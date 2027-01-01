using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Cartoon HUD drawn with IMGUI (no canvas setup needed): health and stamina, the catch prompts,
    /// the line-tension meter, a Souls-style health bar for fish that fight, and pop-up messages.
    /// </summary>
    public class HUD : MonoBehaviour
    {
        public PlayerController Player;
        public static bool PointerOverPanel => false;

        bool showHelp = true;
        static bool helpRequested;
        static string bannerBig, bannerSmall;
        static float bannerAt, bannerUntil;

        /// <summary>A big centre-screen title, e.g. when a boss falls.</summary>
        public static void Banner(string big, string small, float seconds)
        {
            bannerBig = big;
            bannerSmall = small;
            bannerAt = Time.unscaledTime;
            bannerUntil = Time.unscaledTime + seconds;
        }
        /// <summary>Show the controls panel (from the pause menu).</summary>
        public static void ShowControls() => helpRequested = true;
        float helpAutoHideAt;
        GUIStyle label, big, small, title, chip;
        float scale = 1f;
        static Texture2D white;

        static readonly Color Ink = Toon.Ink;

        void Start() => helpAutoHideAt = Time.time + 15f;

        void Update()
        {
            GameInput.Tick();
            if (GameMenu.Open)
            {
                // The help panel's 15 s only start once you're actually playing.
                if (helpAutoHideAt > 0f) helpAutoHideAt = Time.time + 15f;
                return;
            }
            if (helpRequested) { showHelp = true; helpRequested = false; helpAutoHideAt = -1f; }
            if (GameInput.HelpDown) showHelp = !showHelp;
            if (showHelp && Time.time > helpAutoHideAt && helpAutoHideAt > 0f)
            {
                showHelp = false;
                helpAutoHideAt = -1f;
            }
            GameState.Prune();
        }

        void Styles()
        {
            scale = Mathf.Max(0.6f, Screen.height / 1080f);
            if (white == null) white = Texture2D.whiteTexture;
            // Bigger, bolder text everywhere: easy to read from the couch.
            label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(25 * scale), fontStyle = FontStyle.Bold, wordWrap = false };
            label.normal.textColor = Ink;
            small = new GUIStyle(label) { fontSize = Mathf.RoundToInt(22 * scale), fontStyle = FontStyle.Bold };
            big = new GUIStyle(label) { fontSize = Mathf.RoundToInt(54 * scale), alignment = TextAnchor.MiddleCenter };
            title = new GUIStyle(label) { fontSize = Mathf.RoundToInt(24 * scale), fontStyle = FontStyle.Normal, alignment = TextAnchor.LowerLeft };
            title.normal.textColor = new Color(0.96f, 0.93f, 0.84f);
            chip = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(23 * scale), clipping = TextClipping.Overflow };
        }

        void OnGUI()
        {
            if (Player == null || Shop.IsOpen || GameMenu.Open) return;
            Styles();
            float s = scale;
            var stats = Player.Stats;
            var rod = Player.Rod;

            // ---- Top left: who you are, health, stamina, snacks, mode
            float x = 28 * s, y = 24 * s;
            Color coat = FisherBuilder.CoatColor(Player.Kind);
            coat = Progression.CoatFor(Player.Kind);
            Box(new Rect(x, y, 70 * s, 70 * s), coat, 4 * s);
            GUI.Label(new Rect(x, y, 70 * s, 70 * s), "P1", chip);
            float bx = x + 82 * s;
            Bar(new Rect(bx, y + 4 * s, 300 * s * Mathf.Min(2.2f, stats.MaxHealth / 100f), 24 * s), stats.Health / stats.MaxHealth, Toon.Red);
            Bar(new Rect(bx, y + 36 * s, 300 * s * Mathf.Min(2.2f, stats.MaxStamina / 100f), 18 * s), stats.Stamina / stats.MaxStamina, Toon.Lime);
            // On a white box, not straight over the world, so it's always readable.
            Chip(new Rect(bx, y + 60 * s, 300 * s, 32 * s), $"The {Player.Kind}  ·  Lv {Progression.PlayerLevel}  ·  Snacks ×{stats.Snacks}", Color.white);

            string swap = $"   ·   {GameInput.Label("swap")}: swap";
            string mode = Player.Mode == PlayerMode.Rod ? "ROD · " + Progression.Equipped(GearSlot.Bait).Name.ToUpper() + swap : (Player.Combat != null ? Player.Combat.Weapon.Name.ToUpper() : "WEAPON") + swap;
            Chip(new Rect(x, y + 108 * s, 360 * s, 38 * s), mode, Player.Mode == PlayerMode.Rod ? Color.white : coat);

            // ---- Top right: catch score
            string score = $"Coins {GameState.Coins}   Fish {GameState.FishCaught}";
            Chip(new Rect(Screen.width - 330 * s, y, 302 * s, 40 * s), score, Toon.Yellow);
            Chip(new Rect(Screen.width - 330 * s, y + 52 * s, 302 * s, 32 * s), $"Best: {GameState.BiggestCatchName}", Color.white);

            // ---- Centre: rod prompts
            if (rod != null && Player.Mode == PlayerMode.Rod && !stats.IsDead) RodPrompts(rod, s);

            // ---- Fight: Souls-style bar for the nearest fish that fights back
            Fish boss = null;
            float bd = 18f;
            foreach (var f in Fish.All)
            {
                if (f == null || !f.IsFighting) continue;
                float d = Vector3.Distance(f.transform.position, Player.transform.position);
                if (d < bd) { bd = d; boss = f; }
            }
            if (boss != null)
            {
                float w = Mathf.Min(820 * s, Screen.width - 80 * s);
                float bxx = (Screen.width - w) / 2f, byy = Screen.height - 70 * s;
                GUI.color = new Color(0, 0, 0, 0.6f);
                GUI.Label(new Rect(bxx + 2, byy - 36 * s + 2, w, 34 * s), boss.Spec.BarName, title);
                GUI.color = Color.white;
                GUI.Label(new Rect(bxx, byy - 36 * s, w, 34 * s), boss.Spec.BarName, title);
                Fill(new Rect(bxx - 2, byy - 2, w + 4, 16 * s + 4), new Color(0.66f, 0.6f, 0.48f));
                Fill(new Rect(bxx, byy, w, 16 * s), new Color(0.07f, 0.05f, 0.05f));
                Fill(new Rect(bxx, byy, w * Mathf.Clamp01(boss.Health / boss.Spec.Health), 16 * s), new Color(0.49f, 0.08f, 0.08f));
            }

            // ---- Heavy attack charge
            if (Player.Combat != null && Player.Combat.Charging && Player.Combat.HeavyCharge > 0.2f)
                Bar(new Rect(Screen.width / 2f - 80 * s, Screen.height * 0.62f, 160 * s, 14 * s), Player.Combat.HeavyCharge,
                    Player.Combat.HeavyCharge >= 1f ? Toon.Orange : Toon.Steel);

            // ---- Toasts
            float ty = Screen.height * 0.16f;
            var toasts = GameState.Toasts;
            for (int i = 0; i < toasts.Count; i++)
            {
                var t = toasts[i];
                float a = Mathf.Clamp01((t.Until - Time.time) * 3f);
                var content = new GUIContent(t.Text);
                float tw = label.CalcSize(content).x + 40 * s;
                var r = new Rect((Screen.width - tw) / 2f, ty, tw, 40 * s);
                GUI.color = new Color(1, 1, 1, a);
                Box(r, t.Color, 3 * s);
                GUI.Label(r, t.Text, chip);
                GUI.color = Color.white;
                ty += 48 * s;
            }

            // ---- Banner (boss felled)
            if (bannerBig != null && Time.unscaledTime < bannerUntil)
            {
                float age = Time.unscaledTime - bannerAt, left = bannerUntil - Time.unscaledTime;
                float a = Mathf.Clamp01(age * 2f) * Mathf.Clamp01(left);
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a);
                Fill(new Rect(0, Screen.height * 0.3f, Screen.width, 150 * s), new Color(0, 0, 0, 0.6f));
                var bs = new GUIStyle(big);
                bs.normal.textColor = new Color(0.95f, 0.78f, 0.3f);
                GUI.Label(new Rect(0, Screen.height * 0.3f + 8 * s, Screen.width, 90 * s), bannerBig, bs);
                var ss = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                ss.normal.textColor = Color.white;
                GUI.Label(new Rect(Screen.width * 0.15f, Screen.height * 0.3f + 92 * s, Screen.width * 0.7f, 50 * s), bannerSmall, ss);
                GUI.color = old;
            }

            // ---- Death
            if (stats.IsDead)
            {
                Fill(new Rect(0, Screen.height * 0.4f, Screen.width, 120 * s), new Color(0, 0, 0, 0.55f));
                var st = new GUIStyle(big);
                st.normal.textColor = new Color(0.75f, 0.1f, 0.1f);
                GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 120 * s), stats.Downed ? "YOU'RE DOWN!" : "YOU GOT FILLETED", st);
                if (stats.Downed)
                    Chip(new Rect(Screen.width / 2f - 330 * s, Screen.height * 0.4f + 128 * s, 660 * s, 44 * s),
                         $"A friend can revive you with a snack   ·   [{GameInput.Label("dodge")}] respawn now ({Mathf.CeilToInt(stats.RespawnIn)})", Color.white);
            }

            // ---- Click to play / help
            if (Cursor.lockState != CursorLockMode.Locked && GameInput.Current == GameInput.Device.KeyboardMouse)
                Chip(new Rect(Screen.width / 2f - 200 * s, Screen.height - 140 * s, 400 * s, 44 * s), "Click to play   ·   H for controls", Color.white);
            if (showHelp) Help(s);
        }

        void RodPrompts(FishingRod rod, float s)
        {
            float cx = Screen.width / 2f, cy = Screen.height * 0.7f;
            switch (rod.Current)
            {
                case FishingRod.State.Idle:
                    if (rod.Aiming) Crosshair(s);
                    break;
                case FishingRod.State.Charging:
                    Crosshair(s);
                    GUI.Label(new Rect(cx - 150 * s, cy - 40 * s, 300 * s, 30 * s), "CAST POWER", chip);
                    Bar(new Rect(cx - 150 * s, cy, 300 * s, 26 * s), rod.Charge, Toon.Orange);
                    break;
                case FishingRod.State.Waiting:
                    Chip(new Rect(cx - 210 * s, cy, 420 * s, 40 * s),
                        rod.ClaimedBy != null ? "Something's nibbling... wait for it" : $"Waiting for a bite...  ({GameInput.Label("strike")} to reel in)", Color.white);
                    break;
                case FishingRod.State.Bite:
                {
                    var st = new GUIStyle(big);
                    st.normal.textColor = Toon.Red;
                    float pulse = 1f + Mathf.Sin(Time.time * 30f) * 0.08f;
                    GUI.matrix = Matrix4x4.TRS(new Vector3(cx, cy, 0), Quaternion.identity, Vector3.one * pulse) * Matrix4x4.TRS(new Vector3(-cx, -cy, 0), Quaternion.identity, Vector3.one);
                    GUI.Label(new Rect(cx - 300 * s, cy - 50 * s, 600 * s, 100 * s), "!! STRIKE !!", st);
                    GUI.matrix = Matrix4x4.identity;
                    Chip(new Rect(cx - 90 * s, cy + 56 * s, 180 * s, 36 * s), GameInput.Label("strike"), Toon.Yellow);
                    break;
                }
                case FishingRod.State.Reeling:
                {
                    float w = 460 * s;
                    var r = new Rect(cx - w / 2f, cy, w, 34 * s);
                    // Zones: slack (blue), green, snap (red)
                    Fill(new Rect(r.x - 4 * s, r.y - 4 * s, r.width + 8 * s, r.height + 8 * s), Ink);
                    Fill(r, Color.white);
                    Fill(new Rect(r.x, r.y, r.width * rod.GreenMin, r.height), Toon.Sky);
                    Fill(new Rect(r.x + r.width * rod.GreenMin, r.y, r.width * (rod.GreenMax - rod.GreenMin), r.height), Toon.Lime);
                    Fill(new Rect(r.x + r.width * 0.9f, r.y, r.width * 0.1f, r.height), Toon.Red);
                    float mx = r.x + r.width * Mathf.Clamp01(rod.Tension);
                    Fill(new Rect(mx - 5 * s, r.y - 12 * s, 10 * s, r.height + 24 * s), Ink);
                    Fill(new Rect(mx - 2 * s, r.y - 9 * s, 4 * s, r.height + 18 * s), rod.InGreen ? Toon.Lime : Color.white);
                    GUI.Label(new Rect(r.x, r.y - 34 * s, r.width, 30 * s), rod.InGreen ? "LINE TENSION  -  wearing it down!" : "LINE TENSION", chip);

                    bool kb = GameInput.Current == GameInput.Device.KeyboardMouse;
                    string reelBtn = kb ? "click" : GameInput.Label("reel");
                    string pull; Color pc = Color.white;
                    if (rod.SurgeWarning > 0f) { pull = $"!!  IT'S GOING TO SURGE  -  LET GO OF {reelBtn.ToUpper()}  !!"; pc = Time.unscaledTime % 0.25f < 0.125f ? Toon.Red : Toon.Orange; }
                    else switch (rod.Move)
                    {
                        case FishingRod.FishMove.Surge: pull = "SURGING!  Ease off or it snaps"; pc = Toon.Orange; break;
                        case FishingRod.FishMove.Thrash: pull = "Thrashing!  Tap to keep the needle in the green"; pc = Toon.Yellow; break;
                        case FishingRod.FishMove.Run:
                            pull = rod.PullDir < 0 ? $"<<< RUNNING LEFT  -  steer RIGHT ({(kb ? "D" : "stick right")})" : $"RUNNING RIGHT >>>  -  steer LEFT ({(kb ? "A" : "stick left")})";
                            pc = rod.Countering ? Toon.Lime : Color.white; break;
                        default: pull = "It's tiring... reel it in!"; break;
                    }
                    Chip(new Rect(cx - 280 * s, r.y + 46 * s, 560 * s, 36 * s), pull, pc);

                    GUI.Label(new Rect(r.x, r.y + 90 * s, 120 * s, 30 * s), "FISH", small);
                    Bar(new Rect(r.x + 60 * s, r.y + 94 * s, r.width - 60 * s, 18 * s), rod.FishStamina01, Toon.Orange);
                    GUI.Label(new Rect(r.x, r.y + 120 * s, r.width + 200 * s, 30 * s), $"{(kb ? "Hold click" : "Hold " + GameInput.Label("reel"))} to reel  ·  keep the needle in the moving green", small);
                    break;
                }
                case FishingRod.State.ReadyToYank:
                {
                    var st = new GUIStyle(big);
                    st.normal.textColor = Toon.Orange;
                    GUI.Label(new Rect(cx - 400 * s, cy - 50 * s, 800 * s, 100 * s), $"YANK!  [{GameInput.Label("yank")}]", st);
                    Bar(new Rect(cx - 150 * s, cy + 50 * s, 300 * s, 12 * s), rod.YankTimer / rod.YankWindow, Toon.Yellow);
                    break;
                }
            }
        }

        void Help(float s)
        {
            string L(string a) => GameInput.Label(a);
            bool pad = GameInput.Current != GameInput.Device.KeyboardMouse;
            string text =
                (pad ? (GameInput.Current == GameInput.Device.PlayStation ? "PS5 CONTROLLER\n\n" : "GAMEPAD\n\n") : "") +
                "ROD MODE\n" +
                $"  Hold {L("cast")}: charge cast, release to throw\n" +
                $"  {L("aim")}: aim\n" +
                $"  Bobber dunks: {L("strike")} to strike\n" +
                $"  {(pad ? "Hold " + L("reel") : "Hold click")}: reel  ·  {L("steer")}: steer against the pull\n" +
                $"  {L("yank")}: yank a tired fish onto the sand\n\n" +
                "FIGHT MODE\n" +
                $"  {L("light")}: quick attack  ·  {L("heavy")}: heavy attack (slow, hits hard)\n" +
                $"  {L("block")}" + (pad ? (GameInput.Current == GameInput.Device.PlayStation ? " or L2" : " or LT") : "") + $": block  ·  {L("dodge")}: dodge roll\n" +
                $"  {L("jump")}: jump\n" +
                $"  {L("snack")}: eat a snack (heal)\n\n" +
                $"{L("swap")}: swap rod / weapon" + (pad ? "\n" : "  ·  1-3: pick fisher\n") +
                $"{L("help")}: hide this" + (pad ? "" : "  ·  Esc: free the mouse");
            // Sized to fit the text, so nothing is cut off.
            float w = 640 * s;
            var wrap = new GUIStyle(small) { wordWrap = true };
            float h = wrap.CalcHeight(new GUIContent(text), w - 40 * s) + 32 * s;
            var r = new Rect(28 * s, Screen.height - h - 28 * s, w, h);
            Box(r, Color.white, 4 * s);
            GUI.Label(new Rect(r.x + 20 * s, r.y + 16 * s, w - 40 * s, h - 32 * s), text, wrap);
        }

        void Crosshair(float s)
        {
            float cx = Screen.width / 2f, cy = Screen.height / 2f;
            Fill(new Rect(cx - 10 * s, cy - 2 * s, 20 * s, 4 * s), Ink);
            Fill(new Rect(cx - 2 * s, cy - 10 * s, 4 * s, 20 * s), Ink);
        }

        // ---- drawing helpers: chunky cartoon boxes with ink outlines

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, c.a * old.a);
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        static void Box(Rect r, Color c, float border)
        {
            Fill(new Rect(r.x + border, r.y + border * 1.5f, r.width, r.height), Ink); // drop shadow
            Fill(r, Ink);
            Fill(new Rect(r.x + border, r.y + border, r.width - border * 2, r.height - border * 2), c);
        }

        void Bar(Rect r, float t, Color c)
        {
            float b = 3 * scale;
            Fill(r, Ink);
            var inner = new Rect(r.x + b, r.y + b, r.width - 2 * b, r.height - 2 * b);
            Fill(inner, Color.white);
            Fill(new Rect(inner.x, inner.y, inner.width * Mathf.Clamp01(t), inner.height), c);
        }

        /// <summary>
        /// A label in a box. The box grows to fit its words, so nothing is ever cut off: boxes against the left edge
        /// grow to the right, against the right edge to the left, and anything else grows from its centre.
        /// </summary>
        void Chip(Rect r, string text, Color c)
        {
            var size = chip.CalcSize(new GUIContent(text));
            float w = Mathf.Max(r.width, size.x + 36 * scale), h = Mathf.Max(r.height, size.y + 14 * scale);
            float x = r.x;
            if (r.x < Screen.width * 0.25f) x = r.x;
            else if (r.xMax > Screen.width * 0.75f) x = r.xMax - w;
            else x = r.center.x - w / 2f;
            r = new Rect(x, r.y - (h - r.height) / 2f, w, h);
            Box(r, c, 3 * scale);
            GUI.Label(r, text, chip);
        }
    }
}
