using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Souls-style melee: tap for a light attack, hold for a heavy one, block, all paid in stamina.
    /// Each swing has a wind-up (the tell), a hit, and a recovery you're committed to.
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        public float HeavyHoldTime = 0.3f;

        enum Phase { None, Charging, Windup, Recovery }

        PlayerController pc;
        PlayerStats stats;
        WeaponStats w;
        Phase phase;
        float t, holdT;
        bool heavy, queued;
        readonly HashSet<Fish> hitThisSwing = new HashSet<Fish>();

        public bool Busy => phase == Phase.Windup || phase == Phase.Recovery;

        /// <summary>
        /// Modelled fishers: sample the attack clips by the real wind-up and recovery times,
        /// so the hit lands on the frame the damage happens.
        /// In the clips the hit lands at 30% (light) and 45% (heavy) of the way through.
        /// </summary>
        void AnimateModel(FisherAnimator anim)
        {
            switch (phase)
            {
                case Phase.Charging:
                    // Raise the weapon toward the heavy wind-up; shiver when it's ready.
                    anim.Upper("AttackHeavy", HeavyCharge * 0.4f + (HeavyCharge >= 1f ? Mathf.Sin(Time.time * 60f) * 0.008f : 0f), false);
                    break;
                case Phase.Windup:
                {
                    float hitAt = heavy ? 0.55f : 0.45f;   // the frame the blade lands in the Blender clips
                    float wind = heavy ? w.HeavyWindup : w.LightWindup;
                    float from = heavy ? 0.4f : 0f;   // a charged heavy is already wound up
                    float nt = Mathf.Lerp(from, hitAt, Mathf.Clamp01(t / Mathf.Max(0.01f, wind)));
                    // The whole body swings (the step, the crouch, the lunge), not just the arms.
                    anim.Base(heavy ? "AttackHeavy" : "AttackLight", nt, false);
                    anim.Upper(heavy ? "AttackHeavy" : "AttackLight", nt, false);
                    break;
                }
                case Phase.Recovery:
                {
                    float hitAt = heavy ? 0.55f : 0.45f;   // the frame the blade lands in the Blender clips
                    float k = Mathf.Clamp01(t / Mathf.Max(0.05f, w.Recovery));
                    anim.Base(heavy ? "AttackHeavy" : "AttackLight", Mathf.Lerp(hitAt, 1f, k), false);
                    anim.Upper(heavy ? "AttackHeavy" : "AttackLight", Mathf.Lerp(hitAt, 1f, k), false);
                    break;
                }
                default:
                    if (stats.Blocking) anim.Upper("Block", Time.time / anim.Length("Block"));
                    break;
            }
        }
        public bool Charging => phase == Phase.Charging;
        public float HeavyCharge => Mathf.Clamp01(holdT / HeavyHoldTime);
        public WeaponStats Weapon => w;

        void Awake()
        {
            pc = GetComponent<PlayerController>();
            stats = GetComponent<PlayerStats>();
            w = WeaponStats.Current(FisherKind.Harpooner);
        }

        public void SetWeapon(FisherKind kind) => w = WeaponStats.Current(kind);

        void Update()
        {
            float dt = Time.deltaTime;
            bool active = pc.Mode == PlayerMode.Fight && !stats.IsDead && !pc.IsDodging && !pc.IsEating && !Shop.Blocking;
            stats.Blocking = active && phase == Phase.None && GameInput.SecondaryHeld;

            if (!active && phase == Phase.Charging) phase = Phase.None;

            switch (phase)
            {
                case Phase.None:
                    if (!active || stats.Blocking) break;
                    // The click that recaptures the mouse shouldn't swing.
                    if (Cursor.lockState != CursorLockMode.Locked && GameInput.Current == GameInput.Device.KeyboardMouse) break;
                    if (queued) { queued = false; StartSwing(false); }
                    else if (GameInput.HeavyButtonDown) StartSwing(true);
                    else if (GameInput.PrimaryDown) { phase = Phase.Charging; holdT = 0f; }
                    break;

                case Phase.Charging:
                    holdT += dt;
                    if (!GameInput.PrimaryHeld || holdT > 1.2f) StartSwing(holdT >= HeavyHoldTime);
                    break;

                case Phase.Windup:
                    t += dt;
                    if (t >= (heavy ? w.HeavyWindup : w.LightWindup))
                    {
                        DoHit();
                        phase = Phase.Recovery;
                        t = 0f;
                    }
                    break;

                case Phase.Recovery:
                    t += dt;
                    // Buffer the next light attack late in the recovery for simple combos.
                    if (t > w.Recovery * 0.4f && GameInput.PrimaryDown) queued = true;
                    if (t >= w.Recovery) phase = Phase.None;
                    break;
            }
        }

        void StartSwing(bool isHeavy)
        {
            float cost = isHeavy ? w.HeavyCost : w.LightCost;
            if (!stats.TrySpend(cost))
            {
                GameState.Say("Too tired to swing!", Toon.Orange);
                phase = Phase.None;
                return;
            }
            heavy = isHeavy;
            phase = Phase.Windup;
            Sfx.At(isHeavy ? Sfx.S.HeavyWhoosh : Sfx.S.Whoosh, transform.position, 0.7f);
            t = 0f;

            // Soft lock: turn toward the nearest fish in front.
            Fish target = FindTarget(5f);
            Vector3 dir = transform.forward;
            if (target != null)
            {
                dir = target.transform.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
            }
            pc.Nudge(transform.forward * (heavy ? 3f : 1.8f));
        }

        Fish FindTarget(float range)
        {
            Fish best = null;
            float bestScore = float.MaxValue;
            foreach (var f in Fish.All)
            {
                if (f == null || !f.CanBeHit) continue;
                Vector3 to = f.transform.position - transform.position;
                to.y = 0f;
                float d = to.magnitude;
                if (d > range) continue;
                float angle = Vector3.Angle(transform.forward, to);
                if (angle > 100f) continue;
                float score = d + angle * 0.03f;
                if (score < bestScore) { bestScore = score; best = f; }
            }
            return best;
        }

        void DoHit()
        {
            hitThisSwing.Clear();
            float range = w.Range;
            Vector3 center = transform.position + transform.forward * (range * 0.55f) + Vector3.up * 0.5f;
            var cols = Physics.OverlapSphere(center, range * 0.6f, ~0, QueryTriggerInteraction.Ignore);
            bool any = false;
            foreach (var c in cols)
            {
                var f = c.GetComponentInParent<Fish>();
                if (f == null || !f.CanBeHit || hitThisSwing.Contains(f)) continue;
                hitThisSwing.Add(f);
                float dmg = (heavy ? w.HeavyDamage : w.LightDamage) * Progression.DamageMultiplier(pc.Kind);
                f.TakeHit(dmg, transform.position, w.Knockback * (heavy ? 1.6f : 1f), heavy, w.PoiseBreak);
                any = true;
            }
            if (any)
            {
                StartCoroutine(HitStop(heavy ? 0.09f : 0.05f));
                GameInput.Rumble(heavy ? 0.7f : 0.3f, heavy ? 0.5f : 0.6f, heavy ? 0.18f : 0.1f);
            }
        }

        static IEnumerator HitStop(float seconds)
        {
            if (Time.timeScale < 1f) yield break;
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(seconds);
            if (!Shop.IsOpen && !GameMenu.Paused) Time.timeScale = 1f;
        }

        void OnDisable()
        {
            if (Time.timeScale < 1f) Time.timeScale = 1f;
        }

        void LateUpdate()
        {
            var rig = pc.Rig;
            if (rig == null || pc.Mode != PlayerMode.Fight || stats.IsDead) return;
            if (rig.Anim != null)
            {
                AnimateModel(rig.Anim);
                return;
            }

            Quaternion arm;
            switch (phase)
            {
                case Phase.Charging:
                {
                    // Raise the weapon; shake when a heavy is ready.
                    float c = HeavyCharge;
                    float shake = c >= 1f ? Mathf.Sin(Time.time * 60f) * 4f : 0f;
                    arm = Quaternion.Euler(-60f - 110f * c + shake, 0f, 10f);
                    break;
                }
                case Phase.Windup:
                {
                    float wind = heavy ? w.HeavyWindup : w.LightWindup;
                    float k = Mathf.Clamp01(t / wind);
                    float from = heavy ? -170f : -60f;
                    arm = Quaternion.Euler(Mathf.Lerp(from, -170f, k), 0f, 10f);
                    break;
                }
                case Phase.Recovery:
                {
                    // Slam down fast, then settle.
                    float k = Mathf.Clamp01(t / Mathf.Max(0.05f, w.Recovery));
                    float strike = k < 0.25f ? Mathf.Lerp(-170f, 40f, k / 0.25f) : Mathf.Lerp(40f, -40f, (k - 0.25f) / 0.75f);
                    arm = Quaternion.Euler(strike, 0f, 10f);
                    break;
                }
                default:
                    if (stats.Blocking) arm = Quaternion.Euler(-85f, 0f, -45f);
                    else arm = Quaternion.Euler(-40f + Mathf.Sin(Time.time * 2f) * 3f, 0f, 10f);
                    break;
            }
            rig.RightArm.localRotation = arm;
            if (stats.Blocking) rig.LeftArm.localRotation = Quaternion.Euler(-85f, 0f, 40f);
        }
    }
}
