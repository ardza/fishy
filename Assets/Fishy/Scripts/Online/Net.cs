using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

namespace Fishy
{
    /// <summary>
    /// Online co-op for up to 4 fishers. The host makes a Unity Relay allocation and gets a short join
    /// code; friends type the code to join, with no router setup. Messages go straight over Unity
    /// Transport. Builds must match: a friend on a different version is turned away with a message.
    ///
    /// This first slice shares the fishers: where everyone is, what they're doing (walking, casting,
    /// reeling, swinging), their fisher, hat, outfit, rod and weapon. Each player still has their own
    /// fish and coins for now.
    /// </summary>
    public class Net : MonoBehaviour
    {
        /// <summary>Bump when the messages change, so old and new builds refuse each other.</summary>
        public const int Protocol = 2;
        public const int MaxPlayers = 4;
        public const ushort LocalPort = 7777;
        const float SendRate = 20f;
        const float JoinTimeout = 20f;

        /// <summary>Both sides must match exactly to play together.</summary>
        public static string GameVersion => Application.version + "/p" + Protocol;

        public enum Role { Offline, Starting, Host, Client }

        public static Role Mode { get; private set; }
        public static bool Online => Mode == Role.Host || Mode == Role.Client;
        public static bool IsHost => Mode == Role.Host;
        public static bool Busy => Mode == Role.Starting;
        public static string JoinCode { get; private set; }
        /// <summary>Last thing worth telling the player (errors, "Joining..."). Cleared when it goes stale.</summary>
        public static string Status { get; private set; }
        public static float StatusAt { get; private set; }
        public static int LocalId { get; private set; }
        public static int PlayerCount => Online ? 1 + remotes.Count : 1;
        /// <summary>Friends' fishers in your game.</summary>
        public static IEnumerable<RemoteFisher> Friends => remotes.Values;

        /// <summary>Hosting started, or the host let us in.</summary>
        public static event Action Connected;

        static Net instance;
        /// <summary>Bumped on every start and stop, so a slow Relay reply from an old attempt is ignored.</summary>
        static int session;
        static readonly Dictionary<int, RemoteFisher> remotes = new Dictionary<int, RemoteFisher>();

        enum Msg : byte { Hello = 1, Welcome = 2, Refuse = 3, State = 4, Look = 5, Left = 6, FishState = 7, FishGone = 8, FishHit = 9, FishBite = 10, Revive = 11 }
        const byte Everyone = 255;

        /// <summary>One fish message. Which fields are used depends on the type.</summary>
        struct FishMsg
        {
            public Msg Type;
            public byte To, From;
            public uint Key;
            public byte Spec, State;
            public Vector3 Position, HitFrom;
            public Quaternion Rotation;
            public float Health, Damage, Knockback, Poise;
            public bool Telegraph, Heavy, Caught;
            public int Value;
            public string Name;
        }

        class Peer
        {
            public NetworkConnection Conn;
            public int Id;
            public bool Welcomed;
            public float KickAt;     // drop at this time (no hello, or refused)
        }

        struct LookMsg
        {
            public int Id;
            public FisherKind Kind;
            public FisherBuilder.Loadout Gear;
        }

        NetworkDriver driver;
        NetworkPipeline reliable, unreliable;
        bool hosting;
        readonly List<Peer> peers = new List<Peer>();
        NetworkConnection server;
        float startedAt, sendT, lookT, fishT;
        string sentLookKey;
        string refusedBecause;
        readonly Dictionary<int, LookMsg> looks = new Dictionary<int, LookMsg>();   // host: everyone's latest look
        PlayerController me;

        // ---------- setup ----------

        public static Net Ensure()
        {
            if (instance == null) instance = new GameObject("Online").AddComponent<Net>();
            return instance;
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
        }

        void OnDestroy()
        {
            if (instance != this) return;
            Shutdown();
            instance = null;
        }

        void OnApplicationQuit() => Shutdown();

        /// <summary>Start hosting or joining from -host / -join.</summary>
        public static void FromCommandLine()
        {
            if (CommandLine.Host) Host(CommandLine.Local);
            else if (CommandLine.Join)
            {
                string code = CommandLine.Code;
                if (string.IsNullOrEmpty(code)) code = CommandLine.Local ? "LOCAL" : CommandLine.SavedCode();
                if (string.IsNullOrEmpty(code)) Say("No join code. Start the other copy with -host first, or use -join CODE.");
                else Join(code);
            }
        }

