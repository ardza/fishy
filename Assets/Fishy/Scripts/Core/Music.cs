using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Plays the music: the calm loop all the time, with the fight layer fading in while a fish is
    /// fighting near you. Made at startup by MusicSynth, so there are no audio files.
    /// </summary>
    public class Music : MonoBehaviour
    {
        AudioSource calm, fight;
        float fightMix;
        PlayerController player;

        public static void Begin()
        {
            if (FindAnyObjectByType<Music>() == null) new GameObject("Music").AddComponent<Music>();
        }

        void Awake()
        {
            calm = Source("Calm", MusicSynth.Calm());
            fight = Source("Fight", MusicSynth.Fight());
            fight.volume = 0f;
            double at = AudioSettings.dspTime + 0.2;
            calm.PlayScheduled(at);
            fight.PlayScheduled(at);   // same start, same length: they stay in step
        }

        AudioSource Source(string name, float[] data)
        {
            var clip = AudioClip.Create("Music " + name, data.Length, 1, MusicSynth.Rate, false);
            clip.SetData(data, 0);
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip;
            a.loop = true;
            a.spatialBlend = 0f;
            a.playOnAwake = false;
            a.ignoreListenerPause = true;
            return a;
        }

        void Update()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();
            bool fighting = false;
            if (player != null)
                foreach (var f in Fish.All)
                    if (f != null && f.IsFighting && Vector3.Distance(f.transform.position, player.transform.position) < 18f) { fighting = true; break; }
            fightMix = Mathf.MoveTowards(fightMix, fighting ? 1f : 0f, Time.unscaledDeltaTime * (fighting ? 1.2f : 0.35f));
            float v = Settings.Music / 10f * 0.4f;
            calm.volume = v * (1f - 0.35f * fightMix);
            fight.volume = v * fightMix;
        }
    }
}
