using UnityEngine;

namespace VanguardArena.Runtime.Audio
{
    public enum SfxKind
    {
        Shoot,
        Hit,
        Crit,
        Kill,
        XpPickup,
        Dash,
        LevelUp,
        PlayerHurt,
        BossVolley,
        UltNova,
        UltLaser,
        MagicCast,
        FrostHit,
        BuffPickup
    }

    /// <summary>
    /// Synthesizes lightweight retro-tactical PCM AudioClips once at startup and plays them through
    /// a fixed-size AudioSource voice pool (zero per-shot GameObject allocations, zero external asset bloat).
    /// </summary>
    public sealed class ProceduralAudioLibrary : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const int VoicePoolSize = 10;

        private AudioSource[] _voices;
        private AudioSource _bgmSource;
        private int _nextVoice;
        private AudioClip[] _clips;
        private float[] _lastPlayTimes;
        private bool _muted;

        public bool IsMuted => _muted;

        public void Initialize()
        {
            _voices = new AudioSource[VoicePoolSize];
            for (int i = 0; i < VoicePoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _voices[i] = src;
            }

            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.loop = true;
            _bgmSource.playOnAwake = false;
            _bgmSource.volume = 0.22f;
            AudioClip bgmClip = Resources.Load<AudioClip>("Audio/bgm_battle");
            if (bgmClip != null)
            {
                _bgmSource.clip = bgmClip;
            }

            int count = System.Enum.GetValues(typeof(SfxKind)).Length;
            _clips = new AudioClip[count];
            _lastPlayTimes = new float[count];

            _clips[(int)SfxKind.Shoot] = LoadOrFallback("Audio/sfx_shoot_plasma", () => BuildSweepClip("sfx_shoot", 0.065f, 760f, 320f, 0.16f, false));
            _clips[(int)SfxKind.Hit] = LoadOrFallback("Audio/sfx_hit", () => BuildSweepClip("sfx_hit", 0.055f, 240f, 110f, 0.18f, true));
            _clips[(int)SfxKind.Crit] = LoadOrFallback("Audio/sfx_crit", () => BuildDualToneClip("sfx_crit", 0.11f, 880f, 1320f, 0.22f));
            _clips[(int)SfxKind.Kill] = LoadOrFallback("Audio/sfx_tank_explode", () => BuildSweepClip("sfx_kill", 0.12f, 360f, 85f, 0.24f, true));
            _clips[(int)SfxKind.XpPickup] = LoadOrFallback("Audio/sfx_pickup", () => BuildSweepClip("sfx_xp", 0.075f, 620f, 1080f, 0.15f, false));
            _clips[(int)SfxKind.Dash] = BuildSweepClip("sfx_dash", 0.14f, 440f, 180f, 0.22f, true);
            _clips[(int)SfxKind.LevelUp] = BuildArpeggioClip("sfx_lvl", 0.34f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.25f);
            _clips[(int)SfxKind.PlayerHurt] = BuildSweepClip("sfx_hurt", 0.18f, 175f, 62f, 0.30f, true);
            _clips[(int)SfxKind.BossVolley] = LoadOrFallback("Audio/sfx_boss_explode", () => BuildSweepClip("sfx_boss", 0.22f, 320f, 95f, 0.26f, false));
            _clips[(int)SfxKind.UltNova] = LoadOrFallback("Audio/sfx_ult_nova", () => BuildSweepClip("sfx_ult_nova", 0.35f, 240f, 45f, 0.34f, true));
            _clips[(int)SfxKind.UltLaser] = LoadOrFallback("Audio/sfx_ult_laser", () => BuildSweepClip("sfx_ult_laser", 0.22f, 980f, 260f, 0.26f, false));
            _clips[(int)SfxKind.MagicCast] = LoadOrFallback("Audio/sfx_magic_cast", () => BuildDualToneClip("sfx_magic", 0.14f, 540f, 810f, 0.18f));
            _clips[(int)SfxKind.FrostHit] = LoadOrFallback("Audio/sfx_frost_hit", () => BuildDualToneClip("sfx_frost", 0.12f, 1120f, 1580f, 0.16f));
            _clips[(int)SfxKind.BuffPickup] = LoadOrFallback("Audio/sfx_buff_pickup", () => BuildArpeggioClip("sfx_buff", 0.26f, new[] { 587.33f, 783.99f, 1174.66f }, 0.22f));
        }

        public void EnsureBgmPlaying()
        {
            if (_muted || _bgmSource == null || _bgmSource.clip == null) return;
            if (!_bgmSource.isPlaying) _bgmSource.Play();
        }

        public void ToggleMute()
        {
            _muted = !_muted;
            if (_bgmSource != null)
            {
                _bgmSource.mute = _muted;
            }
        }

        private static AudioClip LoadOrFallback(string resourcePath, System.Func<AudioClip> fallback)
        {
            AudioClip clip = Resources.Load<AudioClip>(resourcePath);
            return clip != null ? clip : fallback();
        }

        public void Play(SfxKind kind, float pitchJitter = 0.06f, float minInterval = 0.035f)
        {
            if (_muted || _voices == null) return;

            int idx = (int)kind;
            float now = Time.unscaledTime;
            if (now - _lastPlayTimes[idx] < minInterval) return;
            _lastPlayTimes[idx] = now;

            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            voice.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            voice.PlayOneShot(_clips[idx]);
        }

        private static AudioClip BuildSweepClip(string name, float duration, float startHz, float endHz, float gain, bool addNoise)
        {
            int samples = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[samples];
            float phase = 0f;
            uint rng = 2463534242u;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float env = (1f - t) * (1f - t);
                float freq = Mathf.Lerp(startHz, endHz, t);
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float wave = Mathf.Sin(phase);
                if (addNoise)
                {
                    rng ^= rng << 13;
                    rng ^= rng >> 17;
                    rng ^= rng << 5;
                    float noise = ((rng & 0xFFFF) / 32768f) - 1f;
                    wave = (wave * 0.62f) + (noise * 0.38f);
                }

                data[i] = wave * env * gain;
            }

            return CreateClip(name, data);
        }

        private static AudioClip BuildDualToneClip(string name, float duration, float hzA, float hzB, float gain)
        {
            int samples = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float env = Mathf.Sin(Mathf.Min(1f, t * 8f) * Mathf.PI * 0.5f) * (1f - t);
                float sec = (float)i / SampleRate;
                float wave = 0.55f * Mathf.Sin(2f * Mathf.PI * hzA * sec) + 0.45f * Mathf.Sin(2f * Mathf.PI * hzB * sec);
                data[i] = wave * env * gain;
            }

            return CreateClip(name, data);
        }

        private static AudioClip BuildArpeggioClip(string name, float duration, float[] notesHz, float gain)
        {
            int samples = Mathf.Max(128, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[samples];
            int stepLen = samples / notesHz.Length;

            for (int i = 0; i < samples; i++)
            {
                int noteIdx = Mathf.Min(notesHz.Length - 1, i / stepLen);
                float localT = (float)(i % stepLen) / stepLen;
                float env = (1f - (localT * 0.65f)) * (1f - ((float)i / samples) * 0.35f);
                float sec = (float)i / SampleRate;
                data[i] = Mathf.Sin(2f * Mathf.PI * notesHz[noteIdx] * sec) * env * gain;
            }

            return CreateClip(name, data);
        }

        private static AudioClip CreateClip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
