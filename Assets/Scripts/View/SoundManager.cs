using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// 효과음 재생. 외부 에셋 없이 파형을 코드로 생성한다 (프로젝트의 코드 부트스트랩 원칙).
    /// 온/오프 설정은 PlayerPrefs에 저장되어 세이브 초기화와 무관하게 유지된다.
    /// </summary>
    public sealed class SoundManager : MonoBehaviour
    {
        const string PrefKey = "zbd_sound_on";
        const int SampleRate = 44100;

        public static SoundManager Instance { get; private set; }

        public bool SoundOn { get; private set; }

        AudioSource _source;
        AudioClip _fire;
        AudioClip _wallHit;
        AudioClip _delivery;
        AudioClip _breach;
        AudioClip _buy;

        public static SoundManager Create()
        {
            var go = new GameObject("SoundManager");
            var sm = go.AddComponent<SoundManager>();
            Instance = sm;

            sm._source = go.AddComponent<AudioSource>();
            sm._source.playOnAwake = false;
            sm.SoundOn = PlayerPrefs.GetInt(PrefKey, 1) != 0;

            sm._fire = Tone("Fire", 880f, 0.06f, sweep: -300f);
            sm._wallHit = Noise("WallHit", 0.12f);
            sm._delivery = Tone("Delivery", 523f, 0.16f, sweep: 500f);
            sm._breach = Tone("Breach", 130f, 0.6f, sweep: -60f);
            sm._buy = Tone("Buy", 1320f, 0.04f);
            return sm;
        }

        public void SetSoundOn(bool on)
        {
            SoundOn = on;
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void PlayFire() => Play(_fire, 0.25f);
        public void PlayWallHit() => Play(_wallHit, 0.5f);
        public void PlayDelivery() => Play(_delivery, 0.6f);
        public void PlayBreach() => Play(_breach, 0.9f);
        public void PlayBuy() => Play(_buy, 0.4f);

        void Play(AudioClip clip, float volume)
        {
            if (!SoundOn) return;
            _source.PlayOneShot(clip, volume);
        }

        /// <summary>지수 감쇠 사인 톤. sweep = 재생 동안의 주파수 변화량(Hz).</summary>
        static AudioClip Tone(string name, float freq, float seconds, float sweep = 0f)
        {
            int samples = (int)(SampleRate * seconds);
            var data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float f = freq + sweep * t;
                phase += 2f * Mathf.PI * f / SampleRate;
                data[i] = Mathf.Sin(phase) * Mathf.Exp(-5f * t);
            }
            return MakeClip(name, data);
        }

        /// <summary>지수 감쇠 노이즈 (타격음).</summary>
        static AudioClip Noise(string name, float seconds)
        {
            int samples = (int)(SampleRate * seconds);
            var data = new float[samples];
            uint rng = 0x9E3779B9;
            for (int i = 0; i < samples; i++)
            {
                rng ^= rng << 13;
                rng ^= rng >> 17;
                rng ^= rng << 5;
                float t = i / (float)samples;
                data[i] = ((rng / (float)uint.MaxValue) * 2f - 1f) * Mathf.Exp(-6f * t);
            }
            return MakeClip(name, data);
        }

        static AudioClip MakeClip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
