using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Co-op: stand by a downed friend and hold the snack button to feed them back to their feet.
    /// It doesn't use up one of your snacks.
    /// </summary>
    public class CoopRevive : MonoBehaviour
    {
        public const float Range = 2.2f;
        public const float HoldTime = 1.5f;

        static CoopRevive instance;
        /// <summary>A downed friend is close enough to revive, so the snack button feeds them instead.</summary>
        public static bool NearDownedFriend => instance != null && instance.target != null;

        PlayerController pc;
        RemoteFisher target;
        float progress;

        void Awake()
        {
            instance = this;
            pc = GetComponent<PlayerController>();
        }

        void OnDestroy() { if (instance == this) instance = null; }

        void Update()
        {
            target = null;
            if (!Net.Online || pc == null || pc.Stats == null || pc.Stats.IsDead || Shop.Blocking) { progress = 0f; return; }
            float best = Range;
            foreach (var f in Net.Friends)
            {
                if (f == null || !f.IsDead) continue;
                float d = Vector3.Distance(f.transform.position, transform.position);
                if (d < best) { best = d; target = f; }
            }
            if (target == null || !GameInput.SnackHeld) { progress = Mathf.MoveTowards(progress, 0f, Time.deltaTime * 2f); return; }

            progress += Time.deltaTime;
            if (progress >= HoldTime)
            {
                progress = 0f;
                Net.SendRevive(target.Id);
                GameState.Say($"You revived P{target.Id + 1}!", Toon.Lime);
                Sfx.At(Sfx.S.Eat, transform.position, 0.8f);
                Juice.Pow(target.transform.position + Vector3.up * 2f, "MUNCH!", Toon.Lime, 1.1f);
            }
        }

        void OnGUI()
        {
            if (target == null || GameMenu.Open || Shop.IsOpen) return;
            float s = UIDraw.Scale;
            var r = new Rect(Screen.width / 2f - 230 * s, Screen.height * 0.62f, 460 * s, 50 * s);
            UIDraw.Box(r, Toon.Lime, 3 * s);
            if (progress > 0f) UIDraw.Fill(new Rect(r.x + 3 * s, r.yMax - 10 * s, (r.width - 6 * s) * Mathf.Clamp01(progress / HoldTime), 7 * s), Toon.Ink);
            GUI.Label(r, $"Hold [{GameInput.Label("snack")}]  Feed P{target.Id + 1} a snack to revive them", UIDraw.Style(18, true, TextAnchor.MiddleCenter));
        }
    }
}
