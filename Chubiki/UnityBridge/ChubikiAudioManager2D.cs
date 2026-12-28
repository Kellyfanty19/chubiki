#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>Эмоциональный тон голосовой озвучки Чубиков в диалогах.</summary>
    public enum ChubikVoiceMood { Normal, Sad, Angry }

    /// <summary>
    /// Процедурный 2D-аудиоменеджер с поддержкой голосовых клипов Чубиков (blum1..6 в Resources/Audio/Voices):
    /// мягкие SFX, бесшовный эмбиент-пэд и озвучка реплик (обычная, грустная, злая). Клавиша [M] включает/выключает звук.
    /// </summary>
    public class ChubikiAudioManager2D : MonoBehaviour
    {
        public static ChubikiAudioManager2D? Instance { get; private set; }

        [Header("Headless Gain Layer (0..1)")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1.0f;
        [SerializeField, Range(0f, 1f)] private float musicVolume = 0.08f;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] private float voiceVolume = 0.95f;
        [SerializeField] private bool startMuted;

        [Header("Chubik Dialogue Voices (auto-loaded from Resources/Audio/Voices)")]
        [SerializeField] private AudioClip?[] normalVoices = new AudioClip?[4];
        [SerializeField] private AudioClip? sadVoice;
        [SerializeField] private AudioClip? angryVoice;

        private const string PrefMaster = "Chubiki_Vol_Master";
        private const string PrefVoice = "Chubiki_Vol_Voice";
        private const string PrefSfx = "Chubiki_Vol_Sfx";
        private const string PrefMusic = "Chubiki_Vol_Music";
        private const string PrefMuted = "Chubiki_Vol_Muted";
        private const float MaxMusicGain = 0.18f;

        public bool IsMuted { get; private set; }
        public float MasterVolume => masterVolume;
        public float VoiceVolume => voiceVolume;
        public float SfxVolume => sfxVolume;
        public float MusicVolumeNormalized => Mathf.Clamp01(musicVolume / MaxMusicGain);
        public bool IsChubikVoicePlaying => _voiceSource != null && _voiceSource.isPlaying;

        private AudioSource? _sfxSource, _ambientSource, _voiceSource;
        private AudioClip? _clipUiClick, _clipUiHover, _clipTypeBlip, _clipPickup, _clipRhythmHit, _clipRhythmMiss;
        private AudioClip? _clipQuestComplete, _clipOffended, _clipVictory, _clipAmbient;
        private int _lastNormalVoiceIndex = -1;

        private const int SampleRate = 44100;
        private static readonly float[] RhythmLanePitches = { 1.0f, 1.122462f, 1.259921f, 1.498307f }; // C5, D5, E5, G5

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            LoadVolumePrefs();

            _sfxSource = Create2DSource(loop: false);
            _ambientSource = Create2DSource(loop: true);
            _voiceSource = Create2DSource(loop: true);
            LoadChubikVoicesIfNeeded();

            _clipUiClick = ToneSweep("Chubiki_UiClick", 0.025f, 620f, 420f, 0.55f);
            _clipUiHover = ToneSweep("Chubiki_UiHover", 0.015f, 1350f, 1280f, 0.30f);
            _clipTypeBlip = ToneSweep("Chubiki_TypeBlip", 0.030f, 440f, 410f, 0.40f);
            _clipPickup = ToneSweep("Chubiki_Pickup", 0.095f, 880f, 1320f, 0.55f);
            _clipRhythmHit = BellTone("Chubiki_RhythmHit", 0.110f, 523.25f, 0.65f);
            _clipRhythmMiss = ToneSweep("Chubiki_RhythmMiss", 0.140f, 260f, 165f, 0.50f);
            _clipQuestComplete = Arpeggio("Chubiki_QuestComplete", new[] { 523.25f, 659.25f, 783.99f }, 0.12f, 0.55f);
            _clipOffended = Arpeggio("Chubiki_Offended", new[] { 440.00f, 392.00f, 329.63f }, 0.14f, 0.48f);
            _clipVictory = Arpeggio("Chubiki_Victory", new[] { 523.25f, 659.25f, 783.99f, 1046.50f }, 0.15f, 0.60f);
            _clipAmbient = AmbientPad("Chubiki_Ambient", 6.0f);

            _ambientSource.clip = _clipAmbient;
            ApplyVolumes();
            _ambientSource.Play();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public bool ToggleMute() { SetMuted(!IsMuted); return IsMuted; }
        public void SetMuted(bool muted)
        {
            IsMuted = muted;
            PlayerPrefs.SetInt(PrefMuted, muted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyVolumes();
            if (muted) StopChubikVoice();
        }

        public void SetMasterVolume(float value)
        {
            masterVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefMaster, masterVolume);
            PlayerPrefs.Save();
            ApplyVolumes();
        }

        public void SetVoiceVolume(float value)
        {
            voiceVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefVoice, voiceVolume);
            PlayerPrefs.Save();
            ApplyVolumes();
        }

        public void SetSfxVolume(float value)
        {
            sfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefSfx, sfxVolume);
            PlayerPrefs.Save();
        }

        public void SetMusicVolumeNormalized(float value)
        {
            float n = Mathf.Clamp01(value);
            musicVolume = n * MaxMusicGain;
            PlayerPrefs.SetFloat(PrefMusic, n);
            PlayerPrefs.Save();
            ApplyVolumes();
        }

        /// <summary>Короткий тест громкости голоса «блюм» для кнопки ▶ в настройках звука.</summary>
        public void PlayVoicePreview()
        {
            if (IsMuted || _sfxSource == null) return;
            LoadChubikVoicesIfNeeded();
            AudioClip? clip = PickNormalVoice();
            if (clip == null) return;
            _sfxSource.pitch = 1f;
            _sfxSource.PlayOneShot(clip, Mathf.Clamp01(masterVolume * voiceVolume));
        }

        private void LoadVolumePrefs()
        {
            IsMuted = PlayerPrefs.GetInt(PrefMuted, startMuted ? 1 : 0) != 0;
            masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, masterVolume));
            voiceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefVoice, voiceVolume));
            sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, sfxVolume));
            float musicNorm = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMusic, musicVolume / MaxMusicGain));
            musicVolume = musicNorm * MaxMusicGain;
        }

        private void ApplyVolumes()
        {
            if (_ambientSource != null) _ambientSource.volume = IsMuted ? 0f : Mathf.Clamp01(masterVolume * musicVolume);
            if (_voiceSource != null) _voiceSource.volume = IsMuted ? 0f : Mathf.Clamp01(masterVolume * voiceVolume);
        }

        public static bool IsChubikSpeaker(string? speaker) => (speaker ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "plob" or "плоб" or "blim" or "блим" or "nano" or "нано" or "dap" or "дап" => true,
            _ => false
        };

        /// <summary>Запускает голосовую дорожку Чубика (blum1–4 обычные, blum5 грустная, blum6 злая).</summary>
        public bool PlayChubikVoice(string? speaker, ChubikVoiceMood mood)
        {
            if (IsMuted || _voiceSource == null || !IsChubikSpeaker(speaker)) { StopChubikVoice(); return false; }

            AudioClip? clip = mood switch
            {
                ChubikVoiceMood.Angry => angryVoice ?? sadVoice ?? PickNormalVoice(),
                ChubikVoiceMood.Sad => sadVoice ?? PickNormalVoice(),
                _ => PickNormalVoice()
            };
            if (clip == null) return false;

            _voiceSource.Stop();
            _voiceSource.clip = clip;
            _voiceSource.pitch = 1f;
            _voiceSource.volume = Mathf.Clamp01(masterVolume * voiceVolume);
            _voiceSource.Play();
            return true;
        }

        public void StopChubikVoice() { if (_voiceSource != null && _voiceSource.isPlaying) _voiceSource.Stop(); }

        private void LoadChubikVoicesIfNeeded()
        {
            if (normalVoices == null || normalVoices.Length < 4)
            {
                var resized = new AudioClip?[4];
                if (normalVoices != null)
                    for (int i = 0; i < Mathf.Min(normalVoices.Length, 4); i++) resized[i] = normalVoices[i];
                normalVoices = resized;
            }
            for (int i = 0; i < 4; i++)
                if (normalVoices[i] == null) normalVoices[i] = Resources.Load<AudioClip>($"Audio/Voices/blum{i + 1}");
            if (sadVoice == null) sadVoice = Resources.Load<AudioClip>("Audio/Voices/blum5");
            if (angryVoice == null) angryVoice = Resources.Load<AudioClip>("Audio/Voices/blum6");
        }

        private AudioClip? PickNormalVoice()
        {
            if (normalVoices == null || normalVoices.Length == 0) return null;
            int valid = 0;
            for (int i = 0; i < normalVoices.Length; i++) if (normalVoices[i] != null) valid++;
            if (valid == 0) return null;

            int pick = Random.Range(0, valid), seen = 0, chosen = -1;
            for (int i = 0; i < normalVoices.Length; i++)
            {
                if (normalVoices[i] == null) continue;
                if (seen == pick) { chosen = i; break; }
                seen++;
            }
            if (valid >= 2 && chosen == _lastNormalVoiceIndex)
                for (int i = 0; i < normalVoices.Length; i++)
                    if (normalVoices[i] != null && i != chosen) { chosen = i; break; }

            _lastNormalVoiceIndex = chosen;
            return chosen >= 0 ? normalVoices[chosen] : null;
        }

        public void PlayUiClick() => PlaySfx(_clipUiClick, Random.Range(0.95f, 1.06f), 0.55f);
        public void PlayUiHover() => PlaySfx(_clipUiHover, Random.Range(0.96f, 1.05f), 0.22f);
        public void PlayPickup() => PlaySfx(_clipPickup, Random.Range(0.94f, 1.08f), 0.75f);
        public void PlayRhythmHit(int laneIndex) => PlaySfx(_clipRhythmHit, RhythmLanePitches[Mathf.Clamp(laneIndex, 0, RhythmLanePitches.Length - 1)], 0.80f);
        public void PlayRhythmMiss() => PlaySfx(_clipRhythmMiss, Random.Range(0.93f, 1.05f), 0.65f);
        public void PlayQuestComplete() => PlaySfx(_clipQuestComplete, 1f, 0.85f);
        public void PlayOffended() => PlaySfx(_clipOffended, 1f, 0.80f);
        public void PlayVictoryFanfare() => PlaySfx(_clipVictory, 1f, 0.90f);

        /// <summary>Проигрывает мягкий голосовой блип с уникальной высотой тона для каждого героя.</summary>
        public void PlayTypeBlip(string speaker) => PlaySfx(_clipTypeBlip, speaker.ToLowerInvariant() switch
        {
            "plob" or "плоб" => 0.78f,
            "blim" or "блим" => 1.18f,
            "nano" or "нано" => 1.42f,
            "dap" or "дап" => 1.05f,
            _ => 0.92f
        } * Random.Range(0.94f, 1.06f), 0.16f);

        private AudioSource Create2DSource(bool loop)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.loop = loop;
            return src;
        }

        private void PlaySfx(AudioClip? clip, float pitch, float gain)
        {
            if (IsMuted || _sfxSource == null || clip == null) return;
            _sfxSource.pitch = pitch;
            _sfxSource.PlayOneShot(clip, Mathf.Clamp01(masterVolume * sfxVolume * gain));
        }

        private static AudioClip ToneSweep(string name, float duration, float startHz, float endHz, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(duration * SampleRate));
            float[] data = new float[count];
            float fade = Mathf.Min(count * 0.45f, 0.005f * SampleRate);
            double phase = 0.0;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                phase += 2.0 * Mathf.PI * Mathf.Lerp(startHz, endHz, t) / SampleRate;
                data[i] = Mathf.Sin((float)phase) * amp * FadeEnv(i, count, fade) * (1f - 0.55f * t);
            }
            return MakeClip(name, data);
        }

        private static AudioClip BellTone(string name, float duration, float hz, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(duration * SampleRate));
            float[] data = new float[count];
            float fade = Mathf.Min(count * 0.4f, 0.005f * SampleRate);
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate, r = (float)i / (count - 1);
                data[i] = (Mathf.Sin(2f * Mathf.PI * hz * t) * 0.72f + Mathf.Sin(4f * Mathf.PI * hz * t) * 0.28f)
                        * amp * Mathf.Exp(-r * 4.2f) * FadeEnv(i, count, fade);
            }
            return MakeClip(name, data);
        }

        private static AudioClip Arpeggio(string name, float[] freqs, float noteSec, float amp)
        {
            int step = Mathf.RoundToInt(noteSec * 0.85f * SampleRate), noteLen = Mathf.RoundToInt(noteSec * SampleRate);
            int tail = Mathf.RoundToInt(0.08f * SampleRate);
            float[] data = new float[step * (freqs.Length - 1) + noteLen + tail];
            float fade = 0.005f * SampleRate;
            for (int n = 0; n < freqs.Length; n++)
            {
                int off = n * step, len = n == freqs.Length - 1 ? noteLen + tail : noteLen;
                for (int i = 0; i < len && off + i < data.Length; i++)
                {
                    float t = (float)i / SampleRate, r = (float)i / (len - 1);
                    float w = Mathf.Sin(2f * Mathf.PI * freqs[n] * t) * 0.80f + Mathf.Sin(4f * Mathf.PI * freqs[n] * t) * 0.20f;
                    data[off + i] = Mathf.Clamp(data[off + i] + w * amp * FadeEnv(i, len, fade) * Mathf.Exp(-r * 2.2f), -0.95f, 0.95f);
                }
            }
            return MakeClip(name, data);
        }

        private static AudioClip AmbientPad(string name, float sec)
        {
            int count = Mathf.RoundToInt(sec * SampleRate);
            float[] data = new float[count];
            float c1 = Mathf.Round(261.63f * sec), c2 = Mathf.Round(392.00f * sec), c3 = Mathf.Round(493.88f * sec);
            for (int i = 0; i < count; i++)
            {
                float u = (float)i / count;
                float lfo = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * u);
                data[i] = (Mathf.Sin(2f * Mathf.PI * c1 * u) * 0.42f + Mathf.Sin(2f * Mathf.PI * c2 * u) * 0.30f + Mathf.Sin(2f * Mathf.PI * c3 * u) * 0.16f) * lfo * 0.35f;
            }
            return MakeClip(name, data);
        }

        private static float FadeEnv(int i, int total, float fade) =>
            fade <= 1f ? 1f : Mathf.Min(Mathf.Clamp01(i / fade), Mathf.Clamp01((total - 1 - i) / fade));

        private static AudioClip MakeClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
#endif
