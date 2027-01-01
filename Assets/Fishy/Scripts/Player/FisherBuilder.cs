using UnityEngine;

namespace Fishy
{
    public enum FisherKind { Harpooner, Gutter, Anchor }

    /// <summary>How each fisher's weapon plays. Numbers are first guesses for tuning.</summary>
    public struct WeaponStats
    {
        public string Name;
        public float Range;        // reach in metres
        public float LightDamage;
        public float HeavyDamage;
        public float LightCost;    // stamina
        public float HeavyCost;
        public float LightWindup;  // seconds before the hit lands
        public float HeavyWindup;
        public float Recovery;     // seconds after the hit before you can act
        public float Knockback;
        public float PoiseBreak;   // multiplies poise damage (1 = normal)
        public string Id;

        /// <summary>The weapon this fisher fights with right now: their own, or one bought at the shack.</summary>
        public static WeaponStats Current(FisherKind kind) => ForId(Progression.EquippedId(GearSlot.Weapon), kind);

        public static WeaponStats ForId(string id, FisherKind kind)
        {
            WeaponStats w;
            switch (id)
            {
                case "weapon.pan":
                    w = new WeaponStats { Name = "Cast-Iron Pan", Range = 1.4f, LightDamage = 8, HeavyDamage = 20,
                        LightCost = 7, HeavyCost = 18, LightWindup = 0.1f, HeavyWindup = 0.32f, Recovery = 0.16f, Knockback = 4f, PoiseBreak = 1.9f };
                    break;
                case "weapon.oar":
                    w = new WeaponStats { Name = "Canoe Oar", Range = 2.9f, LightDamage = 10, HeavyDamage = 25,
                        LightCost = 12, HeavyCost = 26, LightWindup = 0.2f, HeavyWindup = 0.5f, Recovery = 0.3f, Knockback = 9f, PoiseBreak = 1f };
                    break;
                case "weapon.mackerel":
                    w = new WeaponStats { Name = "Frozen Mackerel", Range = 1.7f, LightDamage = 11, HeavyDamage = 24,
                        LightCost = 6, HeavyCost = 16, LightWindup = 0.11f, HeavyWindup = 0.3f, Recovery = 0.17f, Knockback = 3f, PoiseBreak = 1.2f };
                    break;
                case "weapon.tuna":
                    w = new WeaponStats { Name = "Frozen Tuna", Range = 2.3f, LightDamage = 21, HeavyDamage = 54,
                        LightCost = 22, HeavyCost = 44, LightWindup = 0.35f, HeavyWindup = 0.8f, Recovery = 0.45f, Knockback = 11f, PoiseBreak = 1.4f };
                    break;
                case "weapon.swordfish":
                    w = new WeaponStats { Name = "Swordfish Bill", Range = 2.8f, LightDamage = 14, HeavyDamage = 32,
                        LightCost = 10, HeavyCost = 24, LightWindup = 0.13f, HeavyWindup = 0.4f, Recovery = 0.2f, Knockback = 4f, PoiseBreak = 0.8f };
                    break;
                default:
                    w = For(kind);
                    id = "weapon.own";
                    break;
            }
            w.Id = id;
            return w;
        }

        public static WeaponStats For(FisherKind kind)
        {
            switch (kind)
            {
                case FisherKind.Gutter:
                    return new WeaponStats
                    {
                        Name = "Meat cleaver", Range = 1.5f, LightDamage = 9, HeavyDamage = 22,
                        LightCost = 8, HeavyCost = 22, LightWindup = 0.1f, HeavyWindup = 0.35f,
                        Recovery = 0.18f, Knockback = 3f, PoiseBreak = 1f, Id = "weapon.own"
                    };
                case FisherKind.Anchor:
                    return new WeaponStats
                    {
                        Name = "Anchor greatsword", Range = 2.1f, LightDamage = 18, HeavyDamage = 45,
                        LightCost = 20, HeavyCost = 40, LightWindup = 0.3f, HeavyWindup = 0.7f,
                        Recovery = 0.4f, Knockback = 9f, PoiseBreak = 1.3f, Id = "weapon.own"
                    };
                default:
                    return new WeaponStats
                    {
                        Name = "Rusty harpoon", Range = 2.6f, LightDamage = 11, HeavyDamage = 28,
                        LightCost = 12, HeavyCost = 28, LightWindup = 0.18f, HeavyWindup = 0.5f,
                        Recovery = 0.28f, Knockback = 5f, PoiseBreak = 1f, Id = "weapon.own"
                    };
            }
        }
    }

