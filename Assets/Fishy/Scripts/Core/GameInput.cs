using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Fishy
{
    /// <summary>
    /// One place for every control, so the game works whichever input setting the Unity project uses
    /// (new Input System package, old Input Manager, or both). Keyboard and mouse always work;
    /// a gamepad works too when the new Input System is active.
    ///
    /// Rod mode:   LMB / RT hold to charge, release to cast, LMB / RT to strike and hold to reel,
    ///             A-D / left stick to fight the pull, Space / A to yank.
    /// Fight mode: LMB / RB light, hold LMB / RT heavy, RMB / LB block, Space / B dodge, F / X snack.
    /// Q / Y swaps rod and weapon. 1-3 picks a fisher. Esc frees the mouse.
    /// </summary>
    public static class GameInput
    {
        public static Vector2 Move
        {
            get
            {
                Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
                var k = Keyboard.current;
                if (k != null)
                {
                    if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1;
                    if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1;
                    if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y -= 1;
                    if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y += 1;
                }
                var g = Gamepad.current;
                if (g != null && g.leftStick.ReadValue().sqrMagnitude > 0.04f) v = g.leftStick.ReadValue();
#elif ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) v.x -= 1;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) v.x += 1;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v.y -= 1;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v.y += 1;
#endif
                return Vector2.ClampMagnitude(v, 1f);
            }
        }

        /// <summary>Camera turn this frame, in degrees.</summary>
        public static Vector2 Look
        {
            get
            {
                Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                if (m != null && Cursor.lockState == CursorLockMode.Locked) v += m.delta.ReadValue() * 0.12f;
                var g = Gamepad.current;
                if (g != null) v += g.rightStick.ReadValue() * 180f * Time.deltaTime;
#elif ENABLE_LEGACY_INPUT_MANAGER
                if (Cursor.lockState == CursorLockMode.Locked)
                    v += new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 2f;
#endif
                v *= Settings.LookScale;
                if (Settings.InvertY) v.y = -v.y;
                return v;
            }
        }

        // --- Primary: LMB / right trigger (cast, strike, reel, attack)
        public static bool PrimaryDown => MouseDown(0) || PadDown(PadButton.RightTrigger) || PadDown(PadButton.RightShoulder);
        public static bool PrimaryHeld => MouseHeld(0) || PadHeld(PadButton.RightTrigger) || PadHeld(PadButton.RightShoulder);
        /// <summary>Which button started a primary press this frame, so a charge only watches that one button.</summary>
        public enum PressSource { None, Mouse, Trigger, Shoulder }
        public static PressSource PrimaryDownSource =>
            MouseDown(0) ? PressSource.Mouse : PadDown(PadButton.RightTrigger) ? PressSource.Trigger : PadDown(PadButton.RightShoulder) ? PressSource.Shoulder : PressSource.None;
        public static bool PrimaryHeldBy(PressSource s)
        {
            switch (s)
            {
                case PressSource.Mouse: return MouseHeld(0);
                case PressSource.Trigger: return PadHeld(PadButton.RightTrigger);
                case PressSource.Shoulder: return PadHeld(PadButton.RightShoulder);
                default: return PrimaryHeld;
            }
        }
        /// <summary>How far the right trigger is squeezed, 0..1 (raw, before any processing).</summary>
        public static float RightTriggerRaw
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var g = Gamepad.current;
                return g == null ? 0f : Mathf.Clamp01(g.rightTrigger.ReadUnprocessedValue());
#else
                return 0f;
#endif
            }
        }
        public static bool PrimaryUp => MouseUp(0) || PadUp(PadButton.RightTrigger) || PadUp(PadButton.RightShoulder);
        /// <summary>The trigger means "heavy" right away on a gamepad.</summary>
        public static bool HeavyButtonDown => PadDown(PadButton.RightTrigger);

        // --- Secondary: RMB / left shoulder / left trigger (aim, block)
        public static bool SecondaryHeld => MouseHeld(1) || PadHeld(PadButton.LeftShoulder) || PadHeld(PadButton.LeftTrigger);

        /// <summary>Jump: Cross / A / Space.</summary>
        public static bool JumpDown => KeyDown(KeyCode.Space) || PadDown(PadButton.South);
        /// <summary>Dodge roll (and cancel a cast): Circle / B / Shift.</summary>
        public static bool DodgeDown => KeyDown(KeyCode.LeftShift) || PadDown(PadButton.East);
        public static bool DodgeOrYankDown => KeyDown(KeyCode.Space) || PadDown(PadButton.South) || PadDown(PadButton.East);
        public static bool SwapDown => KeyDown(KeyCode.Q) || PadDown(PadButton.North);
        public static bool SnackDown => KeyDown(KeyCode.F) || PadDown(PadButton.West);
        /// <summary>Snack button held down (feeding a downed friend).</summary>
        public static bool SnackHeld
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var k = Keyboard.current;
                if (k != null && k.fKey.isPressed) return true;
