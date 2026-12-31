using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Every sound in the game, synthesized in code when the game starts (no audio files):
    /// splashes, plops, whooshes, reel clicks, bonks, clangs, coins, footsteps, little jingles,
    /// plus a looping lake ambience with the odd bird. World sounds are 3D, menu sounds are 2D.
    /// </summary>
    public static class Sfx
    {
        public enum S
        {
            Splash, BigSplash, Plop, Bite, Whoosh, HeavyWhoosh, ReelClick, LineSnap, Yoink, Perfect,
            Bonk, Thud, Clang, Oof, Stagger, Flop, Step, Coin, Death, Blip, Buy, Nope, LevelUp, Eat, Roll
        }

        const int Rate = 22050;
        static readonly Dictionary<S, AudioClip[]> clips = new Dictionary<S, AudioClip[]>();
        static readonly List<AudioSource> pool = new List<AudioSource>();
        static Transform root;
        static int next;
        static System.Random rng = new System.Random(1234);
        public static float Volume = 0.8f;

        /// <summary>Builds the clips and the ambience. Called once by GameBootstrap.</summary>
        public static void Init()
        {
            if (root != null) return;
            root = new GameObject("Sfx").transform;
            UnityEngine.Object.DontDestroyOnLoad(root.gameObject);
            for (int i = 0; i < 16; i++)
            {
                var src = new GameObject("Voice").AddComponent<AudioSource>();
                src.transform.SetParent(root, false);
                src.playOnAwake = false;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 4f;
                src.maxDistance = 45f;
                src.dopplerLevel = 0f;
                pool.Add(src);
            }
            Build();
            root.gameObject.AddComponent<Ambience>();
        }

        /// <summary>A sound at a place in the world (3D).</summary>
        public static void At(S s, Vector3 pos, float vol = 1f, float pitch = 1f)
        {
            var src = Voice(s, vol, pitch);
            if (src == null) return;
            src.spatialBlend = 0.85f;
            src.transform.position = pos;
            src.Play();
        }

        /// <summary>A sound with no place (menus, your own pickups).</summary>
        public static void Ui(S s, float vol = 1f, float pitch = 1f)
        {
            var src = Voice(s, vol, pitch);
            if (src == null) return;
            src.spatialBlend = 0f;
            src.Play();
        }

        static AudioSource Voice(S s, float vol, float pitch)
        {
            if (root == null) Init();
            if (!clips.TryGetValue(s, out var set) || set.Length == 0) return null;
            // Take a free voice, or steal the oldest one.
            AudioSource src = null;
            for (int i = 0; i < pool.Count; i++)
            {
                var p = pool[(next + i) % pool.Count];
                if (!p.isPlaying) { src = p; next = (next + i + 1) % pool.Count; break; }
            }
            if (src == null) { src = pool[next]; next = (next + 1) % pool.Count; }
            src.clip = set[rng.Next(set.Length)];
            src.volume = Mathf.Clamp01(vol * Volume);
            // A little random pitch so repeats don't sound robotic.
            src.pitch = pitch * (0.94f + (float)rng.NextDouble() * 0.12f);
            return src;
        }

        // ---------------------------------------------------------------- synthesis

        static float Rand() => (float)(rng.NextDouble() * 2.0 - 1.0);

        static AudioClip Make(string name, float seconds, Func<float, float> f)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) { data[i] = f(i / (float)Rate); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
            float g = 0.9f / peak;
            // Normalise and fade the last 5 ms so nothing clicks.
            int fade = Mathf.Min(n, Rate / 200);
            for (int i = 0; i < n; i++) data[i] *= g * (i > n - fade ? (n - i) / (float)fade : 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A seamless loop: renders a little extra and crossfades it over the start.</summary>
        static AudioClip MakeLoop(string name, float seconds, Func<float, float> f)
        {
            int n = Mathf.RoundToInt(seconds * Rate), m = Rate / 2;
            var raw = new float[n + m];
            for (int i = 0; i < raw.Length; i++) raw[i] = f(i / (float)Rate);
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                float k = i < m ? i / (float)m : 1f;
                data[i] = i < m ? raw[i] * k + raw[n + i] * (1f - k) : raw[i];
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (int i = 0; i < n; i++) data[i] *= 0.9f / peak;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static void Add(S s, params AudioClip[] set) => clips[s] = set;

        /// <summary>One-pole low-pass filter state, for shaping noise.</summary>
        class Lp
        {
            float y;
            public float Run(float x, float cutoff)
            {
                float a = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(10f, cutoff) / Rate);
                y += a * (x - y);
                return y;
            }
        }

        static float Env(float t, float attack, float decay) => t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);

        static void Build()
        {
            // Splashes: a burst of low-passed noise with bubbly blips riding on it.
            AudioClip SplashClip(string n, float len, float bright, float bubbles, int seed)
            {
                rng = new System.Random(seed);
                var lp = new Lp(); var lp2 = new Lp();
                float bub = 0f, bubF = 0f, bubT = 0f;
                return Make(n, len, t =>
                {
                    float noise = lp.Run(Rand(), bright * (1f - t / len * 0.7f));
                    float body = lp2.Run(Rand(), 300f) * 2.5f;
                    if (t > bubT) { bubT = t + 0.02f + (float)rng.NextDouble() * 0.06f; bubF = 400f + (float)rng.NextDouble() * 900f; bub = 1f; }
                    bub *= 0.9993f;
                    float b = Mathf.Sin(t * bubF * Mathf.PI * 2f * (1f + bub * 0.5f)) * bub * bubbles;
                    return (noise * 1.6f + body) * Env(t, 0.008f, len * 0.3f) + b * Env(t, 0.03f, len * 0.5f) * 0.35f;
                });
            }
            Add(S.Splash, SplashClip("splash1", 0.7f, 2600f, 1f, 11), SplashClip("splash2", 0.7f, 2200f, 1f, 12));
            Add(S.BigSplash, SplashClip("bigsplash1", 1.3f, 1800f, 1.4f, 13), SplashClip("bigsplash2", 1.3f, 1500f, 1.4f, 14));

            // Plop: a bobber hitting the water, a quick falling "bloop".
            Add(S.Plop, Make("plop", 0.25f, t => Mathf.Sin(2f * Mathf.PI * (700f * t - 1400f * t * t)) * Env(t, 0.002f, 0.06f)));
            // Bite: two quick bloops, the float bobbing under.
            Add(S.Bite, Make("bite", 0.45f, t =>
            {
                float a = Mathf.Sin(2f * Mathf.PI * (520f * t - 900f * t * t)) * Env(t, 0.002f, 0.05f);
                float t2 = t - 0.16f;
                float b = t2 > 0 ? Mathf.Sin(2f * Mathf.PI * (420f * t2 - 700f * t2 * t2)) * Env(t2, 0.002f, 0.07f) : 0f;
                return a + b;
            }));

            // Whooshes: band of noise that sweeps up then down.
            AudioClip WhooshClip(string n, float len, float lo, float hi, int seed)
            {
                rng = new System.Random(seed);
                var lp = new Lp(); var hp = new Lp();
                return Make(n, len, t =>
                {
                    float k = Mathf.Sin(Mathf.PI * t / len);
                    float x = Rand();
                    float low = lp.Run(x, lo + (hi - lo) * k);
                    float band = low - hp.Run(low, lo * 0.5f);
                    return band * k * k;
                });
            }
            Add(S.Whoosh, WhooshClip("whoosh1", 0.28f, 600f, 3200f, 21), WhooshClip("whoosh2", 0.3f, 500f, 2800f, 22));
            Add(S.HeavyWhoosh, WhooshClip("heavywhoosh", 0.5f, 250f, 1600f, 23));
            Add(S.Roll, WhooshClip("roll", 0.4f, 200f, 900f, 24));

            // Reel click: a tiny ratchet tick.
            Add(S.ReelClick, Make("reelclick", 0.03f, t => (Mathf.Sin(2f * Mathf.PI * 3200f * t) * 0.6f + Rand() * 0.4f) * Env(t, 0.0005f, 0.006f)));
            // Line snap: a sharp crack and a twang that falls in pitch.
            Add(S.LineSnap, Make("snap", 0.6f, t => Rand() * Env(t, 0.001f, 0.015f) + Mathf.Sin(2f * Mathf.PI * (900f * t - 500f * t * t)) * Env(t, 0.003f, 0.2f) * 0.6f));
            // Yoink: a slide whistle going up.
            Add(S.Yoink, Make("yoink", 0.45f, t => Mathf.Sin(2f * Mathf.PI * (400f * t + 1800f * t * t)) * Env(t, 0.02f, 0.25f)));
            // Perfect: a bright little three-note arpeggio.
            Add(S.Perfect, Make("perfect", 0.6f, t =>
            {
                float s = 0f;
                float[] notes = { 1046.5f, 1318.5f, 1568f };
                for (int i = 0; i < 3; i++)
                {
                    float u = t - i * 0.07f;
                    if (u > 0) s += (Mathf.Sin(2f * Mathf.PI * notes[i] * u) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[i] * u)) * Env(u, 0.003f, 0.18f);
                }
                return s;
            }));

            // Hits: a pitched thump with a click on top; heavy is lower and longer.
            AudioClip Hit(string n, float f0, float len, int seed)
            {
                rng = new System.Random(seed);
                var lp = new Lp();
                float ph = 0f;
                return Make(n, len, t =>
                {
                    ph += f0 * (0.45f + 0.55f * Mathf.Exp(-t * 14f)) / Rate;      // pitch drops, never below 45%
                    float thump = Mathf.Sin(2f * Mathf.PI * ph) * Env(t, 0.002f, len * 0.3f);
                    float click = lp.Run(Rand(), 4000f) * Env(t, 0.0005f, 0.012f);
                    return thump + click * 1.5f;
                });
            }
            Add(S.Bonk, Hit("bonk1", 320f, 0.22f, 31), Hit("bonk2", 360f, 0.22f, 32), Hit("bonk3", 290f, 0.22f, 33));
            Add(S.Thud, Hit("thud1", 120f, 0.45f, 34), Hit("thud2", 105f, 0.45f, 35));
            // Clang: metal on metal, inharmonic partials.
            Add(S.Clang, Make("clang", 0.7f, t =>
            {
                float[] p = { 523f, 1187f, 1754f, 2632f, 3410f };
                float s = 0f;
                for (int i = 0; i < p.Length; i++) s += Mathf.Sin(2f * Mathf.PI * p[i] * t) * Env(t, 0.001f, 0.25f / (1f + i * 0.6f)) / (1f + i * 0.4f);
                return s + Rand() * Env(t, 0.0005f, 0.01f);
            }));
            // Oof: a short grunt, a buzzy tone through a moving "mouth" filter.
            {
                var lp = new Lp();
                float ph = 0f;
                Add(S.Oof, Make("oof", 0.32f, t =>
                {
                    float f = 170f - 90f * t;
                    ph += f / Rate;
                    float saw = (ph % 1f) * 2f - 1f;
                    return lp.Run(saw, 900f - 1500f * t) * Env(t, 0.015f, 0.12f);
                }));
            }
            // Stagger: a wobbly descending "bwoing".
            {
                float ph = 0f;
                Add(S.Stagger, Make("stagger", 0.7f, t =>
                {
                    ph += (430f - 220f * t + 70f * Mathf.Sin(t * 38f)) / Rate;   // always positive
                    return Mathf.Sin(2f * Mathf.PI * ph) * Env(t, 0.005f, 0.3f);
                }));
            }
            // Flop: a wet slap of a fish on the ground.
            {
                rng = new System.Random(41); var lp = new Lp();
                Add(S.Flop, Make("flop", 0.18f, t => lp.Run(Rand(), 1400f) * Env(t, 0.002f, 0.035f) * 2f + Mathf.Sin(2f * Mathf.PI * 180f * t) * Env(t, 0.002f, 0.04f)));
            }
            // Footsteps on grass and gravel: soft short noise.
            AudioClip StepClip(string n, int seed, float cut)
            {
                rng = new System.Random(seed); var lp = new Lp();
                return Make(n, 0.12f, t => lp.Run(Rand(), cut) * Env(t, 0.004f, 0.03f));
            }
            Add(S.Step, StepClip("step1", 51, 1800f), StepClip("step2", 52, 2200f), StepClip("step3", 53, 1500f), StepClip("step4", 54, 2600f));
            // Coin: two bright dings.
            Add(S.Coin, Make("coin", 0.4f, t =>
            {
                float a = Mathf.Sin(2f * Mathf.PI * 1975f * t) * Env(t, 0.001f, 0.06f);
                float u = t - 0.07f;
                float b = u > 0 ? Mathf.Sin(2f * Mathf.PI * 2637f * u) * Env(u, 0.001f, 0.15f) : 0f;
                return a * 0.7f + b;
            }));
            // Death: the sad trombone, "wah wah wah waaah".
            {
                float ph = 0f; var lp = new Lp();
                float[] notes = { 233f, 220f, 207.6f, 196f };
                Add(S.Death, Make("death", 2.2f, t =>
                {
                    int i = Mathf.Min(3, (int)(t / 0.42f));
                    float u = t - i * 0.42f;
                    float f = notes[i] * (i == 3 ? 1f + 0.02f * Mathf.Sin(u * 30f) : 1f);
                    ph += f / Rate;
                    float saw = (ph % 1f) * 2f - 1f;
                    float env = i < 3 ? Env(u, 0.03f, 0.25f) : Env(u, 0.03f, 0.7f);
                    return lp.Run(saw, 600f + 1400f * env) * env;
                }));
            }
            // Menu sounds.
            Add(S.Blip, Make("blip", 0.06f, t => (Mathf.Sin(2f * Mathf.PI * 1200f * t) > 0 ? 1f : -1f) * Env(t, 0.001f, 0.02f) * 0.5f));
            Add(S.Buy, Make("buy", 0.35f, t =>
            {
                float a = Mathf.Sin(2f * Mathf.PI * 784f * t) * Env(t, 0.002f, 0.08f);
                float u = t - 0.09f;
                float b = u > 0 ? Mathf.Sin(2f * Mathf.PI * 1175f * u) * Env(u, 0.002f, 0.15f) : 0f;
                return a + b;
            }));
            Add(S.Nope, Make("nope", 0.25f, t => ((t * 150f % 1f) * 2f - 1f) * Env(t, 0.005f, 0.09f) * 0.6f));
            Add(S.LevelUp, Make("levelup", 0.9f, t =>
            {
                float[] notes = { 523f, 659f, 784f, 1046f };
                float s = 0f;
                for (int i = 0; i < 4; i++)
                {
                    float u = t - i * 0.1f;
                    if (u > 0) s += Mathf.Sin(2f * Mathf.PI * notes[i] * u) * Env(u, 0.004f, 0.25f);
                }
                return s;
            }));
            // Eat: three munches.
            {
                rng = new System.Random(61); var lp = new Lp();
                Add(S.Eat, Make("eat", 0.7f, t =>
                {
                    float u = t % 0.22f;
                    return lp.Run(Rand(), 1200f) * Env(u, 0.004f, 0.04f) * 1.5f;
                }));
            }
            rng = new System.Random(99);
        }

        /// <summary>Lapping water on the shore and the odd bird, so the world is never silent.</summary>
        class Ambience : MonoBehaviour
        {
            AudioSource water;
            AudioClip[] birds;
            float nextBird = 3f;

            void Start()
            {
                water = gameObject.AddComponent<AudioSource>();
                water.loop = true;
                water.spatialBlend = 0f;
                water.volume = 0.22f * Volume;
                var r = new System.Random(77);
                var lp = new Lp(); var lpb = new Lp(); var lp2 = new Lp(); var lp2b = new Lp();
                const float len = 8f;
                // Brown-ish noise, gently swelling like small waves (period divides the loop, so it is seamless).
                water.clip = MakeLoop("lake", len, t =>
                {
                    float x = (float)(r.NextDouble() * 2.0 - 1.0);
                    // Small waves lap every two seconds, each a quick wash that drains away; a slower swell on top.
                    float lap = Mathf.Repeat(t, 2f);
                    float wash = lap < 0.35f ? lap / 0.35f : Mathf.Exp(-(lap - 0.35f) / 0.6f);
                    float swell = 0.6f + 0.4f * Mathf.Sin(t / len * Mathf.PI * 2f * 2f);
                    float hiss = lpb.Run(lp.Run(x, 350f + 1400f * wash), 350f + 1400f * wash);   // two-pole: soft, not static
                    float rumble = lp2b.Run(lp2.Run(x, 90f), 90f);
                    return (hiss * (0.25f + wash) * 3f + rumble * 6f) * swell;
                });
                water.Play();

                birds = new AudioClip[3];
                for (int b = 0; b < birds.Length; b++)
                {
                    float f0 = 2600f + b * 500f, chirps = 2 + b;
                    birds[b] = Make("bird" + b, 0.15f * chirps + 0.1f, t =>
                    {
                        float u = t % 0.15f;
                        int i = (int)(t / 0.15f);
                        if (i >= chirps) return 0f;
                        return Mathf.Sin(2f * Mathf.PI * (f0 * u + 9000f * u * u * (b % 2 == 0 ? 1f : -0.6f))) * Env(u, 0.005f, 0.03f);
                    });
                }
            }

            void Update()
            {
                if (water != null) water.volume = 0.22f * Volume;
                nextBird -= Time.unscaledDeltaTime;
                if (nextBird > 0f || birds == null) return;
                nextBird = UnityEngine.Random.Range(4f, 11f);
                var cam = Camera.main;
                if (cam == null) return;
                // A bird somewhere off in the trees behind the shore.
                var pos = cam.transform.position + new Vector3(UnityEngine.Random.Range(-25f, 25f), 6f, UnityEngine.Random.Range(-20f, -8f));
                var src = Voice(S.Plop, 0.25f, 1f);
                if (src == null) return;
                src.clip = birds[UnityEngine.Random.Range(0, birds.Length)];
                src.spatialBlend = 0.9f;
                src.transform.position = pos;
                src.Play();
            }
        }
    }
}
