using UnityEngine;

namespace Fishy
{
    public enum PlayerMode { Rod, Fight }

    /// <summary>
    /// Moves the fisher, handles the dodge roll (with invincibility frames), swapping rod and weapon,
    /// eating snacks, picking a fisher, and the bouncy cartoon walk.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerStats))]
    public class PlayerController : MonoBehaviour
    {
        public float MoveSpeed = 4.8f;
        public float TurnSpeed = 14f;
        public float Gravity = -25f;
        public float DodgeSpeed = 14f;
        public float DodgeTime = 0.45f;
        public float DodgeCost = 20f;
        public float JumpSpeed = 7.5f;
        float airT;
        /// <summary>True while off the ground from a jump or a drop.</summary>
        public bool Airborne => !cc.isGrounded && airT > 0.08f;
        public float IFrameStart = 0.03f, IFrameEnd = 0.3f;

        public PlayerMode Mode = PlayerMode.Rod;
        public FisherKind Kind = FisherKind.Harpooner;
        public ThirdPersonCamera Cam;
        public FisherRig Rig { get; private set; }

        public bool IsDodging => dodgeT >= 0f;
        /// <summary>Current ground speed (for animation).</summary>
        public float Speed { get; private set; }
        public bool IsEating => snackT > 0f;
        public PlayerStats Stats { get; private set; }
        public FishingRod Rod { get; private set; }
        public PlayerCombat Combat { get; private set; }

        CharacterController cc;
        float vy;
        float dodgeT = -1f;
        Vector3 dodgeDir;
        Vector3 nudge;
        float walkCycle;
        float snackT;
        Vector3 smoothedVel;
        Vector3[] pupilBase;
        float hitSquash;
        float lastSeenHit = -10f;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            Stats = GetComponent<PlayerStats>();
            Rod = GetComponent<FishingRod>();
            Combat = GetComponent<PlayerCombat>();
        }

        void Start()
        {
            if (Rig == null)
            {
                if (Progression.Data != null) Kind = (FisherKind)Mathf.Clamp(Progression.Data.fisher, 0, 2);
                Rebuild(Kind);
            }
        }

        void OnEnable() => Progression.Changed += RefreshLook;
        void OnDisable() => Progression.Changed -= RefreshLook;

        /// <summary>New hat, outfit or rod: rebuild the fisher if the look changed.</summary>
        void RefreshLook()
        {
            if (Rig == null) return;
            if (LookKey() != builtLook) Rebuild(Kind);
        }

        string builtLook;

        static string LookKey() => Progression.EquippedId(GearSlot.Hat) + Progression.EquippedId(GearSlot.Outfit)
                                  + Progression.EquippedId(GearSlot.Rod) + Progression.EquippedId(GearSlot.Reel)
                                  + Progression.EquippedId(GearSlot.Weapon);

        /// <summary>Switch fisher and remember the choice.</summary>
        public void PickFisher(FisherKind kind)
        {
            if (kind == Kind) return;
            Rebuild(kind);
            if (Progression.Data != null) { Progression.Data.fisher = (int)kind; Progression.Save(); }
        }

        public void Rebuild(FisherKind kind)
        {
            if (Rig != null) Destroy(Rig.gameObject);
            Kind = kind;
            Rig = FisherBuilder.Build(transform, kind);
            builtLook = LookKey();
            pupilBase = new Vector3[Rig.Pupils.Length];
            for (int i = 0; i < Rig.Pupils.Length; i++) pupilBase[i] = Rig.Pupils[i].localPosition;
            if (Combat != null) Combat.SetWeapon(kind);
            GameInput.SetLightBar(Progression.CoatFor(kind));
            ApplyMode();
        }

        public void SetMode(PlayerMode mode)
        {
            Mode = mode;
            ApplyMode();
        }

        void ApplyMode()
        {
            if (Rig == null) return;
            Rig.Rod.SetActive(Mode == PlayerMode.Rod);
            Rig.Weapon.SetActive(Mode == PlayerMode.Fight);
        }

        /// <summary>A short push, e.g. stepping into a swing.</summary>
        public void Nudge(Vector3 v) => nudge = v;

