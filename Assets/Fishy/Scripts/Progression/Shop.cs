using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// The Bait Shack. Walk up and press E / Options. Level up your stats, buy and upgrade weapons,
    /// buy and equip bait, rods, reels, lines, hooks, hats and outfits. Boats are listed for later.
    /// The game pauses while it's open. Works with mouse, keyboard and controller.
    /// </summary>
    public class Shop : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        static int closedFrame = -1;
        /// <summary>True while open and on the frame it closed, so the closing button press doesn't leak into play.</summary>
        public static bool Blocking => IsOpen || closedFrame == Time.frameCount || GameMenu.Blocking;
        CursorLockMode prevLock;
        bool prevVisible;

        public PlayerController Player;
        public Vector3 Counter;
        public float Radius = 3.6f;

        static readonly string[] Tabs = { "Level Up", "Weapons", "Bait", "Rods", "Reels", "Lines", "Hooks", "Hats", "Outfits", "Boats" };
        static readonly GearSlot[] TabSlots = { GearSlot.Rod, GearSlot.Weapon, GearSlot.Bait, GearSlot.Rod, GearSlot.Reel, GearSlot.Line, GearSlot.Hook, GearSlot.Hat, GearSlot.Outfit, GearSlot.Boat };

        struct Row
        {
            public string Title, Blurb, Right;
            public bool Highlight, Disabled;
            public Action Act;
        }

        int tab, row;
        string flash;
        Color flashColor;
        float flashUntil;
        readonly List<Row> rows = new List<Row>();

        public bool PlayerNear
        {
            get
            {
                if (Player == null || Player.Stats.IsDead) return false;
                Vector3 d = Player.transform.position - Counter;
                d.y = 0f;
                return d.magnitude < Radius;
            }
        }

        void Update()
        {
            if (GameMenu.Open) return;
            if (!IsOpen)
            {
                if (PlayerNear && GameInput.InteractDown && Player.Rod.IsIdle && !Player.Combat.Busy) Open();
                return;
            }

            if (GameInput.InteractDown || GameInput.MenuBackDown || Player.Stats.IsDead)
            {
                Close();
                return;
            }

            BuildRows();
            var nav = GameInput.MenuNav;
            if (nav.x != 0)
            {
                tab = (tab + nav.x + Tabs.Length) % Tabs.Length;
                row = 0;
                BuildRows();
            }
            if (nav.y != 0) row = Mathf.Clamp(row - nav.y, 0, Mathf.Max(0, rows.Count - 1));
            if (GameInput.MenuConfirmDown && row < rows.Count) Activate(row);
        }

        void Open()
        {
            IsOpen = true;
            prevLock = Cursor.lockState;
            prevVisible = Cursor.visible;
            if (!Net.Online) Time.timeScale = 0f;   // co-op: the world keeps going

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            row = 0;
        }

        void Close()
        {
            IsOpen = false;
            closedFrame = Time.frameCount;
            Time.timeScale = 1f;
            Cursor.lockState = prevLock;
            Cursor.visible = prevVisible;
        }

        void OnDisable()
        {
            if (IsOpen)
            {
                IsOpen = false;
                Time.timeScale = 1f;
            }
        }

        void Activate(int i)
        {
            var r = rows[i];
            if (r.Disabled || r.Act == null) return;
            r.Act();
        }

        void Flash(string text, Color c)
        {
            flash = text;
            flashColor = c;
            flashUntil = Time.unscaledTime + 1.6f;
        }

        void Bought(bool ok, string what)
        {
            if (ok)
            {
                Flash(what, Toon.Lime);
                GameInput.Rumble(0.2f, 0.4f, 0.12f);
                Sfx.Ui(Sfx.S.Buy, 0.7f);
            }
            else
            {
                Flash("Not enough coins!", Toon.Red);
                Sfx.Ui(Sfx.S.Nope, 0.6f);
            }
        }

        void BuildRows()
        {
            rows.Clear();
            if (tab == 0)
            {
                int cost = Progression.LevelUpCost;
                AddStat(Progression.Stat.Vigor, "Vigor", $"+12 max health  (now {Progression.MaxHealth:0})", cost);
                AddStat(Progression.Stat.Endurance, "Endurance", $"+9 max stamina  (now {Progression.MaxStamina:0})", cost);
                AddStat(Progression.Stat.Strength, "Strength", "+7% damage with every weapon", cost);
                return;
            }
            if (tab == 1)
            {
                // Buy or equip a weapon; pick the one you hold again to upgrade it (+1 to +5).
                var kind = Player.Kind;
                string held = Progression.EquippedId(GearSlot.Weapon);
                foreach (var g in Progression.InSlot(GearSlot.Weapon))
                {
                    var item = g;
                    var w = WeaponStats.ForId(item.Id, kind);
                    bool owned = Progression.Owns(item.Id), isOn = owned && held == item.Id;
                    int lvl = Progression.WeaponLevel(kind, item.Id);
                    int cost = Progression.WeaponUpgradeCost(kind, item.Id);
                    string stats = $"Reach {w.Range:0.0}m · Hit {w.LightDamage:0}/{w.HeavyDamage:0} · Stamina {w.LightCost:0}/{w.HeavyCost:0}";
                    string blurb = item.Id == "weapon.own" ? $"The {kind}'s own. {stats}" : $"{item.Blurb}  {stats}";
                    rows.Add(new Row
                    {
                        Title = owned ? $"{w.Name} +{lvl}" : w.Name,
                        Blurb = blurb,
                        Right = isOn ? (cost < 0 ? "MAX" : $"Upgrade {cost}") : owned ? "Equip" : $"{item.Price} coins",
                        Highlight = isOn,
                        Disabled = isOn && cost < 0,
                        Act = () =>
                        {
                            if (isOn) Bought(Progression.TryUpgradeWeapon(kind, item.Id), $"{w.Name} is now +{Progression.WeaponLevel(kind, item.Id)}!");
                            else if (owned) { Progression.Equip(item); Flash($"Equipped {w.Name}", Color.white); Sfx.Ui(Sfx.S.Blip, 0.6f); }
                            else Bought(Progression.TryBuy(item), $"Bought {w.Name}!");
                        }
                    });
                }
                return;
            }

            var slot = TabSlots[tab];
            string equipped = Progression.EquippedId(slot);
            foreach (var g in Progression.InSlot(slot))
            {
                var item = g;
                bool owned = Progression.Owns(item.Id);
                bool isOn = owned && equipped == item.Id;
                string right = item.ComingSoon ? "Coming soon" : isOn ? "EQUIPPED" : owned ? "Equip" : $"{item.Price} coins";
                rows.Add(new Row
                {
                    Title = item.Name,
                    Blurb = item.ComingSoon ? item.Blurb + "  (boats arrive with open water)" : item.Blurb,
                    Right = right,
                    Highlight = isOn,
                    Disabled = item.ComingSoon || isOn,
                    Act = () =>
                    {
                        if (Progression.Owns(item.Id))
                        {
                            Progression.Equip(item);
                            Flash($"Equipped {item.Name}", Color.white);
                            Sfx.Ui(Sfx.S.Blip, 0.6f);
                        }
                        else Bought(Progression.TryBuy(item), $"Bought {item.Name}!");
                    }
                });
            }
        }

        void AddStat(Progression.Stat stat, string name, string blurb, int cost)
        {
            rows.Add(new Row
            {
                Title = $"{name}  {Progression.GetLevel(stat)}",
                Blurb = blurb,
                Right = $"{cost} coins",
                Act = () => Bought(Progression.TryLevelUp(stat), $"{name} up! You're level {Progression.PlayerLevel}.")
            });
        }

        void OnGUI()
        {
            if (Player == null || GameMenu.Open) return;
            float s = UIDraw.Scale;

            if (!IsOpen)
            {
                if (PlayerNear && Player.Rod.IsIdle)
                {
                    var r = new Rect(Screen.width / 2f - 170 * s, Screen.height * 0.58f, 340 * s, 46 * s);
                    UIDraw.Box(r, Toon.Yellow, 3 * s);
                    GUI.Label(r, $"[{GameInput.Label("shop")}]  Bait Shack", UIDraw.Style(22, true, TextAnchor.MiddleCenter));
                }
                return;
            }

            BuildRows();
            GUI.depth = -10;
            UIDraw.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.05f, 0.1f, 0.2f, 0.55f));

            float w = Mathf.Min(1000 * s, Screen.width - 40 * s), h = Mathf.Min(680 * s, Screen.height - 40 * s);
            var panel = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            UIDraw.Box(panel, Toon.Sand, 5 * s);

            var titleStyle = UIDraw.Style(40);
            GUI.Label(new Rect(panel.x + 28 * s, panel.y + 16 * s, w, 54 * s), "BAIT SHACK", titleStyle);
            var coinR = new Rect(panel.xMax - 300 * s, panel.y + 22 * s, 270 * s, 44 * s);
            UIDraw.Box(coinR, Toon.Yellow, 3 * s);
            GUI.Label(coinR, $"Coins {Progression.Coins}   ·   Lv {Progression.PlayerLevel}", UIDraw.Style(20, true, TextAnchor.MiddleCenter));

            // Tabs
            float tx = panel.x + 24 * s, ty = panel.y + 84 * s;
            var tabStyle = UIDraw.Style(17, true, TextAnchor.MiddleCenter);
            float tw = (w - 48 * s) / Tabs.Length;
            for (int i = 0; i < Tabs.Length; i++)
            {
                var tr = new Rect(tx + i * tw, ty, tw - 6 * s, 40 * s);
                UIDraw.Box(tr, i == tab ? Color.white : Toon.Hex("F2CF7E"), 3 * s);
                GUI.Label(tr, Tabs[i], tabStyle);
                if (GUI.Button(tr, GUIContent.none, GUIStyle.none)) { tab = i; row = 0; }
            }

            // Rows
            float ry = ty + 58 * s;
            float rowH = 54 * s;
            var titleS = UIDraw.Style(21);
            var blurbS = UIDraw.Style(16, false);
            var rightS = UIDraw.Style(19, true, TextAnchor.MiddleRight);
            for (int i = 0; i < rows.Count; i++)
            {
                var rr = new Rect(panel.x + 24 * s, ry + i * (rowH + 6 * s), w - 48 * s, rowH);
                if (rr.yMax > panel.yMax - 54 * s) break;
                var rw = rows[i];
                Color bg = i == row ? Color.white : (rw.Highlight ? Toon.Hex("D8F5C0") : Toon.Hex("FFF1C9"));
                UIDraw.Box(rr, bg, (i == row ? 4 : 2) * s);
                GUI.Label(new Rect(rr.x + 18 * s, rr.y + 4 * s, rr.width * 0.65f, 26 * s), rw.Title, titleS);
                GUI.Label(new Rect(rr.x + 18 * s, rr.y + 28 * s, rr.width * 0.7f, 22 * s), rw.Blurb, blurbS);
                var old = GUI.color;
                if (rw.Disabled) GUI.color = new Color(1, 1, 1, 0.6f);
                GUI.Label(new Rect(rr.x, rr.y, rr.width - 18 * s, rr.height), rw.Right, rightS);
                GUI.color = old;
                if (GUI.Button(rr, GUIContent.none, GUIStyle.none)) { row = i; Activate(i); }
            }

            // Footer
            string hint = GameInput.Current == GameInput.Device.KeyboardMouse
                ? "Click or Enter: buy / equip   ·   A / D: tabs   ·   W / S: move   ·   E or Esc: leave"
                : $"{GameInput.Label("confirm")}: buy / equip   ·   {GameInput.Label("tabs")} or d-pad: tabs   ·   {GameInput.Label("back")}: leave";
            GUI.Label(new Rect(panel.x + 24 * s, panel.yMax - 50 * s, w - 48 * s, 36 * s), hint, UIDraw.Style(16, false));

            if (flash != null && Time.unscaledTime < flashUntil)
            {
                var fs = UIDraw.Style(22, true, TextAnchor.MiddleCenter);
                float fw = fs.CalcSize(new GUIContent(flash)).x + 40 * s;
                var fr = new Rect((Screen.width - fw) / 2f, panel.y - 54 * s, fw, 44 * s);
                UIDraw.Box(fr, flashColor, 3 * s);
                GUI.Label(fr, flash, fs);
            }
        }
    }
}
