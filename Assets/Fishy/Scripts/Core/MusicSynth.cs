using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Writes the game's music in code, like the sound effects: an easy-going acoustic loop
    /// (plucked guitar, a whistled tune, soft bass, shaker) and a fight layer (kick, snare, driving bass)
    /// that sits on top of it. Both are the same length so they stay in step.
    /// </summary>
    public static class MusicSynth
    {
        public const int Rate = 22050;
        const float Bpm = 84f;
        const int Bars = 8;
        static float Beat => 60f / Bpm;
        public static int Length => Mathf.RoundToInt(Bars * 4 * Beat * Rate);

        // Chords, two bars each: G, Em, C, D. Bass root, then arpeggio notes (MIDI numbers).
        static readonly int[] Roots = { 43, 40, 48, 38 };
        static readonly int[][] Arps =
        {
            new[] { 55, 59, 62, 67 }, new[] { 52, 55, 59, 64 }, new[] { 48, 52, 55, 60 }, new[] { 50, 54, 57, 62 }
        };
        static readonly int[] ArpOrder = { 0, 2, 1, 3, 2, 1, 3, 2 };

        // The whistled tune: bar, beat, note, length in beats.
        static readonly float[,] Tune =
        {
            { 1, 2, 74, 1 }, { 1, 3, 71, 1 },
            { 2, 0, 71, 2 }, { 2, 2, 67, 2 },
            { 3, 0, 69, 1 }, { 3, 1, 71, 1 }, { 3, 2, 67, 2 },
            { 4, 0, 72, 2 }, { 4, 2, 71, 1 }, { 4, 3, 69, 1 },
            { 5, 0, 67, 3 },
            { 6, 0, 69, 1 }, { 6, 1, 71, 1 }, { 6, 2, 74, 2 },
            { 7, 0, 72, 2 }, { 7, 2, 69, 2 },
        };

        static float Hz(float midi) => 440f * Mathf.Pow(2f, (midi - 69f) / 12f);
        static int At(int bar, float beat) => Mathf.RoundToInt((bar * 4 + beat) * Beat * Rate);

        public static float[] Calm()
        {
            var b = new float[Length];
            var rng = new System.Random(11);
            for (int bar = 0; bar < Bars; bar++)
            {
                int chord = bar / 2;
                // Plucked guitar: eighth-note arpeggio, a touch of swing, softer off-beats.
                for (int e = 0; e < 8; e++)
                {
                    float beat = e * 0.5f + (e % 2 == 1 ? 0.06f : 0f);
                    int note = Arps[chord][ArpOrder[e]];
                    Pluck(b, At(bar, beat), Hz(note), 1.6f, e % 2 == 0 ? 0.32f : 0.22f, rng);
                }
                // Soft round bass on beats 1 and 3.
                Bass(b, At(bar, 0), Hz(Roots[chord]), Beat * 1.8f, 0.42f);
                Bass(b, At(bar, 2), Hz(Roots[chord] + (bar % 2 == 1 ? 7 : 0)), Beat * 1.8f, 0.34f);
                // Shaker on the off-beats.
                for (int e = 1; e < 8; e += 2) Noise(b, At(bar, e * 0.5f), 0.07f, 0.05f, 0.5f, rng);
            }
            for (int i = 0; i < Tune.GetLength(0); i++)
                Whistle(b, At((int)Tune[i, 0], Tune[i, 1]), Hz(Tune[i, 2]), Tune[i, 3] * Beat * 0.95f, 0.2f);
            Finish(b, 0.8f);
            return b;
        }

        public static float[] Fight()
        {
            var b = new float[Length];
            var rng = new System.Random(23);
            for (int bar = 0; bar < Bars; bar++)
            {
                int chord = bar / 2;
                for (int beat = 0; beat < 4; beat++)
                {
                    Kick(b, At(bar, beat), 0.9f);
                    if (beat % 2 == 1) Noise(b, At(bar, beat), 0.16f, 0.5f, 0.15f, rng);   // snare
                }
                if (bar % 2 == 1) Kick(b, At(bar, 3.5f), 0.6f);
                // Driving eighth-note bass, an octave jump on the last two.
                for (int e = 0; e < 8; e++)
                    Saw(b, At(bar, e * 0.5f), Hz(Roots[chord] + (e >= 6 ? 12 : 0)), Beat * 0.42f, 0.26f);
                // Closed hi-hat sixteenths, very quiet.
                for (int s = 0; s < 16; s++) Noise(b, At(bar, s * 0.25f), 0.03f, s % 4 == 2 ? 0.08f : 0.04f, 0.9f, rng);
            }
            Finish(b, 0.8f);
            return b;
        }

        // ---------- instruments (all wrap around the end, so the loop is seamless) ----------

        static void Add(float[] b, int i, float v) => b[((i % b.Length) + b.Length) % b.Length] += v;

        /// <summary>Karplus-Strong: a burst of noise in a short delay line that dulls as it loops, like a string.</summary>
        static void Pluck(float[] b, int start, float hz, float seconds, float amp, System.Random rng)
        {
            int p = Mathf.Max(2, Mathf.RoundToInt(Rate / hz));
            var line = new float[p];
            for (int i = 0; i < p; i++) line[i] = (float)(rng.NextDouble() * 2.0 - 1.0);
            // Soften the attack a little.
            for (int i = 1; i < p; i++) line[i] = 0.5f * (line[i] + line[i - 1]);
            int n = Mathf.RoundToInt(seconds * Rate);
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                float v = line[k];
                int next = (k + 1) % p;
                line[k] = 0.996f * 0.5f * (line[k] + line[next]);
                k = next;
                float fade = i > n - 400 ? (n - i) / 400f : 1f;
                Add(b, start + i, v * amp * fade);
            }
        }

        static void Bass(float[] b, int start, float hz, float seconds, float amp)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Min(1f, t * 60f) * Mathf.Exp(-t * 2.2f) * (i > n - 300 ? (n - i) / 300f : 1f);
                float ph = 2f * Mathf.PI * hz * t;
                Add(b, start + i, amp * env * (Mathf.Sin(ph) + 0.25f * Mathf.Sin(2f * ph)));
            }
        }

        static void Whistle(float[] b, int start, float hz, float seconds, float amp)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float vib = 1f + 0.006f * Mathf.Sin(2f * Mathf.PI * 5.5f * t) * Mathf.Min(1f, t * 3f);
                ph += 2f * Mathf.PI * hz * vib / Rate;
                float env = Mathf.Min(1f, t * 14f) * Mathf.Min(1f, (n - i) / (0.08f * Rate));
                Add(b, start + i, amp * env * (Mathf.Sin(ph) + 0.08f * Mathf.Sin(2f * ph)));
            }
        }

        static void Kick(float[] b, int start, float amp)
        {
            int n = Mathf.RoundToInt(0.28f * Rate);
            float ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                ph += 2f * Mathf.PI * (45f + 110f * Mathf.Exp(-t * 30f)) / Rate;
                Add(b, start + i, amp * Mathf.Exp(-t * 11f) * Mathf.Sin(ph));
            }
        }

        static void Saw(float[] b, int start, float hz, float seconds, float amp)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float raw = 2f * (t * hz - Mathf.Floor(t * hz + 0.5f));
                lp += (raw - lp) * 0.18f;    // muffled, so it growls instead of buzzing
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 4f) * (i > n - 200 ? (n - i) / 200f : 1f);
                Add(b, start + i, amp * env * lp);
            }
        }

        /// <summary>Noise burst. bright 0..1: 0 = dull thump, 1 = hiss.</summary>
        static void Noise(float[] b, int start, float seconds, float amp, float bright, System.Random rng)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            float lp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (w - lp) * 0.3f;
                float hp = w - lp;
                float v = Mathf.Lerp(lp, hp, bright);
                prev = v;
                Add(b, start + i, amp * Mathf.Exp(-t / (seconds * 0.35f)) * v);
            }
        }

        static void Finish(float[] b, float peak)
        {
            float max = 1e-6f;
            for (int i = 0; i < b.Length; i++) max = Mathf.Max(max, Mathf.Abs(b[i]));
            float k = peak / max;
            for (int i = 0; i < b.Length; i++) b[i] *= k;
        }
    }
}