        void Update()
        {
            float dt = Time.deltaTime;
            if (Rig == null || Shop.Blocking) return;

            if (Stats.IsDead)
            {
                if (Stats.Downed && GameInput.DodgeOrYankDown) Stats.RespawnNow();
                dodgeT = -1f;
                Stats.Invulnerable = false;
                if (Rig.Anim != null)
                {
                    deadT += dt;
                    Rig.Visual.localScale = Vector3.Lerp(Rig.Visual.localScale, Vector3.one, 10f * dt);
                    Rig.Anim.Base("Death", deadT / 1.25f, false);
                    Rig.Anim.Upper(null);
                }
                else
                {
                    // Tip over like a cartoon.
                    Rig.Visual.localRotation = Quaternion.Slerp(Rig.Visual.localRotation, Quaternion.Euler(-90f, 0f, 0f), 8f * dt);
                    Rig.Visual.localPosition = Vector3.Lerp(Rig.Visual.localPosition, new Vector3(0f, 0.3f, 0f), 8f * dt);
                }
                vy = cc.isGrounded ? -2f : vy + Gravity * dt;
                cc.Move(Vector3.up * vy * dt);
                return;
            }

            // Pick a fisher (1-3) while the rod is put away or idle.
            int pick = GameInput.FisherPick;
            if (pick >= 0 && (FisherKind)pick != Kind && RodIdle && !CombatBusy)
            {
                PickFisher((FisherKind)pick);
                var w = WeaponStats.Current(Kind);
                GameState.Say($"The {Kind}: {w.Name}", FisherBuilder.CoatColor(Kind));
            }

            if (GameInput.SwapDown && RodIdle && !CombatBusy && !IsDodging)
                SetMode(Mode == PlayerMode.Rod ? PlayerMode.Fight : PlayerMode.Rod);

            if (GameInput.SnackDown && !IsEating && !IsDodging && !CombatBusy && !CoopRevive.NearDownedFriend && Stats.EatSnack())
            {
                Sfx.At(Sfx.S.Eat, transform.position, 0.7f);
                snackT = 0.9f;
            }
            if (snackT > 0f) snackT -= dt;

            Vector2 mv = (Rod != null && Rod.LocksMovement) ? Vector2.zero : GameInput.Move;
            Vector3 fwd = transform.forward, right = transform.right;
            if (Cam != null) Cam.FlatAxes(out fwd, out right);
            Vector3 wish = fwd * mv.y + right * mv.x;

            // Dodge roll: Space in fight mode, or with the rod put away and idle.
            bool canDodge = !IsDodging && !CombatBusy && !IsEating && (Mode == PlayerMode.Fight || RodIdle)
                            && (Rod == null || Rod.LastYankFrame != Time.frameCount);
            if (canDodge && GameInput.DodgeDown)
            {
                if (Stats.TrySpend(DodgeCost))
                {
                    dodgeT = 0f;
                    Juice.Dust(transform.position, 5, 0.3f);
                    Sfx.At(Sfx.S.Roll, transform.position, 0.8f);
                    // Roll the way you're pushing the stick; with the stick let go, the way you were last
                    // moving (or facing), never a standstill roll in place.
                    dodgeDir = wish.sqrMagnitude > 0.01f ? wish.normalized
                             : lastMoveDir.sqrMagnitude > 0.01f && Time.time - lastMoveAt < 0.25f ? lastMoveDir : transform.forward;
                    dodgeDir.y = 0f;
                    dodgeDir.Normalize();
                    transform.rotation = Quaternion.LookRotation(dodgeDir);   // turn into the roll at once
                }
            }

            Vector3 horiz;
            if (IsDodging)
            {
                dodgeT += dt;
                float k = 1f - dodgeT / DodgeTime;
                // Fast out of the gate, easing off at the end so it flows back into running.
                horiz = dodgeDir * DodgeSpeed * Mathf.Lerp(0.4f, 1f, k * k);
                Stats.Invulnerable = dodgeT > IFrameStart && dodgeT < IFrameEnd;
                Face(dodgeDir, 30f);
                if (dodgeT >= DodgeTime)
                {
                    dodgeT = -1f;
                    Stats.Invulnerable = false;
                }
            }
            else
            {
                float speed = MoveSpeed;
                if (CombatBusy || IsEating) speed *= 0.25f;
                if (Stats.Blocking) speed *= 0.45f;
                if (Rod != null && Rod.Aiming) speed *= 0.5f;
                if (Rod != null) speed *= Rod.MoveScale;
                horiz = wish * speed;

                if (Rod != null && Rod.FaceDirection(out var rodFace)) Face(rodFace, TurnSpeed);
                else if (Cam != null && Cam.LockTarget != null) Face(Cam.LockTarget.position - transform.position, TurnSpeed);
                else if (wish.sqrMagnitude > 0.01f) Face(wish, TurnSpeed);
            }

            if (!IsDodging && wish.sqrMagnitude > 0.01f) { lastMoveDir = wish.normalized; lastMoveAt = Time.time; }
            horiz += nudge;
            nudge = Vector3.Lerp(nudge, Vector3.zero, 10f * dt);

            vy = cc.isGrounded && vy <= 0f ? -2f : vy + Gravity * dt;
            // Jump (Cross / A / Space): not mid-roll or mid-swing, and not while a fish is on the line
            // (there Cross yanks it in).
            bool rodFree = Rod == null || Mode == PlayerMode.Fight || Rod.IsIdle || Rod.Current == FishingRod.State.Waiting;
            if (GameInput.JumpDown && cc.isGrounded && !IsDodging && !CombatBusy && !IsEating && rodFree
                && (Rod == null || Rod.LastYankFrame != Time.frameCount))
            {
                vy = JumpSpeed;
                airT = 0f;
                Sfx.At(Sfx.S.Roll, transform.position, 0.4f, 1.3f);
                Juice.Dust(transform.position, 4, 0.25f);
            }
            if (!cc.isGrounded) airT += dt;
            cc.Move((horiz + Vector3.up * vy) * dt);

            // Little dust puffs from the boots while running.
            float run = new Vector3(horiz.x, 0f, horiz.z).magnitude;
            if (run > 2f && cc.isGrounded)
            {
                stepDust -= dt * run;
                if (stepDust <= 0f)
                {
                    stepDust = 2.2f;
                    Juice.Dust(transform.position - transform.forward * 0.2f, 1, 0.18f);
                }
            }

            Animate(horiz, dt);
        }

