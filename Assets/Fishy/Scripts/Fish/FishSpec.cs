using UnityEngine;

namespace Fishy
{
    /// <summary>One kind of fish: how it looks, fights on the line, and fights on land.</summary>
    public class FishSpec
    {
        public string Name;
        public float Length;          // metres
        public Color Body, Belly, Fin;
        public float Speed;           // swimming
        public float Depth;           // below the surface
        public float MaxStamina;      // on the line
        public float Pull;            // how hard it tugs (tension per second)
        public float PullChangeRate;  // higher = changes direction more often
        public float Health;          // on land
        public float Poise;           // damage before it staggers
        public bool Aggressive;       // gets up and fights on land
        public float Damage;
        public float LungeSpeed;
        public float TelegraphTime;   // the tell before a lunge
        public int Value;
        public float SpawnWeight;

        public static readonly FishSpec PebblePerch = new FishSpec
        {
            Name = "Pebble Perch", Length = 0.5f,
            Body = Toon.Hex("FF9E3D"), Belly = Toon.Hex("FFE0B5"), Fin = Toon.Hex("FF6F3D"),
            Speed = 2.2f, Depth = 0.6f, MaxStamina = 30f, Pull = 0.35f, PullChangeRate = 1.2f,
            Health = 10f, Poise = 5f, Aggressive = false, Damage = 0f, LungeSpeed = 0f, TelegraphTime = 0f,
            Value = 5, SpawnWeight = 5f
        };

        public static readonly FishSpec GrumpyGrouper = new FishSpec
        {
            Name = "Grumpy Grouper", Length = 0.95f,
            Body = Toon.Hex("6FA86B"), Belly = Toon.Hex("D9EFC4"), Fin = Toon.Hex("4E7F4B"),
            Speed = 1.6f, Depth = 1.1f, MaxStamina = 60f, Pull = 0.55f, PullChangeRate = 1f,
            Health = 45f, Poise = 20f, Aggressive = true, Damage = 15f, LungeSpeed = 8f, TelegraphTime = 0.8f,
            Value = 15, SpawnWeight = 3f
        };

        public static readonly FishSpec BruiserBass = new FishSpec
        {
            Name = "Bruiser Bass", Length = 1.6f,
            Body = Toon.Hex("5C6FB8"), Belly = Toon.Hex("CFD8FF"), Fin = Toon.Hex("3D4A8A"),
            Speed = 1.3f, Depth = 1.8f, MaxStamina = 100f, Pull = 0.75f, PullChangeRate = 0.8f,
            Health = 110f, Poise = 45f, Aggressive = true, Damage = 28f, LungeSpeed = 10f, TelegraphTime = 0.65f,
            Value = 40, SpawnWeight = 1.2f
        };

        public static readonly FishSpec[] All = { PebblePerch, GrumpyGrouper, BruiserBass };

        /// <summary>Better hooks attract bigger fish.</summary>
        static float Weight(FishSpec s) => s.SpawnWeight * (s == BruiserBass ? 1f + 0.35f * Progression.HookTier : 1f);

        public static FishSpec RandomWeighted()
        {
            float total = 0f;
            foreach (var s in All) total += Weight(s);
            float r = Random.value * total;
            foreach (var s in All)
            {
                r -= Weight(s);
                if (r <= 0f) return s;
            }
            return All[0];
        }
    }
}