    /// <summary>The pieces of a built fisher that scripts animate.</summary>
    public class FisherRig : MonoBehaviour
    {
        public FisherKind Kind;
        public Transform Visual;     // squash and stretch this
        public Transform RightArm;   // pivot at the shoulder
        public Transform LeftArm;
        public Transform Head;
        public GameObject Rod;
        public Transform RodTip;
        public GameObject Weapon;
        public Transform[] Pupils;
        /// <summary>Set when this fisher is a modelled, animated character rather than built from shapes.</summary>
        public FisherAnimator Anim;
        public Transform Crank;
        public Transform Grip;
    }

    /// <summary>
    /// Builds a round cartoon fisher from spheres, capsules and boxes:
    /// sphere head, capsule body, rounded boots, rain hat, googly eyes.
    /// </summary>
    public static class FisherBuilder
    {
        /// <summary>The top colour of the modelled fishers (matches STYLE coat in Tools/Blender/fisher_rig.py).</summary>
        public static Color ModelCoatColor(FisherKind kind)
        {
            switch (kind)
            {
                case FisherKind.Gutter: return Toon.Hex("B5453A");
                case FisherKind.Anchor: return Toon.Hex("3B4A6B");
                default: return Toon.Hex("D9A93B");
            }
        }

        public static Color CoatColor(FisherKind kind)
        {
            switch (kind)
            {
                case FisherKind.Gutter: return Toon.Teal;
                case FisherKind.Anchor: return Toon.Pink;
                default: return Toon.Yellow;
            }
        }

        /// <summary>What a fisher is wearing and holding. Set Override to build someone else's fisher (a co-op friend).</summary>
        public struct Loadout
        {
            public string Hat, Outfit, Rod, Reel, Weapon;
            public static Loadout Mine => new Loadout
            {
                Hat = Progression.EquippedId(GearSlot.Hat), Outfit = Progression.EquippedId(GearSlot.Outfit),
                Rod = Progression.EquippedId(GearSlot.Rod), Reel = Progression.EquippedId(GearSlot.Reel),
                Weapon = Progression.EquippedId(GearSlot.Weapon)
            };
            public string Key => Hat + "|" + Outfit + "|" + Rod + "|" + Reel + "|" + Weapon;
        }
        /// <summary>While set, Build uses this loadout instead of your saved gear.</summary>
        public static Loadout? Override;

        static string Gear(GearSlot slot)
        {
            if (Override == null) return Progression.EquippedId(slot);
            var o = Override.Value;
            switch (slot)
            {
                case GearSlot.Hat: return o.Hat;
                case GearSlot.Outfit: return o.Outfit;
                case GearSlot.Rod: return o.Rod;
                case GearSlot.Reel: return o.Reel;
                case GearSlot.Weapon: return o.Weapon;
                default: return Progression.EquippedId(slot);
            }
        }

        static Color Coat(FisherKind kind)
        {
            var o = Progression.Find(Gear(GearSlot.Outfit));
            return o == null || o.Id == "outfit.classic" ? CoatColor(kind) : o.Tint;
        }

