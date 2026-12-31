using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// The title screen and the pause menu. The game opens on the title, with the camera drifting
    /// over the lake. Esc or Options pauses (Options at the Bait Shack counter still opens the shop).
    /// Pages: main, settings (volume, camera speed, invert Y, rumble). Mouse, keyboard and controller.
    /// </summary>
    [DefaultExecutionOrder(1000)]   // after the follow camera, so the title shot wins
    public class GameMenu : MonoBehaviour
    {
        enum Screen { None, Title, Pause }
        enum Page { Main, Settings, ConfirmQuit, Join }

        static GameMenu instance;
        static int closedFrame = -1;

        /// <summary>The title or pause menu is showing.</summary>
        public static bool Open => instance != null && instance.screen != Screen.None;
        public static bool Paused => instance != null && instance.screen == Screen.Pause;
        /// <summary>True while open and on the frame it closed, so the closing press doesn't leak into play.</summary>
        public static bool Blocking => Open || closedFrame == Time.frameCount;

        public PlayerController Player;
        public Shop Shop;
        public ThirdPersonCamera Cam;

        Screen screen = Screen.Title;
        Page page = Page.Main;
        int row;
        float openedAt;
        string code = "";
        string note;
        float noteUntil;

        struct Row
        {
            public string Title, Blurb, Value;
            public bool Disabled;
            public Action Act;
            public Action<int> Adjust;   // left / right
        }
        readonly List<Row> rows = new List<Row>();

        void Awake()
        {
            instance = this;
            Settings.EnsureLoaded();
        }

        void Start()
        {
            Net.Connected += OnNetConnected;
            if (CommandLine.AutoNet)
            {
                // Testing with -host / -join: straight into the game.
                screen = Screen.Title;
                Play();
                Net.FromCommandLine();
            }
            else ShowTitle();
        }

        void OnNetConnected()
        {
            if (Net.IsHost && JoinCodeIsRelay)
            {
                GUIUtility.systemCopyBuffer = Net.JoinCode;
                GameState.Say($"Invite code {Net.JoinCode} copied: send it to your friends", Toon.Lime);
            }
            if (screen == Screen.Title) Play();
            else if (screen == Screen.Pause) Time.timeScale = 1f;   // co-op started from the pause menu
        }

        static bool JoinCodeIsRelay => Net.JoinCode != null && Net.JoinCode != "LOCAL";

        void Note(string text)
        {
            note = text;
            noteUntil = Time.unscaledTime + 2.5f;
        }

        void OnDestroy()
        {
            Net.Connected -= OnNetConnected;
            if (instance == this)
            {
                if (screen == Screen.Pause) Time.timeScale = 1f;
                instance = null;
            }
        }

        // ---------- open / close ----------

        void ShowTitle()
        {
            if (screen == Screen.Pause) Time.timeScale = 1f;
            screen = Screen.Title;
            page = Page.Main;
            row = 0;
            openedAt = Time.unscaledTime;
            FreeCursor();
        }

        void Pause()
        {
            screen = Screen.Pause;
            page = Page.Main;
            row = 0;
            openedAt = Time.unscaledTime;
            // In co-op the world keeps going for your friends (and your fish), so only solo pauses time.
            if (!Net.Online) Time.timeScale = 0f;
            GameInput.StopRumble();
            FreeCursor();
            Sfx.Ui(Sfx.S.Blip, 0.5f);
        }

        void Play()
        {
            if (screen == Screen.Pause) Time.timeScale = 1f;
            screen = Screen.None;
            closedFrame = Time.frameCount;
            if (GameInput.Current == GameInput.Device.KeyboardMouse)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            Sfx.Ui(Sfx.S.Blip, 0.5f);
        }

        static void FreeCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------- input ----------

        void Update()
        {
            if (screen == Screen.None)
            {
                if (!GameInput.PauseDown || Shop == null || Shop.Blocking) return;
                // Options / Start also opens the shop: at the counter it's the shop's press.
                bool padStart = !GameInput.EscapeDown;
                if (padStart && Shop.PlayerNear) return;
                Pause();
                return;
            }

            // Don't let the press that opened the menu also pick something.
            if (Time.unscaledTime - openedAt < 0.1f) return;

            BuildRows();
            if (GameInput.MenuBackDown || (screen == Screen.Pause && GameInput.PauseDown))
            {
                if (page != Page.Main) { page = Page.Main; row = 0; Sfx.Ui(Sfx.S.Blip, 0.4f); }
                else if (screen == Screen.Pause) Play();
                return;
            }

            bool keyboard = GameInput.Current == GameInput.Device.KeyboardMouse;
            if (page == Page.Join && keyboard)
            {
                // Letters type into the code (see OnGUI), so W/A/S/D don't move the menu here.
                if (GameInput.MenuConfirmDown) StartJoin();
                return;
            }

            var nav = GameInput.MenuNav;
            if (nav.y != 0 && rows.Count > 0)
            {
                // Skip disabled rows.
                int r = row;
                for (int i = 0; i < rows.Count; i++)
                {
                    r = (r - nav.y + rows.Count) % rows.Count;
                    if (!rows[r].Disabled) break;
                }
                if (r != row) { row = r; Sfx.Ui(Sfx.S.Blip, 0.25f); }
            }
            if (nav.x != 0 && row < rows.Count && rows[row].Adjust != null)
            {
                rows[row].Adjust(nav.x);
                Sfx.Ui(Sfx.S.Blip, 0.3f);
            }
            if (GameInput.MenuConfirmDown && row < rows.Count) Activate(row);
        }

        void Activate(int i)
        {
            var r = rows[i];
            if (r.Disabled) return;
            if (r.Act != null) r.Act();
            else if (r.Adjust != null) { r.Adjust(1); Sfx.Ui(Sfx.S.Blip, 0.3f); }
        }

        void GoTo(Page p)
        {
            page = p;
            row = p == Page.Join ? 1 : 0;
            Sfx.Ui(Sfx.S.Blip, 0.4f);
        }

        void StartJoin()
        {
            if (Net.Busy) return;
            if (code.Length == 0) { Note("Type or paste the host's code first"); Sfx.Ui(Sfx.S.Nope, 0.5f); return; }
            Net.Join(code);
            Sfx.Ui(Sfx.S.Blip, 0.5f);
        }

        void PasteCode()
        {
            string clip = GUIUtility.systemCopyBuffer ?? "";
            var b = new System.Text.StringBuilder();
            foreach (char c in clip.Trim())
                if ((char.IsLetterOrDigit(c) || c == '.') && b.Length < 21) b.Append(char.ToUpperInvariant(c));
            if (b.Length == 0) { Note("Nothing to paste: copy the code first"); Sfx.Ui(Sfx.S.Nope, 0.5f); return; }
            code = b.ToString();
            Sfx.Ui(Sfx.S.Blip, 0.4f);
        }

        // ---------- rows ----------

        static string Bar(int v, int max)
        {
            return new string('|', v) + new string('.', max - v) + "  " + v;
        }

        void BuildRows()
        {
            rows.Clear();
            bool title = screen == Screen.Title;
            switch (page)
            {
                case Page.Main:
                    if (title)
                    {
                        bool hasSave = Progression.Data != null && (Progression.Data.totalCaught > 0 || Progression.Coins > 0 || Progression.PlayerLevel > 1);
                        rows.Add(new Row { Title = hasSave ? "Continue" : "Play", Blurb = hasSave ? "Back to the shore" : "Grab a rod and head to the shore", Act = Play });
                        if (Player != null)
                            rows.Add(new Row
                            {
                                Title = "Fisher", Value = "< " + Player.Kind + " >",
                                Blurb = WeaponStats.Current(Player.Kind).Name,
                                Adjust = d => Player.PickFisher((FisherKind)(((int)Player.Kind + d + 3) % 3))
                            });
                        if (!Net.Online)
                        {
                            rows.Add(new Row { Title = "Host co-op", Blurb = Net.Busy ? "Starting..." : "Get a code to send your friends", Disabled = Net.Busy, Act = () => Net.Host() });
                            rows.Add(new Row { Title = "Join co-op", Blurb = "Type a friend's code", Disabled = Net.Busy, Act = () => GoTo(Page.Join) });
                        }
                    }
                    else
                    {
                        rows.Add(new Row { Title = "Resume", Blurb = "Back to it", Act = Play });
                        if (Net.Online)
                        {
                            if (Net.IsHost)
                                rows.Add(new Row
                                {
                                    Title = "Invite code", Value = Net.JoinCode,
                                    Blurb = JoinCodeIsRelay ? $"Copy it and send it to friends   ·   {Net.PlayerCount}/{Net.MaxPlayers} fishers" : "Local game: friends join with -join LOCAL or your IP",
                                    Act = () => { GUIUtility.systemCopyBuffer = Net.JoinCode; Note("Code copied"); Sfx.Ui(Sfx.S.Blip, 0.5f); }
                                });
                            rows.Add(new Row { Title = "Leave co-op", Blurb = Net.IsHost ? "Ends the game for your friends" : "Keep playing solo", Act = () => { Net.Leave(); Note("Left co-op"); } });
                        }
                        else
                            rows.Add(new Row { Title = "Host co-op", Blurb = Net.Busy ? "Starting..." : "Let friends join this game", Disabled = Net.Busy, Act = () => Net.Host() });
                        rows.Add(new Row { Title = "Controls", Blurb = "Show the controls panel", Act = () => { HUD.ShowControls(); Play(); } });
                    }
                    rows.Add(new Row { Title = "Settings", Blurb = "Volume, music, camera, rumble", Act = () => GoTo(Page.Settings) });
                    if (!title) rows.Add(new Row { Title = "Title screen", Blurb = "Your progress is saved", Act = ShowTitle });
                    rows.Add(new Row { Title = "Quit", Blurb = "Your progress is saved", Act = () => GoTo(Page.ConfirmQuit) });
                    break;

                case Page.Settings:
                    rows.Add(new Row { Title = "Volume", Value = Bar(Settings.Volume, 10), Adjust = d => Settings.SetVolume(Settings.Volume + d) });
                    rows.Add(new Row { Title = "Music", Value = Bar(Settings.Music, 10), Adjust = d => Settings.SetMusic(Settings.Music + d) });
                    rows.Add(new Row { Title = "Camera speed", Value = Bar(Settings.CameraSpeed, 10), Adjust = d => Settings.SetCameraSpeed(Settings.CameraSpeed + d) });
                    rows.Add(new Row { Title = "Invert camera Y", Value = Settings.InvertY ? "On" : "Off", Adjust = d => Settings.SetInvertY(!Settings.InvertY) });
                    rows.Add(new Row { Title = "Controller rumble", Value = Settings.Rumble ? "On" : "Off", Adjust = d => { Settings.SetRumble(!Settings.Rumble); if (Settings.Rumble) GameInput.Rumble(0.4f, 0.4f, 0.15f); } });
                    rows.Add(new Row { Title = "Back", Act = () => GoTo(Page.Main) });
                    break;

                case Page.Join:
                    rows.Add(new Row { Title = "Code", Value = code + (Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? "_" : " "), Blurb = "Type it, or paste it" });
                    rows.Add(new Row { Title = "Paste code", Blurb = "From what you copied", Act = PasteCode });
                    rows.Add(new Row { Title = Net.Busy ? "Joining..." : "Join", Disabled = Net.Busy, Act = StartJoin });
                    rows.Add(new Row { Title = "Back", Act = () => GoTo(Page.Main) });
                    break;

                case Page.ConfirmQuit:
                    rows.Add(new Row { Title = "Keep playing", Act = () => GoTo(Page.Main) });
                    rows.Add(new Row { Title = "Quit the game", Act = Quit });
                    break;
            }
            if (row >= rows.Count) row = Mathf.Max(0, rows.Count - 1);
            if (rows.Count > 0 && rows[row].Disabled) row = 0;
        }

        // ---------- title camera ----------

        void LateUpdate()
        {
            if (screen != Screen.Title || Cam == null) return;
            // A slow drift along the shore, looking out over the water with the woods behind.
            float t = Time.unscaledTime * 0.05f;
            var at = new Vector3(Mathf.Sin(t) * 9f, 3.2f + Mathf.Sin(t * 1.7f) * 0.4f, World.ShoreZ - 9f);
            var look = new Vector3(Mathf.Sin(t + 0.6f) * 6f, 0.6f, World.ShoreZ + 12f);
            Cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
        }

        // ---------- drawing ----------

        void OnGUI()
        {
            if (screen == Screen.None) return;
            GUI.depth = -20;
            float s = UIDraw.Scale;
            float sw = UnityEngine.Screen.width, sh = UnityEngine.Screen.height;
            BuildRows();

            if (screen == Screen.Title)
            {
                // Soft fade at the left so the menu reads over the scenery.
                for (int i = 0; i < 16; i++)
                    UIDraw.Fill(new Rect(0, 0, sw * 0.5f * (1f - i / 16f), sh), new Color(0.05f, 0.1f, 0.2f, 0.035f));
                DrawLogo(s, 70 * s, 60 * s);
            }
            else
            {
                UIDraw.Fill(new Rect(0, 0, sw, sh), new Color(0.05f, 0.1f, 0.2f, 0.55f));
                var ps = UIDraw.Style(64, true, TextAnchor.MiddleLeft);
                Shadowed(new Rect(70 * s, 70 * s, 800 * s, 90 * s), "PAUSED", ps, Toon.Sand);
            }

            if (page == Page.Join && Event.current.type == EventType.KeyDown && GameInput.Current == GameInput.Device.KeyboardMouse)
            {
                var e = Event.current;
                if (e.keyCode == KeyCode.Backspace && code.Length > 0) { code = code.Substring(0, code.Length - 1); e.Use(); }
                else if ((char.IsLetterOrDigit(e.character) || e.character == '.') && code.Length < 21)
                {
                    code += char.ToUpperInvariant(e.character);
                    e.Use();
                }
                else if (e.keyCode == KeyCode.V && (e.control || e.command)) { PasteCode(); e.Use(); }
            }

            string heading = page == Page.Settings ? "SETTINGS" : page == Page.ConfirmQuit ? "QUIT FISHY?" : page == Page.Join ? "JOIN A FRIEND" : null;
            float x = 70 * s, y = screen == Screen.Title ? 300 * s : 190 * s;
            float w = 520 * s, rowH = 62 * s;
            if (heading != null)
            {
                GUI.Label(new Rect(x, y, w, 40 * s), heading, Colored(UIDraw.Style(26), Toon.Sand));
                y += 48 * s;
            }

            var titleS = UIDraw.Style(24);
            var blurbS = UIDraw.Style(15, false);
            var valueS = UIDraw.Style(20, true, TextAnchor.MiddleRight);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                bool sel = i == row;
                var rr = new Rect(x + (sel ? 14 * s : 0f), y + i * (rowH + 8 * s), w, rowH);
                var old = GUI.color;
                if (r.Disabled) GUI.color = new Color(1, 1, 1, 0.55f);
                UIDraw.Box(rr, sel ? Color.white : Toon.Hex("FFF1C9"), (sel ? 4 : 2) * s);
                bool hasBlurb = !string.IsNullOrEmpty(r.Blurb);
                GUI.Label(new Rect(rr.x + 20 * s, rr.y + (hasBlurb ? 6 * s : 0f), rr.width * 0.6f, hasBlurb ? 30 * s : rr.height), r.Title, titleS);
                if (hasBlurb) GUI.Label(new Rect(rr.x + 20 * s, rr.y + 34 * s, rr.width - 30 * s, 22 * s), r.Blurb, blurbS);
                if (!string.IsNullOrEmpty(r.Value)) GUI.Label(new Rect(rr.x, rr.y, rr.width - 20 * s, hasBlurb ? 36 * s : rr.height), r.Value, valueS);
                GUI.color = old;
                if (!r.Disabled && GUI.Button(rr, GUIContent.none, GUIStyle.none))
                {
                    row = i;
                    if (r.Adjust != null && r.Act == null)
                    {
                        // Click the right half to raise, the left half to lower.
                        r.Adjust(Event.current.mousePosition.x > rr.center.x ? 1 : -1);
                        Sfx.Ui(Sfx.S.Blip, 0.3f);
                    }
                    else Activate(i);
                }
            }

            // Co-op progress and errors, and little confirmations.
            float ny = y + rows.Count * (rowH + 8 * s) + 10 * s;
            string msg = !string.IsNullOrEmpty(Net.Status) && (Net.Busy || Time.unscaledTime - Net.StatusAt < 10f) ? Net.Status
                       : note != null && Time.unscaledTime < noteUntil ? note : null;
            if (msg != null)
            {
                var ms = UIDraw.Style(17, true, TextAnchor.MiddleLeft);
                ms.wordWrap = true;
                var mr = new Rect(x, ny, w + 120 * s, 64 * s);
                UIDraw.Box(mr, Toon.Yellow, 3 * s);
                GUI.Label(new Rect(mr.x + 14 * s, mr.y, mr.width - 28 * s, mr.height), msg, ms);
            }

            // Footer: your save, and how to drive the menu.
            if (screen == Screen.Title && Progression.Data != null)
            {
                string goal = Progression.BossFelled(FishSpec.DrownedKing) ? "Mawgrim felled" : "Goal: fell Mawgrim, the Drowned King";
                string save = $"Level {Progression.PlayerLevel}   ·   {Progression.Coins} coins   ·   {Progression.Data.totalCaught} fish caught   ·   {goal}";
                GUI.Label(new Rect(x, sh - 96 * s, sw, 30 * s), save, Colored(UIDraw.Style(18), Toon.Sand));
            }
            string hint = GameInput.Current == GameInput.Device.KeyboardMouse
                ? (page == Page.Join ? "Type the code   ·   Ctrl+V: paste   ·   Enter: join   ·   Esc: back"
                                     : "W / S: move   ·   A / D: change   ·   Enter or click: choose   ·   Esc: back")
                : $"D-pad: move and change   ·   {GameInput.Label("confirm")}: choose   ·   {GameInput.Label("back")}: back";
            GUI.Label(new Rect(x, sh - 60 * s, sw, 30 * s), hint, Colored(UIDraw.Style(16, false), new Color(1f, 1f, 1f, 0.85f)));
        }

        void DrawLogo(float s, float x, float y)
        {
            // Big chunky logo with a little bob, like a bobber on the water.
            float bob = Mathf.Sin(Time.unscaledTime * 2.2f) * 4f * s;
            var logo = UIDraw.Style(120);
            var r = new Rect(x, y + bob, 900 * s, 140 * s);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Sin(Time.unscaledTime * 1.1f) * 1.5f - 3f, new Vector2(x + 200 * s, y + 70 * s));
            Shadowed(r, "FISHY", logo, Toon.Yellow, 7 * s);
            GUI.matrix = m;
            GUI.Label(new Rect(x + 6 * s, y + 140 * s, 900 * s, 40 * s), "Catch it.  Fight it.  Sell it.", Colored(UIDraw.Style(28), Toon.Sand));
        }

        static void Shadowed(Rect r, string text, GUIStyle st, Color c, float d = 4f)
        {
            var sh = new GUIStyle(st);
            sh.normal.textColor = Toon.Ink;
            GUI.Label(new Rect(r.x + d, r.y + d, r.width, r.height), text, sh);
            GUI.Label(new Rect(r.x - d * 0.35f, r.y - d * 0.35f, r.width, r.height), text, sh);
            GUI.Label(r, text, Colored(st, c));
        }

        static GUIStyle Colored(GUIStyle st, Color c)
        {
            var o = new GUIStyle(st);
            o.normal.textColor = c;
            return o;
        }
    }
}