        float stepDust;
        Vector3 lastMoveDir;
        float lastMoveAt = -9f;

        bool RodIdle => Rod == null || Rod.IsIdle;
        bool CombatBusy => Combat != null && Combat.Busy;

        void Face(Vector3 dir, float speed)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir),
                1f - Mathf.Exp(-speed * Time.deltaTime));
        }

        float deadT, walkPhase, idlePhase;

        /// <summary>Modelled fishers: pick the whole-body clip from movement. The rod and combat pick the upper body.</summary>
        void AnimateModel(Vector3 horiz, float dt)
        {
            deadT = 0f;
            var anim = Rig.Anim;
            float speed = new Vector3(horiz.x, 0f, horiz.z).magnitude;
            Speed = speed;
            idlePhase += dt / anim.Length("Idle");

            if (IsDodging)
            {
                anim.Base("Dodge", dodgeT / DodgeTime, false);
            }
            else if (Airborne)
            {
                // Mid-jump: a running stride held at full stretch, legs tucking as it comes down.
                anim.Base("Run", vy > 0f ? 0.2f : 0.3f, false);
            }
            else if (speed > 0.25f)
            {
                // Advance the stride by distance travelled so the feet don't slide.
                bool running = speed > 3.2f;
                // Metres per cycle (model units) for the Harpooner's legs; shorter legs take shorter steps.
                float legs = Rig.Kind == FisherKind.Gutter ? 0.94f / 1.06f : Rig.Kind == FisherKind.Anchor ? 1f / 1.06f : 1f;
                float stride = (running ? 5.2f : 1.9f) * legs;
                float before = walkPhase;
                walkPhase += dt * speed / (stride * FisherModel.ModelScale);
                // Two footfalls per cycle.
                if (Mathf.Floor(walkPhase * 2f) != Mathf.Floor(before * 2f))
                    Sfx.At(Sfx.S.Step, transform.position, running ? 0.45f : 0.25f, running ? 1f : 1.15f);
                anim.Base(running ? "Run" : "Walk", walkPhase);
            }
            else
            {
                anim.Base(Mode == PlayerMode.Fight && anim.Has("FightReady") ? "FightReady" : "Idle", idlePhase);
            }

            // Upper body: eating and getting hit here; the rod and combat scripts set theirs in LateUpdate.
            if (IsEating) anim.Upper("Eat", Time.time / anim.Length("Eat"), true, FisherAnimator.PriorityEat);
            if (Time.time - Stats.LastHitTime < 0.3f && !CombatBusy) anim.Upper("Hit", (Time.time - Stats.LastHitTime) / 0.3f, false, FisherAnimator.PriorityHit);

            // A little extra squash when hit, on top of the animation.
            if (Stats.LastHitTime != lastSeenHit)
            {
                lastSeenHit = Stats.LastHitTime;
                hitSquash = 1f;
            }
            hitSquash = Mathf.MoveTowards(hitSquash, 0f, dt * 4f);
            float s = -hitSquash * 0.18f;
            Rig.Visual.localScale = new Vector3(1f - s * 0.5f, 1f + s, 1f - s * 0.5f);
            Rig.Visual.localRotation = Quaternion.identity;
            Rig.Visual.localPosition = Vector3.zero;
        }

        void Animate(Vector3 horiz, float dt)
        {
            if (Rig.Anim != null) { AnimateModel(horiz, dt); return; }
            float speed = new Vector3(horiz.x, 0f, horiz.z).magnitude;
            float amt = Mathf.Clamp01(speed / 3f);
            walkCycle += speed * dt * 2.4f;

            if (Stats.LastHitTime != lastSeenHit)
            {
                lastSeenHit = Stats.LastHitTime;
                hitSquash = 1f;
            }
            hitSquash = Mathf.MoveTowards(hitSquash, 0f, dt * 4f);

            Quaternion rot = Quaternion.identity;
            if (IsDodging)
            {
                // Forward roll around the belly.
                rot = Quaternion.Euler(dodgeT / DodgeTime * 360f, 0f, 0f);
            }
            Vector3 pivot = new Vector3(0f, 0.7f, 0f);
            float bounce = Mathf.Abs(Mathf.Sin(walkCycle * Mathf.PI)) * 0.09f * amt;
            Rig.Visual.localRotation = rot;
            Rig.Visual.localPosition = pivot - rot * pivot + Vector3.up * bounce;

            // Squash and stretch: walking bounce, idle breathing, getting hit.
            float breathe = Mathf.Sin(Time.time * 2.2f) * 0.02f;
            float s = breathe + Mathf.Sin(walkCycle * Mathf.PI * 2f) * 0.04f * amt - hitSquash * 0.25f;
            Rig.Visual.localScale = new Vector3(1f - s * 0.5f, 1f + s, 1f - s * 0.5f);

            // Arms swing while walking; rod and combat scripts override the right arm in LateUpdate.
            float swing = Mathf.Sin(walkCycle * Mathf.PI) * 35f * amt;
            Rig.LeftArm.localRotation = Quaternion.Euler(swing, 0f, -8f);
            Rig.RightArm.localRotation = Quaternion.Euler(-swing, 0f, 8f);
            if (IsEating) Rig.LeftArm.localRotation = Quaternion.Euler(-130f + Mathf.Sin(Time.time * 25f) * 10f, 0f, 30f);

            // Googly eyes lag behind movement.
            smoothedVel = Vector3.Lerp(smoothedVel, horiz, 6f * dt);
            Vector3 local = transform.InverseTransformDirection(smoothedVel - horiz) * 0.01f;
            local = Vector3.ClampMagnitude(new Vector3(local.x, local.y - local.z * 0.5f, 0f), 0.04f);
            for (int i = 0; i < Rig.Pupils.Length; i++)
                Rig.Pupils[i].localPosition = pupilBase[i] + local + new Vector3(0f, Mathf.Sin(Time.time * 9f + i) * 0.004f, 0f);
        }
    }
}