        public static FisherRig Build(Transform root, FisherKind kind)
        {
            var modelled = BuildModel(root, kind);
            if (modelled != null) return modelled;

            var coat = Coat(kind);

            var visual = Toon.Empty("Visual", root, Vector3.zero);
            var rig = visual.gameObject.AddComponent<FisherRig>();
            rig.Kind = kind;
            rig.Visual = visual;

            // Legs and boots
            Toon.Part(PrimitiveType.Capsule, visual, new Vector3(-0.13f, 0.2f, 0f), new Vector3(0.18f, 0.16f, 0.18f), Toon.Navy);
            Toon.Part(PrimitiveType.Capsule, visual, new Vector3(0.13f, 0.2f, 0f), new Vector3(0.18f, 0.16f, 0.18f), Toon.Navy);
            Toon.Part(PrimitiveType.Sphere, visual, new Vector3(-0.13f, 0.06f, 0.05f), new Vector3(0.24f, 0.13f, 0.34f), Toon.Boot);
            Toon.Part(PrimitiveType.Sphere, visual, new Vector3(0.13f, 0.06f, 0.05f), new Vector3(0.24f, 0.13f, 0.34f), Toon.Boot);

            // Raincoat body and belt
            Toon.Part(PrimitiveType.Capsule, visual, new Vector3(0f, 0.62f, 0f), new Vector3(0.62f, 0.32f, 0.52f), coat);
            Toon.Part(PrimitiveType.Cylinder, visual, new Vector3(0f, 0.5f, 0f), new Vector3(0.6f, 0.03f, 0.5f), Toon.Ink);

            // Head
            var head = Toon.Empty("Head", visual, new Vector3(0f, 1.2f, 0f));
            rig.Head = head;
            Toon.Part(PrimitiveType.Sphere, head, Vector3.zero, Vector3.one * 0.78f, Toon.Skin);
            BuildHat(head, Gear(GearSlot.Hat), coat);
            // Googly eyes
            Toon.Part(PrimitiveType.Sphere, head, new Vector3(-0.14f, 0.0f, 0.32f), Vector3.one * 0.2f, Color.white);
            Toon.Part(PrimitiveType.Sphere, head, new Vector3(0.14f, 0.0f, 0.32f), Vector3.one * 0.2f, Color.white);
            var pl = Toon.Part(PrimitiveType.Sphere, head, new Vector3(-0.14f, 0.0f, 0.41f), Vector3.one * 0.08f, Toon.Ink);
            var pr = Toon.Part(PrimitiveType.Sphere, head, new Vector3(0.14f, 0.0f, 0.41f), Vector3.one * 0.08f, Toon.Ink);
            rig.Pupils = new[] { pl.transform, pr.transform };
            // Cheeks and mouth
            Toon.Part(PrimitiveType.Sphere, head, new Vector3(-0.26f, -0.1f, 0.26f), new Vector3(0.1f, 0.05f, 0.05f), Toon.Hex("FF9FB8"));
            Toon.Part(PrimitiveType.Sphere, head, new Vector3(0.26f, -0.1f, 0.26f), new Vector3(0.1f, 0.05f, 0.05f), Toon.Hex("FF9FB8"));
            Toon.Part(PrimitiveType.Cube, head, new Vector3(0f, -0.17f, 0.36f), new Vector3(0.12f, 0.025f, 0.02f), Toon.Ink);
            if (kind == FisherKind.Gutter)
            {
                // Angry brows
                Toon.Part(PrimitiveType.Cube, head, new Vector3(-0.14f, 0.13f, 0.37f), new Vector3(0.14f, 0.03f, 0.02f), Toon.Ink, new Vector3(0, 0, -18));
                Toon.Part(PrimitiveType.Cube, head, new Vector3(0.14f, 0.13f, 0.37f), new Vector3(0.14f, 0.03f, 0.02f), Toon.Ink, new Vector3(0, 0, 18));
            }

            // Arms: pivot at the shoulder, hanging down
            rig.RightArm = BuildArm(visual, coat, 1f, out var rightHand);
            rig.LeftArm = BuildArm(visual, coat, -1f, out _);

            // Fishing rod in the right hand
            var rod = Toon.Empty("Rod", rightHand, Vector3.zero, new Vector3(80f, 0f, 0f));
            BuildRod(rod, Gear(GearSlot.Rod), Gear(GearSlot.Reel));
            rig.Rod = rod.gameObject;
            rig.RodTip = FisherModel.Find(rod, "RodTip");

            // Weapon in the right hand
            rig.Weapon = BuildWeapon(rightHand, kind, 70f, Gear(GearSlot.Weapon)).gameObject;
            rig.Weapon.SetActive(false);

            return rig;
        }