        static void Say(string s)
        {
            Status = s;
            StatusAt = Time.unscaledTime;
            if (!string.IsNullOrEmpty(s)) Debug.Log("[Fishy co-op] " + s);
        }

        static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();
                if (!string.IsNullOrEmpty(CommandLine.Profile)) options.SetProfile(CommandLine.Profile);
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        static string Friendly(Exception e)
        {
            string m = e.Message ?? e.GetType().Name;
            string low = m.ToLowerInvariant();
            if (low.Contains("join code") || low.Contains("not found")) return "That code didn't work. Check it and try again.";
            if (low.Contains("project") || low.Contains("cloud") || low.Contains("environment"))
                return "This copy isn't linked to the Fishy Unity Cloud project, or Relay isn't turned on. (" + m + ")";
            if (low.Contains("network") || low.Contains("timeout") || low.Contains("connect"))
                return "Couldn't reach Unity's servers. Check the internet connection. (" + m + ")";
            return m.Length > 160 ? m.Substring(0, 160) : m;
        }

        /// <summary>Start a co-op game others can join. local: skip Relay (this PC or home network only).</summary>
        public static async void Host(bool local = false)
        {
            var n = Ensure();
            if (Mode != Role.Offline) return;
            Mode = Role.Starting;
            int mine = ++session;
            Say(local ? "Starting a local co-op game..." : "Starting co-op...");
            try
            {
                Allocation alloc = null;
                string code = "LOCAL";
                if (!local)
                {
                    await SignIn();
                    alloc = await RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);
                    code = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);
                }
                if (n == null || mine != session || Mode != Role.Starting) return;   // left while waiting

                var settings = new NetworkSettings(Allocator.Temp);
                if (!local)
                {
                    var relay = alloc.ToRelayServerData("dtls");
                    settings.WithRelayParameters(ref relay);
                }
                n.driver = NetworkDriver.Create(settings);
                n.MakePipelines();
                var at = local ? NetworkEndpoint.AnyIpv4.WithPort(LocalPort) : NetworkEndpoint.AnyIpv4;
                if (n.driver.Bind(at) != 0) throw new Exception(local ? $"Port {LocalPort} is already in use." : "Couldn't open a network connection.");
                if (n.driver.Listen() != 0) throw new Exception("Couldn't start listening for friends.");

