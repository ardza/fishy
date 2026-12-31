using UnityEngine;

namespace Fishy
{
    /// <summary>Player options, kept between sessions: volume, camera speed, invert Y and rumble.</summary>
    public static class Settings
    {
        const string Key = "fishy.settings.";

        /// <summary>0..10</summary>
        public static int Volume { get; private set; } = 8;
        /// <summary>1..10, 5 is the default speed.</summary>
        public static int CameraSpeed { get; private set; } = 5;
        /// <summary>Music volume, 0..10 (on top of the main volume).</summary>
        public static int Music { get; private set; } = 6;
        public static bool InvertY { get; private set; }
        public static bool Rumble { get; private set; } = true;

        /// <summary>Multiplier for camera turning: 0.4x at 1, 1x at 5, 2x at 10.</summary>
        public static float LookScale => CameraSpeed <= 5 ? Mathf.Lerp(0.4f, 1f, (CameraSpeed - 1) / 4f) : Mathf.Lerp(1f, 2f, (CameraSpeed - 5) / 5f);

        static bool loaded;

        public static void Load()
        {
            Volume = Mathf.Clamp(PlayerPrefs.GetInt(Key + "volume", 8), 0, 10);
            CameraSpeed = Mathf.Clamp(PlayerPrefs.GetInt(Key + "camera", 5), 1, 10);
            Music = Mathf.Clamp(PlayerPrefs.GetInt(Key + "music", 6), 0, 10);
            InvertY = PlayerPrefs.GetInt(Key + "invertY", 0) == 1;
            Rumble = PlayerPrefs.GetInt(Key + "rumble", 1) == 1;
            loaded = true;
            Apply();
        }

        public static void EnsureLoaded() { if (!loaded) Load(); }

        public static void SetVolume(int v) { Volume = Mathf.Clamp(v, 0, 10); Save(); }
        public static void SetMusic(int v) { Music = Mathf.Clamp(v, 0, 10); Save(); }
        public static void SetCameraSpeed(int v) { CameraSpeed = Mathf.Clamp(v, 1, 10); Save(); }
        public static void SetInvertY(bool on) { InvertY = on; Save(); }
        public static void SetRumble(bool on) { Rumble = on; if (!on) GameInput.StopRumble(); Save(); }

        static void Save()
        {
            PlayerPrefs.SetInt(Key + "volume", Volume);
            PlayerPrefs.SetInt(Key + "camera", CameraSpeed);
            PlayerPrefs.SetInt(Key + "music", Music);
            PlayerPrefs.SetInt(Key + "invertY", InvertY ? 1 : 0);
            PlayerPrefs.SetInt(Key + "rumble", Rumble ? 1 : 0);
            PlayerPrefs.Save();
            Apply();
        }

        static void Apply()
        {
            // A gentle curve so the low steps are still audible.
            float v = Volume / 10f;
            AudioListener.volume = v * v;
        }
    }
}
