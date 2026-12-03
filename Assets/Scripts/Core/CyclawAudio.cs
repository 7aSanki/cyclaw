using UnityEngine;

namespace Cyclaw
{
    /// <summary>
    /// Procedural WebAudio-style sound synthesizer so Cyclaw ships with rich, crisp SFX
    /// (bike bell, police whistle, brake squeal, ticket stamp, safety chime, fanfare, ambient city).
    /// </summary>
    public class CyclawAudio : MonoBehaviour
    {
        public static CyclawAudio Instance { get; private set; }

        private AudioSource _sfxSource;
        private AudioSource _ambientSource;
        private AudioSource _pedalSource;

        private AudioClip _bellClip;
        private AudioClip _whistleClip;
        private AudioClip _ticketStampClip;
        private AudioClip _safeChimeClip;
        private AudioClip _brakeClip;
        private AudioClip _pedalTickClip;
        private AudioClip _stageClearClip;
        private AudioClip _bustedClip;
        private AudioClip _upgradeClip;
        private AudioClip _phoneBuzzClip;
        private AudioClip _ambientClip;

        private const int SampleRate = 44100;
        private float _lastBrakeSoundTime;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.volume = 0.72f;

            _pedalSource = gameObject.AddComponent<AudioSource>();
            _pedalSource.playOnAwake = false;
            _pedalSource.volume = 0.25f;

            _ambientSource = gameObject.AddComponent<AudioSource>();
            _ambientSource.loop = true;
            _ambientSource.volume = 0.14f;

            SynthesizeAllClips();

            _ambientSource.clip = _ambientClip;
            _ambientSource.Play();
        }

        private void SynthesizeAllClips()
        {
            _bellClip = MakeBicycleBell();
            _whistleClip = MakePoliceWhistle();
            _ticketStampClip = MakeTicketStamp();
            _safeChimeClip = MakeChord(new[] { 659.25f, 880f, 1046.5f }, 0.28f, 0.35f);
            _brakeClip = MakeBrakeSqueal();
            _pedalTickClip = MakeClick(190f, 0.04f);
            _stageClearClip = MakeArpeggio(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.11f, 0.4f);
            _bustedClip = MakeArpeggio(new[] { 392f, 349.23f, 311.13f, 261.63f }, 0.15f, 0.45f);
            _upgradeClip = MakeArpeggio(new[] { 587.33f, 783.99f, 1174.66f }, 0.08f, 0.35f);
            _phoneBuzzClip = MakePhoneBuzz();
            _ambientClip = MakeCityBreeze();
        }

        public void PlayBell() => PlayOneShot(_bellClip, 0.85f, Random.Range(0.97f, 1.04f));
        public void PlayViolationWhistle()
        {
            PlayOneShot(_whistleClip, 0.8f, 1f);
            PlayOneShot(_ticketStampClip, 0.75f, 1f);
        }
        public void PlaySafeChime() => PlayOneShot(_safeChimeClip, 0.65f, Random.Range(0.98f, 1.05f));
        public void PlayPedalTick(float speedRatio)
        {
            if (_pedalSource != null && _pedalTickClip != null)
            {
                _pedalSource.pitch = Mathf.Lerp(0.85f, 1.35f, speedRatio);
                _pedalSource.PlayOneShot(_pedalTickClip, 0.35f);
            }
        }
        public void PlayBrakeSqueal()
        {
            if (Time.time - _lastBrakeSoundTime < 0.45f) return;
            _lastBrakeSoundTime = Time.time;
            PlayOneShot(_brakeClip, 0.38f, Random.Range(0.95f, 1.08f));
        }
        public void PlayStageClear() => PlayOneShot(_stageClearClip, 0.85f, 1f);
        public void PlayBusted() => PlayOneShot(_bustedClip, 0.85f, 1f);
        public void PlayUpgrade() => PlayOneShot(_upgradeClip, 0.75f, 1f);
        public void PlayPhoneBuzz() => PlayOneShot(_phoneBuzzClip, 0.55f, 1f);

