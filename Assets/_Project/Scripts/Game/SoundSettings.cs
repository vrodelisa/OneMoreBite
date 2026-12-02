using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Volumes from the «Настройки звука» plaque (master, music, ambience, effects), 0..1, kept between launches in
    /// PlayerPrefs — independent of the single save slot. Changes apply at once: master drives the AudioListener;
    /// music / ambience / effects are read by the audio sources (sound itself arrives with the sound stage).
    /// </summary>
    public static class SoundSettings
    {
        public enum Channel { Master, Music, Ambience, Effects }
        static readonly string[] Keys = { "omb_vol_master", "omb_vol_music", "omb_vol_ambience", "omb_vol_effects" };
        static readonly float[] Defaults = { 1f, 0.6f, 0.8f, 0.9f };

        public static float Get(Channel c) => PlayerPrefs.GetFloat(Keys[(int)c], Defaults[(int)c]);

        public static void Set(Channel c, float v)
        {
            v = Mathf.Clamp01(v);
            if (Mathf.Abs(v - Get(c)) < 0.0005f) return;
            PlayerPrefs.SetFloat(Keys[(int)c], v);   // written to disk when the settings plaque closes (and on quit)
            Apply();
        }

        public static void Apply() => AudioListener.volume = Get(Channel.Master);
    }
}