        /// <summary>The modelled fisher from Resources, with animations, or null if it isn't in the project.</summary>
        static FisherRig BuildModel(Transform root, FisherKind kind)
        {
            var prefab = FisherModel.Load(kind);
            if (prefab == null) return null;
            var clips = FisherModel.Clips(kind);
            if (clips.Length == 0) return null;

            var visual = Toon.Empty("Visual", root, Vector3.zero);
            var rig = visual.gameObject.AddComponent<FisherRig>();
            rig.Kind = kind;
            rig.Visual = visual;

            var model = Object.Instantiate(prefab, visual, false);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * FisherModel.ModelScale;
            FisherModel.ApplyToon(model);
            // Outfit colour: recolour the coat (the model's own coat colour) to the equipped outfit.
            var outfit = Progression.Find(Gear(GearSlot.Outfit));
            if (outfit != null && outfit.Id != "outfit.classic") Recolour(model, ModelCoatColor(kind), outfit.Tint);

            rig.Head = FisherModel.Find(model.transform, "Head");
            rig.RightArm = FisherModel.Find(model.transform, "UpperArm.R");
            rig.LeftArm = FisherModel.Find(model.transform, "UpperArm.L");
            rig.Pupils = new Transform[0];
            rig.Grip = FisherModel.MakeGrip(model.transform);

            // Hat: the model wears its own hat ("Hat") and carries every shop hat as "Hat_<name>",
            // shaped to its head; show the one that's worn. Older models fall back to the shape-built hats.
            string hatId = Gear(GearSlot.Hat);
            bool modelHat = false;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.StartsWith("Hat_")) continue;
                bool on = hatId == "hat." + r.name.Substring(4);
                r.enabled = on;
                modelHat |= on;
            }
            if (modelHat)
            {
                var rainHat = FisherModel.Find(model.transform, "Hat");
                if (rainHat != null && rainHat.TryGetComponent<Renderer>(out var hr0)) hr0.enabled = false;
                var prop = FisherModel.Find(model.transform, "Propeller");
                if (prop != null && hatId == "hat.propeller")
                    prop.gameObject.AddComponent<Spin>().Axis = prop.InverseTransformDirection(root.up).normalized;
            }
            else if (hatId != "hat.rain" && rig.Head != null)
            {
                var rainHat = FisherModel.Find(model.transform, "Hat");
                if (rainHat != null && rainHat.TryGetComponent<Renderer>(out var hr)) hr.enabled = false;
                // The shape-built hats were made for a head of radius 0.39 centred on their origin.
                // The modelled heads are about 0.17 wide (times the model scale); HatPoint marks the top.
                var top = FisherModel.Find(model.transform, "HatPoint");
                var hatRoot = Toon.Empty("HatMount", top != null ? top : rig.Head, Vector3.zero);
                hatRoot.rotation = Quaternion.LookRotation(root.forward, Vector3.up);
                float headR = 0.175f * FisherModel.ModelScale;
                float k = headR / 0.39f;
                hatRoot.localScale = Vector3.one / Mathf.Max(0.0001f, hatRoot.lossyScale.x) * k;
                hatRoot.position = top != null ? top.position + root.up * (0.02f * FisherModel.ModelScale - 0.39f * k) : rig.Head.position + Vector3.up * 0.3f;
                BuildHat(hatRoot, hatId, Coat(kind));
            }

