using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// A co-op friend's fisher, moved and animated from what their game sends. It has no collider,
    /// so fishers walk through each other rather than getting stuck.
    /// </summary>
    public class RemoteFisher : MonoBehaviour
    {
        public struct State
        {
            public int Id;
            public Vector3 Position;
            public float Yaw;
            public byte Mode;
            public bool Dead;
            public string Base, Upper;
            public float BaseTime, UpperTime;
            public bool Bobber;
            public Vector3 BobberPos;
            public float LineTight;
        }

        public int Id;
        FisherRig rig;
        FisherKind kind;
        FisherBuilder.Loadout gear;
        string builtKey;
        bool haveLook, haveState;

        Vector3 targetPos;
        float targetYaw;
        PlayerMode mode;
        bool dead;
        string baseClip, upperClip;
        float baseTime, upperTime;
        float baseRate, upperRate;      // normalized time per second, measured from the updates
        float lastBaseTime = -1f, lastUpperTime = -1f, lastStateAt;
        string lastBaseClip, lastUpperClip;

        GameObject bobber;
        LineRenderer line;
        Vector3 bobberTarget;
        float lineTight;
        bool bobberOut;

        public string Label => $"P{Id + 1}  {kind}";
        public bool IsDead => dead;

        public void ApplyLook(FisherKind k, FisherBuilder.Loadout g)
        {
            kind = k;
            gear = g;
            haveLook = true;
            string key = k + "|" + g.Key;
            if (key == builtKey && rig != null) return;
            builtKey = key;
            if (rig != null) Destroy(rig.gameObject);
            FisherBuilder.Override = g;
            try { rig = FisherBuilder.Build(transform, k); }
            finally { FisherBuilder.Override = null; }
            // The line is drawn after the pose is evaluated, so it starts at the rod tip.
            if (rig.Anim != null) rig.Anim.AfterEvaluate = DrawLine;
            ApplyMode();
        }

        public void ApplyState(State s)
        {
            float now = Time.unscaledTime;
            float gap = Mathf.Max(0.02f, now - lastStateAt);
            lastStateAt = now;
            if (!haveState)
            {
                transform.SetPositionAndRotation(s.Position, Quaternion.Euler(0f, s.Yaw, 0f));
                haveState = true;
            }
            targetPos = s.Position;
            targetYaw = s.Yaw;
            dead = s.Dead;
            var m = s.Mode == (byte)PlayerMode.Fight ? PlayerMode.Fight : PlayerMode.Rod;
            if (m != mode) { mode = m; ApplyMode(); }

            // Estimate how fast each clip is playing so it keeps moving smoothly between updates.
            baseRate = s.Base == lastBaseClip && lastBaseTime >= 0f ? Rate(lastBaseTime, s.BaseTime, gap) : 0f;
            upperRate = s.Upper == lastUpperClip && lastUpperTime >= 0f ? Rate(lastUpperTime, s.UpperTime, gap) : 0f;
            lastBaseClip = s.Base; lastBaseTime = s.BaseTime;
            lastUpperClip = s.Upper; lastUpperTime = s.UpperTime;
            baseClip = s.Base; baseTime = s.BaseTime;
            upperClip = s.Upper; upperTime = s.UpperTime;

            // Their bobber and fishing line.
            if (s.Bobber && !bobberOut && bobber != null) bobber.transform.position = s.BobberPos;
            bobberOut = s.Bobber;
            bobberTarget = s.BobberPos;
            lineTight = s.LineTight;

            // A friend who never sent their look yet still shows up, in default gear.
            if (!haveLook) ApplyLook(FisherKind.Harpooner, FisherBuilder.Loadout.Mine);
        }

        static float Rate(float from, float to, float gap)
        {
            float d = to - from;
            if (d < -0.5f) d += 1f;          // wrapped around a loop
            if (d < 0f) return 0f;
            return Mathf.Min(d / gap, 4f);
        }

        void ApplyMode()
        {
            if (rig == null) return;
            if (rig.Rod != null) rig.Rod.SetActive(mode == PlayerMode.Rod);
            if (rig.Weapon != null) rig.Weapon.SetActive(mode == PlayerMode.Fight);
        }

        void MakeBobber()
        {
            // Looks like your own bobber, without the physics.
            bobber = Toon.Part(PrimitiveType.Sphere, null, bobberTarget, Vector3.one * 0.28f, Toon.Red, default, false, "Friend Bobber");
            Toon.Part(PrimitiveType.Sphere, bobber.transform, new Vector3(0f, 0.22f, 0f), new Vector3(0.95f, 0.6f, 0.95f), Color.white);
            Toon.Part(PrimitiveType.Cylinder, bobber.transform, new Vector3(0f, 0.6f, 0f), new Vector3(0.12f, 0.25f, 0.12f), Toon.Ink);
            foreach (var c in bobber.GetComponentsInChildren<Collider>()) Destroy(c);
            var lg = new GameObject("Friend Line");
            lg.transform.SetParent(transform, false);
            line = lg.AddComponent<LineRenderer>();
            line.positionCount = 16;
            line.widthMultiplier = 0.025f;
            line.numCapVertices = 2;
            line.sharedMaterial = Toon.Mat(Color.white);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.useWorldSpace = true;
        }

        void DrawLine()
        {
            if (line == null) return;
            bool show = bobberOut && rig != null && rig.RodTip != null && mode == PlayerMode.Rod;
            line.enabled = show;
            if (!show) return;
            Vector3 a = rig.RodTip.position;
            Vector3 b = bobber.transform.position + Vector3.up * 0.1f;
            float sag = Mathf.Lerp(0.12f, 0.01f, lineTight) * Vector3.Distance(a, b);
            Vector3 mid = (a + b) * 0.5f + Vector3.down * sag;
            for (int i = 0; i < line.positionCount; i++)
            {
                float t = i / (line.positionCount - 1f);
                line.SetPosition(i, (1 - t) * (1 - t) * a + 2 * (1 - t) * t * mid + t * t * b);
            }
        }

        void OnDestroy()
        {
            if (bobber != null) Destroy(bobber);
        }

        void Update()
        {
            if (!haveState) return;
            if (bobberOut && bobber == null) MakeBobber();
            if (bobber != null)
            {
                bobber.SetActive(bobberOut);
                if (bobberOut)
                    bobber.transform.position = Vector3.Lerp(bobber.transform.position, bobberTarget, 1f - Mathf.Exp(-16f * Time.deltaTime));
            }
            if (rig != null && rig.Anim == null) DrawLine();   // shape-built fishers have no pose pass
            float dt = Time.deltaTime;
            float k = 1f - Mathf.Exp(-14f * dt);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, targetYaw, 0f), k);

            // Run the clips on between updates, but no further than ~1/4 s past the last one.
            if (Time.unscaledTime - lastStateAt < 0.25f)
            {
                baseTime += baseRate * dt;
                upperTime += upperRate * dt;
            }
            var anim = rig != null ? rig.Anim : null;
            if (anim == null) return;
            bool baseLoops = !dead && baseClip != "Death";
            if (!string.IsNullOrEmpty(baseClip)) anim.Base(baseClip, baseLoops ? baseTime : Mathf.Min(baseTime, 1f), baseLoops);
            // Upper-body clips are mostly one-shots (swings, casts); hold the last frame rather than wrap.
            if (!string.IsNullOrEmpty(upperClip)) anim.Upper(upperClip, upperTime, false);
        }

        void OnGUI()
        {
            if (GameMenu.Open || Shop.IsOpen || !haveState) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.4f);
            if (sp.z < 0.5f || sp.z > 60f) return;
            float s = UIDraw.Scale;
            var st = UIDraw.Style(16, true, TextAnchor.MiddleCenter);
            float w = st.CalcSize(new GUIContent(Label)).x + 24 * s;
            var r = new Rect(sp.x - w / 2f, Screen.height - sp.y - 16 * s, w, 30 * s);
            UIDraw.Box(r, dead ? Toon.Hex("B8B8B8") : FisherBuilder.CoatColor(kind), 2 * s);
            GUI.Label(r, Label, st);
        }
    }
}