                n.hosting = true;
                JoinCode = code;
                LocalId = 0;
                Mode = Role.Host;
                n.sentLookKey = null;
                CommandLine.SaveCode(code);
                Say(null);
                Connected?.Invoke();
            }
            catch (Exception e)
            {
                if (mine != session) return;   // an old attempt: don't touch the new one
                n?.Shutdown();
                Say("Couldn't start co-op: " + Friendly(e));
            }
        }

        /// <summary>Join with a Relay code, "LOCAL" for this PC, or an IP address on your home network.</summary>
        public static async void Join(string code)
        {
            var n = Ensure();
            if (Mode != Role.Offline) return;
            code = (code ?? "").Trim();
            if (code.Length == 0) { Say("Type the host's join code first."); return; }
            Mode = Role.Starting;
            int mine = ++session;
            Say("Joining " + code + "...");
            try
            {
                bool direct = code.Equals("LOCAL", StringComparison.OrdinalIgnoreCase) || code.Contains(".");
                JoinAllocation join = null;
                NetworkEndpoint to = default;
                if (direct)
                {
                    if (code.Equals("LOCAL", StringComparison.OrdinalIgnoreCase)) to = NetworkEndpoint.LoopbackIpv4.WithPort(LocalPort);
                    else if (!NetworkEndpoint.TryParse(code, LocalPort, out to)) throw new Exception("That doesn't look like an IP address.");
                }
                else
                {
                    code = code.ToUpperInvariant();
                    await SignIn();
                    join = await RelayService.Instance.JoinAllocationAsync(code);
                }
                if (n == null || mine != session || Mode != Role.Starting) return;

                var settings = new NetworkSettings(Allocator.Temp);
                if (!direct)
                {
                    var relay = join.ToRelayServerData("dtls");
                    settings.WithRelayParameters(ref relay);
                    to = relay.Endpoint;
                }
                n.driver = NetworkDriver.Create(settings);
                n.MakePipelines();
                if (!direct && n.driver.Bind(NetworkEndpoint.AnyIpv4) != 0) throw new Exception("Couldn't open a network connection.");
                n.server = n.driver.Connect(to);
                n.hosting = false;
                n.startedAt = Time.unscaledTime;
                JoinCode = code;
                // Mode stays Starting until the host says welcome.
            }
            catch (Exception e)
            {
                if (mine != session) return;
                n?.Shutdown();
                Say("Couldn't join: " + Friendly(e));
            }
        }

        /// <summary>Leave co-op and go back to playing solo.</summary>
        public static void Leave()
        {
            if (instance != null) instance.Shutdown();
            Say(null);
        }

        void MakePipelines()
        {
            reliable = driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));
            unreliable = driver.CreatePipeline(typeof(UnreliableSequencedPipelineStage));
        }

        void Shutdown()
        {
            session++;
            if (driver.IsCreated)
            {
                foreach (var p in peers) if (p.Conn.IsCreated) driver.Disconnect(p.Conn);
                if (server.IsCreated) driver.Disconnect(server);
                driver.ScheduleUpdate().Complete();   // flush the goodbyes
                driver.Dispose();
            }
            driver = default;
            peers.Clear();
            server = default;
            looks.Clear();
            foreach (var r in remotes.Values) if (r != null) Destroy(r.gameObject);
            remotes.Clear();
            RemovePuppetFish(-1);
            Fish.ClearNetKeys();   // our fish go back to being only ours
            recentlyGone.Clear();
            hosting = false;
            refusedBecause = null;
            Mode = Role.Offline;
            JoinCode = null;
        }

        // ---------- loop ----------

        void Update()
        {
            if (!driver.IsCreated) return;
            driver.ScheduleUpdate().Complete();
            if (hosting) HostUpdate();
            else ClientUpdate();
            if (!driver.IsCreated) return;   // shut down while handling messages

            if (Online)
            {
                sendT -= Time.unscaledDeltaTime;
                if (sendT <= 0f) { sendT = 1f / SendRate; SendMyState(); }
                lookT -= Time.unscaledDeltaTime;
                if (lookT <= 0f) { lookT = 0.5f; SendMyLookIfChanged(); }
                fishT -= Time.unscaledDeltaTime;
                if (fishT <= 0f) { fishT = 1f / 15f; SendMyFish(); }
            }
        }

        void HostUpdate()
        {
            while (true)
            {
                var c = driver.Accept();
                if (!c.IsCreated) break;
                peers.Add(new Peer { Conn = c, Id = NextId(), KickAt = Time.unscaledTime + 10f });
            }

            for (int i = peers.Count - 1; i >= 0; i--)
            {
                var p = peers[i];
                bool gone = false;
                NetworkEvent.Type t;
                while (!gone && (t = driver.PopEventForConnection(p.Conn, out var r)) != NetworkEvent.Type.Empty)
                {
                    if (t == NetworkEvent.Type.Data) HostReceive(p, ref r);
                    else if (t == NetworkEvent.Type.Disconnect) gone = true;
                }
                if (!gone && p.KickAt > 0f && Time.unscaledTime > p.KickAt)
                {
                    driver.Disconnect(p.Conn);
                    gone = true;
                }
                if (gone) DropPeer(i);
            }
        }

        int NextId()
        {
            for (int id = 1; id < 16; id++)
            {
                bool used = false;
                foreach (var p in peers) if (p.Id == id) { used = true; break; }
                if (!used) return id;
            }
            return 15;
        }

        void DropPeer(int index)
        {
            var p = peers[index];
            peers.RemoveAt(index);
            if (!p.Welcomed) return;
            looks.Remove(p.Id);
            RemoveRemote(p.Id, true);
            RemovePuppetFish(p.Id);
            foreach (var o in peers)
                if (o.Welcomed && Begin(reliable, o.Conn, Msg.Left, out var w)) { w.WriteByte((byte)p.Id); End(w); }
        }

        void HostReceive(Peer p, ref DataStreamReader r)
        {
            var type = (Msg)r.ReadByte();
            if (type == Msg.Hello)
            {
                int protocol = r.ReadInt();
                string version = ReadStr(ref r);
                if (protocol != Protocol || version != GameVersion)
                {
                    Refuse(p, $"Different version of Fishy. Host has {GameVersion}, you have {version}. Use the same build.");
                    return;
                }
                int welcomed = 0;
                foreach (var o in peers) if (o.Welcomed) welcomed++;
                if (welcomed + 1 >= MaxPlayers) { Refuse(p, "That game is full (4 fishers)."); return; }

                p.Welcomed = true;
                p.KickAt = 0f;
                if (Begin(reliable, p.Conn, Msg.Welcome, out var w)) { w.WriteByte((byte)p.Id); End(w); }
                // Tell the newcomer what everyone looks like, the host included.
                looks[LocalId] = MyLook();
                foreach (var l in looks.Values) SendLook(p.Conn, l);
                GameState.Say($"P{p.Id + 1} joined", Toon.Lime);
                Sfx.Ui(Sfx.S.Coin, 0.5f);
                return;
            }
            if (!p.Welcomed) return;

            if (type == Msg.State)
            {
                var s = ReadState(ref r);
                if (r.HasFailedReads) return;
                s.Id = p.Id;   // never trust the id a client claims
                ApplyState(s);
                foreach (var o in peers)
                    if (o != p && o.Welcomed && Begin(unreliable, o.Conn, Msg.State, out var w)) { WriteState(ref w, s); End(w); }
            }
            else if (type == Msg.FishState || type == Msg.FishGone || type == Msg.FishHit || type == Msg.FishBite || type == Msg.Revive)
            {
                var m = ReadFish(type, ref r);
                if (r.HasFailedReads) return;
                m.From = (byte)p.Id;   // never trust who a client says it is
                // A client can only speak for its own fish.
                if ((type == Msg.FishState || type == Msg.FishGone) && (m.Key >> 24) != (uint)p.Id) return;
                Route(m, p);
            }
            else if (type == Msg.Look)
            {
                var l = ReadLook(ref r);
                if (r.HasFailedReads) return;
                l.Id = p.Id;
                looks[p.Id] = l;
                ApplyLook(l);
                foreach (var o in peers) if (o != p && o.Welcomed) SendLook(o.Conn, l);
            }
        }

        void Refuse(Peer p, string reason)
        {
            if (Begin(reliable, p.Conn, Msg.Refuse, out var w)) { WriteStr(ref w, reason); End(w); }
            p.KickAt = Time.unscaledTime + 1.5f;   // give the message time to arrive
        }

        void ClientUpdate()
        {
            NetworkEvent.Type t;
            while (driver.IsCreated && (t = driver.PopEventForConnection(server, out var r)) != NetworkEvent.Type.Empty)
            {
                if (t == NetworkEvent.Type.Connect)
                {
                    if (Begin(reliable, server, Msg.Hello, out var w))
                    {
                        w.WriteInt(Protocol);
                        WriteStr(ref w, GameVersion);
                        End(w);
                    }
                }
                else if (t == NetworkEvent.Type.Data) ClientReceive(ref r);
                else if (t == NetworkEvent.Type.Disconnect)
                {
                    bool wasIn = Mode == Role.Client;
                    string why = refusedBecause;
                    Shutdown();
                    if (why != null) Say(why);
                    else Say(wasIn ? "Lost connection to the host." : "Couldn't connect to that game.");
                    return;
                }
            }
            if (Mode == Role.Starting && Time.unscaledTime - startedAt > JoinTimeout)
            {
                Shutdown();
                Say("The host didn't answer. Check the code and that their game is still running.");
            }
        }

        void ClientReceive(ref DataStreamReader r)
        {
            var type = (Msg)r.ReadByte();
            switch (type)
            {
                case Msg.Welcome:
                    LocalId = r.ReadByte();
                    Mode = Role.Client;
                    sentLookKey = null;
                    Say(null);
                    GameState.Say("Joined the co-op game!", Toon.Lime);
                    Connected?.Invoke();
                    break;
                case Msg.Refuse:
                    refusedBecause = ReadStr(ref r);
                    Say(refusedBecause);
                    break;
                case Msg.State:
                {
                    var s = ReadState(ref r);
                    if (!r.HasFailedReads && s.Id != LocalId) ApplyState(s);
                    break;
                }
                case Msg.Look:
                {
                    var l = ReadLook(ref r);
                    if (!r.HasFailedReads && l.Id != LocalId) ApplyLook(l);
                    break;
                }
                case Msg.Left:
                {
                    int id = r.ReadByte();
                    RemoveRemote(id, true);
                    RemovePuppetFish(id);
                    break;
                }
                case Msg.FishState:
                case Msg.FishGone:
                case Msg.FishHit:
                case Msg.FishBite:
                case Msg.Revive:
                {
                    var m = ReadFish(type, ref r);
                    if (!r.HasFailedReads) HandleFish(m);
                    break;
                }
            }
        }

        // ---------- my fisher ----------

        PlayerController Me
        {
            get
            {
                if (me == null) me = FindAnyObjectByType<PlayerController>();
                return me;
            }
        }

        LookMsg MyLook()
        {
            var p = Me;
            return new LookMsg { Id = LocalId, Kind = p != null ? p.Kind : FisherKind.Harpooner, Gear = FisherBuilder.Loadout.Mine };
        }

        void SendMyLookIfChanged()
        {
            var l = MyLook();
            string key = l.Kind + "|" + l.Gear.Key;
            if (key == sentLookKey) return;
            sentLookKey = key;
            if (hosting)
            {
                looks[LocalId] = l;
                foreach (var p in peers) if (p.Welcomed) SendLook(p.Conn, l);
            }
            else SendLook(server, l);
        }

        void SendMyState()
        {
            var p = Me;
            if (p == null) return;
            var s = new RemoteFisher.State
            {
                Id = LocalId,
                Position = p.transform.position,
                Yaw = p.transform.eulerAngles.y,
                Mode = (byte)p.Mode,
                Dead = p.Stats != null && p.Stats.IsDead,
            };
            var rod = p.Rod;
            if (rod != null && rod.BobberOut)
            {
                s.Bobber = true;
                s.BobberPos = rod.BobberPosition;
                s.LineTight = rod.LineTightness;
            }
            var anim = p.Rig != null ? p.Rig.Anim : null;
            if (anim != null)
            {
                s.Base = anim.NetBase; s.BaseTime = anim.NetBaseTime;
                s.Upper = anim.NetUpper; s.UpperTime = anim.NetUpperTime;
            }
            if (hosting)
            {
                foreach (var o in peers)
                    if (o.Welcomed && Begin(unreliable, o.Conn, Msg.State, out var w)) { WriteState(ref w, s); End(w); }
            }
            else if (Begin(unreliable, server, Msg.State, out var w)) { WriteState(ref w, s); End(w); }
        }

        // ---------- remote fishers ----------

        static RemoteFisher Remote(int id)
        {
            if (remotes.TryGetValue(id, out var r) && r != null) return r;
            r = new GameObject("Co-op P" + (id + 1)).AddComponent<RemoteFisher>();
            r.Id = id;
            remotes[id] = r;
            return r;
        }

        static void RemoveRemote(int id, bool announce)
        {
            if (!remotes.TryGetValue(id, out var r)) return;
            remotes.Remove(id);
            if (r != null) Destroy(r.gameObject);
            if (announce) GameState.Say($"P{id + 1} left", Toon.Sand);
        }

        static void ApplyState(RemoteFisher.State s) => Remote(s.Id).ApplyState(s);
        static void ApplyLook(LookMsg l) => Remote(l.Id).ApplyLook(l.Kind, l.Gear);

        // ---------- shared fish ----------

        static void RemovePuppetFish(int ownerId)
        {
            for (int i = Fish.All.Count - 1; i >= 0; i--)
            {
                var f = Fish.All[i];
                if (f != null && f.Puppet && (ownerId < 0 || (f.NetKey >> 24) == (uint)ownerId)) Destroy(f.gameObject);
            }
        }

        void SendMyFish()
        {
            foreach (var f in Fish.All)
            {
                if (f == null || !f.SharedByMe) continue;
                Send(new FishMsg
                {
                    Type = Msg.FishState, To = Everyone, Key = f.NetKey, Spec = (byte)Mathf.Max(0, f.SpecIndex),
                    State = (byte)f.Current, Position = f.transform.position, Rotation = f.transform.rotation,
                    Health = f.Health, Telegraph = f.IsTelegraphing
                });
            }
        }

        public static void SendFishGone(uint key, bool caught, int value, string name)
        {
            if (instance == null || !Online) return;
            instance.Send(new FishMsg { Type = Msg.FishGone, To = Everyone, Key = key, Caught = caught, Value = value, Name = name });
        }

        public static void SendFishHit(uint key, float damage, Vector3 from, float knockback, bool heavy, float poiseMult)
        {
            if (instance == null || !Online) return;
            instance.Send(new FishMsg
            {
                Type = Msg.FishHit, To = (byte)(key >> 24), Key = key, Damage = damage, HitFrom = from,
                Knockback = knockback, Heavy = heavy, Poise = poiseMult
            });
        }

        public static void SendFishBite(int friendId, float damage, Vector3 from)
        {
            if (instance == null || !Online) return;
            instance.Send(new FishMsg { Type = Msg.FishBite, To = (byte)friendId, Damage = damage, HitFrom = from });
        }

        /// <summary>Feed a downed friend a snack.</summary>
        public static void SendRevive(int friendId)
        {
            if (instance == null || !Online) return;
            instance.Send(new FishMsg { Type = Msg.Revive, To = (byte)friendId });
        }

        /// <summary>Send from this game: a client sends everything to the host, who passes it on.</summary>
        void Send(FishMsg m)
        {
            m.From = (byte)LocalId;
            var pipe = m.Type == Msg.FishState ? unreliable : reliable;
            if (!hosting)
            {
                if (Begin(pipe, server, m.Type, out var w)) { WriteFish(ref w, m); End(w); }
                return;
            }
            foreach (var p in peers)
                if (p.Welcomed && (m.To == Everyone || m.To == p.Id) && Begin(pipe, p.Conn, m.Type, out var w)) { WriteFish(ref w, m); End(w); }
        }

        /// <summary>Host: a fish message from a client. Pass it on and/or handle it here.</summary>
        void Route(FishMsg m, Peer sender)
        {
            var pipe = m.Type == Msg.FishState ? unreliable : reliable;
            foreach (var p in peers)
            {
                if (p == sender || !p.Welcomed) continue;
                if ((m.To == Everyone || m.To == p.Id) && Begin(pipe, p.Conn, m.Type, out var w)) { WriteFish(ref w, m); End(w); }
            }
            if (m.To == Everyone || m.To == LocalId) HandleFish(m);
        }

        // Fish that just ended. A late, out-of-order state update for one mustn't bring it back as a ghost.
        static readonly Dictionary<uint, float> recentlyGone = new Dictionary<uint, float>();

        static bool JustGone(uint key)
        {
            if (!recentlyGone.TryGetValue(key, out float at)) return false;
            if (Time.unscaledTime - at < 5f) return true;
            recentlyGone.Remove(key);
            return false;
        }

        static void HandleFish(FishMsg m)
        {
            switch (m.Type)
            {
                case Msg.FishState:
                {
                    if ((m.Key >> 24) == (uint)LocalId) return;   // our own fish echoed back
                    if (JustGone(m.Key)) return;
                    var f = Fish.Find(m.Key);
                    if (f == null) f = Fish.SpawnPuppet(m.Spec, m.Key, m.Position, m.Rotation);
                    if (f.Puppet) f.ApplyNet((Fish.State)m.State, m.Position, m.Rotation, m.Health, m.Telegraph);
                    break;
                }
                case Msg.FishGone:
                {
                    recentlyGone[m.Key] = Time.unscaledTime;
                    var f = Fish.Find(m.Key);
                    if (f != null && f.Puppet) f.NetGone(m.Caught, m.Value);
                    break;
                }
                case Msg.FishHit:
                {
                    var f = Fish.Find(m.Key);
                    if (f != null && !f.Puppet) f.TakeHit(m.Damage, m.HitFrom, m.Knockback, m.Heavy, m.Poise);
                    break;
                }
                case Msg.Revive:
                {
                    var me = instance != null ? instance.Me : null;
                    if (me != null && me.Stats != null) me.Stats.Revive($"P{m.From + 1}");
                    break;
                }
                case Msg.FishBite:
                {
                    var me = instance != null ? instance.Me : null;
                    if (me != null && me.Stats != null && me.Stats.TakeHit(m.Damage, m.HitFrom))
                        me.Nudge((me.transform.position - m.HitFrom).normalized * 6f);
                    break;
                }
            }
        }

        static void WriteFish(ref DataStreamWriter w, FishMsg m)
        {
            w.WriteByte(m.To);
            w.WriteByte(m.From);
            switch (m.Type)
            {
                case Msg.FishState:
                    w.WriteUInt(m.Key); w.WriteByte(m.Spec); w.WriteByte((byte)(m.State | (m.Telegraph ? 0x80 : 0)));
                    WriteVec(ref w, m.Position);
                    w.WriteFloat(m.Rotation.x); w.WriteFloat(m.Rotation.y); w.WriteFloat(m.Rotation.z); w.WriteFloat(m.Rotation.w);
                    w.WriteFloat(m.Health);
                    break;
                case Msg.FishGone:
                    w.WriteUInt(m.Key); w.WriteByte((byte)(m.Caught ? 1 : 0)); w.WriteInt(m.Value); WriteStr(ref w, m.Name);
                    break;
                case Msg.FishHit:
                    w.WriteUInt(m.Key); w.WriteFloat(m.Damage); WriteVec(ref w, m.HitFrom);
                    w.WriteFloat(m.Knockback); w.WriteByte((byte)(m.Heavy ? 1 : 0)); w.WriteFloat(m.Poise);
                    break;
                case Msg.FishBite:
                    w.WriteFloat(m.Damage); WriteVec(ref w, m.HitFrom);
                    break;
            }
        }

        static FishMsg ReadFish(Msg type, ref DataStreamReader r)
        {
            var m = new FishMsg { Type = type, To = r.ReadByte(), From = r.ReadByte() };
            switch (type)
            {
                case Msg.FishState:
                {
                    m.Key = r.ReadUInt(); m.Spec = r.ReadByte();
                    int s = r.ReadByte();
                    m.State = (byte)(s & 0x7F); m.Telegraph = (s & 0x80) != 0;
                    m.Position = ReadVec(ref r);
                    var q = new Quaternion(r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat());
                    m.Rotation = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.5f ? q : Quaternion.identity;
                    m.Health = r.ReadFloat();
                    if (m.State > (byte)Fish.State.Dead) m.State = (byte)Fish.State.Land;
                    break;
                }
                case Msg.FishGone:
                    m.Key = r.ReadUInt(); m.Caught = r.ReadByte() == 1; m.Value = Mathf.Clamp(r.ReadInt(), 0, 10000); m.Name = ReadStr(ref r);
                    break;
                case Msg.FishHit:
                    m.Key = r.ReadUInt(); m.Damage = Mathf.Clamp(r.ReadFloat(), 0f, 500f); m.HitFrom = ReadVec(ref r);
                    m.Knockback = Mathf.Clamp(r.ReadFloat(), 0f, 50f); m.Heavy = r.ReadByte() == 1; m.Poise = Mathf.Clamp(r.ReadFloat(), 0f, 5f);
                    break;
                case Msg.FishBite:
                    m.Damage = Mathf.Clamp(r.ReadFloat(), 0f, 500f); m.HitFrom = ReadVec(ref r);
                    break;
            }
            return m;
        }

        static void WriteVec(ref DataStreamWriter w, Vector3 v) { w.WriteFloat(v.x); w.WriteFloat(v.y); w.WriteFloat(v.z); }
        static Vector3 ReadVec(ref DataStreamReader r) => new Vector3(r.ReadFloat(), r.ReadFloat(), r.ReadFloat());

        // ---------- messages ----------

        void End(DataStreamWriter w)
        {
            int result = driver.EndSend(w);
            if (result < 0) Debug.LogWarning("[Fishy co-op] A message didn't send (error " + result + ").");
        }

        bool Begin(NetworkPipeline pipe, NetworkConnection c, Msg type, out DataStreamWriter w)
        {
            if (driver.BeginSend(pipe, c, out w) != 0) return false;
            w.WriteByte((byte)type);
            return true;
        }

        void SendLook(NetworkConnection c, LookMsg l)
        {
            if (!Begin(reliable, c, Msg.Look, out var w)) return;
            w.WriteByte((byte)l.Id);
            w.WriteByte((byte)l.Kind);
            WriteStr(ref w, l.Gear.Hat);
            WriteStr(ref w, l.Gear.Outfit);
            WriteStr(ref w, l.Gear.Rod);
            WriteStr(ref w, l.Gear.Reel);
            WriteStr(ref w, l.Gear.Weapon);
            End(w);
        }

        static LookMsg ReadLook(ref DataStreamReader r)
        {
            var l = new LookMsg { Id = r.ReadByte() };
            int k = r.ReadByte();
            l.Kind = k >= 0 && k <= 2 ? (FisherKind)k : FisherKind.Harpooner;
            l.Gear = new FisherBuilder.Loadout
            {
                Hat = ReadStr(ref r), Outfit = ReadStr(ref r), Rod = ReadStr(ref r), Reel = ReadStr(ref r), Weapon = ReadStr(ref r)
            };
            return l;
        }

        static void WriteState(ref DataStreamWriter w, RemoteFisher.State s)
        {
            w.WriteByte((byte)s.Id);
            w.WriteFloat(s.Position.x); w.WriteFloat(s.Position.y); w.WriteFloat(s.Position.z);
            w.WriteFloat(s.Yaw);
            w.WriteByte((byte)(s.Mode | (s.Dead ? 0x80 : 0) | (s.Bobber ? 0x40 : 0)));
            WriteStr(ref w, s.Base); w.WriteFloat(s.BaseTime);
            WriteStr(ref w, s.Upper); w.WriteFloat(s.UpperTime);
            if (s.Bobber) { WriteVec(ref w, s.BobberPos); w.WriteByte((byte)Mathf.RoundToInt(Mathf.Clamp01(s.LineTight) * 255f)); }
        }

        static RemoteFisher.State ReadState(ref DataStreamReader r)
        {
            var s = new RemoteFisher.State { Id = r.ReadByte() };
            s.Position = new Vector3(r.ReadFloat(), r.ReadFloat(), r.ReadFloat());
            s.Yaw = r.ReadFloat();
            int f = r.ReadByte();
            s.Mode = (byte)(f & 0x3F);
            s.Dead = (f & 0x80) != 0;
            s.Bobber = (f & 0x40) != 0;
            s.Base = ReadStr(ref r); s.BaseTime = r.ReadFloat();
            s.Upper = ReadStr(ref r); s.UpperTime = r.ReadFloat();
            if (s.Bobber) { s.BobberPos = ReadVec(ref r); s.LineTight = r.ReadByte() / 255f; }
            return s;
        }

        // Short ASCII strings: a length byte, then one byte per character.
        static void WriteStr(ref DataStreamWriter w, string s)
        {
            s = s ?? "";
            int n = Mathf.Min(s.Length, 200);
            w.WriteByte((byte)n);
            for (int i = 0; i < n; i++) w.WriteByte(s[i] < 128 ? (byte)s[i] : (byte)'?');
        }

        static string ReadStr(ref DataStreamReader r)
        {
            int n = r.ReadByte();
            if (n == 0) return null;
            var c = new char[n];
            for (int i = 0; i < n; i++) c[i] = (char)r.ReadByte();
            return new string(c);
        }

        // ---------- on screen ----------

        void OnGUI()
        {
            float s = UIDraw.Scale;
            bool menu = GameMenu.Open;
            // Errors and progress show on the menus too; the co-op chip only in play.
            if (!string.IsNullOrEmpty(Status) && (Busy || Time.unscaledTime - StatusAt < 8f) && !menu)
                Chip(new Rect(Screen.width / 2f - 360 * s, 70 * s, 720 * s, 40 * s), Status, Toon.Sand, s);
            if (!Online || menu || Shop.IsOpen) return;
            string text = IsHost
                ? $"CO-OP   ·   code {JoinCode}   ·   {PlayerCount}/{MaxPlayers}"
                : $"CO-OP   ·   P{LocalId + 1}   ·   {PlayerCount} fishers";
            Chip(new Rect(Screen.width - 430 * s, 18 * s, 410 * s, 36 * s), text, Toon.Teal, s);
        }

        static void Chip(Rect r, string text, Color c, float s)
        {
            UIDraw.Box(r, c, 3 * s);
            var st = UIDraw.Style(17, true, TextAnchor.MiddleCenter);
            st.wordWrap = true;
            GUI.Label(r, text, st);
        }
    }
}