#elif ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKey(KeyCode.F)) return true;
#endif
                return PadHeld(PadButton.West);
            }
        }
        public static bool HelpDown => KeyDown(KeyCode.H) || PadDown(PadButton.Select);
        public static bool EscapeDown => KeyDown(KeyCode.Escape);
        /// <summary>Esc or Options/Start: open or close the pause menu.</summary>
        public static bool PauseDown => KeyDown(KeyCode.Escape) || PadDown(PadButton.Start);

        // ---------- menus (the Bait Shack) ----------

        /// <summary>Open/close the shop when standing at it: E / Options (PS) / Menu (Xbox).</summary>
        public static bool InteractDown => KeyDown(KeyCode.E) || PadDown(PadButton.Start);
        public static bool MenuConfirmDown => KeyDown(KeyCode.Return) || KeyDown(KeyCode.Space) || PadDown(PadButton.South);
        public static bool MenuBackDown => KeyDown(KeyCode.Escape) || PadDown(PadButton.East);

        static float navRepeatAt;
        static Vector2Int lastNav;

        /// <summary>Up/down/left/right for menus, with key-repeat. y = +1 means up.</summary>
        public static Vector2Int MenuNav
        {
            get
            {
                Vector2Int pressed = Vector2Int.zero, held = Vector2Int.zero;
                if (KeyDown(KeyCode.W) || KeyDown(KeyCode.UpArrow) || PadDown(PadButton.DpadUp)) pressed.y = 1;
                if (KeyDown(KeyCode.S) || KeyDown(KeyCode.DownArrow) || PadDown(PadButton.DpadDown)) pressed.y = -1;
                if (KeyDown(KeyCode.A) || KeyDown(KeyCode.LeftArrow) || PadDown(PadButton.DpadLeft) || PadDown(PadButton.LeftShoulder)) pressed.x = -1;
                if (KeyDown(KeyCode.D) || KeyDown(KeyCode.RightArrow) || PadDown(PadButton.DpadRight) || PadDown(PadButton.RightShoulder)) pressed.x = 1;
                if (pressed != Vector2Int.zero)
                {
                    lastNav = pressed;
                    navRepeatAt = Time.unscaledTime + 0.4f;
                    return pressed;
                }
                // Stick or held direction repeats.
                Vector2 m = Move;
                if (Mathf.Abs(m.y) > 0.6f) held.y = m.y > 0 ? 1 : -1;
                else if (Mathf.Abs(m.x) > 0.6f) held.x = m.x > 0 ? 1 : -1;
                if (held == Vector2Int.zero) { lastNav = Vector2Int.zero; return held; }
                if (held != lastNav) { lastNav = held; navRepeatAt = Time.unscaledTime + 0.4f; return held; }
                if (Time.unscaledTime >= navRepeatAt) { navRepeatAt = Time.unscaledTime + 0.12f; return held; }
                return Vector2Int.zero;
            }
        }

        /// <summary>1, 2 or 3 pressed this frame picks a fisher; -1 if none.</summary>
        public static int FisherPick
        {
            get
            {
                if (KeyDown(KeyCode.Alpha1)) return 0;
                if (KeyDown(KeyCode.Alpha2)) return 1;
                if (KeyDown(KeyCode.Alpha3)) return 2;
                return -1;
            }
        }

        // ---------- controller type, prompts, rumble, light bar ----------

        public enum Device { KeyboardMouse, Xbox, PlayStation }

        /// <summary>What the player last touched, so prompts show the right buttons.</summary>
        public static Device Current { get; private set; } = Device.KeyboardMouse;

        static float rumbleUntil;
        static bool rumbling;

        /// <summary>Call once per frame (the HUD does).</summary>
        public static void Tick()
        {
#if ENABLE_INPUT_SYSTEM
            var g = Gamepad.current;
            if (g != null && PadActive(g))
                Current = g is UnityEngine.InputSystem.DualShock.DualShockGamepad ? Device.PlayStation : Device.Xbox;
            var k = Keyboard.current;
            var m = Mouse.current;
            if ((k != null && k.anyKey.wasPressedThisFrame) ||
                (m != null && (m.leftButton.wasPressedThisFrame || m.delta.ReadValue().sqrMagnitude > 4f)))
                Current = Device.KeyboardMouse;
#endif
            if (rumbling && Time.unscaledTime >= rumbleUntil) StopRumble();
        }

#if ENABLE_INPUT_SYSTEM
        static bool PadActive(Gamepad g)
        {
            return g.leftStick.ReadValue().sqrMagnitude > 0.1f || g.rightStick.ReadValue().sqrMagnitude > 0.1f ||
                   g.buttonSouth.isPressed || g.buttonEast.isPressed || g.buttonWest.isPressed || g.buttonNorth.isPressed ||
                   g.leftShoulder.isPressed || g.rightShoulder.isPressed || Trig(PadButton.LeftTrigger).Held || Trig(PadButton.RightTrigger).Held;
        }
