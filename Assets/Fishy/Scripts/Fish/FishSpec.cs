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
        /// <summary>A boss: only comes for its own lure, fights with a BossBrain, has a title on its health bar.</summary>
        public bool Boss;
        public string Title;
        public string BarName => string.IsNullOrEmpty(Title) ? Name : Name + ", " + Title;

        public static readonly FishSpec PebblePerch = new FishSpec
        {
            Name = "Pebble Perch", Length = 0.5f,
            Body = Toon.Hex("C98A3E"), Belly = Toon.Hex("E6D3A8"), Fin = Toon.Hex("A8652F"),
            Speed = 2.2f, Depth = 0.6f, MaxStamina = 30f, Pull = 0.35f, PullChangeRate = 1.2f,
            Health = 10f, Poise = 5f, Aggressive = false, Damage = 0f, LungeSpeed = 0f, TelegraphTime = 0f,
            Value = 5, SpawnWeight = 5f
        };

        public static readonly FishSpec GrumpyGrouper = new FishSpec
        {
            Name = "Grumpy Grouper", Length = 0.95f,
            Body = Toon.Hex("7C8A55"), Belly = Toon.Hex("CFC9A0"), Fin = Toon.Hex("5E6B40"),
            Speed = 1.6f, Depth = 1.1f, MaxStamina = 60f, Pull = 0.55f, PullChangeRate = 1f,
            Health = 45f, Poise = 20f, Aggressive = true, Damage = 15f, LungeSpeed = 8f, TelegraphTime = 0.8f,
            Value = 15, SpawnWeight = 3f
        };

        public static readonly FishSpec BruiserBass = new FishSpec
        {
            Name = "Bruiser Bass", Length = 1.6f,
            Body = Toon.Hex("56704F"), Belly = Toon.Hex("D6D2B4"), Fin = Toon.Hex("3F5539"),
            Speed = 1.3f, Depth = 1.8f, MaxStamina = 100f, Pull = 0.75f, PullChangeRate = 0.8f,
            Health = 110f, Poise = 45f, Aggressive = true, Damage = 28f, LungeSpeed = 10f, TelegraphTime = 0.65f,
            Value = 40, SpawnWeight = 1.2f
        };

        /// <summary>Small and quick: zig-zags hard on the line, flops back to the water on land.</summary>
        public static readonly FishSpec SilverTrout = new FishSpec
        {
            Name = "Silver Trout", Length = 0.6f,
            Body = Toon.Hex("8E9C86"), Belly = Toon.Hex("E8E2D0"), Fin = Toon.Hex("77836C"),
            Speed = 3f, Depth = 0.8f, MaxStamina = 40f, Pull = 0.45f, PullChangeRate = 2.3f,
            Health = 18f, Poise = 8f, Aggressive = false, Damage = 0f, LungeSpeed = 0f, TelegraphTime = 0f,
            Value = 9, SpawnWeight = 3f
        };

        /// <summary>Long and mean: lunges fast with a very short tell, so it's hard to dodge.</summary>
        public static readonly FishSpec SnappyPike = new FishSpec
        {
            Name = "Snappy Pike", Length = 1.25f,
            Body = Toon.Hex("66743F"), Belly = Toon.Hex("D8D2A6"), Fin = Toon.Hex("525C35"),
            Speed = 2.4f, Depth = 1.3f, MaxStamina = 70f, Pull = 0.6f, PullChangeRate = 1.6f,
            Health = 65f, Poise = 24f, Aggressive = true, Damage = 20f, LungeSpeed = 12f, TelegraphTime = 0.45f,
            Value = 25, SpawnWeight = 1.6f
        };

        /// <summary>
        /// The first boss: a monstrous ancient pike, six and a half metres of it, that lives at the bottom of the lake.
        /// Only the Drowned Crown Lure brings it up. Fights in three phases (see BossBrain).
        /// </summary>
        public static readonly FishSpec DrownedKing = new FishSpec
        {
            Name = "Mawgrim", Title = "the Drowned King", Length = 6.5f, Boss = true,
            Body = Toon.Hex("3A4436"), Belly = Toon.Hex("8C8A6E"), Fin = Toon.Hex("2A3128"),
            Speed = 2.6f, Depth = 2.4f, MaxStamina = 240f, Pull = 0.8f, PullChangeRate = 1.1f,
            Health = 900f, Poise = 150f, Aggressive = true, Damage = 34f, LungeSpeed = 14f, TelegraphTime = 0.8f,
            Value = 600, SpawnWeight = 0f
        };

        public static readonly FishSpec[] All = { PebblePerch, SilverTrout, GrumpyGrouper, SnappyPike, BruiserBass, DrownedKing };

        /// <summary>Better hooks attract bigger fish; bait decides who's around.</summary>
        static float Weight(FishSpec s) => s.SpawnWeight * (s == BruiserBass ? 1f + 0.35f * Progression.HookTier : 1f) * Progression.BaitAppeal(s);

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
