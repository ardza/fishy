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

        public static WeaponStats For(FisherKind kind)
        {
            switch (kind)
            {
                case FisherKind.Gutter:
                    return new WeaponStats
                    {
                        Name = "Meat cleaver", Range = 1.5f, LightDamage = 9, HeavyDamage = 22,
                        LightCost = 8, HeavyCost = 22, LightWindup = 0.1f, HeavyWindup = 0.35f,
                        Recovery = 0.18f, Knockback = 3f
                    };
                case FisherKind.Anchor:
                    return new WeaponStats
                    {
                        Name = "Anchor greatsword", Range = 2.1f, LightDamage = 18, HeavyDamage = 45,
                        LightCost = 20, HeavyCost = 40, LightWindup = 0.3f, HeavyWindup = 0.7f,
                        Recovery = 0.4f, Knockback = 9f
                    };
                default:
                    return new WeaponStats
                    {
                        Name = "Rusty harpoon", Range = 2.6f, LightDamage = 11, HeavyDamage = 28,
                        LightCost = 12, HeavyCost = 28, LightWindup = 0.18f, HeavyWindup = 0.5f,
                        Recovery = 0.28f, Knockback = 5f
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
    }

    /// <summary>
    /// Builds a round cartoon fisher from spheres, capsules and boxes:
    /// sphere head, capsule body, rounded boots, rain hat, googly eyes.
    /// </summary>
    public static class FisherBuilder
    {
        public static Color CoatColor(FisherKind kind)
        {
            switch (kind)
            {
                case FisherKind.Gutter: return Toon.Teal;
                case FisherKind.Anchor: return Toon.Pink;
                default: return Toon.Yellow;
            }
        }

        public static FisherRig Build(Transform root, FisherKind kind)
        {
            var coat = CoatColor(kind);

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
            // Rain hat: dome plus brim
            Toon.Part(PrimitiveType.Sphere, head, new Vector3(0f, 0.17f, 0f), new Vector3(0.84f, 0.5f, 0.84f), coat);
            Toon.Part(PrimitiveType.Cylinder, head, new Vector3(0f, 0.12f, 0.02f), new Vector3(1.0f, 0.02f, 1.0f), coat);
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
            var rod = Toon.Empty("Rod", rightHand, Vector3.zero, new Vector3(-50f, 0f, 0f));
            Toon.Part(PrimitiveType.Cylinder, rod, new Vector3(0f, 0.75f, 0f), new Vector3(0.035f, 0.75f, 0.035f), Toon.Wood);
            Toon.Part(PrimitiveType.Cylinder, rod, new Vector3(0f, 0.15f, 0.06f), new Vector3(0.1f, 0.03f, 0.1f), Toon.DarkSteel, new Vector3(90, 0, 0));
            rig.Rod = rod.gameObject;
            rig.RodTip = Toon.Empty("RodTip", rod, new Vector3(0f, 1.5f, 0f));

            // Weapon in the right hand
            rig.Weapon = BuildWeapon(rightHand, kind).gameObject;
            rig.Weapon.SetActive(false);

            return rig;
        }

        static Transform BuildArm(Transform visual, Color coat, float side, out Transform hand)
        {
            var pivot = Toon.Empty(side > 0 ? "RightArm" : "LeftArm", visual, new Vector3(0.34f * side, 0.82f, 0f));
            Toon.Part(PrimitiveType.Capsule, pivot, new Vector3(0f, -0.17f, 0f), new Vector3(0.15f, 0.19f, 0.15f), coat);
            hand = Toon.Empty("Hand", pivot, new Vector3(0f, -0.38f, 0f));
            Toon.Part(PrimitiveType.Sphere, hand, Vector3.zero, Vector3.one * 0.15f, Toon.Skin);
            return pivot;
        }

        static Transform BuildWeapon(Transform hand, FisherKind kind)
        {
            // Weapons point along the hand's local +Y (out of the fist), tilted forward.
            var w = Toon.Empty("Weapon", hand, Vector3.zero, new Vector3(-70f, 0f, 0f));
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
    }
}
