using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Cartoon feedback: comic-book words that pop up ("BONK!"), dust puffs, star sparks and screen shake.
    /// </summary>
    public class Juice : MonoBehaviour
    {
        struct Word
        {
            public string Text;
            public Vector3 Pos;
            public Color Color;
            public float Born, Life, Size, Tilt;
        }

        static Juice inst;
        static readonly List<Word> words = new List<Word>();
        static float shake;

        static readonly string[] HitWords = { "BONK!", "WHACK!", "SLAP!", "THWACK!", "BOP!" };
        static readonly string[] HeavyWords = { "KA-POW!", "SMASH!", "WALLOP!", "KRAKOOM!" };

        static Juice Inst
        {
            get
            {
                if (inst == null) inst = new GameObject("Juice").AddComponent<Juice>();
                return inst;
            }
        }

        // ---------- words ----------

        public static void Pow(Vector3 worldPos, string text, Color color, float size = 1f)
        {
            _ = Inst;
            words.Add(new Word
            {
                Text = text, Pos = worldPos, Color = color, Born = Time.unscaledTime, Life = 0.8f,
                Size = size, Tilt = Random.Range(-12f, 12f)
            });
            if (words.Count > 12) words.RemoveAt(0);
        }

        public static string HitWord(bool heavy)
        {
            var list = heavy ? HeavyWords : HitWords;
            return list[Random.Range(0, list.Length)];
        }

        // ---------- particles ----------

        /// <summary>A few dust balls that puff out and shrink away.</summary>
        public static void Dust(Vector3 pos, int count = 4, float size = 0.25f)
        {
            for (int i = 0; i < count; i++)
            {
                var go = Toon.Part(PrimitiveType.Sphere, null, pos + Random.insideUnitSphere * 0.15f, Vector3.one * size, Toon.Hex("FFF3CF"));
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var b = go.AddComponent<Bit>();
                Vector3 d = Random.insideUnitSphere;
                d.y = Mathf.Abs(d.y) * 0.6f + 0.2f;
                b.Velocity = d * 1.6f;
                b.Gravity = -0.5f;
                b.Life = Random.Range(0.3f, 0.45f);
                b.Grow = 1.6f;
            }
        }

        /// <summary>Little spinning stars that burst out from a hit.</summary>
        public static void Sparks(Vector3 pos, Color color, int count = 6)
        {
            for (int i = 0; i < count; i++)
            {
                var go = Toon.Part(PrimitiveType.Cube, null, pos, Vector3.one * 0.12f, color, Random.rotation.eulerAngles);
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var b = go.AddComponent<Bit>();
                b.Velocity = Random.onUnitSphere * Random.Range(3f, 5.5f) + Vector3.up * 2f;
                b.Gravity = 12f;
                b.Life = Random.Range(0.3f, 0.5f);
                b.Spin = Random.onUnitSphere * 720f;
            }
        }

        // ---------- shake ----------

        public static void Shake(float amount) => shake = Mathf.Max(shake, amount);

        /// <summary>The camera adds this to its position every frame.</summary>
        public static Vector3 ShakeOffset(Transform cam)
        {
            if (shake <= 0.001f) return Vector3.zero;
            float t = Time.unscaledTime * 40f;
            var o = (cam.right * (Mathf.PerlinNoise(t, 0f) - 0.5f) + cam.up * (Mathf.PerlinNoise(0f, t) - 0.5f)) * shake * 0.6f;
            return o;
        }

        void Update()
        {
            shake = Mathf.MoveTowards(shake, 0f, Time.unscaledDeltaTime * 2.2f);
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam == null || Shop.IsOpen || GameMenu.Open) return;
            float now = Time.unscaledTime, s = UIDraw.Scale;
            for (int i = words.Count - 1; i >= 0; i--)
            {
                var w = words[i];
                float age = (now - w.Born) / w.Life;
                if (age >= 1f) { words.RemoveAt(i); continue; }
                Vector3 sp = cam.WorldToScreenPoint(w.Pos + Vector3.up * age * 0.8f);
                if (sp.z < 0f) continue;
                // Pop in big, settle, then fade.
                float pop = age < 0.15f ? Mathf.Lerp(1.6f, 1f, age / 0.15f) : 1f;
                float alpha = age > 0.7f ? 1f - (age - 0.7f) / 0.3f : 1f;
                int size = Mathf.RoundToInt(34 * w.Size * pop * s);
                var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                var content = new GUIContent(w.Text);
                Vector2 dim = style.CalcSize(content);
                var r = new Rect(sp.x - dim.x / 2f, Screen.height - sp.y - dim.y / 2f, dim.x, dim.y);

                var oldM = GUI.matrix;
                GUIUtility.RotateAroundPivot(w.Tilt, r.center);
                var oldC = GUI.color;
                style.normal.textColor = new Color(Toon.Ink.r, Toon.Ink.g, Toon.Ink.b, alpha);
                float o = Mathf.Max(2f, size * 0.09f);
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) GUI.Label(new Rect(r.x + dx * o, r.y + dy * o, r.width, r.height), content, style);
                GUI.Label(new Rect(r.x + o, r.y + o * 1.6f, r.width, r.height), content, style);
                style.normal.textColor = new Color(w.Color.r, w.Color.g, w.Color.b, alpha);
                GUI.Label(r, content, style);
                GUI.color = oldC;
                GUI.matrix = oldM;
            }
        }
    }

    /// <summary>A short-lived bit of debris: moves, spins, grows or shrinks, then disappears.</summary>
    public class Bit : MonoBehaviour
    {
        public Vector3 Velocity, Spin;
        public float Gravity = 9.8f, Life = 0.4f, Grow = 1f;
        float age;
        Vector3 startScale;

        void Start() => startScale = transform.localScale;

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            Velocity += Vector3.down * Gravity * dt;
            transform.position += Velocity * dt;
            transform.Rotate(Spin * dt, Space.World);
            float k = age / Life;
            float size = k < 0.3f ? Mathf.Lerp(1f, Grow, k / 0.3f) : Mathf.Lerp(Grow, 0f, (k - 0.3f) / 0.7f);
            transform.localScale = startScale * Mathf.Max(0f, size);
            if (age >= Life) Destroy(gameObject);
        }
    }
}
