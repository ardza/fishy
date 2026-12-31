using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    public enum GearSlot { Rod, Reel, Line, Hook, Hat, Outfit, Boat }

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
        const string SaveKey = "fishy.save.v1";

        [Serializable]
        public class SaveData
        {
            public int coins;
            public int vigor, endurance, strength;
            public int[] weaponLevels = new int[3];
            public List<string> owned = new List<string>();
            public string rod = "rod.twig", reel = "reel.rusty", line = "line.string", hook = "hook.pin";
            public string hat = "hat.rain", outfit = "outfit.classic", boat = "";
            public int lostCoins;
            public float lostX, lostY, lostZ;
            public int totalCaught;
            public int fisher;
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

        public static int WeaponLevel(FisherKind kind)
        {
            Ensure();
            return Data.weaponLevels[(int)kind];
        }

        public static int WeaponUpgradeCost(FisherKind kind)
        {
            int lvl = WeaponLevel(kind);
            return lvl >= MaxWeaponLevel ? -1 : Mathf.RoundToInt(25f * Mathf.Pow(lvl + 1, 1.45f));
        }

        public static bool TryUpgradeWeapon(FisherKind kind)
        {
            Ensure();
            int cost = WeaponUpgradeCost(kind);
            if (cost < 0 || Data.coins < cost) return false;
            Data.coins -= cost;
            Data.weaponLevels[(int)kind]++;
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
        public static float FishStartStamina => 1f - 0.08f * HookTier;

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
