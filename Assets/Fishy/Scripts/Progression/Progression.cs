using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    public enum GearSlot { Rod, Reel, Line, Hook, Hat, Outfit, Boat, Weapon, Bait }

    /// <summary>Something you can buy at the Bait Shack.</summary>
    public class GearItem
    {
        public string Id;
        public GearSlot Slot;
        public string Name;
        public string Blurb;
        public int Price;
        public float Power;       // what it does depends on the slot
        public Color Tint;        // outfits and hats
        public bool ComingSoon;   // shown but not for sale yet (boats)
    }

    /// <summary>
    /// Both kinds of progression in one place:
    /// Souls-style levels (Vigor, Endurance, Strength) and weapon upgrades (+1 to +5),
    /// plus gear to buy and equip (rods, reels, lines, hooks, hats, outfits, boats).
    /// Saved to PlayerPrefs, so it carries over between play sessions.
    /// </summary>
    public static class Progression
    {
        public const int MaxWeaponLevel = 5;
        // A second copy on the same PC (-profile / -join) keeps its own save.
        static string SaveKey => "fishy.save.v1" + CommandLine.SaveSuffix;

        [Serializable]
        public class SaveData
        {
            public int coins;
            public int vigor, endurance, strength;
            public int[] weaponLevels = new int[3];
            public List<string> owned = new List<string>();
            public string rod = "rod.twig", reel = "reel.rusty", line = "line.string", hook = "hook.pin";
            public string hat = "hat.rain", outfit = "outfit.classic", boat = "";
            public string weapon = "weapon.own", bait = "bait.bread";
            // Upgrade levels for bought weapons (each fisher's own weapon uses weaponLevels).
            public List<string> upgradeIds = new List<string>();
            public List<int> upgradeLevels = new List<int>();
            public int lostCoins;
            public float lostX, lostY, lostZ;
            public int totalCaught;
            public int fisher;
            public List<string> bossesFelled = new List<string>();
        }

        public static SaveData Data { get; private set; }
        public static event Action Changed;

        // ---------- the catalogue ----------

        public static readonly GearItem[] Catalog =
        {
            // Rods: cast further.
            Item("rod.twig", GearSlot.Rod, "Driftwood Twig", "It bends. Mostly.", 0, 1f),
            Item("rod.bamboo", GearSlot.Rod, "Bamboo Pole", "Casts 20% further.", 40, 1.2f),
            Item("rod.carbon", GearSlot.Rod, "Carbon Whip", "Casts 40% further.", 140, 1.4f),
            Item("rod.lighthouse", GearSlot.Rod, "The Lighthouse", "Casts 60% further. Visible from space.", 400, 1.6f),

            // Reels: reel faster for less stamina.
            Item("reel.rusty", GearSlot.Reel, "Rusty Reel", "Squeaks. Reels.", 0, 1f),
            Item("reel.clicky", GearSlot.Reel, "Clicky Reel", "Reels 25% faster.", 50, 1.25f),
            Item("reel.turbo", GearSlot.Reel, "Turbo Spinner", "Reels 50% faster, less tiring.", 160, 1.5f),
            Item("reel.golden", GearSlot.Reel, "Golden Reel", "Reels 80% faster. Shiny.", 450, 1.8f),

            // Lines: tension builds slower, so it snaps less.
            Item("line.string", GearSlot.Line, "Kitchen String", "Found it in a drawer.", 0, 1f),
            Item("line.braided", GearSlot.Line, "Braided Line", "Tension builds 15% slower.", 35, 1.15f),
            Item("line.floss", GearSlot.Line, "Shark Floss", "Tension builds 35% slower.", 120, 1.35f),
            Item("line.kraken", GearSlot.Line, "Kraken Cable", "Tension builds 60% slower.", 380, 1.6f),

            // Hooks: easier strikes and weaker fish (Power = tier).
            Item("hook.pin", GearSlot.Hook, "Bent Safety Pin", "Technically a hook.", 0, 0f),
            Item("hook.barbed", GearSlot.Hook, "Barbed Hook", "Longer strike window.", 45, 1f),
            Item("hook.treble", GearSlot.Hook, "Treble Hook", "Longer window, fish start a bit tired.", 150, 2f),
            Item("hook.golden", GearSlot.Hook, "Golden Hook", "Best window, tired fish, big ones bite more.", 420, 3f),

            // Hats (cosmetic)
            Item("hat.rain", GearSlot.Hat, "Rain Hat", "The classic. Matches your coat.", 0, 0f),
            Item("hat.bucket", GearSlot.Hat, "Bucket Hat", "Dad energy.", 25, 0f, Toon.Hex("C8B27A")),
            Item("hat.captain", GearSlot.Hat, "Captain's Cap", "You don't have a boat yet. Wear it anyway.", 60, 0f, Color.white),
            Item("hat.pirate", GearSlot.Hat, "Pirate Hat", "Arr.", 90, 0f, Toon.Ink),
            Item("hat.fish", GearSlot.Hat, "Fish Hat", "A fish. On your head. It's fine.", 120, 0f, Toon.Orange),
            Item("hat.propeller", GearSlot.Hat, "Propeller Cap", "Does not fly. We checked.", 150, 0f, Toon.Red),
            Item("hat.crown", GearSlot.Hat, "Crown of the Shore", "For the angler who has everything.", 500, 0f, Toon.Hex("FFC83D")),

            // Outfits (cosmetic coat colours)
            Item("outfit.classic", GearSlot.Outfit, "Classic Coat", "Your fisher's own colour.", 0, 0f),
            Item("outfit.midnight", GearSlot.Outfit, "Midnight Coat", "Mysterious. Slightly damp.", 40, 0f, Toon.Hex("3B3F7A")),
            Item("outfit.lava", GearSlot.Outfit, "Lava Coat", "Hot hot hot.", 60, 0f, Toon.Hex("FF5A36")),
            Item("outfit.mint", GearSlot.Outfit, "Mint Coat", "Fresh.", 60, 0f, Toon.Hex("9BF0C8")),
            Item("outfit.grape", GearSlot.Outfit, "Grape Coat", "Purple is a power colour.", 80, 0f, Toon.Hex("9B5CF0")),
            Item("outfit.gold", GearSlot.Outfit, "Golden Coat", "Fish can see you coming. You don't care.", 300, 0f, Toon.Hex("FFC83D")),

            // Weapons any fisher can use (stats in WeaponStats.ForId). "Your own" is each fisher's signature weapon.
            Item("weapon.own", GearSlot.Weapon, "Your Own Weapon", "Harpoon, cleaver or anchor: whatever your fisher brought.", 0, 0f),
            Item("weapon.pan", GearSlot.Weapon, "Cast-Iron Pan", "Short and quick. BONG! Staggers fish fast.", 60, 0f),
            Item("weapon.oar", GearSlot.Weapon, "Canoe Oar", "Longest reach. Shoves fish right back.", 110, 0f),
            Item("weapon.mackerel", GearSlot.Weapon, "Frozen Mackerel", "Fast, cheap on stamina. Fish fight fish.", 180, 0f),
            Item("weapon.tuna", GearSlot.Weapon, "Frozen Tuna", "Huge, slow, devastating. Lift with your legs.", 320, 0f),
            Item("weapon.swordfish", GearSlot.Weapon, "Swordfish Bill", "Long, quick jabs. Slices through poise less.", 450, 0f),

            // Bait: what comes to your bobber, and how fast (see Progression.Bait).
            Item("bait.bread", GearSlot.Bait, "Bread Crumbs", "Everything nibbles. Eventually.", 0, 0f),
            Item("bait.worms", GearSlot.Bait, "Wiggly Worms", "Fish notice from further and bite sooner. Trout love them.", 30, 0f),
            Item("bait.cheese", GearSlot.Bait, "Stinky Cheese", "Grumpy Groupers can't resist it.", 70, 0f),
            Item("bait.spinner", GearSlot.Bait, "Shiny Spinner", "Little fish ignore it. Pike and Bruiser Bass love it.", 140, 0f),
            Item("bait.chum", GearSlot.Bait, "Mystery Chum", "Big fish frenzy: fast bites, angrier fish, +50% coins.", 300, 0f),
            Item("bait.kinglure", GearSlot.Bait, "Drowned Crown Lure", "Something huge sleeps at the bottom of the lake. This wakes it. BOSS", 450, 0f),

            // Boats (open water comes later)
            Item("boat.duck", GearSlot.Boat, "Rubber Duck Raft", "Squeaky. Seats one.", 200, 0f, Toon.Yellow, true),
            Item("boat.row", GearSlot.Boat, "Rowboat", "Seats your whole crew.", 500, 0f, Toon.Wood, true),
            Item("boat.trawler", GearSlot.Boat, "Trawler", "Deep sea, big fish.", 1500, 0f, Color.white, true),
        };

        static GearItem Item(string id, GearSlot slot, string name, string blurb, int price, float power,
            Color tint = default, bool comingSoon = false)
        {
            return new GearItem { Id = id, Slot = slot, Name = name, Blurb = blurb, Price = price, Power = power, Tint = tint, ComingSoon = comingSoon };
        }

        public static IEnumerable<GearItem> InSlot(GearSlot slot)
        {
            foreach (var g in Catalog)
                if (g.Slot == slot) yield return g;
        }

        public static GearItem Find(string id)
        {
            foreach (var g in Catalog)
                if (g.Id == id) return g;
            return null;
        }

        // ---------- save / load ----------

        public static void Load()
        {
            Data = null;
            string json = PlayerPrefs.GetString(SaveKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try { Data = JsonUtility.FromJson<SaveData>(json); }
                catch (Exception e) { Debug.LogWarning("Fishy: couldn't read save, starting fresh. " + e.Message); }
            }
            if (Data == null) Data = new SaveData();
            if (Data.owned == null) Data.owned = new List<string>();
            if (Data.upgradeIds == null || Data.upgradeLevels == null || Data.upgradeIds.Count != Data.upgradeLevels.Count)
            {
                Data.upgradeIds = new List<string>();
                Data.upgradeLevels = new List<int>();
            }
            if (string.IsNullOrEmpty(Data.weapon) || Find(Data.weapon) == null) Data.weapon = "weapon.own";
            if (string.IsNullOrEmpty(Data.bait) || Find(Data.bait) == null) Data.bait = "bait.bread";
            int kinds = Enum.GetValues(typeof(FisherKind)).Length;
            if (Data.weaponLevels == null) Data.weaponLevels = new int[kinds];
            else if (Data.weaponLevels.Length < kinds)
            {
                var a = Data.weaponLevels;
                Array.Resize(ref a, kinds);
                Data.weaponLevels = a;
            }
            foreach (var g in Catalog)
                if (g.Price == 0 && !Data.owned.Contains(g.Id)) Data.owned.Add(g.Id);
        }

        public static void Save()
        {
            if (Data == null) return;
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(Data));
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Wipes all progress (for testing).</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            Load();
            Save();
        }

        static void Ensure()
        {
            if (Data == null) Load();
        }

        // ---------- coins ----------

        public static int Coins
        {
            get { Ensure(); return Data.coins; }
        }

        public static void AddCoins(int amount)
        {
            Ensure();
            Data.coins = Mathf.Max(0, Data.coins + amount);
            Save();
        }

        // ---------- Souls-style levels ----------

        public enum Stat { Vigor, Endurance, Strength }

        public static int GetLevel(Stat s)
        {
            Ensure();
            switch (s)
            {
                case Stat.Vigor: return Data.vigor;
                case Stat.Endurance: return Data.endurance;
                default: return Data.strength;
            }
        }

        /// <summary>Your overall level, Souls-style: 1 + every stat point.</summary>
        public static int PlayerLevel
        {
            get { Ensure(); return 1 + Data.vigor + Data.endurance + Data.strength; }
        }

        /// <summary>Each level costs more than the last, whichever stat you raise.</summary>
        public static int LevelUpCost => Mathf.RoundToInt(15f * Mathf.Pow(1.28f, PlayerLevel - 1));

        public static bool TryLevelUp(Stat s)
        {
            Ensure();
            int cost = LevelUpCost;
            if (Data.coins < cost) return false;
            Data.coins -= cost;
            switch (s)
            {
                case Stat.Vigor: Data.vigor++; break;
                case Stat.Endurance: Data.endurance++; break;
                default: Data.strength++; break;
            }
            Save();
            return true;
        }

        public static float MaxHealth => 100f + 12f * GetLevel(Stat.Vigor);
        public static float MaxStamina => 100f + 9f * GetLevel(Stat.Endurance);

        // ---------- weapon upgrades ----------

        // Each fisher's own weapon has its own level; a bought weapon's level is shared by every fisher.

        /// <summary>Upgrade level of a weapon: "weapon.own" means that fisher's signature weapon.</summary>
        public static int WeaponLevel(FisherKind kind, string weaponId)
        {
            Ensure();
            if (weaponId == "weapon.own") return Data.weaponLevels[(int)kind];
            int i = Data.upgradeIds.IndexOf(weaponId);
            return i < 0 ? 0 : Data.upgradeLevels[i];
        }

        /// <summary>Level of the weapon this fisher has equipped.</summary>
        public static int WeaponLevel(FisherKind kind) => WeaponLevel(kind, EquippedId(GearSlot.Weapon));

        public static int WeaponUpgradeCost(FisherKind kind, string weaponId)
        {
            int lvl = WeaponLevel(kind, weaponId);
            return lvl >= MaxWeaponLevel ? -1 : Mathf.RoundToInt(25f * Mathf.Pow(lvl + 1, 1.45f));
        }

        public static bool TryUpgradeWeapon(FisherKind kind, string weaponId)
        {
            Ensure();
            if (!Owns(weaponId)) return false;
            int cost = WeaponUpgradeCost(kind, weaponId);
            if (cost < 0 || Data.coins < cost) return false;
            Data.coins -= cost;
            if (weaponId == "weapon.own") Data.weaponLevels[(int)kind]++;
            else
            {
                int i = Data.upgradeIds.IndexOf(weaponId);
                if (i < 0) { Data.upgradeIds.Add(weaponId); Data.upgradeLevels.Add(1); }
                else Data.upgradeLevels[i]++;
            }
            Save();
            return true;
        }

        /// <summary>Strength plus weapon upgrades.</summary>
        public static float DamageMultiplier(FisherKind kind)
        {
            return (1f + 0.07f * GetLevel(Stat.Strength)) * (1f + 0.12f * WeaponLevel(kind));
        }

        // ---------- gear ----------

        public static bool Owns(string id)
        {
            Ensure();
            return Data.owned.Contains(id);
        }

        public static string EquippedId(GearSlot slot)
        {
            Ensure();
            switch (slot)
            {
                case GearSlot.Rod: return Data.rod;
                case GearSlot.Reel: return Data.reel;
                case GearSlot.Line: return Data.line;
                case GearSlot.Hook: return Data.hook;
                case GearSlot.Hat: return Data.hat;
                case GearSlot.Outfit: return Data.outfit;
                case GearSlot.Weapon: return Data.weapon;
                case GearSlot.Bait: return Data.bait;
                default: return Data.boat;
            }
        }

        public static GearItem Equipped(GearSlot slot)
        {
            var g = Find(EquippedId(slot));
            if (g != null) return g;
            foreach (var first in InSlot(slot)) return first;
            return null;
        }

        public static bool TryBuy(GearItem g)
        {
            Ensure();
            if (g.ComingSoon || Owns(g.Id) || Data.coins < g.Price) return false;
            Data.coins -= g.Price;
            Data.owned.Add(g.Id);
            Equip(g);
            return true;
        }

        public static void Equip(GearItem g)
        {
            Ensure();
            if (!Owns(g.Id)) return;
            switch (g.Slot)
            {
                case GearSlot.Rod: Data.rod = g.Id; break;
                case GearSlot.Reel: Data.reel = g.Id; break;
                case GearSlot.Line: Data.line = g.Id; break;
                case GearSlot.Hook: Data.hook = g.Id; break;
                case GearSlot.Hat: Data.hat = g.Id; break;
                case GearSlot.Outfit: Data.outfit = g.Id; break;
                case GearSlot.Boat: Data.boat = g.Id; break;
                case GearSlot.Weapon: Data.weapon = g.Id; break;
                case GearSlot.Bait: Data.bait = g.Id; break;
            }
            Save();
        }

        // What the equipped gear does, for the fishing code.
        public static float CastMultiplier => Equipped(GearSlot.Rod).Power;
        public static float ReelSpeedMultiplier => Equipped(GearSlot.Reel).Power;
        public static float ReelStaminaMultiplier => 1f / Mathf.Sqrt(Equipped(GearSlot.Reel).Power);
        public static float LineStrength => Equipped(GearSlot.Line).Power;
        public static int HookTier => Mathf.RoundToInt(Equipped(GearSlot.Hook).Power);
        public static float BiteWindowBonus => 0.15f * HookTier;
        public static float PerfectWindowBonus => 0.06f * HookTier;
        public static float FishStartStamina => (1f - 0.08f * HookTier) * Bait.FishStamina;

        // ---------- bait ----------

        /// <summary>What a bait does to the fish.</summary>
        public class BaitInfo
        {
            public float Notice = 9f;              // metres a fish will come from
            public int NibblesMin = 1, NibblesMax = 3;
            public float Perch = 1f, Trout = 1f, Grouper = 1f, Pike = 1f, Bass = 1f;   // how much each fish wants it
            public float Boss = 0f;                // only the boss lure brings a boss
            public float FishStamina = 1f;         // fish start this fresh on the line
            public float Coins = 1f;
        }

        static readonly BaitInfo Bread = new BaitInfo();
        static readonly BaitInfo Worms = new BaitInfo { Notice = 12f, NibblesMin = 0, NibblesMax = 2, Trout = 2.5f };
        static readonly BaitInfo Cheese = new BaitInfo { Notice = 10f, Perch = 0.5f, Trout = 0.5f, Grouper = 3f, Pike = 0.5f, Bass = 0.8f };
        static readonly BaitInfo Spinner = new BaitInfo { Notice = 13f, Perch = 0.15f, Trout = 0.7f, Grouper = 1f, Pike = 2.5f, Bass = 2.5f };
        static readonly BaitInfo KingLure = new BaitInfo { Notice = 22f, NibblesMin = 1, NibblesMax = 2, Perch = 0f, Trout = 0f, Grouper = 0f, Pike = 0f, Bass = 0f, Boss = 1f };
        static readonly BaitInfo Chum = new BaitInfo { Notice = 15f, NibblesMin = 0, NibblesMax = 1, Perch = 0.4f, Trout = 0.5f, Grouper = 1.5f, Pike = 2f, Bass = 3f, FishStamina = 1.3f, Coins = 1.5f };

        public static BaitInfo Bait
        {
            get
            {
                switch (EquippedId(GearSlot.Bait))
                {
                    case "bait.worms": return Worms;
                    case "bait.cheese": return Cheese;
                    case "bait.spinner": return Spinner;
                    case "bait.chum": return Chum;
                    case "bait.kinglure": return KingLure;
                    default: return Bread;
                }
            }
        }

        /// <summary>How much this fish wants the current bait (spawn weight and bite chance both use it).</summary>
        public static float BaitAppeal(FishSpec s)
        {
            var b = Bait;
            if (s.Boss) return b.Boss;
            if (s == FishSpec.BruiserBass) return b.Bass;
            if (s == FishSpec.SnappyPike) return b.Pike;
            if (s == FishSpec.GrumpyGrouper) return b.Grouper;
            if (s == FishSpec.SilverTrout) return b.Trout;
            return b.Perch;
        }

        // ---------- bosses ----------

        public static bool BossFelled(FishSpec s) => Data != null && Data.bossesFelled != null && Data.bossesFelled.Contains(s.Name);

        /// <summary>Marks a boss beaten. The first time, it also gives the Crown of the Shore. Returns true the first time.</summary>
        public static bool FellBoss(FishSpec s)
        {
            if (Data == null) Load();
            if (Data.bossesFelled == null) Data.bossesFelled = new List<string>();
            if (Data.bossesFelled.Contains(s.Name)) return false;
            Data.bossesFelled.Add(s.Name);
            if (!Data.owned.Contains("hat.crown")) Data.owned.Add("hat.crown");
            Save();
            return true;
        }

        /// <summary>Coat colour: the outfit's, or the fisher's own for the classic coat.</summary>
        public static Color CoatFor(FisherKind kind)
        {
            var o = Equipped(GearSlot.Outfit);
            return o == null || o.Id == "outfit.classic" ? FisherBuilder.CoatColor(kind) : o.Tint;
        }

        // ---------- Souls-style lost coins ----------

        /// <summary>On death you drop every coin where you fell. Die again before you get back and they're gone.</summary>
        public static void DropCoinsAt(Vector3 where)
        {
            Ensure();
            if (Data.lostCoins > 0) GameState.Say($"Your old {Data.lostCoins} coins are lost to the sea...", Toon.Steel);
            Data.lostCoins = Data.coins;
            Data.coins = 0;
            Data.lostX = where.x;
            Data.lostY = where.y;
            Data.lostZ = where.z;
            Save();
        }

        public static bool HasLostCoins
        {
            get { Ensure(); return Data.lostCoins > 0; }
        }

        public static Vector3 LostCoinsPosition
        {
            get { Ensure(); return new Vector3(Data.lostX, Data.lostY, Data.lostZ); }
        }

        public static int RecoverLostCoins()
        {
            Ensure();
            int n = Data.lostCoins;
            Data.coins += n;
            Data.lostCoins = 0;
            Save();
            return n;
        }
    }
}