#endif

        /// <summary>Shakes the controller (PS5 DualSense, Xbox and most gamepads) for a moment.</summary>
        public static void Rumble(float low, float high, float seconds)
        {
#if ENABLE_INPUT_SYSTEM
            var g = Gamepad.current;
            if (g == null || !Settings.Rumble) return;
            g.SetMotorSpeeds(Mathf.Clamp01(low), Mathf.Clamp01(high));
            rumbling = true;
            rumbleUntil = Mathf.Max(rumbleUntil, Time.unscaledTime + seconds);
#endif
        }

        public static void StopRumble()
        {
            rumbling = false;
            rumbleUntil = 0f;
#if ENABLE_INPUT_SYSTEM
            var g = Gamepad.current;
            if (g != null) g.SetMotorSpeeds(0f, 0f);
#endif
        }

        /// <summary>Sets a PlayStation controller's light bar (does nothing on other pads).</summary>
        public static void SetLightBar(Color c)
        {
#if ENABLE_INPUT_SYSTEM
            foreach (var g in Gamepad.all)
                if (g is UnityEngine.InputSystem.DualShock.DualShockGamepad ds) ds.SetLightBarColor(c);
#endif
        }

        /// <summary>The button name to show for an action on the device in use.</summary>
        public static string Label(string action)
        {
            switch (Current)
            {
                case Device.PlayStation:
                    switch (action)
                    {
                        case "cast": case "strike": case "reel": case "heavy": return "R2";
                        case "light": return "R1";
                        case "aim": case "block": return "L1";
                        case "dodge": return "Circle";
                        case "yank": return "Cross";
                        case "jump": return "Cross";
                        case "swap": return "Triangle";
                        case "snack": return "Square";
                        case "steer": return "left stick";
                        case "help": return "Create";
                        case "shop": return "Options";
                        case "confirm": return "Cross";
                        case "back": return "Circle";
                        case "tabs": return "L1 / R1";
                    }
                    break;
                case Device.Xbox:
                    switch (action)
                    {
                        case "cast": case "strike": case "reel": case "heavy": return "RT";
                        case "light": return "RB";
                        case "aim": case "block": return "LB";
                        case "dodge": return "B";
                        case "yank": return "A";
                        case "jump": return "A";
                        case "swap": return "Y";
                        case "snack": return "X";
                        case "steer": return "left stick";
                        case "help": return "View";
                        case "shop": return "Menu";
                        case "confirm": return "A";
                        case "back": return "B";
                        case "tabs": return "LB / RB";
                    }
                    break;
            }
            switch (action)
            {
                case "cast": case "strike": return "Click";
                case "reel": return "Hold click";
                case "light": return "Click";
                case "heavy": return "Hold click";
                case "aim": case "block": return "Right mouse";
                case "dodge": return "Shift";
                case "yank": case "jump": return "Space";
                case "swap": return "Q";
                case "snack": return "F";
                case "steer": return "A / D";
                case "help": return "H";
                case "shop": return "E";
                case "confirm": return "Enter";
                case "back": return "Esc";
                case "tabs": return "A / D";
            }
            return action;
        }

        enum PadButton { South, East, West, North, LeftShoulder, RightShoulder, LeftTrigger, RightTrigger, Select, Start, DpadUp, DpadDown, DpadLeft, DpadRight }

        static bool KeyDown(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return false;
            switch (key)
            {
                case KeyCode.Space: return k.spaceKey.wasPressedThisFrame;
                case KeyCode.LeftShift: return k.leftShiftKey.wasPressedThisFrame || k.rightShiftKey.wasPressedThisFrame;
                case KeyCode.Q: return k.qKey.wasPressedThisFrame;
                case KeyCode.F: return k.fKey.wasPressedThisFrame;
                case KeyCode.H: return k.hKey.wasPressedThisFrame;
                case KeyCode.Escape: return k.escapeKey.wasPressedThisFrame;
                case KeyCode.Alpha1: return k.digit1Key.wasPressedThisFrame;
                case KeyCode.Alpha2: return k.digit2Key.wasPressedThisFrame;
                case KeyCode.Alpha3: return k.digit3Key.wasPressedThisFrame;
                case KeyCode.E: return k.eKey.wasPressedThisFrame;
                case KeyCode.Return: return k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame;
                case KeyCode.W: return k.wKey.wasPressedThisFrame;
                case KeyCode.A: return k.aKey.wasPressedThisFrame;
                case KeyCode.S: return k.sKey.wasPressedThisFrame;
                case KeyCode.D: return k.dKey.wasPressedThisFrame;
                case KeyCode.UpArrow: return k.upArrowKey.wasPressedThisFrame;
                case KeyCode.DownArrow: return k.downArrowKey.wasPressedThisFrame;
                case KeyCode.LeftArrow: return k.leftArrowKey.wasPressedThisFrame;
                case KeyCode.RightArrow: return k.rightArrowKey.wasPressedThisFrame;
                default: return false;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(key);
#else
            return false;
#endif
        }

        static bool MouseDown(int b)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            return m != null && (b == 0 ? m.leftButton : m.rightButton).wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonDown(b);
#else
            return false;
#endif
        }

        static bool MouseHeld(int b)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            return m != null && (b == 0 ? m.leftButton : m.rightButton).isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButton(b);
