using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// TEMPORARY sound effects synthesised in code (the sound stage will replace them with recorded ones):
    /// the crash of a falling tree and the big splash of the willow falling into its lake.
    /// Volume = master (AudioListener) × effects channel of the «Настройки звука» plaque.
    /// </summary>
    public static class Sfx
    {
        static AudioClip splash, thud;
        static AudioSource source;

        static AudioSource Source
        {
            get
            {
                if (source != null) return source;
                var go = new GameObject("Sfx");
                Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0.35f;
                return source;
            }
        }

        public static void PlaySplash(Vector3 at) => Play(splash ??= MakeSplash(), at, 1f);
        public static void PlayThud(Vector3 at) => Play(thud ??= MakeThud(), at, 0.9f);

        static void Play(AudioClip clip, Vector3 at, float vol)
        {
            var s = Source;
            s.transform.position = at;
            s.PlayOneShot(clip, vol * SoundSettings.Get(SoundSettings.Channel.Effects));
        }

        const int Rate = 44100;

        /// <summary>Heavy splash: a low whump, a burst of noisy spray falling away, then bubbling drops.</summary>
        static AudioClip MakeSplash()
        {
            int n = Rate * 3;
            var d = new float[n];
            var rnd = new System.Random(7);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rnd.NextDouble() * 2 - 1);
                // spray: noise through a falling low-pass, strong at first
                float cut = Mathf.Lerp(0.55f, 0.06f, Mathf.Clamp01(t / 1.4f));
                lp += (noise - lp) * cut;
                lp2 += (lp - lp2) * 0.5f;
                float spray = lp2 * Mathf.Exp(-t * 2.2f) * Mathf.Clamp01(t / 0.015f);
                // whump: low thump of the trunk hitting the water
                float whump = Mathf.Sin(2 * Mathf.PI * (55f - 25f * t) * t) * Mathf.Exp(-t * 7f) * 0.9f;
                // bubbles / falling drops: short rising chirps
                float drops = 0f;
                for (int k = 0; k < 14; k++)
                {
                    float st = 0.25f + k * 0.15f + (k * 37 % 11) * 0.013f;
                    float u = t - st;
                    if (u < 0f || u > 0.06f) continue;
                    float f = 600f + (k * 53 % 9) * 120f + u * 6000f;
                    drops += Mathf.Sin(2 * Mathf.PI * f * u) * Mathf.Exp(-u * 70f) * 0.25f * Mathf.Exp(-st * 0.8f);
                }
                d[i] = Mathf.Clamp(spray * 1.6f + whump + drops, -1f, 1f);
            }
            var clip = AudioClip.Create("splash_tmp", n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        /// <summary>Tree hitting the ground: cracking branches over a deep thud.</summary>
        static AudioClip MakeThud()
        {
            int n = Rate * 2;
            var d = new float[n];
            var rnd = new System.Random(3);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rnd.NextDouble() * 2 - 1);
                lp += (noise - lp) * 0.12f;
                float body = Mathf.Sin(2 * Mathf.PI * (48f - 16f * t) * t) * Mathf.Exp(-t * 5f);
                float rustle = lp * Mathf.Exp(-t * 2.5f) * 0.8f;
                float crack = (rnd.NextDouble() < 0.0025 * Mathf.Exp(-t * 3f)) ? noise : 0f;
                d[i] = Mathf.Clamp(body + rustle + crack * 0.6f, -1f, 1f);
            }
            var clip = AudioClip.Create("thud_tmp", n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}
