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

        // Ride loops, music and world one-shots
        private AudioSource _rollSource, _freewheelSource, _musicSource;
        private AudioClip _rollClip, _freewheelClip, _engineClip, _hornClip, _thudClip, _crashClip, _yelpClip, _meowClip, _sirenClip, _clickClip, _countClip, _goClip, _musicClip, _cricketClip;
        private float _musicTarget, _musicPitch = 1f;

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat("Cyclaw_VolSfx", 0.8f);
            set { PlayerPrefs.SetFloat("Cyclaw_VolSfx", Mathf.Clamp01(value)); Instance?.ApplyVolumes(); }
        }
        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat("Cyclaw_VolBgm", 0.6f);
            set { PlayerPrefs.SetFloat("Cyclaw_VolBgm", Mathf.Clamp01(value)); Instance?.ApplyVolumes(); }
        }
        private float _sfx = 0.8f, _bgm = 0.6f;
        private void ApplyVolumes() { _sfx = SfxVolume; _bgm = MusicVolume; _sfxSource.volume = 0.9f * _sfx; _pedalSource.volume = 0.3f * _sfx; _ambientSource.volume = 0.22f * _sfx; }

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
            _rollSource = Loop(_rollClip);
            _freewheelSource = Loop(_freewheelClip);
            _musicSource = Loop(_musicClip);
            ApplyVolumes();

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
            SynthesizeWorldClips();
        }

        private AudioSource Loop(AudioClip c)
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = c; a.loop = true; a.volume = 0f; a.playOnAwake = false; a.Play();
            return a;
        }

        private void Update()
        {
            if (_musicSource == null) return;
            float dt = Time.unscaledDeltaTime;
            _musicSource.volume = Mathf.MoveTowards(_musicSource.volume, _musicTarget * _bgm, dt * 0.5f);
            _musicSource.pitch = Mathf.MoveTowards(_musicSource.pitch, _musicPitch, dt * 0.3f);
        }

        public void SetMusic(GameState s)
        {
            _musicTarget = s == GameState.Playing ? 0.34f : s == GameState.Busted ? 0.10f : s == GameState.Paused ? 0.14f : 0.42f;
            _musicPitch = s == GameState.Busted ? 0.75f : 1f;
        }

        public void SetNight(bool night)
        {
            AudioClip want = night ? _cricketClip : _ambientClip;
            if (_ambientSource.clip == want) return;
            _ambientSource.clip = want;
            _ambientSource.Play();
        }

        /// <summary>Tyre + wind rush, and the freewheel ratchet that clicks only while coasting.</summary>
        public void SetRideLoop(float speed, bool pedalling, bool silentHub)
        {
            float k = 1f - Mathf.Exp(-10f * Time.deltaTime), r = Mathf.Clamp01(speed / 9f);
            _rollSource.volume = Mathf.Lerp(_rollSource.volume, r * r * 0.5f * _sfx, k);
            _rollSource.pitch = 0.75f + r * 0.6f;
            _freewheelSource.volume = Mathf.Lerp(_freewheelSource.volume, !pedalling && !silentHub && speed > 1f ? 0.16f * _sfx : 0f, k);
            _freewheelSource.pitch = 0.45f + r * 0.95f;
        }

        public void AttachEngine(AudioSource a) { a.clip = _engineClip; a.volume = 0f; a.time = Random.value * 0.4f; a.Play(); }
        private AudioClip _ambulanceClip, _fireClip;
        public void AttachSiren(AudioSource a, bool fire)
        {
            float ph = 0f;
            // Ambulance: the two-tone "pii-poo" (960 / 770 Hz). Fire engine: slow rising wail.
            if (_ambulanceClip == null) _ambulanceClip = Synth("SFX_Ambulance", 2.6f, t => { ph += (Mathf.Repeat(t, 1.3f) < 0.65f ? 960f : 770f) / SampleRate; return Sin(ph) * 0.34f + Sin(ph * 2f) * 0.07f; });
            ph = 0f;
            if (_fireClip == null) _fireClip = Synth("SFX_FireEngine", 4f, t => { ph += (420f + 430f * Mathf.Sin(Mathf.PI * t / 4f)) / SampleRate; return Sin(ph) * 0.30f + Sin(ph * 2f) * 0.10f + Sin(ph * 3f) * 0.05f; });
            a.clip = fire ? _fireClip : _ambulanceClip;
            a.volume = 0f;
            a.Play();
        }
        public void PlayClick() => PlayOneShot(_clickClip, 0.5f, 1f);
        public void PlayThud(float k) => PlayOneShot(_thudClip, Mathf.Clamp(0.25f + k * 0.5f, 0.2f, 0.9f), 1f);
        public void PlayCrash() => PlayOneShot(_crashClip, 0.9f, 1f);
        public void PlayYelp(float pitch) => PlayOneShot(_yelpClip, 0.7f, pitch);
        public void PlayMeow() => PlayOneShot(_meowClip, 0.7f, 1f);
        public void PlayCount(bool go) => PlayOneShot(go ? _goClip : _countClip, 0.6f, 1f);
        public void PlayHorn(Vector3 at) => AudioSource.PlayClipAtPoint(_hornClip, at, 0.8f * _sfx);
        public void PlaySiren(Vector3 at) => AudioSource.PlayClipAtPoint(_sirenClip, at, 0.8f * _sfx);

        private static AudioClip Synth(string name, float dur, System.Func<float, float> f, int rate = SampleRate)
        {
            int len = Mathf.FloorToInt(rate * dur);
            var d = new float[len];
            for (int i = 0; i < len; i++) d[i] = Mathf.Clamp(f(i / (float)rate), -1f, 1f);
            var c = AudioClip.Create(name, len, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        private static float Sin(float hzTimesT) => Mathf.Sin(6.2831853f * hzTimesT);
        private static float Saw(float x) => 2f * (x - Mathf.Floor(x + 0.5f));

        private void SynthesizeWorldClips()
        {
            var rng = new System.Random(5);
            float N() => (float)rng.NextDouble() * 2f - 1f;
            float lp = 0f, bp = 0f;
            _rollClip = Synth("Loop_Roll", 2f, t => { lp += (N() - lp) * 0.12f; bp += (lp - bp) * 0.02f; return (lp - bp) * 1.4f; });
            _freewheelClip = Synth("Loop_Freewheel", 1f, t => { float p = Mathf.Repeat(t * 24f, 1f) / 24f; return Sin(3300f * p) * Mathf.Exp(-p * 420f) * 0.6f + Sin(5200f * p) * Mathf.Exp(-p * 600f) * 0.3f; });
            _engineClip = Synth("Loop_Engine", 1f, t => (Saw(44f * t) * 0.25f + Saw(88f * t) * 0.16f + Sin(132f * t) * 0.2f) * (0.8f + 0.2f * Sin(11f * t)));
            _hornClip = Synth("SFX_Horn", 0.62f, t => { float e = (t < 0.16f || (t > 0.24f && t < 0.58f)) ? 1f : 0f; return e * (Saw(392f * t) + Saw(494f * t)) * 0.2f; });
            _thudClip = Synth("SFX_Thud", 0.2f, t => Sin(95f * t - 120f * t * t) * Mathf.Exp(-t * 26f) * 0.9f + N() * Mathf.Exp(-t * 70f) * 0.25f);
            _crashClip = Synth("SFX_Crash", 1.25f, t =>
            {
                float v = Sin(80f * t) * Mathf.Exp(-t * 14f) * 0.8f + N() * Mathf.Exp(-t * 10f) * 0.35f;
                foreach (float d in new[] { 0.02f, 0.19f, 0.37f, 0.52f, 0.63f })
                    if (t > d) { float u = t - d; v += (Sin((1130f + d * 900f) * u) + Sin((1870f - d * 400f) * u) * 0.6f + Sin(2930f * u) * 0.3f) * Mathf.Exp(-u * 16f) * 0.22f * (1f - d); }
                return v;
            });
            _yelpClip = Synth("SFX_Yelp", 0.34f, t => { float f = 420f + 520f * Mathf.Sin(t / 0.34f * 2.6f); return (Saw(f * t) * 0.16f + Sin(f * t) * 0.35f) * Mathf.Sin(t / 0.34f * Mathf.PI); });
            float ph = 0f;
            _meowClip = Synth("SFX_Meow", 0.55f, t => { float k = t / 0.55f; float f = 560f + 330f * Mathf.Sin(Mathf.Pow(k, 0.7f) * Mathf.PI); ph += f / SampleRate; return (Sin(ph) * 0.35f + Sin(ph * 2f) * 0.22f * k + Sin(ph * 3f) * 0.12f) * Mathf.Sin(k * Mathf.PI); });
            _sirenClip = Synth("SFX_Siren", 3.2f, t => { ph += (700f + 190f * Mathf.Sin(6.283f * t / 1.6f - 1.57f)) / SampleRate; return (Sin(ph) * 0.35f + Sin(ph * 3f) * 0.08f) * Mathf.Clamp01((3.2f - t) / 0.4f); });
            _clickClip = Synth("SFX_Click", 0.07f, t => (Sin(1250f * t) + 0.5f * Sin(2500f * t)) * Mathf.Exp(-t * 75f) * 0.5f);
            _countClip = Synth("SFX_Count", 0.25f, t => Sin(587f * t) * Mathf.Exp(-t * 12f) * 0.6f);
            _goClip = Synth("SFX_Go", 0.6f, t => (Sin(1174f * t) + 0.4f * Sin(587f * t)) * Mathf.Exp(-t * 6f) * 0.5f);
            _cricketClip = Synth("Amb_Night", 4f, t => { float a = Mathf.Max(0f, Sin(0.75f * t)) * Mathf.Max(0f, Sin(17f * t)); float b = Mathf.Max(0f, Sin(0.5f * t + 0.3f)) * Mathf.Max(0f, Sin(23f * t)); lp += (N() - lp) * 0.02f; return Sin(4100f * t) * a * 0.10f + Sin(4700f * t) * b * 0.07f + lp * 0.5f; });
            _musicClip = ComposeTheme();
        }

        /// <summary>A cheerful 16-bar cycling tune: ukulele plucks, round bass, whistle lead and a shaker.</summary>
        private static AudioClip ComposeTheme()
        {
            const int rate = 22050;
            const float beat = 60f / 116f;
            const int bars = 16;
            int len = Mathf.RoundToInt(bars * 4 * beat * rate);
            var d = new float[len];
            void Note(float startBeat, float durBeats, int midi, float vol, int voice)
            {
                float f = 440f * Mathf.Pow(2f, (midi - 69) / 12f), dur = durBeats * beat;
                int a = Mathf.RoundToInt(startBeat * beat * rate), n = Mathf.RoundToInt((dur + 0.12f) * rate);
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)rate, v;
                    if (voice == 0) v = (Sin(f * t) + 0.5f * Sin(2f * f * t) * Mathf.Exp(-t * 9f) + 0.25f * Sin(3f * f * t) * Mathf.Exp(-t * 14f)) * Mathf.Exp(-t * 5.5f);
                    else if (voice == 1) v = (Sin(f * t) + 0.3f * Sin(2f * f * t)) * Mathf.Exp(-t * 2.8f) * Mathf.Clamp01((dur + 0.05f - t) / 0.05f);
                    else v = Sin(f * t + 0.006f * f / 60f * Sin(5.5f * t)) * Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((dur + 0.08f - t) / 0.12f);
                    d[(a + i) % len] += v * vol * Mathf.Clamp01(t / 0.003f);
                }
            }
            int[][] chords = { new[] { 60, 64, 67, 72 }, new[] { 59, 62, 67, 71 }, new[] { 57, 60, 64, 69 }, new[] { 57, 60, 65, 69 } };
            int[] bass = { 36, 43, 45, 41 };
            int[] prog = { 0, 1, 2, 3, 0, 1, 3, 1, 2, 3, 0, 1, 2, 3, 1, 0 };
            for (int b = 0; b < bars; b++)
            {
                int[] c = chords[prog[b]];
                int root = bass[prog[b]];
                Note(b * 4, 1.3f, root, 0.26f, 1); Note(b * 4 + 2f, 0.8f, root + 7, 0.20f, 1); Note(b * 4 + 3f, 0.8f, root + 12, 0.14f, 1);
                float[] hits = { 0f, 1f, 1.5f, 2.5f, 3f, 3.5f };
                for (int h = 0; h < hits.Length; h++)
                    for (int k = 0; k < 4; k++) Note(b * 4 + hits[h] + k * 0.018f, 0.5f, c[k], h % 2 == 0 ? 0.055f : 0.04f, 0);
            }
            // beat, length, pitch
            float[] m = { 0,1,76, 1,.5f,79, 1.5f,1.5f,76, 3,1,74, 4,1.5f,74, 5.5f,.5f,71, 6,2,67, 8,1,72, 9,.5f,76, 9.5f,1.5f,72, 11,1,71, 12,1,69, 13,1,72, 14,2,77,
                          16,1,76, 17,.5f,79, 17.5f,1.5f,84, 19,1,83, 20,1.5f,79, 21.5f,.5f,74, 22,2,71, 24,1,69, 25,1,72, 26,1,77, 27,1,76, 28,2,74, 30,2,79,
                          32,1.5f,81, 33.5f,.5f,79, 34,1,76, 35,1,72, 36,1.5f,77, 37.5f,.5f,76, 38,2,72, 40,1,79, 41,1,76, 42,2,72, 44,1,74, 45,1,76, 46,2,74,
                          48,1.5f,81, 49.5f,.5f,79, 50,1,76, 51,1,72, 52,1,77, 53,1,81, 54,2,84, 56,1,83, 57,1,81, 58,1,79, 59,1,74, 60,3,72 };
            for (int i = 0; i < m.Length; i += 3) Note(m[i], m[i + 1], (int)m[i + 2], 0.085f, 2);
            var rng = new System.Random(9);
            for (int e = 0; e < bars * 8; e++)
            {
                int a = Mathf.RoundToInt(e * 0.5f * beat * rate);
                float v = e % 2 == 1 ? 0.05f : 0.022f, prev = 0f;
                for (int i = 0; i < 900; i++) { float w = (float)rng.NextDouble() * 2f - 1f; d[(a + i) % len] += (w - prev) * v * Mathf.Exp(-i / 260f); prev = w; }
                if (e % 8 == 0 || e % 8 == 5) for (int i = 0; i < 3200; i++) { float t = i / (float)rate; d[(a + i) % len] += Sin(70f * t + 1.6f * (1f - Mathf.Exp(-t * 30f))) * Mathf.Exp(-t * 18f) * 0.28f; }
            }
            float peak = 0f;
            foreach (float x in d) peak = Mathf.Max(peak, Mathf.Abs(x));
            for (int i = 0; i < len; i++) d[i] *= 0.85f / peak;
            var clip = AudioClip.Create("BGM_Cyclaw", len, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        public void PlayBell() => PlayOneShot(_bellClip, 0.85f, Random.Range(0.97f, 1.04f));
        public void PlayViolationWhistle()
        {
            PlayOneShot(_whistleClip, 0.8f, 1f);
            PlayOneShot(_ticketStampClip, 0.75f, 1f);
        }
        public void PlaySafeChime(int combo = 1) => PlayOneShot(_safeChimeClip, 0.65f, Mathf.Pow(2f, Mathf.Min(combo - 1, 8) / 12f));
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