            var rod = Toon.Empty("Rod", rig.Grip, Vector3.zero);
            rig.Crank = BuildRod(rod, Gear(GearSlot.Rod), Gear(GearSlot.Reel), FisherModel.ModelScale);
            rig.Rod = rod.gameObject;
            rig.RodTip = FisherModel.Find(rod, "RodTip");
            rig.Weapon = BuildWeapon(rig.Grip, kind, 0f, Gear(GearSlot.Weapon)).gameObject;
            rig.Weapon.AddComponent<WeaponClearance>();
            rig.Weapon.SetActive(false);

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            rig.Anim = visual.gameObject.AddComponent<FisherAnimator>();
            rig.Anim.Init(animator, clips, FisherModel.Find(model.transform, "Chest"));
            return rig;
        }

        static void Recolour(GameObject model, Color from, Color to)
        {
            var target = Toon.Mat(to);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == Toon.Mat(from)) mats[i] = target;
                r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// The rod, with its reel and crank. <paramref name="reelScale"/> is the model scale for modelled
        /// fishers: the Reel animation puts the left hand on the crank in model units.
        /// </summary>
        static Transform BuildRod(Transform rod, string rodId, string reelId, float reelScale = 1f)
        {
            Color a = Toon.Wood, b = Toon.Wood;
            float thick = 0.035f;
            switch (rodId)
            {
                case "rod.bamboo": a = Toon.Hex("C9D46A"); b = Toon.Hex("8FA33F"); break;
                case "rod.carbon": a = Toon.Hex("2F3440"); b = Toon.Red; thick = 0.03f; break;
                case "rod.lighthouse": a = Color.white; b = Toon.Red; thick = 0.04f; break;
            }
            // Two-tone pole in linked segments ("Seg"), so it can bend: each one is a child of the last.
            Transform parent = rod;
            for (int i = 0; i < 3; i++)
            {
                var seg = Toon.Empty("Seg", parent, i == 0 ? Vector3.zero : new Vector3(0f, 0.5f, 0f));
                Toon.Part(PrimitiveType.Cylinder, seg, new Vector3(0f, 0.25f, 0f), new Vector3(thick * (1f - i * 0.15f), 0.25f, thick * (1f - i * 0.15f)), i % 2 == 0 ? a : b);
                parent = seg;
            }
            var tip = Toon.Empty("RodTip", parent, new Vector3(0f, 0.5f, 0f));
            if (rodId == "rod.lighthouse")
                Toon.Part(PrimitiveType.Sphere, tip, Vector3.zero, Vector3.one * 0.09f, Toon.Yellow);

            Color reel = Toon.DarkSteel;
            switch (reelId)
            {
                case "reel.clicky": reel = Toon.Teal; break;
                case "reel.turbo": reel = Toon.Red; break;
                case "reel.golden": reel = Toon.Hex("FFC83D"); break;
            }
            float s = reelScale;
            Toon.Part(PrimitiveType.Cylinder, rod, new Vector3(-0.02f, 0.15f, 0.08f) * s, new Vector3(0.12f, 0.035f, 0.12f) * s, reel, new Vector3(0, 0, 90));
            // Crank on the fisher's left (-X), centred where the Reel animation circles the left hand
            // (REEL_UP/REEL_UNDER/REEL_SIDE/CRANK_R in Tools/Blender/fisher_rig.py). FishingRod spins it
            // about X in step with the Reel clip, so the handle stays in the hand.
            var crank = Toon.Empty("Crank", rod, new Vector3(-0.07f, 0.15f, 0.10f) * s);
            Toon.Part(PrimitiveType.Cube, crank, new Vector3(0f, 0.015f, 0f) * s, new Vector3(0.012f, 0.04f, 0.012f) * s, Toon.Ink);
            Toon.Part(PrimitiveType.Cylinder, crank, new Vector3(-0.015f, 0.03f, 0f) * s, new Vector3(0.022f, 0.02f, 0.022f) * s, Toon.Ink, new Vector3(0, 0, 90));
            return crank;
        }

        /// <summary>Every hat is a few primitives sat on the head (head radius is about 0.39).</summary>
        static void BuildHat(Transform head, string hatId, Color coat)
        {
            var hat = Toon.Empty("Hat", head, Vector3.zero);
            switch (hatId)
            {
                case "hat.bucket":
                {
                    var c = Toon.Hex("C8B27A");
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.26f, 0f), new Vector3(0.66f, 0.13f, 0.66f), c);
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.15f, 0f), new Vector3(0.98f, 0.02f, 0.98f), c);
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.2f, 0f), new Vector3(0.68f, 0.03f, 0.68f), Toon.Ink);
                    break;
                }
                case "hat.captain":
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.3f, 0f), new Vector3(0.74f, 0.1f, 0.74f), Color.white);
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.2f, 0f), new Vector3(0.7f, 0.05f, 0.7f), Toon.Ink);
                    Toon.Part(PrimitiveType.Cube, hat, new Vector3(0f, 0.17f, 0.36f), new Vector3(0.42f, 0.03f, 0.2f), Toon.Ink, new Vector3(12f, 0f, 0f));
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0f, 0.27f, 0.37f), new Vector3(0.12f, 0.1f, 0.04f), Toon.Hex("FFC83D"));
                    break;
                case "hat.pirate":
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0f, 0.26f, 0f), new Vector3(1.15f, 0.28f, 0.62f), Toon.Ink);
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0f, 0.34f, 0.2f), new Vector3(0.14f, 0.12f, 0.05f), Color.white);
                    Toon.Part(PrimitiveType.Cube, hat, new Vector3(0f, 0.23f, 0.25f), new Vector3(1f, 0.03f, 0.03f), Toon.Hex("FFC83D"));
                    break;
                case "hat.fish":
                {
                    var c = Toon.Orange;
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0f, 0.36f, 0f), new Vector3(0.95f, 0.38f, 0.42f), c);
                    Toon.Part(PrimitiveType.Cube, hat, new Vector3(-0.55f, 0.36f, 0f), new Vector3(0.22f, 0.32f, 0.04f), Toon.Hex("FF6F3D"), new Vector3(0f, 0f, 45f));
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0.3f, 0.42f, 0.16f), Vector3.one * 0.13f, Color.white);
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0.33f, 0.42f, 0.21f), Vector3.one * 0.06f, Toon.Ink);
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0.3f, 0.42f, -0.16f), Vector3.one * 0.13f, Color.white);
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0.33f, 0.42f, -0.21f), Vector3.one * 0.06f, Toon.Ink);
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0.47f, 0.33f, 0f), new Vector3(0.07f, 0.06f, 0.12f), Toon.Red);
                    break;
                }
                case "hat.propeller":
                {
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0f, 0.2f, 0f), new Vector3(0.82f, 0.5f, 0.82f), Toon.Red);
                    Toon.Part(PrimitiveType.Cube, hat, new Vector3(0f, 0.12f, 0.36f), new Vector3(0.5f, 0.03f, 0.22f), Toon.Yellow);
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.5f, 0f), new Vector3(0.04f, 0.08f, 0.04f), Toon.Ink);
                    var blades = Toon.Empty("Propeller", hat, new Vector3(0f, 0.58f, 0f));
                    Toon.Part(PrimitiveType.Cube, blades, Vector3.zero, new Vector3(0.7f, 0.02f, 0.1f), Toon.Teal);
                    Toon.Part(PrimitiveType.Cube, blades, Vector3.zero, new Vector3(0.1f, 0.02f, 0.7f), Toon.Yellow);
                    blades.gameObject.AddComponent<Spin>().DegreesPerSecond = new Vector3(0f, 540f, 0f);
                    break;
                }
                case "hat.crown":
                {
                    var gold = Toon.Hex("FFC83D");
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.36f, 0f), new Vector3(0.5f, 0.09f, 0.5f), gold);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i * Mathf.PI * 2f / 5f;
                        var p = new Vector3(Mathf.Sin(a) * 0.23f, 0.5f, Mathf.Cos(a) * 0.23f);
                        Toon.Part(PrimitiveType.Cube, hat, p, new Vector3(0.08f, 0.14f, 0.08f), gold, new Vector3(0f, a * Mathf.Rad2Deg, 45f));
                        Toon.Part(PrimitiveType.Sphere, hat, p + Vector3.up * 0.09f, Vector3.one * 0.06f, i % 2 == 0 ? Toon.Red : Toon.Teal);
                    }
                    break;
                }
                default:
                    // Rain hat: dome plus brim in the coat colour
                    Toon.Part(PrimitiveType.Sphere, hat, new Vector3(0f, 0.17f, 0f), new Vector3(0.84f, 0.5f, 0.84f), coat);
                    Toon.Part(PrimitiveType.Cylinder, hat, new Vector3(0f, 0.12f, 0.02f), new Vector3(1.0f, 0.02f, 1.0f), coat);
                    break;
            }
        }

        static Transform BuildArm(Transform visual, Color coat, float side, out Transform hand)
        {
            var pivot = Toon.Empty(side > 0 ? "RightArm" : "LeftArm", visual, new Vector3(0.34f * side, 0.82f, 0f));
            Toon.Part(PrimitiveType.Capsule, pivot, new Vector3(0f, -0.17f, 0f), new Vector3(0.15f, 0.19f, 0.15f), coat);
            hand = Toon.Empty("Hand", pivot, new Vector3(0f, -0.38f, 0f));
            Toon.Part(PrimitiveType.Sphere, hand, Vector3.zero, Vector3.one * 0.15f, Toon.Skin);
            return pivot;
        }

        static Transform BuildWeapon(Transform hand, FisherKind kind, float tilt, string weaponId)
        {
            // Weapons are built along local +Y. The hanging hand's +Y points back up the arm,
            // so the weapon is tilted +70 degrees to point forward and up. Blades (cleaver) lie in the
            // Y-Z swing plane to hit edge-first; pans and oar blades lie across it to hit face-first.
            var w = Toon.Empty("Weapon", hand, Vector3.zero, new Vector3(tilt, 0f, 0f));
            if (LoadWeaponModel(w, weaponId == "weapon.own" || Progression.Find(weaponId) == null ? "own_" + kind : weaponId.Substring(7))) return w;
            if (BuildShopWeapon(w, weaponId)) return w;
            switch (kind)
            {
                case FisherKind.Gutter:
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.12f, 0f), new Vector3(0.06f, 0.14f, 0.06f), Toon.Wood);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 0.42f, 0.1f), new Vector3(0.04f, 0.34f, 0.3f), Toon.Steel);
                    Toon.Part(PrimitiveType.Sphere, w, new Vector3(0.025f, 0.52f, 0.17f), new Vector3(0.02f, 0.06f, 0.06f), Color.white);
                    break;
                case FisherKind.Anchor:
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.8f, 0f), new Vector3(0.1f, 0.8f, 0.1f), Toon.DarkSteel);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 0.25f, 0f), new Vector3(0.6f, 0.08f, 0.08f), Toon.Ink);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 1.62f, 0f), new Vector3(0.9f, 0.12f, 0.12f), Toon.DarkSteel);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(-0.42f, 1.48f, 0f), new Vector3(0.12f, 0.35f, 0.12f), Toon.DarkSteel, new Vector3(0, 0, -25));
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0.42f, 1.48f, 0f), new Vector3(0.12f, 0.35f, 0.12f), Toon.DarkSteel, new Vector3(0, 0, 25));
                    Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, -0.06f, 0f), Vector3.one * 0.16f, Toon.Ink);
                    break;
                default:
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.7f, 0f), new Vector3(0.05f, 0.9f, 0.05f), Toon.Wood);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 1.66f, 0f), new Vector3(0.14f, 0.22f, 0.04f), Toon.Steel, new Vector3(0, 0, 45));
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 1.52f, 0f), new Vector3(0.22f, 0.04f, 0.04f), Toon.Steel);
                    break;
            }
            return w;
        }

        /// <summary>A frozen fish held by the tail: fork below the fist, body up +Y, snout at the far end; back toward +Z.</summary>
        static void FishOnAStick(Transform w, float len, float g, Color back, Color belly, bool stripes, bool finlets)
        {
            foreach (float sz in new[] { -1f, 1f })
                Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, -0.04f * len, sz * 0.035f * len), new Vector3(0.015f, 0.14f * len, 0.05f * len), back, new Vector3(-sz * 35f, 0f, 0f));
            Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 0.06f * len, 0f), new Vector3(g * 0.35f, 0.18f * len, g * 0.4f), back);
            Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 0.48f * len, 0f), new Vector3(g, 0.7f * len, g * 1.15f), back);
            Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 0.5f * len, -g * 0.22f), new Vector3(g * 0.9f, 0.6f * len, g * 0.9f), belly);
            Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 0.8f * len, 0f), new Vector3(g * 0.7f, 0.25f * len, g * 0.8f), back);
            Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 0.5f * len, g * 0.55f), new Vector3(0.012f, 0.18f * len, g * 0.45f), back, new Vector3(25f, 0f, 0f));
            foreach (float sx in new[] { -1f, 1f })
            {
                Toon.Part(PrimitiveType.Sphere, w, new Vector3(sx * g * 0.3f, 0.78f * len, g * 0.12f), Vector3.one * g * 0.22f, Color.white);
                Toon.Part(PrimitiveType.Sphere, w, new Vector3(sx * g * 0.4f, 0.78f * len, g * 0.13f), Vector3.one * g * 0.08f, Toon.Ink);
            }
            if (stripes)
                for (int i = 0; i < 4; i++)
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, (0.3f + i * 0.1f) * len, g * 0.5f), new Vector3(g * 0.42f, 0.012f, 0.03f), Toon.Hex("2E4756"), new Vector3(0f, 0f, i % 2 == 0 ? 12f : -12f));
            if (finlets)
                for (int i = 0; i < 3; i++)
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, (0.17f + i * 0.06f) * len, g * 0.28f), new Vector3(0.01f, 0.03f * len, 0.03f * len), Toon.Hex("E0B84A"), new Vector3(30f, 0f, 0f));
        }

        /// <summary>
        /// The low-poly weapon model from Resources/Weapons (made by Tools/Blender/weapon_models.py,
        /// in the same frame as the shapes below), or false if it isn't in the project.
        /// </summary>
        static bool LoadWeaponModel(Transform w, string name)
        {
            var prefab = Resources.Load<GameObject>("Weapons/Weapon_" + name);
            if (prefab == null) return false;
            var model = Object.Instantiate(prefab, w, false);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            FisherModel.ApplyToon(model);
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            return true;
        }

        /// <summary>The weapons any fisher can buy. Returns false for the fisher's own weapon.</summary>
        static bool BuildShopWeapon(Transform w, string id)
        {
            switch (id)
            {
                case "weapon.pan":
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.14f, 0f), new Vector3(0.045f, 0.16f, 0.045f), Toon.Hex("5A3A2A"));
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.5f, 0f), new Vector3(0.4f, 0.035f, 0.4f), Toon.DarkSteel, new Vector3(90f, 0f, 0f));
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.5f, 0.012f), new Vector3(0.32f, 0.03f, 0.32f), Toon.Hex("4A4F57"), new Vector3(90f, 0f, 0f));
                    return true;
                case "weapon.oar":
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.8f, 0f), new Vector3(0.045f, 0.9f, 0.045f), Toon.Wood);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 1.9f, 0f), new Vector3(0.22f, 0.55f, 0.035f), Toon.Hex("C9A46A"));
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 1.6f, 0f), new Vector3(0.16f, 0.08f, 0.04f), Toon.Hex("B23A2E"));
                    Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, -0.1f, 0f), Vector3.one * 0.09f, Toon.Wood);
                    return true;
                case "weapon.mackerel":
                    FishOnAStick(w, 0.75f, 0.12f, Toon.Hex("6F93A8"), Toon.Hex("DDE8EC"), true, false);
                    return true;
                case "weapon.tuna":
                    FishOnAStick(w, 1.5f, 0.26f, Toon.Hex("3E5A78"), Toon.Hex("CFD8DC"), false, true);
                    return true;
                case "weapon.swordfish":
                    Toon.Part(PrimitiveType.Cylinder, w, new Vector3(0f, 0.12f, 0f), new Vector3(0.05f, 0.14f, 0.05f), Toon.Ink);
                    Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 0.36f, 0f), new Vector3(0.15f, 0.2f, 0.17f), Toon.Hex("4A5E7A"));
                    Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 0.36f, -0.03f), new Vector3(0.13f, 0.17f, 0.12f), Toon.Hex("C9D3D8"));
                    foreach (float sx in new[] { -1f, 1f })
                        Toon.Part(PrimitiveType.Sphere, w, new Vector3(sx * 0.065f, 0.42f, 0.03f), Vector3.one * 0.05f, Color.white);
                    Toon.Part(PrimitiveType.Cube, w, new Vector3(0f, 1.15f, 0f), new Vector3(0.035f, 1.4f, 0.05f), Toon.Hex("D8D0BC"));
                    Toon.Part(PrimitiveType.Sphere, w, new Vector3(0f, 1.86f, 0f), new Vector3(0.03f, 0.06f, 0.04f), Toon.Hex("D8D0BC"));
                    return true;
            }
            return false;
        }
    }
}