#else
            return false;
#endif
        }

        static bool MouseUp(int b)
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            return m != null && (b == 0 ? m.leftButton : m.rightButton).wasReleasedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonUp(b);
#else
            return false;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static UnityEngine.InputSystem.Controls.ButtonControl Pad(PadButton b)
        {
            var g = Gamepad.current;
            if (g == null) return null;
            switch (b)
            {
                case PadButton.South: return g.buttonSouth;
                case PadButton.East: return g.buttonEast;
                case PadButton.West: return g.buttonWest;
                case PadButton.North: return g.buttonNorth;
                case PadButton.LeftShoulder: return g.leftShoulder;
                case PadButton.RightShoulder: return g.rightShoulder;
                case PadButton.LeftTrigger: return g.leftTrigger;
                case PadButton.RightTrigger: return g.rightTrigger;
                case PadButton.Select: return g.selectButton;
                case PadButton.Start: return g.startButton;
                case PadButton.DpadUp: return g.dpad.up;
                case PadButton.DpadDown: return g.dpad.down;
                case PadButton.DpadLeft: return g.dpad.left;
                case PadButton.DpadRight: return g.dpad.right;
            }
            return null;
        }
        static bool PadDown(PadButton b)
        {
            if (b == PadButton.LeftTrigger || b == PadButton.RightTrigger) return Trig(b).Down;
            var c = Pad(b); return c != null && c.wasPressedThisFrame;
        }
        static bool PadHeld(PadButton b)
        {
            if (b == PadButton.LeftTrigger || b == PadButton.RightTrigger) return Trig(b).Held;
            var c = Pad(b); return c != null && c.isPressed;
        }
        static bool PadUp(PadButton b)
        {
            if (b == PadButton.LeftTrigger || b == PadButton.RightTrigger) return Trig(b).Up;
            var c = Pad(b); return c != null && c.wasReleasedThisFrame;
        }

        /// <summary>
        /// Triggers are read from their raw value, with our own press and release points measured from where the
        /// trigger rests. Some controllers and drivers (a DualSense through some Windows setups) rest a trigger at
        /// half-way, which made Unity think R2 was held forever: the cast charged and never let go.
        /// </summary>
        class TriggerState
        {
            public float Rest = -1f, LastValue = -1f, SteadySince;
            public bool Held, Down, Up;
            public int Frame = -1;
        }
        static readonly TriggerState leftTrig = new TriggerState(), rightTrig = new TriggerState();

        static TriggerState Trig(PadButton b)
        {
            var st = b == PadButton.LeftTrigger ? leftTrig : rightTrig;
            if (st.Frame == Time.frameCount) return st;
            st.Frame = Time.frameCount;
            st.Down = st.Up = false;
            var g = Gamepad.current;
            if (g == null) { if (st.Held) { st.Held = false; st.Up = true; } return st; }
            float v = (b == PadButton.LeftTrigger ? g.leftTrigger : g.rightTrigger).ReadUnprocessedValue();
            v = Mathf.Clamp01(v);
            // Where it rests: the lowest value seen, or a value it has sat at, untouched, for two seconds
            // (a trigger that rests half-way). A fully pressed trigger (near 1) is never taken as resting.
            if (st.Rest < 0f) st.Rest = v;
            if (Mathf.Abs(v - st.LastValue) > 0.01f) { st.LastValue = v; st.SteadySince = Time.unscaledTime; }
            else if (Time.unscaledTime - st.SteadySince > 2f && v < 0.7f) st.Rest = v;
            st.Rest = Mathf.Min(st.Rest, v);
            float span = Mathf.Max(0.2f, 1f - st.Rest);
            float amount = (v - st.Rest) / span;
            bool held = st.Held ? amount > 0.25f : amount > 0.45f;   // press at 45%, let go below 25%
            if (held && !st.Held) st.Down = true;
            if (!held && st.Held) st.Up = true;
            st.Held = held;
            return st;
        }
#else
        static bool PadDown(PadButton b) => false;
        static bool PadHeld(PadButton b) => false;
        static bool PadUp(PadButton b) => false;
#endif
    }
}
