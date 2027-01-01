using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// The five-step catch: Cast, Wait, Hook it, Reel, Yank and fight.
    /// Reeling costs the same stamina you need for dodging, and the fish pulls left and right:
    /// steer against the pull to keep tension in the green.
    /// </summary>
    public class FishingRod : MonoBehaviour
    {
        public enum State { Idle, Charging, Flying, Waiting, Bite, Reeling, ReadyToYank, Recover }

        public static readonly List<FishingRod> All = new List<FishingRod>();

        [Header("Casting")]
        public float ChargeTime = 1.1f;
        public float MinCastSpeed = 6f, MaxCastSpeed = 19f;

        [Header("Hooking")]
        public float BiteWindow = 0.8f;
        public float PerfectWindow = 0.25f;

        [Header("Reeling")]
        /// <summary>The green "sweet spot" on the tension bar. It's narrow and it moves with what the fish is doing.</summary>
        public float GreenMin => Mathf.Clamp01(zoneCenter - zoneHalf);
        public float GreenMax => Mathf.Clamp01(zoneCenter + zoneHalf);
        public enum FishMove { Tired, Run, Surge, Thrash }
        /// <summary>What the fish on the line is doing right now (the HUD tells the player).</summary>
        public FishMove Move { get; private set; }
        /// <summary>Seconds of warning left before a surge hits (0 when none is coming).</summary>
        public float SurgeWarning { get; private set; }
        float zoneCenter = 0.5f, zoneTarget = 0.5f, zoneHalf = 0.12f, moveT, thrashKick;
        public float ReelSpeed = 3.2f;
        public float ReelStaminaPerSecond = 9f;
        public float MinLine = 3f, MaxLine = 32f;
        public float SlackEscapeTime = 1.6f;
        public float YankWindow = 2.5f;

        public State Current { get; private set; } = State.Idle;
        public float Charge { get; private set; }
        public float Tension { get; private set; }
        public float SlackTimer { get; private set; }
        public float BiteTimer { get; private set; }
        public float YankTimer { get; private set; }
        public int PullDir { get; private set; }    // -1 left, +1 right, 0 resting (from the player's view)
        public bool Countering { get; private set; }
        /// <summary>True while the needle is in the green (the fish is being worn down).</summary>
        public bool InGreen { get; private set; }
        public Fish Hooked { get; private set; }
        public Fish ClaimedBy { get; private set; }
        public PlayerController Player { get; private set; }
        public int LastYankFrame { get; private set; } = -1;

        public bool IsIdle => Current == State.Idle;
        /// <summary>
        /// You can walk with a fish on: slowly, still facing it. Walking never reels the line in: the fish stays
        /// where it is and the line pays out or gathers slack (see KeepFishPut). Sideways steps still steer against it.
        /// </summary>
        public bool LocksMovement => false;
        public float MoveScale => Current == State.Reeling || Current == State.ReadyToYank || Current == State.Bite ? 0.4f : 1f;
        public bool Aiming => Current == State.Charging || (Current == State.Idle && Player != null && Player.Mode == PlayerMode.Rod && GameInput.SecondaryHeld);
        public bool WantsFish => Current == State.Waiting && ClaimedBy == null && bobber != null && bobber.InWater;
        public Vector3 BobberPosition => bobber != null ? bobber.transform.position : transform.position;
        /// <summary>For co-op: the bobber is out (and drawn with a line), and how tight the line is.</summary>
        public bool BobberOut => bobber != null && Player != null && Player.Mode == PlayerMode.Rod;
        public float LineTightness => (Current == State.Reeling || Current == State.ReadyToYank) ? Tension : 0.1f;
        public float FishStamina01 => Hooked != null ? Mathf.Clamp01(Hooked.Stamina / Hooked.Spec.MaxStamina) : 0f;

        PlayerStats stats;
        Bobber bobber;
        LineRenderer line;
        float timer;
        float pullTimer;
        float lineLength;
        float lateral;

        void Awake()
        {
            Player = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();

            var lineGo = new GameObject("FishingLine");
            lineGo.transform.SetParent(transform, false);
            line = lineGo.AddComponent<LineRenderer>();
            line.positionCount = 16;
            line.widthMultiplier = 0.025f;
            line.numCapVertices = 2;
            line.sharedMaterial = Toon.Mat(Color.white);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Update()
        {
            float dt = Time.deltaTime;
            if (Shop.Blocking) return;
            if (Player.Mode != PlayerMode.Rod || stats.IsDead)
            {
                if (Current == State.Recover) Current = State.Idle;
                else if (Current != State.Idle) Cancel(stats.IsDead ? null : "Put the rod away.");
                SetCamera(false, null);
                return;
            }

            switch (Current)
            {
                case State.Idle:
                    if (GameInput.PrimaryDown && (Cursor.lockState == CursorLockMode.Locked || GameInput.Current != GameInput.Device.KeyboardMouse))
                    {
                        Current = State.Charging;
                        Charge = 0f;
                        chargeSource = GameInput.PrimaryDownSource;
                        triggerPeak = GameInput.RightTriggerRaw;
                        fullFor = 0f;
                    }
                    break;

                case State.Charging:
                {
                    Charge = Mathf.Clamp01(Charge + dt / ChargeTime);
                    // Changed your mind? The dodge button (Circle / B / Space) puts the cast down.
                    if (GameInput.DodgeDown) { Charge = 0f; Current = State.Idle; LastYankFrame = Time.frameCount; GameState.Say("Cast cancelled.", Color.white); break; }
                    // Let go of the button that started the cast to throw. For the trigger we also count easing
                    // off it (dropping well below the deepest squeeze), in case a controller never reports it fully up.
                    bool released = !GameInput.PrimaryHeldBy(chargeSource);
                    if (chargeSource == GameInput.PressSource.Trigger)
                    {
                        float v = GameInput.RightTriggerRaw;
                        triggerPeak = Mathf.Max(triggerPeak, v);
                        if (triggerPeak > 0.5f && v < triggerPeak - 0.35f) released = true;
                    }
                    // Held at full power for a moment: it throws itself, so a cast can never get stuck.
                    fullFor = Charge >= 1f ? fullFor + dt : 0f;
                    if (fullFor > 0.9f)
                    {
                        if (!released) Debug.Log($"[Fishy] Full-power cast thrown automatically (source {chargeSource}, trigger {GameInput.RightTriggerRaw:0.00}, peak {triggerPeak:0.00}).");
                        released = true;
                    }
                    if (released) SafeCast();
                    break;
                }

                case State.Flying:
                    timer += dt;
                    if (pendingCast)
                    {
                        if (timer < WhipDelay + releaseCatchUp) break;
                        pendingCast = false;
                        try { LaunchBobber(Player.Rig.RodTip.position, pendingVel); }
                        catch (System.Exception e) { Debug.LogException(e); GameState.Say("Cast failed: " + e.Message, Toon.Red); Current = State.Idle; break; }
                        timer = WhipDelay + releaseCatchUp;
                        break;
                    }
                    if (bobber == null) { Cancel(null); break; }
                    if (bobber.InWater) Current = State.Waiting;
                    else if (bobber.Landed || timer > 5f) Cancel("Missed the water!");
                    else if (GameInput.PrimaryDown) Cancel(null);
                    break;

                case State.Waiting:
                    if (GameInput.PrimaryDown && (Cursor.lockState == CursorLockMode.Locked || GameInput.Current != GameInput.Device.KeyboardMouse))
                    {
                        if (ClaimedBy != null && ClaimedBy.Current == Fish.State.Nibble)
                        {
                            GameState.Say("Too early! You spooked it.", Toon.Orange);
                            var f = ClaimedBy;
                            ClaimedBy = null;
                            f.Escape();
                        }
                        else Cancel(null); // reel in to recast
                    }
                    break;

                case State.Bite:
                    BiteTimer += dt;
                    if (GameInput.PrimaryDown) HookFish(BiteTimer <= PerfectWindow + Progression.PerfectWindowBonus);
                    else if (BiteTimer > BiteWindow + Progression.BiteWindowBonus)
                    {
                        var f = ClaimedBy;
                        ClaimedBy = null;
                        if (f != null) f.Escape();
                        Cancel("Too slow! It stole your bait.");
                    }
                    break;

                case State.Reeling:
                    KeepFishPut();
                    ReelUpdate(dt);
                    break;

                case State.ReadyToYank:
                    YankTimer -= dt;
                    if (Hooked == null) { Cancel(null); break; }
                    KeepFishPut();
                    HoldFish(dt, 0);
                    if (GameInput.DodgeOrYankDown) Yank();
                    else if (YankTimer <= 0f)
                    {
                        Hooked.Stamina = Hooked.Spec.MaxStamina * 0.35f;
                        Current = State.Reeling;
                        GameState.Say("It caught its breath!", Toon.Orange);
                    }
                    break;

                case State.Recover:
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        Current = State.Idle;
                        if (switchToFightAfterYank)
                        {
                            switchToFightAfterYank = false;
                            Player.SetMode(PlayerMode.Fight);
                        }
                    }
                    break;
            }

            SetCamera(Aiming, Hooked != null ? Hooked.transform : null);
        }

        float castAt = -10f, yankAt = -10f;
        const float CastFollowThrough = 0.55f;   // seconds from release to the end of the cast clip
        const float WhipDelay = 0.11f;           // the bobber leaves when the rod whips forward

        /// <summary>Modelled fishers: arm animation for each rod state, and the rod bending under load.</summary>
        void AnimateModel(FisherRig rig)
        {
            var anim = rig.Anim;
            float bend = 0f;
            if (Player.IsDodging)
            {
                // Let the roll animate the whole body.
                rodBendNow = Mathf.Lerp(rodBendNow, 0f, 1f - Mathf.Exp(-14f * Time.deltaTime));
                if (rig.Rod != null) BendRod(rig.Rod.transform, rodBendNow);
                return;
            }
            switch (Current)
            {
                case State.Charging:
                    // Wind back over the shoulder as the cast charges; shiver at full power.
                    anim.Upper("Cast", Charge * 0.45f + (Charge >= 1f ? Mathf.Sin(Time.time * 50f) * 0.006f : 0f), false);
                    bend = -Charge * 10f;
                    break;
                case State.Flying:
                case State.Idle when Time.time - castAt < CastFollowThrough + releaseCatchUp:
                {
                    // A quick tap winds up the rest of the way first, so the arm never snaps.
                    float since = Time.time - castAt;
                    if (since < releaseCatchUp)
                    {
                        anim.Upper("Cast", Mathf.Lerp(releaseNt, 0.45f, since / releaseCatchUp), false);
                        bend = -15f;
                        break;
                    }
                    float k = Mathf.Clamp01((since - releaseCatchUp) / CastFollowThrough);
                    anim.Upper("Cast", 0.45f + 0.55f * k, false);
                    // The rod lags behind the whip, then springs forward.
                    bend = k < 0.25f ? Mathf.Lerp(-25f, 30f, k / 0.25f) : Mathf.Lerp(30f, 0f, (k - 0.25f) / 0.75f);
                    break;
                }
                case State.Reeling:
                case State.ReadyToYank:
                    if (GameInput.PrimaryHeld)
                    {
                        reelPhase += Time.deltaTime * 1.6f / anim.Length("Reel");
                        // Ratchet: eight clicks per turn of the crank, a bit higher as the line tightens.
                        int click = Mathf.FloorToInt(reelPhase * 8f);
                        if (click != lastReelClick) Sfx.At(Sfx.S.ReelClick, transform.position, 0.35f, 1f + Tension * 0.4f);
                        lastReelClick = click;
                    }
                    anim.Upper("Reel", reelPhase);
                    // The baked hand goes round the crank once per clip loop (CRANK_R in fisher_rig.py).
                    if (rig.Crank != null) rig.Crank.localRotation = Quaternion.AngleAxis(Mathf.Repeat(reelPhase, 1f) * 360f, Vector3.right);
                    bend = Tension * 40f + (PullDir != 0 ? Mathf.Sin(Time.time * 18f) * 3f : 0f);
                    break;
                case State.Bite:
                    anim.Upper("RodHold", 0f);
                    bend = 15f + Mathf.Sin(Time.time * 40f) * 8f;
                    break;
                case State.Recover:
                    anim.Upper("Yank", Mathf.Clamp01((Time.time - yankAt) / 0.6f), false);
                    bend = 20f * (1f - Mathf.Clamp01((Time.time - yankAt) / 0.4f));
                    break;
                default:
                    anim.Upper("RodHold", Time.time / anim.Length("RodHold"));
                    if (Current == State.Waiting && bobber != null && ClaimedBy != null) bend = 6f + Mathf.Sin(Time.time * 30f) * 4f;
                    break;
            }
            rodBendNow = Mathf.Lerp(rodBendNow, bend, 1f - Mathf.Exp(-14f * Time.deltaTime));
            if (rig.Rod != null) BendRod(rig.Rod.transform, rodBendNow);
        }

        bool switchToFightAfterYank;
        int lastReelClick;
        float rodBendNow, reelPhase, releaseNt = 0.45f, releaseCatchUp;

        /// <summary>Bends the rod's segments progressively, so the tip curves most.</summary>
        static void BendRod(Transform rod, float degrees)
        {
            // Each segment bends a bit more than the one before, so the tip curves most.
            Transform seg = rod.Find("Seg");
            int i = 0;
            while (seg != null)
            {
                seg.localRotation = Quaternion.Euler(degrees * (0.15f + 0.2f * i), 0f, 0f);
                seg = seg.Find("Seg");
                i++;
            }
        }

        Vector3 pendingVel;
        bool pendingCast;

        GameInput.PressSource chargeSource;
        float triggerPeak, fullFor;

        /// <summary>Throws; if anything goes wrong it reports it on screen and puts the rod down instead of freezing.</summary>
        void SafeCast()
        {
            try { Cast(); }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                GameState.Say("Cast failed: " + e.Message, Toon.Red);
                Charge = 0f;
                pendingCast = false;
                Current = State.Idle;
            }
        }

        void Cast()
        {
            castAt = Time.time;
            releaseNt = Charge * 0.45f;
            releaseCatchUp = Mathf.Lerp(0.1f, 0f, Charge);   // a full charge is already wound up
            if (Player.Rig != null && Player.Rig.Anim != null)
            {
                // Release now, launch the bobber when the rod whips forward.
                pendingVel = CastVelocity();
                pendingCast = true;
                Sfx.At(Sfx.S.Whoosh, transform.position, 0.6f + 0.4f * Charge, 1.1f - 0.2f * Charge);
                Current = State.Flying;
                timer = 0f;
                return;
            }
            LaunchBobber(Player.Rig.RodTip.position, CastVelocity());
        }

        Vector3 CastVelocity()
        {
            Vector3 aim = Player.Cam != null ? Player.Cam.AimDirection : transform.forward;
            aim.y = Mathf.Max(aim.y, 0f);
            aim.Normalize();
            float speed = Mathf.Lerp(MinCastSpeed, MaxCastSpeed, Charge) * Mathf.Sqrt(Progression.CastMultiplier);
            return aim * speed + Vector3.up * Mathf.Lerp(3f, 6f, Charge);
        }

        void LaunchBobber(Vector3 from, Vector3 vel)
        {
            bobber = Bobber.Create(from, vel);
            Physics.IgnoreCollision(bobber.Col, GetComponent<CharacterController>(), true);
            Current = State.Flying;
            timer = 0f;
        }

        // ---------- called by fish ----------

        public bool TryClaim(Fish f)
        {
            if (!WantsFish) return false;
            ClaimedBy = f;
            return true;
        }

        public void OnNibble()
        {
            if (bobber != null) bobber.Nibble();
            GameInput.Rumble(0.1f, 0.35f, 0.08f);
        }

        public void OnBite(Fish f)
        {
            if (Current != State.Waiting || f != ClaimedBy) { f.LoseInterest(); return; }
            Current = State.Bite;
            BiteTimer = 0f;
            if (bobber != null) bobber.Dunk();
            GameInput.Rumble(0.4f, 0.9f, 0.3f);
        }

        // ---------- the fight on the line ----------

        void HookFish(bool perfect)
        {
            Hooked = ClaimedBy;
            ClaimedBy = null;
            if (Hooked == null) { Cancel(null); return; }
            Hooked.Hook();
            Hooked.Stamina *= Progression.FishStartStamina;
            GameInput.Rumble(0.6f, 0.6f, 0.2f);
            if (perfect)
            {
                Hooked.Stamina *= 0.7f;
                GameState.Say("Perfect hook!", Toon.Lime);
                Juice.Pow(Hooked.transform.position + Vector3.up * 1.2f, "PERFECT!", Toon.Lime, 1.2f);
                Sfx.Ui(Sfx.S.Perfect, 0.7f);
            }
            else GameState.Say("Hooked!", Color.white);

            Tension = 0.5f;
            zoneCenter = zoneTarget = 0.5f;
            SurgeWarning = 0f;
            SlackTimer = 0f;
            lateral = 0f;
            Vector3 flat = Hooked.transform.position - transform.position;
            flat.y = 0f;
            lineLength = Mathf.Clamp(flat.magnitude, MinLine, MaxLine);
            NewPull();
            Current = State.Reeling;
        }

        /// <summary>How hard this fish is to land, 0 (a perch) to 1 (a boss).</summary>
        float Difficulty => Hooked == null ? 0f : Mathf.InverseLerp(0.3f, 0.85f, Hooked.Spec.Pull);

        /// <summary>
        /// The fish picks its next move. Fresh fish run and surge a lot; tired ones mostly wallow.
        /// Run: it swims hard to one side - steer against it. Surge: a sudden hard dive, warned a moment
        /// before - let go of reel or the line snaps. Thrash: it shakes its head - the tension jumps about.
        /// </summary>
        void NewPull()
        {
            float fresh = FishStamina01, d = Difficulty, r = Random.value;
            float pSurge = 0.18f + 0.22f * d * fresh, pThrash = 0.18f + 0.1f * d, pRun = 0.4f * (0.5f + 0.5f * fresh);
            if (r < pSurge)
            {
                Move = FishMove.Surge; PullDir = 0;
                SurgeWarning = Mathf.Lerp(0.55f, 0.35f, d);
                moveT = SurgeWarning + Random.Range(0.6f, 1.1f);
                zoneTarget = Random.Range(0.18f, 0.32f);        // ease right off
            }
            else if (r < pSurge + pThrash)
            {
                Move = FishMove.Thrash; PullDir = 0;
                moveT = Random.Range(1.0f, 1.8f);
                zoneTarget = Random.Range(0.4f, 0.6f);
            }
            else if (r < pSurge + pThrash + pRun)
            {
                Move = FishMove.Run; PullDir = Random.value < 0.5f ? -1 : 1;
                moveT = Random.Range(1.2f, 2.4f) / Mathf.Max(0.4f, Hooked.Spec.PullChangeRate);
                zoneTarget = Random.Range(0.5f, 0.75f);          // it takes a firm hand
            }
            else
            {
                Move = FishMove.Tired; PullDir = 0;
                moveT = Random.Range(0.9f, 1.6f);
                zoneTarget = Random.Range(0.4f, 0.7f);
            }
            pullTimer = moveT;
        }

        void ReelUpdate(float dt)
        {
            if (Hooked == null) { Cancel(null); return; }

            pullTimer -= dt;
            if (pullTimer <= 0f) NewPull();
            if (SurgeWarning > 0f)
            {
                float before = SurgeWarning;
                SurgeWarning = Mathf.Max(0f, SurgeWarning - dt);
                if (before > 0f && SurgeWarning <= 0f)
                {
                    // The surge hits: a splash and a hard jolt.
                    Splash.Spawn(Hooked.transform.position, 1.2f, Color.white);
                    Sfx.At(Sfx.S.Splash, Hooked.transform.position, 0.8f);
                    GameInput.Rumble(0.8f, 0.6f, 0.25f);
                    Tension += 0.08f;
                }
            }

            float d = Difficulty;
            float steer = GameInput.Move.x;
            bool reeling = GameInput.PrimaryHeld && stats.Stamina > 0f;
            Countering = PullDir != 0 && Mathf.Abs(steer) > 0.3f && Mathf.Sign(steer) == -PullDir;
            bool wrongWay = PullDir != 0 && Mathf.Abs(steer) > 0.3f && Mathf.Sign(steer) == PullDir;
            float line = Progression.LineStrength;

            // The sweet spot: narrower for strong fish, wider with a better line; it slides toward where
            // the fish's current move wants it, and judders while it thrashes.
            zoneHalf = Mathf.Lerp(0.13f, 0.075f, d) * Mathf.Sqrt(line) * (0.85f + 0.3f * (1f - FishStamina01));
            zoneCenter = Mathf.MoveTowards(zoneCenter, zoneTarget, dt * (0.25f + 0.3f * d));
            if (Move == FishMove.Thrash) zoneCenter += (Mathf.PerlinNoise(Time.time * 3f, 7.3f) - 0.5f) * 0.9f * dt;
            zoneCenter = Mathf.Clamp(zoneCenter, zoneHalf + 0.05f, 0.9f - zoneHalf);

            // What the fish does to the line (tension per second).
            float fishPull;
            float power = Hooked.Spec.Pull * (0.45f + 0.55f * FishStamina01);
            switch (Move)
            {
                case FishMove.Run: fishPull = power * (Countering ? 0.25f : wrongWay ? 1.9f : 1.15f); break;
                case FishMove.Surge: fishPull = SurgeWarning > 0f ? power * 0.2f : power * 2.6f; break;
                case FishMove.Thrash:
                    thrashKick -= dt;
                    if (thrashKick <= 0f)
                    {
                        thrashKick = Random.Range(0.18f, 0.4f);
                        Tension += Random.Range(-0.07f, 0.13f) * (0.6f + d);   // a head shake yanks the needle
                        GameInput.Rumble(0.4f, 0.3f, 0.08f);
                    }
                    fishPull = power * 0.6f;
                    break;
                default: fishPull = power * 0.35f; break;
            }

            float dT = fishPull / line;
            if (reeling)
            {
                dT += 0.6f / line;
                stats.Drain(ReelStaminaPerSecond * Progression.ReelStaminaMultiplier);
                float gain = Tension > GreenMax ? 0.4f : 1f;   // over-tight line barely comes in
                lineLength -= ReelSpeed * Progression.ReelSpeedMultiplier * dt * (Countering ? 1.25f : 1f) * gain;
            }
            else
            {
                dT -= 0.75f;
                lineLength += power * 2.2f * dt; // it swims away while you rest
            }
            Tension = Mathf.Clamp(Tension + dT * dt, 0f, 1.05f);
            // The controller hums harder as the line tightens.
            GameInput.Rumble(Tension * 0.3f, Tension * Tension * 0.35f, 0.1f);

            // Only time in the green wears the fish down; outside it, it gets its breath back.
            bool green = Tension >= GreenMin && Tension <= GreenMax;
            if (green)
            {
                float drain = 7f + (reeling ? 4f : 0f) + (Countering ? 6f : 0f);
                Hooked.Stamina -= drain * dt;
            }
            else Hooked.Stamina = Mathf.Min(Hooked.Spec.MaxStamina, Hooked.Stamina + (2f + 3f * d) * dt);
            InGreen = green;

            if (Tension >= 1f)
            {
                var f = Hooked;
                Hooked = null;
                f.Escape();
                GameInput.Rumble(1f, 1f, 0.35f);
                Juice.Pow(transform.position + transform.forward * 2f + Vector3.up * 2f, "SNAP!", Toon.Red, 1.3f);
                Sfx.At(Sfx.S.LineSnap, transform.position);
                Juice.Shake(0.3f);
                Cancel("SNAP! The line broke.");
                return;
            }

            if (Tension <= 0.03f)
            {
                SlackTimer += dt;
                if (SlackTimer > SlackEscapeTime)
                {
                    var f = Hooked;
                    Hooked = null;
                    f.Escape();
                    Cancel("Too slack! It wriggled off.");
                    return;
                }
            }
            else SlackTimer = Mathf.Max(0f, SlackTimer - dt);

            if (lineLength > MaxLine)
            {
                var f = Hooked;
                Hooked = null;
                f.Escape();
                Cancel("It ran out all your line!");
                return;
            }

            // A fish with fight left won't come closer than MinLine.
            lineLength = Mathf.Max(lineLength, MinLine);

            HoldFish(dt, PullDir);

            if (Hooked.Stamina <= 0f)
            {
                Hooked.Stamina = 0f;
                Current = State.ReadyToYank;
                YankTimer = YankWindow;
                GameState.Say("It's tired! YANK IT!", Toon.Yellow);
            }
        }

        Vector3 lastFeet;
        int lastFeetFrame = -10;

        /// <summary>
        /// When you walk, the fish stays put: the line lengthens if you step back and slackens if you step in,
        /// instead of the fish being dragged along with you.
        /// </summary>
        void KeepFishPut()
        {
            if (Hooked == null) return;
            Vector3 feet = transform.position;
            if (lastFeetFrame >= Time.frameCount - 1)
            {
                Vector3 toFish = Hooked.transform.position - feet;
                toFish.y = 0f;
                if (toFish.sqrMagnitude > 0.01f)
                {
                    float stepAway = Vector3.Dot(feet - lastFeet, -toFish.normalized);
                    lineLength += stepAway;
                    if (stepAway < 0f) Tension = Mathf.Max(0f, Tension + stepAway * 0.15f);   // stepping in gives slack
                }
            }
            lastFeet = feet;
            lastFeetFrame = Time.frameCount;
        }

        /// <summary>Places the hooked fish on its arc out in the water, swinging toward its pull.</summary>
        void HoldFish(float dt, int pull)
        {
            Vector3 toFish = Hooked.transform.position - transform.position;
            toFish.y = 0f;
            if (toFish.sqrMagnitude < 0.01f) toFish = transform.forward;
            toFish.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toFish);

            lateral = Mathf.Lerp(lateral, pull * 2.5f, 1.5f * dt);
            Vector3 target = transform.position + toFish * lineLength + right * lateral * dt * 20f;
            target = World.ClampToSea(target);
            target.y = World.WaterSurfaceY - 0.35f + Mathf.Sin(Time.time * 9f) * 0.08f;
            Vector3 swimDir = pull != 0 ? right * pull : toFish;
            Hooked.SetHookedPose(target, swimDir, dt);
            if (bobber != null) bobber.Follow(Hooked.transform.position, dt);
        }

        void Yank()
        {
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 land = transform.position + right * (Random.value < 0.5f ? -2.2f : 2.2f) - fwd * 0.5f;
            land.z = Mathf.Min(land.z, World.ShoreZ - 3f);
            land.y = 0.4f;

            var f = Hooked;
            Hooked = null;
            Physics.IgnoreCollision(f.GetComponent<Collider>(), GetComponent<CharacterController>(), true);
            LastYankFrame = Time.frameCount;
            yankAt = Time.time;
            f.Yank(land);
            GameInput.Rumble(0.8f, 0.4f, 0.25f);
            Juice.Pow(f.transform.position + Vector3.up * 1.2f, "YOINK!", Toon.Yellow, 1.3f);
            Sfx.At(Sfx.S.Yoink, transform.position);
            Juice.Shake(0.2f);
            DestroyBobber();
            Current = State.Recover;
            timer = 0.5f;
            // Modelled fishers finish the yank animation with the rod, then draw their weapon.
            if (Player.Rig != null && Player.Rig.Anim != null) switchToFightAfterYank = true;
            else Player.SetMode(PlayerMode.Fight);
            GameState.Say(f.Spec.Aggressive ? "Here it comes! FIGHT!" : "Bonk it before it flops away!", Toon.Yellow);
        }

        /// <summary>Ends the cast, letting any fish go.</summary>
        public void Cancel(string message)
        {
            pendingCast = false;
            if (message != null) GameState.Say(message, Toon.Orange);
            if (ClaimedBy != null)
            {
                ClaimedBy.LoseInterest();
                ClaimedBy = null;
            }
            if (Hooked != null)
            {
                Hooked.Escape();
                Hooked = null;
            }
            DestroyBobber();
            Tension = 0f;
            Charge = 0f;
            Current = State.Recover;
            timer = 0.25f;
        }

        void DestroyBobber()
        {
            if (bobber != null) Destroy(bobber.gameObject);
            bobber = null;
        }

        void SetCamera(bool aiming, Transform focus)
        {
            if (Player.Cam == null) return;
            Player.Cam.Aiming = aiming;
            Player.Cam.Focus = focus;
        }

        /// <summary>Which way the fisher should face, if the rod cares.</summary>
        public bool FaceDirection(out Vector3 dir)
        {
            dir = Vector3.zero;
            if (Player.Mode != PlayerMode.Rod) return false;
            if (Aiming && Player.Cam != null) { dir = Player.Cam.AimDirection; return true; }
            if (Hooked != null) { dir = Hooked.transform.position - transform.position; return true; }
            if (bobber != null && Current != State.Flying) { dir = bobber.transform.position - transform.position; return true; }
            return false;
        }

        void LateUpdate()
        {
            var rig = Player.Rig;
            if (rig == null) return;

            // With a modelled fisher the line is drawn after the pose is evaluated, so it starts at the rod tip.
            if (rig.Anim != null) rig.Anim.AfterEvaluate = DrawLine;
            else DrawLine();

            if (Player.Mode != PlayerMode.Rod || stats.IsDead) return;

            if (rig.Anim != null)
            {
                AnimateModel(rig);
                return;
            }
            OldPoses(rig);
        }

        void DrawLine()
        {
            var rig = Player != null ? Player.Rig : null;
            if (rig == null || rig.RodTip == null) { line.enabled = false; return; }

            // Line from rod tip to bobber, sagging when slack.
            if (bobber != null && Player.Mode == PlayerMode.Rod)
            {
                line.enabled = true;
                Vector3 a = rig.RodTip.position;
                Vector3 b = bobber.transform.position + Vector3.up * 0.1f;
                float tight = (Current == State.Reeling || Current == State.ReadyToYank) ? Tension : 0.1f;
                float sag = Mathf.Lerp(0.12f, 0.01f, tight) * Vector3.Distance(a, b);
                Vector3 mid = (a + b) * 0.5f + Vector3.down * sag;
                for (int i = 0; i < line.positionCount; i++)
                {
                    float t = i / (line.positionCount - 1f);
                    line.SetPosition(i, (1 - t) * (1 - t) * a + 2 * (1 - t) * t * mid + t * t * b);
                }
            }
            else line.enabled = false;
        }

        void OldPoses(FisherRig rig)
        {
            // Arm and rod poses
            float armX = -40f;
            float rodBend = 0f;
            switch (Current)
            {
                case State.Charging: armX = -60f - 120f * Charge; break;
                case State.Flying: armX = -45f; break;
                case State.Bite: armX = -55f + Mathf.Sin(Time.time * 50f) * 6f; break;
                case State.Reeling:
                case State.ReadyToYank:
                    armX = -55f + (GameInput.PrimaryHeld ? Mathf.Sin(Time.time * 22f) * 7f : 0f);
                    rodBend = Tension * 35f;
                    rig.LeftArm.localRotation = Quaternion.Euler(-60f + Mathf.Sin(Time.time * 22f) * 15f, 0f, 25f);
                    break;
            }
            rig.RightArm.localRotation = Quaternion.Euler(armX, 0f, 8f);
            rig.Rod.transform.localRotation = Quaternion.Euler(80f, 0f, 0f);
            BendRod(rig.Rod.transform, rodBend * 0.6f);
        }
    }
}