        private void PlayOneShot(AudioClip clip, float vol, float pitch)
        {
            if (_sfxSource == null || clip == null) return;
            _sfxSource.pitch = pitch;
            _sfxSource.PlayOneShot(clip, vol);
        }

        private static AudioClip MakeBicycleBell()
        {
            float dur = 0.55f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env1 = Mathf.Exp(-t * 9f);
                float env2 = t > 0.14f ? Mathf.Exp(-(t - 0.14f) * 8.5f) : 0f;
                float s1 = Mathf.Sin(2f * Mathf.PI * 2240f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 4490f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 6710f * t);
                data[i] = Mathf.Clamp((env1 + env2 * 0.9f) * s1 * 0.28f, -1f, 1f);
            }
            var clip = AudioClip.Create("SFX_BikeBell", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakePoliceWhistle()
        {
            float dur = 0.42f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float peaTrill = 1f + 0.045f * Mathf.Sin(2f * Mathf.PI * 38f * t);
                float freq = (t < 0.12f ? 2850f : 3150f) * peaTrill;
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.03f) * Mathf.PI * 0.5f) * Mathf.Clamp01((dur - t) / 0.06f);
                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.2f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t);
                data[i] = wave * env * 0.26f;
            }
            var clip = AudioClip.Create("SFX_PoliceWhistle", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeTicketStamp()
        {
            float dur = 0.22f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            var rng = new System.Random(101);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 52f, t / dur) * t) * Mathf.Exp(-t * 22f);
                float slap = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 40f) * 0.35f;
                data[i] = Mathf.Clamp((thump + slap) * 0.7f, -1f, 1f);
            }
            var clip = AudioClip.Create("SFX_TicketStamp", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeBrakeSqueal()
        {
            float dur = 0.3f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            var rng = new System.Random(202);
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Sin((t / dur) * Mathf.PI);
                float squeal = Mathf.Sin(2f * Mathf.PI * (1450f + 120f * Mathf.Sin(t * 25f)) * t) * 0.16f;
                float grit = ((float)rng.NextDouble() * 2f - 1f) * 0.14f;
                data[i] = (squeal + grit) * env;
            }
            var clip = AudioClip.Create("SFX_Brake", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeClick(float freq, float dur)
        {
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-t * 70f) * 0.45f;
            }
            var clip = AudioClip.Create("SFX_Click", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeChord(float[] freqs, float dur, float vol)
        {
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 7.5f) * Mathf.Clamp01(t / 0.01f);
                float sum = 0f;
                for (int f = 0; f < freqs.Length; f++)
                    sum += Mathf.Sin(2f * Mathf.PI * freqs[f] * t);
                data[i] = (sum / freqs.Length) * env * vol;
            }
            var clip = AudioClip.Create("SFX_Chord", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeArpeggio(float[] notes, float stepDur, float vol)
        {
            float dur = notes.Length * stepDur + 0.25f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = Mathf.FloorToInt(n * stepDur * SampleRate);
                int noteLen = Mathf.FloorToInt((stepDur + 0.22f) * SampleRate);
                for (int i = 0; i < noteLen && start + i < len; i++)
                {
                    float t = i / (float)SampleRate;
                    float env = Mathf.Exp(-t * 8f) * Mathf.Clamp01(t / 0.008f);
                    data[start + i] += Mathf.Sin(2f * Mathf.PI * notes[n] * t) * env * vol * 0.6f;
                }
            }
            var clip = AudioClip.Create("SFX_Arp", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakePhoneBuzz()
        {
            float dur = 0.45f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                bool pulse = (t < 0.14f) || (t > 0.22f && t < 0.38f);
                data[i] = pulse ? Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.35f : 0f;
            }
            var clip = AudioClip.Create("SFX_PhoneBuzz", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeCityBreeze()
        {
            float dur = 3.0f;
            int len = Mathf.FloorToInt(SampleRate * dur);
            float[] data = new float[len];
            var rng = new System.Random(777);
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                lp = Mathf.Lerp(lp, white, 0.015f);
                float t = i / (float)SampleRate;
                float mod = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * (t / dur));
                data[i] = lp * mod * 0.35f;
            }
            var clip = AudioClip.Create("Amb_CityBreeze", len, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
