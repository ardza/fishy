using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// A fish. In the sea it wanders, notices a bobber, nibbles, then bites.
    /// On the line the rod drives it. Yanked onto the sand, small fish flop back toward the sea
    /// and big ones get up and fight with telegraphed lunges.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public partial class Fish : MonoBehaviour
    {
        public enum State { Swim, Approach, Nibble, Biting, Hooked, Airborne, Land, Flee, Dead }
        enum LandPhase { Flop, Stalk, Telegraph, Lunge, Cooldown }

        public static readonly List<Fish> All = new List<Fish>();

        public FishSpec Spec { get; private set; }
        public State Current { get; private set; }
        public float Stamina;
        public float Health { get; private set; }
        public bool CanBeHit => Current == State.Land || Current == State.Airborne;
        public bool IsFighting => Current == State.Land && Spec.Aggressive;
        public bool IsTelegraphing => Current == State.Land && (Puppet ? netTelegraph : Spec.Boss ? BossTelegraphing : phase == LandPhase.Telegraph);

        Rigidbody rb;
        Collider col;
        Transform visual, tail;
        Material bodyMat;
        Vector3 swimTarget;
        FishingRod rod;
        float timer;
        int nibblesLeft;
        float scaredUntil;
        float flashUntil;
        float poise;
        LandPhase phase;
        float phaseT;
        bool lungeHit;
        float tailT;
        float hopT;

        // ---------- building ----------

        public static Fish Spawn(FishSpec spec, Vector3 position)
        {
            var go = new GameObject(spec.Name);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = true;
            rb.mass = spec.Boss ? 400f : spec.Length * 4f;
            rb.interpolation = RigidbodyInterpolation.None; // moved by script while swimming
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            cap.radius = spec.Length * 0.24f;
            cap.height = spec.Length;

            var f = go.AddComponent<Fish>();
            f.Spec = spec;
            f.rb = rb;
            f.col = cap;
            f.Build();
            World.IgnoreShoreWall(cap);
            return f;
        }

        Transform spineBone, tailBone;
        Quaternion spineRest, tailRest;
        Vector3 spineAxis, tailAxis;

        /// <summary>The modelled fish from Resources/Fish (made in Blender), or false if it isn't in the project.</summary>
        bool BuildModel()
        {
            var prefab = Resources.Load<GameObject>("Fish/Fish_" + Spec.Name.Replace(" ", ""));
            if (prefab == null) return false;
            visual = Toon.Empty("Visual", transform, Vector3.zero);
            var model = Instantiate(prefab, visual, false);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            if (Spec.Boss)
            {
                // Bosses are the one realistic thing in the world: lit, textured materials instead of toon.
                bodyMat = BossLook.Apply(model, Spec.Name);
                foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;
                FindBones(model.transform);
                SetupBossAnim(model);
                return true;
            }
            FisherModel.ApplyToon(model);
            // The body colour gets its own material so the fish can flash when hit.
            bodyMat = Toon.NewMat(Spec.Body);
            var shared = Toon.Mat(Spec.Body);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) if (mats[i] == shared) mats[i] = bodyMat;
                r.sharedMaterials = mats;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            FindBones(model.transform);
            return true;
        }

        void FindBones(Transform model)
        {
            spineBone = FisherModel.Find(model, "Spine");
            tailBone = FisherModel.Find(model, "Tail");
            if (spineBone != null) { spineRest = spineBone.localRotation; spineAxis = spineBone.InverseTransformDirection(transform.up); }
            if (tailBone != null) { tailRest = tailBone.localRotation; tailAxis = tailBone.InverseTransformDirection(transform.up); }
            jawBone = FisherModel.Find(model, "Jaw");
            if (jawBone != null) { jawRest = jawBone.localRotation; jawAxis = jawBone.InverseTransformDirection(transform.right); }
        }

        void Build()
        {
            if (BuildModel()) return;
            float L = Spec.Length;
            visual = Toon.Empty("Visual", transform, Vector3.zero);
            var body = Toon.Part(PrimitiveType.Sphere, visual, Vector3.zero, new Vector3(0.42f, 0.55f, 1f) * L, Spec.Body);
            bodyMat = Toon.NewMat(Spec.Body);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;
            Toon.Part(PrimitiveType.Sphere, visual, new Vector3(0f, -0.1f, 0.05f) * L, new Vector3(0.36f, 0.35f, 0.8f) * L, Spec.Belly);

            // Tail on a pivot so it can wag.
            tail = Toon.Empty("Tail", visual, new Vector3(0f, 0f, -0.45f) * L);
            Toon.Part(PrimitiveType.Cube, tail, new Vector3(0f, 0.12f, -0.14f) * L, new Vector3(0.04f, 0.3f, 0.22f) * L, Spec.Fin, new Vector3(35f, 0f, 0f));
            Toon.Part(PrimitiveType.Cube, tail, new Vector3(0f, -0.12f, -0.14f) * L, new Vector3(0.04f, 0.3f, 0.22f) * L, Spec.Fin, new Vector3(-35f, 0f, 0f));

            // Fins
            Toon.Part(PrimitiveType.Cube, visual, new Vector3(0f, 0.28f, -0.05f) * L, new Vector3(0.03f, 0.18f, 0.45f) * L, Spec.Fin, new Vector3(-12f, 0f, 0f));
            Toon.Part(PrimitiveType.Cube, visual, new Vector3(0.2f, -0.08f, 0.12f) * L, new Vector3(0.03f, 0.1f, 0.2f) * L, Spec.Fin, new Vector3(0f, 30f, 20f));
            Toon.Part(PrimitiveType.Cube, visual, new Vector3(-0.2f, -0.08f, 0.12f) * L, new Vector3(0.03f, 0.1f, 0.2f) * L, Spec.Fin, new Vector3(0f, -30f, -20f));

            // Big cartoon eyes on both sides
            for (int s = -1; s <= 1; s += 2)
            {
                Toon.Part(PrimitiveType.Sphere, visual, new Vector3(0.17f * s, 0.08f, 0.3f) * L, Vector3.one * 0.17f * L, Color.white);
                Toon.Part(PrimitiveType.Sphere, visual, new Vector3(0.24f * s, 0.08f, 0.33f) * L, Vector3.one * 0.07f * L, Toon.Ink);
                if (Spec.Aggressive)
                {
                    // Angry brow
                    Toon.Part(PrimitiveType.Cube, visual, new Vector3(0.19f * s, 0.19f, 0.31f) * L, new Vector3(0.05f, 0.03f, 0.18f) * L, Toon.Ink, new Vector3(-25f * s, 0f, 0f));
                }
            }
            // Lips
            Toon.Part(PrimitiveType.Sphere, visual, new Vector3(0f, -0.04f, 0.49f) * L, new Vector3(0.14f, 0.07f, 0.06f) * L, Toon.Red);
            if (Spec.Aggressive)
            {
                Toon.Part(PrimitiveType.Cube, visual, new Vector3(0.03f, -0.08f, 0.49f) * L, new Vector3(0.025f, 0.04f, 0.02f) * L, Color.white);
                Toon.Part(PrimitiveType.Cube, visual, new Vector3(-0.03f, -0.08f, 0.49f) * L, new Vector3(0.025f, 0.04f, 0.02f) * L, Color.white);
            }
        }

        void Awake()
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Start()
        {
            if (Puppet) return;   // a friend's fish: its state comes from their game
            Stamina = Spec.MaxStamina;
            Health = Spec.Health;
            Current = State.Swim;
            swimTarget = World.RandomSeaPoint(Spec.Depth);
        }

        // ---------- per frame ----------

        void Update()
        {
            float dt = Time.deltaTime;
            tailT += dt * (Current == State.Hooked || Current == State.Flee ? 22f : 9f);
            if (tail != null) tail.localRotation = Quaternion.Euler(0f, Mathf.Sin(tailT) * 25f, 0f);
            // Modelled fish: the back half sways and the tail fin follows a beat later.
            if (spineBone != null) spineBone.localRotation = spineRest * Quaternion.AngleAxis(Mathf.Sin(tailT) * 14f, spineAxis);
            if (tailBone != null) tailBone.localRotation = tailRest * Quaternion.AngleAxis(Mathf.Sin(tailT - 0.9f) * 28f, tailAxis);

            if (Spec.Boss) BossAnimate();

            if (Puppet)
            {
                PuppetUpdate(dt);
                UpdateColor();
                return;
            }

            switch (Current)
            {
                case State.Swim: SwimUpdate(dt); break;
                case State.Approach: ApproachUpdate(dt); break;
                case State.Nibble: NibbleUpdate(dt); break;
                case State.Biting: HoverAt(BobberUnderPoint(), dt); break;
                case State.Hooked: visual.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 18f) * 20f); break;
                case State.Airborne: AirborneUpdate(); break;
                case State.Land: LandUpdate(dt); break;
                case State.Flee: FleeUpdate(dt); break;
                case State.Dead: DeadUpdate(dt); break;
            }

            UpdateColor();
        }

        void SwimUpdate(float dt)
        {
            MoveToward(swimTarget, Spec.Speed, dt);
            if ((transform.position - swimTarget).sqrMagnitude < 1f) swimTarget = World.RandomSeaPoint(Spec.Depth);

            if (Time.time < scaredUntil) return;
            foreach (var r in FishingRod.All)
            {
                if (r == null || !r.WantsFish) continue;
                Vector3 to = r.BobberPosition - transform.position;
                to.y = 0f;
                if (to.magnitude < Progression.Bait.Notice && r.WantsFish)
                {
                    // Not every fish likes every bait: a fish that turns its nose up swims off for a bit.
                    if (Random.value > Mathf.Min(1f, Progression.BaitAppeal(Spec)))
                    {
                        scaredUntil = Time.time + Random.Range(3f, 6f);
                        return;
                    }
                    if (!r.TryClaim(this)) continue;
                    rod = r;
                    Current = State.Approach;
                    return;
                }
            }
        }

        void ApproachUpdate(float dt)
        {
            if (!RodStillMine()) { LoseInterest(); return; }
            Vector3 p = BobberUnderPoint();
            MoveToward(p, Spec.Speed * 0.7f, dt);
            if ((transform.position - p).sqrMagnitude < 0.3f)
            {
                Current = State.Nibble;
                nibblesLeft = Random.Range(Progression.Bait.NibblesMin, Progression.Bait.NibblesMax + 1);
                timer = Random.Range(0.7f, 1.5f);
            }
        }

        void NibbleUpdate(float dt)
        {
            if (!RodStillMine()) { LoseInterest(); return; }
            HoverAt(BobberUnderPoint(), dt);
            timer -= dt;
            if (timer > 0f) return;
            if (nibblesLeft > 0)
            {
                nibblesLeft--;
                rod.OnNibble();
                visual.localPosition = Vector3.forward * 0.15f; // little dart
                timer = Random.Range(0.6f, 1.4f);
            }
            else
            {
                Current = State.Biting;
                rod.OnBite(this);
            }
        }

        void FleeUpdate(float dt)
        {
            MoveToward(swimTarget, Spec.Speed * 2.2f, dt);
            timer -= dt;
            if (timer <= 0f) Current = State.Swim;
        }

        void AirborneUpdate()
        {
            visual.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 25f) * 30f);
            // Fell back into the sea
            if (World.IsInWater(transform.position) && rb.linearVelocity.y < 0f) ReturnToSea("It splashed back into the sea!");
        }

        void OnCollisionEnter(Collision c)
        {
            if (Puppet) return;
            if (Current == State.Airborne && !World.IsInWater(transform.position)) EnterLand();
        }

        // ---------- on land ----------

        void EnterLand()
        {
            Current = State.Land;
            poise = Spec.Poise;
            phase = LandPhase.Flop;
            phaseT = Spec.Aggressive ? 1.2f : 999f;
            hopT = 0.3f;
            rb.constraints = RigidbodyConstraints.None;
            rb.linearDamping = 0.3f;
            rb.angularDamping = 2f;
            if (Spec.Boss) { BossOnLand(); return; }
            if (Spec.Aggressive) GameState.Say($"The {Spec.Name} wants to fight!", Toon.Red);
        }

        bool wasGrounded;
        float lastVy, landSquash;

        /// <summary>Stretch in the air, squash on landing, puff of sand.</summary>
        void SquashAndStretch(float dt)
        {
            bool g = Grounded();
            float vy = rb.linearVelocity.y;
            if (g && !wasGrounded && lastVy < -1.5f)
            {
                landSquash = 1f;
                Juice.Dust(transform.position, 3, 0.18f + Spec.Length * 0.1f);
                Sfx.At(Sfx.S.Flop, transform.position, 0.5f, 1.2f - Spec.Length * 0.3f);
            }
            wasGrounded = g;
            lastVy = vy;
            landSquash = Mathf.MoveTowards(landSquash, 0f, dt * 5f);
            if (phase == LandPhase.Telegraph || phase == LandPhase.Cooldown) return;
            float st = Mathf.Clamp(Mathf.Abs(vy) * 0.05f, 0f, 0.22f) - landSquash * 0.35f;
            visual.localScale = new Vector3(1f - st * 0.5f, 1f + st, 1f - st * 0.5f);
        }

        void LandUpdate(float dt)
        {
            if (Spec.Boss) { BossUpdate(dt); return; }
            visual.localRotation = Quaternion.Slerp(visual.localRotation, Quaternion.identity, 10f * dt);
            SquashAndStretch(dt);
            if (World.IsInWater(transform.position))
            {
                ReturnToSea($"The {Spec.Name} flopped back into the sea!");
                return;
            }

            var player = NearestTarget(out float dist, out var friend);
            phaseT -= dt;

            switch (phase)
            {
                case LandPhase.Flop:
                    hopT -= dt;
                    if (hopT <= 0f && Grounded())
                    {
                        hopT = Random.Range(0.45f, 1f);
                        // Flop, drifting toward the sea so small fish try to escape.
                        Vector3 dir = new Vector3(Random.Range(-1f, 1f), 0f, 0.5f).normalized;
                        rb.AddForce((Vector3.up * 3.5f + dir * 0.6f), ForceMode.VelocityChange);
                        rb.AddTorque(Random.insideUnitSphere * 6f, ForceMode.VelocityChange);
                    }
                    if (Spec.Aggressive && phaseT <= 0f && Grounded()) StandUp();
                    break;

                case LandPhase.Stalk:
                    FacePlayer(player, dt, 6f);
                    hopT -= dt;
                    if (player != null && dist > 2.5f && hopT <= 0f && Grounded())
                    {
                        hopT = 0.5f;
                        rb.AddForce(transform.forward * 2.6f + Vector3.up * 2.2f, ForceMode.VelocityChange);
                    }
                    if (player != null && dist < 5.5f && phaseT <= 0f)
                    {
                        phase = LandPhase.Telegraph;
                        phaseT = Spec.TelegraphTime;
                    }
                    break;

                case LandPhase.Telegraph:
                    FacePlayer(player, dt, 10f);
                    // Wind up: rear back and shiver.
                    float k = 1f - Mathf.Clamp01(phaseT / Spec.TelegraphTime);
                    visual.localScale = new Vector3(1f + 0.15f * k, 1f + 0.15f * k, 1f - 0.3f * k);
                    visual.localPosition = new Vector3(Mathf.Sin(Time.time * 70f) * 0.03f * k, 0f, -0.2f * k);
                    if (phaseT <= 0f)
                    {
                        visual.localScale = Vector3.one;
                        visual.localPosition = Vector3.zero;
                        phase = LandPhase.Lunge;
                        phaseT = 0.6f;
                        lungeHit = false;
                        rb.linearVelocity = transform.forward * Spec.LungeSpeed + Vector3.up * 3f;
                        Juice.Dust(transform.position, 5, 0.3f);
                        Sfx.At(Sfx.S.HeavyWhoosh, transform.position, 0.8f, 0.8f);
                    }
                    break;

                case LandPhase.Lunge:
                    if (!lungeHit && player != null && dist < Spec.Length * 0.6f + 0.7f)
                    {
                        lungeHit = true;
                        if (friend != null) Net.SendFishBite(friend.Id, Spec.Damage, transform.position);
                        else if (player.GetComponent<PlayerController>() is PlayerController pc && pc.Stats.TakeHit(Spec.Damage, transform.position))
                            pc.Nudge((pc.transform.position - transform.position).normalized * 6f);
                    }
                    if (phaseT <= 0f)
                    {
                        phase = LandPhase.Cooldown;
                        phaseT = Random.Range(1f, 1.8f);
                    }
                    break;

                case LandPhase.Cooldown:
                    // The punish window: it pants and doesn't turn.
                    visual.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 12f) * 0.04f);
                    if (phaseT <= 0f)
                    {
                        visual.localScale = Vector3.one;
                        phase = LandPhase.Stalk;
                        phaseT = Random.Range(0.6f, 1.5f);
                    }
                    break;
            }
        }

        void StandUp()
        {
            phase = LandPhase.Stalk;
            phaseT = 1f;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.angularVelocity = Vector3.zero;
            Vector3 f = transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
            rb.MoveRotation(Quaternion.LookRotation(f));
        }

        public void TakeHit(float damage, Vector3 from, float knockback, bool heavy) => TakeHit(damage, from, knockback, heavy, 1f);

        /// <param name="poiseMult">How hard this weapon breaks poise (a frying pan staggers fast).</param>
        public void TakeHit(float damage, Vector3 from, float knockback, bool heavy, float poiseMult)
        {
            if (!CanBeHit) return;
            if (Puppet)
            {
                // A friend's fish: their game decides what the hit does; show it straight away here.
                Net.SendFishHit(NetKey, damage, from, knockback, heavy, poiseMult);
                HitEffects(heavy);
                return;
            }
            Health -= damage;
            Vector3 dir = transform.position - from;
            dir.y = 0f;
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            rb.AddForce(dir * knockback / Mathf.Max(0.6f, Spec.Length) + Vector3.up * 2f, ForceMode.VelocityChange);
            HitEffects(heavy);

            if (Health <= 0f)
            {
                Die();
                return;
            }
            Poise(damage, heavy, poiseMult);
        }

        void HitEffects(bool heavy)
        {
            flashUntil = Time.time + 0.12f;
            Splash.Spawn(transform.position + Vector3.up * 0.3f, 0.3f + Spec.Length * 0.2f, Color.white);
            Juice.Pow(transform.position + Vector3.up * 0.6f, Juice.HitWord(heavy), heavy ? Toon.Orange : Toon.Yellow, heavy ? 1.3f : 1f);
            Juice.Sparks(transform.position + Vector3.up * 0.3f, heavy ? Toon.Orange : Toon.Yellow, heavy ? 9 : 5);
            Sfx.At(heavy ? Sfx.S.Thud : Sfx.S.Bonk, transform.position, 1f, heavy ? 1f : 1.1f - Spec.Length * 0.2f);
            Juice.Shake(heavy ? 0.35f : 0.15f);
        }

        void Poise(float damage, bool heavy, float poiseMult)
        {
            if (Spec.Boss) { BossPoise(damage, heavy, poiseMult); return; }
            if (Spec.Aggressive && Current == State.Land)
            {
                poise -= damage * (heavy ? 1.5f : 1f) * poiseMult;
                if (poise <= 0f)
                {
                    // Staggered: knocked over, flops for a moment.
                    poise = Spec.Poise;
                    phase = LandPhase.Flop;
                    phaseT = 1.4f;
                    visual.localScale = Vector3.one;
                    visual.localPosition = Vector3.zero;
                    rb.constraints = RigidbodyConstraints.None;
                    rb.AddTorque(Random.onUnitSphere * 8f, ForceMode.VelocityChange);
                    GameState.Say("Staggered!", Toon.Yellow);
                    Juice.Pow(transform.position + Vector3.up * 1.2f, "STAGGERED!", Toon.Lime, 1.1f);
                    Sfx.At(Sfx.S.Stagger, transform.position);
                }
            }
        }

        void Die()
        {
            Current = State.Dead;
            timer = 0.35f;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            col.enabled = false;
            bool firstBoss = Spec.Boss && !Progression.BossFelled(Spec);
            int value = Spec.Boss ? (firstBoss ? Spec.Value : 200) : Mathf.RoundToInt(Spec.Value * Progression.Bait.Coins);
            GameState.AddCatch(Spec.Name, value);
            if (Spec.Boss) BossFelledHere(firstBoss);
            if (NetKey != 0) { Net.SendFishGone(NetKey, true, value, Spec.Name); NetKey = 0; }   // everyone gets the coins
            Juice.Pow(transform.position + Vector3.up * 1.1f, $"+{value} coins", Toon.Yellow, 0.9f);
            Sfx.At(Sfx.S.Coin, transform.position);
            Splash.Spawn(transform.position, 0.8f + Spec.Length * 0.5f, Toon.Yellow);
        }

        void DeadUpdate(float dt)
        {
            if (Spec.Boss && bossAnim != null)
            {
                // A boss doesn't pop: it rolls over (the Death clip), lies there, then sinks into the sand.
                deathT += dt;
                if (deathT > 4f) transform.position += Vector3.down * dt * 0.6f;
                if (deathT > 9f) Destroy(gameObject);
                return;
            }
            timer -= dt;
            transform.localScale = Vector3.one * Mathf.Max(0f, timer / 0.35f);
            transform.position += Vector3.up * dt * 2f;
            if (timer <= 0f) Destroy(gameObject);
        }

        // ---------- called by the rod ----------

        public void Hook()
        {
            Publish();
            Current = State.Hooked;
            Stamina = Spec.MaxStamina;
        }

        /// <summary>Drives the fish while it's on the line.</summary>
        public void SetHookedPose(Vector3 position, Vector3 swimDir, float dt)
        {
            transform.position = Vector3.Lerp(transform.position, position, 1f - Mathf.Exp(-6f * dt));
            swimDir.y = 0f;
            if (swimDir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(swimDir), 1f - Mathf.Exp(-6f * dt));
        }

        /// <summary>The fish gets away (line snapped, too slow, scared...).</summary>
        public void Escape()
        {
            Unpublish();
            rod = null;
            scaredUntil = Time.time + 8f;
            Current = State.Flee;
            timer = 2f;
            swimTarget = World.ClampToSea(transform.position + new Vector3(Random.Range(-8f, 8f), 0f, 10f));
            swimTarget.y = World.WaterSurfaceY - Spec.Depth;
            visual.localRotation = Quaternion.identity;
        }

        public void LoseInterest()
        {
            Unpublish();
            rod = null;
            Current = State.Swim;
            scaredUntil = Time.time + 3f;
        }

        /// <summary>Launches the fish in an arc so it lands at landPoint.</summary>
        public void Yank(Vector3 landPoint)
        {
            Publish();
            rod = null;
            Current = State.Airborne;
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.None;
            float T = 1.1f;
            Vector3 v = (landPoint - transform.position) / T - 0.5f * Physics.gravity * T;
            rb.linearVelocity = v;
            rb.angularVelocity = Random.onUnitSphere * 10f;
            Splash.Spawn(new Vector3(transform.position.x, World.WaterSurfaceY, transform.position.z), 1f + Spec.Length, Color.white);
            Sfx.At(Spec.Length > 0.7f ? Sfx.S.BigSplash : Sfx.S.Splash, transform.position);
        }

        void ReturnToSea(string message)
        {
            GameState.Say(message, Toon.Sky);
            Splash.Spawn(new Vector3(transform.position.x, World.WaterSurfaceY, transform.position.z), 1f, Color.white);
            Sfx.At(Sfx.S.Splash, transform.position);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.constraints = RigidbodyConstraints.None;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            visual.localScale = Vector3.one;
            visual.localPosition = Vector3.zero;
            Escape();
        }

        // ---------- co-op ----------
        // A fish you hook is shared: friends see it on the line and on the sand, can hit it, and it can
        // bite them. Your game runs it; theirs show a copy (a "puppet") and send their hits to you.

        /// <summary>0 while the fish is only in your game.</summary>
        public uint NetKey { get; private set; }
        public bool Puppet { get; private set; }
        /// <summary>Yours and shared: your game sends its state to friends.</summary>
        public bool SharedByMe => NetKey != 0 && !Puppet && (Current == State.Hooked || Current == State.Airborne || Current == State.Land);
        public int SpecIndex => System.Array.IndexOf(FishSpec.All, Spec);

        static uint keyCounter;
        Vector3 netPos;
        Quaternion netRot;
        bool netTelegraph;
        float netHeardAt;

        void Publish()
        {
            if (Puppet || NetKey != 0 || !Net.Online) return;
            keyCounter = (keyCounter + 1) & 0xFFFFFF;
            if (keyCounter == 0) keyCounter = 1;
            NetKey = ((uint)Net.LocalId << 24) | keyCounter;
        }

        void Unpublish()
        {
            if (Puppet || NetKey == 0) return;
            Net.SendFishGone(NetKey, false, 0, Spec.Name);
            NetKey = 0;
        }

        void OnDestroy()
        {
            OnDestroyBoss();
            if (!Puppet && NetKey != 0 && Net.Online) Net.SendFishGone(NetKey, false, 0, Spec.Name);
        }

        public static Fish Find(uint key)
        {
            if (key == 0) return null;
            foreach (var f in All) if (f != null && f.NetKey == key) return f;
            return null;
        }

        /// <summary>A friend's shared fish, shown in your game.</summary>
        public static Fish SpawnPuppet(int specIndex, uint key, Vector3 position, Quaternion rotation)
        {
            var spec = FishSpec.All[Mathf.Clamp(specIndex, 0, FishSpec.All.Length - 1)];
            var f = Spawn(spec, position);
            f.Puppet = true;
            f.NetKey = key;
            f.transform.rotation = rotation;
            f.netPos = position;
            f.netRot = rotation;
            f.netHeardAt = Time.unscaledTime;
            return f;
        }

        /// <summary>The owner's latest word on this fish.</summary>
        public void ApplyNet(State state, Vector3 position, Quaternion rotation, float health, bool telegraph)
        {
            if (!Puppet || Current == State.Dead) return;
            if (state == State.Land && Current != State.Land)
            {
                Juice.Dust(position, 6, 0.4f);
                Sfx.At(Sfx.S.Flop, position, 0.8f);
            }
            Current = state;
            Health = health;
            netPos = position;
            netRot = rotation;
            netTelegraph = telegraph;
            netHeardAt = Time.unscaledTime;
        }

        /// <summary>Leaving co-op: your fish stop being shared.</summary>
        public static void ClearNetKeys()
        {
            foreach (var f in All) if (f != null && !f.Puppet) f.NetKey = 0;
        }

        /// <summary>The owner says it's gone: caught (everyone gets the coins) or got away.</summary>
        public void NetGone(bool caught, int value)
        {
            if (!Puppet || Current == State.Dead) return;
            if (caught)
            {
                bool firstBoss = Spec.Boss && !Progression.BossFelled(Spec);
                GameState.AddCatch(Spec.Name, value);
                if (Spec.Boss) BossFelledHere(firstBoss);
                Juice.Pow(transform.position + Vector3.up * 1.1f, $"+{value} coins", Toon.Yellow, 0.9f);
                Sfx.At(Sfx.S.Coin, transform.position);
                Splash.Spawn(transform.position, 0.8f + Spec.Length * 0.5f, Toon.Yellow);
                Current = State.Dead;
                timer = 0.35f;
                col.enabled = false;
            }
            else
            {
                if (World.IsInWater(transform.position))
                    Splash.Spawn(new Vector3(transform.position.x, World.WaterSurfaceY, transform.position.z), 1f, Color.white);
                Destroy(gameObject);
            }
        }

        void PuppetUpdate(float dt)
        {
            if (Current == State.Dead) { DeadUpdate(dt); return; }
            // Its owner stopped talking about it (a lost "gone" message): don't leave a ghost behind.
            if (Time.unscaledTime - netHeardAt > 2.5f) { Destroy(gameObject); return; }
            float k = 1f - Mathf.Exp(-14f * dt);
            transform.position = Vector3.Lerp(transform.position, netPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, netRot, k);
            if (Current == State.Hooked) visual.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 18f) * 20f);
            else visual.localRotation = Quaternion.Slerp(visual.localRotation, Quaternion.identity, 10f * dt);
            if (netTelegraph)
                visual.localPosition = new Vector3(Mathf.Sin(Time.time * 70f) * 0.03f, 0f, -0.1f);
            else
                visual.localPosition = Vector3.Lerp(visual.localPosition, Vector3.zero, 10f * dt);
        }

        // ---------- helpers ----------

        bool RodStillMine() => rod != null && rod.ClaimedBy == this;

        Vector3 BobberUnderPoint()
        {
            Vector3 p = rod != null ? rod.BobberPosition : transform.position;
            p.y = World.WaterSurfaceY - 0.25f - Spec.Length * 0.25f;
            return p;
        }

        void MoveToward(Vector3 target, float speed, float dt)
        {
            Vector3 to = target - transform.position;
            if (to.sqrMagnitude < 0.0001f) return;
            Vector3 step = Vector3.ClampMagnitude(to, speed * dt);
            transform.position += step;
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            if (flat.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat), 1f - Mathf.Exp(-4f * dt));
            visual.localPosition = Vector3.Lerp(visual.localPosition, Vector3.zero, 6f * dt);
        }

        void HoverAt(Vector3 p, float dt)
        {
            transform.position = Vector3.Lerp(transform.position, p + Vector3.up * Mathf.Sin(Time.time * 3f) * 0.03f, 4f * dt);
            visual.localPosition = Vector3.Lerp(visual.localPosition, Vector3.zero, 8f * dt);
        }

        bool Grounded()
        {
            return Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down,
                Spec.Length * 0.35f + 0.25f, ~0, QueryTriggerInteraction.Ignore) && rb.linearVelocity.y < 0.5f;
        }

        void FacePlayer(Transform p, float dt, float speed)
        {
            if (p == null) return;
            Vector3 to = p.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-speed * dt)));
        }

        /// <summary>The closest living fisher: you, or (in co-op, for a fish you own) a friend.</summary>
        Transform NearestTarget(out float dist, out RemoteFisher friend)
        {
            friend = null;
            var me = NearestPlayer(out dist);
            Transform best = me != null ? me.transform : null;
            foreach (var r in Net.Friends)
            {
                if (r == null || r.IsDead) continue;
                float d = Vector3.Distance(r.transform.position, transform.position);
                if (d < dist) { dist = d; best = r.transform; friend = r; }
            }
            return best;
        }

        PlayerController NearestPlayer(out float dist)
        {
            dist = float.MaxValue;
            PlayerController best = null;
            foreach (var r in FishingRod.All)
            {
                if (r == null) continue;
                var pc = r.Player;
                if (pc == null || pc.Stats.IsDead) continue;
                float d = Vector3.Distance(pc.transform.position, transform.position);
                if (d < dist)
                {
                    dist = d;
                    best = pc;
                }
            }
            return best;
        }

        void UpdateColor()
        {
            if (bodyMat == null) return;
            if (Spec.Boss)
            {
                // Textured: flash and telegraph with a glow instead of recolouring.
                Color glow = Color.black;
                if (Time.time < flashUntil) glow = new Color(0.7f, 0.7f, 0.7f);
                else if (IsTelegraphing) glow = new Color(0.6f, 0.05f, 0.02f) * (0.5f + 0.5f * Mathf.Sin(Time.time * 30f));
                BossLook.Glow(bodyMat, glow);
                return;
            }
            Color c = Spec.Body;
            if (Time.time < flashUntil) c = Color.white;
            else if (IsTelegraphing) c = Color.Lerp(Spec.Body, Toon.Red, 0.5f + 0.5f * Mathf.Sin(Time.time * 30f));
            Toon.SetColor(bodyMat, c);
        }
    }
}
