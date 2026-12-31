using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// How a boss fish fights on land (Mawgrim, the Drowned King). Three phases:
    ///   1 (100-60%): stalks you; a telegraphed lunging bite; a spinning tail sweep if you get behind it.
    ///   2 (60-25%):  adds a leaping slam: it crouches, a red ring marks where it'll land, and the
    ///                landing shockwave hits everyone inside. Roll out of the ring.
    ///   3 (below 25%): enraged. Everything is faster and the bite becomes a three-bite combo.
    /// After every big attack it pants for a moment: that's your opening. Heavy hits break its poise.
    /// In co-op, the game that hooked it runs the fight and the attacks hit whichever fisher they reach.
    /// </summary>
    public partial class Fish
    {
        Transform jawBone;
        Quaternion jawRest;
        Vector3 jawAxis;

        enum BossMove { Roar, Stalk, BiteWind, Bite, SweepWind, Sweep, LeapWind, Leap, Recover, Stagger }

        BossMove bossMove;
        float bossT;
        int bossPhase = 1;
        int biteCombo;
        bool bossHitDone;
        Vector3 leapTo;
        GameObject leapRing;
        readonly HashSet<Transform> bossHitList = new HashSet<Transform>();

        bool BossTelegraphing => bossMove == BossMove.BiteWind || bossMove == BossMove.SweepWind || bossMove == BossMove.LeapWind || bossMove == BossMove.Roar;
        float BossSpeed => bossPhase == 3 ? 1.45f : 1f;

        void BossOnLand()
        {
            StandUp();
            rb.linearDamping = 1.5f;
            poise = Spec.Poise;
            Roar($"{Spec.Name.ToUpperInvariant()}, {Spec.Title.ToUpperInvariant()}", 2f);
        }

        void Roar(string text, float seconds)
        {
            bossMove = BossMove.Roar;
            bossT = seconds;
            GameState.Say(text, Toon.Red);
            Juice.Shake(0.7f);
            Sfx.At(Sfx.S.HeavyWhoosh, transform.position, 1f, 0.35f);
            Sfx.At(Sfx.S.Thud, transform.position, 1f, 0.5f);
            GameInput.Rumble(0.8f, 0.4f, 0.6f);
        }

        float jawOpen;

        /// <summary>Opens the jaw: wide while winding up a bite or roaring, snapping shut on the bite, panting after.</summary>
        void BossJaw(float dt)
        {
            if (jawBone == null || bossAnim != null) return;   // the keyframed clips move the jaw
            float target = 0.08f;
            float speed = 6f;
            switch (bossMove)
            {
                case BossMove.Roar: target = 1f; speed = 10f; break;
                case BossMove.BiteWind: target = 1f; speed = 4f; break;
                case BossMove.Bite: target = 0f; speed = 30f; break;
                case BossMove.Recover: target = 0.35f + 0.2f * Mathf.Sin(Time.time * 7f); break;
                case BossMove.LeapWind: target = 0.6f; break;
                case BossMove.Leap: target = 0.9f; break;
                case BossMove.Stagger: target = 0.5f; break;
            }
            jawOpen = Mathf.MoveTowards(jawOpen, target, speed * dt);
            jawBone.localRotation = jawRest * Quaternion.AngleAxis(jawOpen * 34f, jawAxis);
        }

        void BossUpdate(float dt)
        {
            BossJaw(dt);
            visual.localRotation = Quaternion.Slerp(visual.localRotation, Quaternion.identity, 10f * dt);
            // It won't go back in the water: if it's knocked in, it drags itself back onto the shore.
            if (World.IsInWater(transform.position) && bossMove != BossMove.Leap)
            {
                var v = rb.linearVelocity;
                rb.linearVelocity = new Vector3(v.x, v.y, Mathf.Min(v.z, -5f));
            }

            // Phase changes.
            float frac = Health / Spec.Health;
            if (bossPhase == 1 && frac < 0.6f && bossMove != BossMove.Leap) { bossPhase = 2; ClearRing(); Roar("Mawgrim thrashes. It's getting serious!", 1.6f); }
            else if (bossPhase == 2 && frac < 0.25f && bossMove != BossMove.Leap) { bossPhase = 3; ClearRing(); Roar("THE DROWNED KING IS ENRAGED", 1.6f); }

            var target = NearestTarget(out float dist, out var friend);
            float k = BossSpeed;
            bossT -= dt * k;
            Vector3 flatTo = target != null ? Flat(target.position - transform.position) : transform.forward;

            switch (bossMove)
            {
                case BossMove.Roar:
                    if (bossAnim == null) visual.localPosition = new Vector3(Mathf.Sin(Time.time * 60f) * 0.06f, 0f, 0f);
                    if (bossT <= 0f) { visual.localPosition = Vector3.zero; Next(BossMove.Stalk, 0.6f); }
                    break;

                case BossMove.Stalk:
                    if (target == null) break;
                    FacePlayer(target, dt, 3.5f * k);
                    if (dist > Spec.Length * 0.6f) Walk(transform.forward * 3.3f * k);
                    if (bossT > 0f) break;
                    float behind = Vector3.Angle(transform.forward, flatTo);
                    if (dist < Spec.Length * 0.85f && behind > 95f) Next(BossMove.SweepWind, 0.6f);
                    else if (bossPhase >= 2 && dist > Spec.Length * 0.8f && dist < 18f && Random.value < 0.65f)
                    {
                        leapTo = target.position;
                        leapTo.y = 0f;
                        ShowRing(leapTo);
                        Next(BossMove.LeapWind, 0.95f);
                    }
                    else if (dist < Spec.Length * 1.6f) { biteCombo = bossPhase == 3 ? 3 : 1; Next(BossMove.BiteWind, Spec.TelegraphTime); }
                    break;

                case BossMove.BiteWind:
                {
                    if (target != null) FacePlayer(target, dt, 9f);
                    float w = 1f - Mathf.Clamp01(bossT / Spec.TelegraphTime);
                    if (bossAnim == null) visual.localScale = new Vector3(1f + 0.1f * w, 1f + 0.1f * w, 1f - 0.2f * w);
                    if (bossAnim == null) visual.localPosition = new Vector3(Mathf.Sin(Time.time * 70f) * 0.04f * w, 0f, -0.35f * w);
                    if (bossT <= 0f)
                    {
                        visual.localScale = Vector3.one;
                        visual.localPosition = Vector3.zero;
                        rb.linearVelocity = transform.forward * Spec.LungeSpeed + Vector3.up * 2.5f;
                        bossHitDone = false;
                        Sfx.At(Sfx.S.HeavyWhoosh, transform.position, 1f, 0.6f);
                        Juice.Dust(transform.position, 8, 0.5f);
                        Next(BossMove.Bite, 0.55f);
                    }
                    break;
                }

                case BossMove.Bite:
                    if (!bossHitDone)
                    {
                        Vector3 mouth = transform.position + transform.forward * Spec.Length * 0.45f;
                        if (HitOne(mouth, 1.8f, Spec.Damage)) bossHitDone = true;
                    }
                    if (bossT <= 0f)
                    {
                        if (--biteCombo > 0) Next(BossMove.BiteWind, 0.35f);
                        else Next(BossMove.Recover, 1.5f);
                    }
                    break;

                case BossMove.SweepWind:
                    if (bossAnim == null) visual.localPosition = new Vector3(Mathf.Sin(Time.time * 80f) * 0.05f, 0f, 0f);
                    if (bossT <= 0f)
                    {
                        visual.localPosition = Vector3.zero;
                        bossHitList.Clear();
                        Sfx.At(Sfx.S.HeavyWhoosh, transform.position, 1f, 0.45f);
                        Next(BossMove.Sweep, 0.5f);
                    }
                    break;

                case BossMove.Sweep:
                    rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, 760f * dt * k, 0f));
                    HitAll(transform.position, Spec.Length * 0.85f, Spec.Damage * 0.75f, false);
                    if (bossT <= 0f) Next(BossMove.Recover, 1.1f);
                    break;

                case BossMove.LeapWind:
                {
                    FacePlayer(target != null ? target : transform, dt, 6f);
                    float w = 1f - Mathf.Clamp01(bossT / 0.95f);
                    if (bossAnim == null) visual.localScale = new Vector3(1f + 0.15f * w, 1f - 0.3f * w, 1f + 0.1f * w);
                    PulseRing();
                    if (bossT <= 0f)
                    {
                        visual.localScale = Vector3.one;
                        float T = 1.0f;
                        Vector3 v = (leapTo - transform.position) / T - 0.5f * Physics.gravity * T;
                        rb.linearVelocity = v;
                        Sfx.At(Sfx.S.BigSplash, transform.position, 0.8f, 0.7f);
                        Juice.Dust(transform.position, 10, 0.6f);
                        Next(BossMove.Leap, 1.0f);
                    }
                    break;
                }

                case BossMove.Leap:
                    PulseRing();
                    if (bossT <= 0f || (bossT < 0.6f && Grounded()))
                    {
                        // The slam: everyone in the ring gets hit.
                        ClearRing();
                        bossHitList.Clear();
                        HitAll(transform.position, 6.5f, Spec.Damage * 0.9f, true);
                        Juice.Shake(0.9f);
                        Juice.Dust(transform.position, 22, 1.2f);
                        Splash.Spawn(transform.position, 3.5f, Toon.Sand);
                        Sfx.At(Sfx.S.Thud, transform.position, 1f, 0.45f);
                        Sfx.At(Sfx.S.BigSplash, transform.position, 0.7f, 0.5f);
                        GameInput.Rumble(1f, 0.8f, 0.4f);
                        slamPending = true;
                        Next(BossMove.Recover, 1.8f);
                    }
                    break;

                case BossMove.Recover:
                    // The opening: it pants and doesn't turn.
                    if (bossAnim == null) visual.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 10f) * 0.03f);
                    if (bossT <= 0f) { visual.localScale = Vector3.one; Next(BossMove.Stalk, Random.Range(0.5f, 1.1f) / k); }
                    break;

                case BossMove.Stagger:
                    if (bossT <= 0f && Grounded()) { StandUp(); Next(BossMove.Stalk, 0.6f); }
                    break;
            }
        }

        void Next(BossMove m, float t)
        {
            bossMove = m;
            bossT = t;
            bossDur = Mathf.Max(0.01f, t);
            if (m == BossMove.Recover && slamPending) { slamT = 0f; slamPending = false; }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void Walk(Vector3 v)
        {
            var cur = rb.linearVelocity;
            rb.linearVelocity = new Vector3(v.x, cur.y, v.z);
        }

        void BossPoise(float damage, bool heavy, float poiseMult)
        {
            if (bossMove == BossMove.Leap || bossMove == BossMove.Stagger || bossMove == BossMove.Roar) return;
            poise -= damage * (heavy ? 1.5f : 1f) * poiseMult;
            if (poise > 0f) return;
            poise = Spec.Poise * (bossPhase == 3 ? 1.3f : 1f);
            ClearRing();
            visual.localScale = Vector3.one;
            visual.localPosition = Vector3.zero;
            rb.constraints = RigidbodyConstraints.None;
            rb.AddTorque(transform.forward * 4f, ForceMode.VelocityChange);
            Next(BossMove.Stagger, 2.6f);
            GameState.Say("Mawgrim staggers! Hit it!", Toon.Yellow);
            Juice.Pow(transform.position + Vector3.up * 2f, "STAGGERED!", Toon.Lime, 1.4f);
            Sfx.At(Sfx.S.Stagger, transform.position, 1f, 0.7f);
        }

        // ---------- hitting fishers ----------

        /// <summary>Hits the first fisher within radius of a point. Returns true if it hit someone.</summary>
        bool HitOne(Vector3 at, float radius, float damage)
        {
            foreach (var t in Fishers())
            {
                if (Flat(t.position - at).magnitude > radius) continue;
                Strike(t, damage);
                return true;
            }
            return false;
        }

        /// <summary>Hits every fisher within radius once per attack (bossHitList is cleared when the attack starts).</summary>
        void HitAll(Vector3 at, float radius, float damage, bool once)
        {
            foreach (var t in Fishers())
            {
                if (bossHitList.Contains(t)) continue;
                if (Flat(t.position - at).magnitude > radius) continue;
                bossHitList.Add(t);
                Strike(t, damage);
            }
        }

        IEnumerable<Transform> Fishers()
        {
            foreach (var r in FishingRod.All)
                if (r != null && r.Player != null && !r.Player.Stats.IsDead) yield return r.Player.transform;
            foreach (var f in Net.Friends)
                if (f != null && !f.IsDead) yield return f.transform;
        }

        void Strike(Transform t, float damage)
        {
            var friend = t.GetComponent<RemoteFisher>();
            if (friend != null) { Net.SendFishBite(friend.Id, damage, transform.position); return; }
            var pc = t.GetComponent<PlayerController>();
            if (pc != null && pc.Stats.TakeHit(damage, transform.position))
                pc.Nudge(Flat(pc.transform.position - transform.position).normalized * 9f);
        }

        // ---------- the landing ring ----------

        void ShowRing(Vector3 at)
        {
            ClearRing();
            leapRing = Toon.Part(PrimitiveType.Cylinder, null, at + Vector3.up * 0.03f, new Vector3(13f, 0.01f, 13f), Toon.Hex("8E1F1F"), default, false, "Slam Warning");
        }

        void PulseRing()
        {
            if (leapRing == null) return;
            float p = 1f + Mathf.Sin(Time.time * 14f) * 0.04f;
            leapRing.transform.localScale = new Vector3(13f * p, 0.01f, 13f * p);
        }

        void ClearRing()
        {
            if (leapRing != null) Destroy(leapRing);
            leapRing = null;
        }

        // ---------- victory ----------

        void BossFelledHere(bool first)
        {
            ClearRing();
            Progression.FellBoss(Spec);
            HUD.Banner($"{Spec.Name.ToUpperInvariant()} FELLED",
                first ? "You beat the Drowned King! The Crown of the Shore is yours: wear it from the Bait Shack."
                      : "The Drowned King sinks again... for now.", 8f);
            Sfx.Ui(Sfx.S.LevelUp, 1f);
            Juice.Shake(0.6f);
            GameInput.Rumble(0.6f, 0.6f, 0.8f);
        }

        void OnDestroyBoss() => ClearRing();

        // ---------- keyframed animation (clips made in Blender by Tools/Blender/boss_mawgrim.py) ----------

        FisherAnimator bossAnim;
        float bossDur = 1f, slamT = 99f, deathT, animClock;
        bool slamPending;

        void SetupBossAnim(GameObject model)
        {
            var clips = new System.Collections.Generic.List<AnimationClip>();
            foreach (var c in Resources.LoadAll<AnimationClip>("Fish/Fish_" + Spec.Name.Replace(" ", "")))
                if (!c.name.StartsWith("__preview__")) clips.Add(c);
            if (clips.Count == 0) return;
            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            bossAnim = model.AddComponent<FisherAnimator>();
            bossAnim.FadeTime = 0.12f;
            bossAnim.Init(animator, clips.ToArray(), null);
        }

        /// <summary>Picks the clip for what the boss is doing right now, and how far through it is.</summary>
        void BossAnimate()
        {
            if (bossAnim == null || !bossAnim.Ready) return;
            animClock += Time.deltaTime;
            float progress = 1f - Mathf.Clamp01(bossT / bossDur);
            string clip; float t; bool loop = false;
            if (Current == State.Dead) { clip = "Death"; t = Mathf.Clamp01(deathT / 2f); }
            else if (Current != State.Land) { clip = "Swim"; t = animClock / bossAnim.Length("Swim") * (Current == State.Hooked ? 1.6f : 1f); loop = true; }
            else
            {
                slamT += Time.deltaTime;
                switch (bossMove)
                {
                    case BossMove.Roar: clip = "Roar"; t = progress; break;
                    case BossMove.BiteWind: clip = "BiteWind"; t = progress; break;
                    case BossMove.Bite: clip = "Bite"; t = progress; break;
                    case BossMove.SweepWind: clip = "SweepWind"; t = progress; break;
                    case BossMove.Sweep: clip = "Sweep"; t = progress; break;
                    case BossMove.LeapWind: clip = "LeapWind"; t = progress; break;
                    case BossMove.Leap: clip = "Leap"; t = progress; break;
                    case BossMove.Stagger: clip = "Stagger"; t = progress; break;
                    case BossMove.Recover:
                        if (slamT < 0.8f) { clip = "Slam"; t = slamT / 0.8f; }
                        else { clip = "Recover"; t = animClock / bossAnim.Length("Recover"); loop = true; }
                        break;
                    default:
                        bool moving = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).sqrMagnitude > 0.5f;
                        clip = moving ? "Stalk" : "Idle";
                        t = animClock / bossAnim.Length(clip) * (bossPhase == 3 ? 1.4f : 1f);
                        loop = true;
                        break;
                }
            }
            if (bossAnim.Has(clip)) bossAnim.Base(clip, t, loop);
        }
    }
}
