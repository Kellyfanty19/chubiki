#if UNITY_5_3_OR_NEWER
#nullable enable
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Управляет верхним HUD: шкалой настроения, таймером, подсказками и счётчиком найденных Чубиков.
    /// Оптимизирован под 0 лишних перестроений Canvas: таймер обновляется только при смене целой секунды,
    /// а анимации слайдера и pop-эффектов полностью «спят», когда значения не меняются.
    /// </summary>
    public class HudController2D : MonoBehaviour
    {
        [Header("Top-Right: Mood & Timer")]
        [SerializeField] private Slider? moodSlider;
        [SerializeField] private TMP_Text? moodLabelText;
        [SerializeField] private TMP_Text? timerText;

        [Header("Top-Left: Hints & Progress")]
        [SerializeField] private TMP_Text? hintText;
        [SerializeField] private TMP_Text? progressText;

        [Header("HUD Panels (Toggled with game session)")]
        [SerializeField] private GameObject? topLeftPanel;
        [SerializeField] private GameObject? topRightPanel;
        [SerializeField] private GameObject? minimapPanel;

        private GameEngine? _engine;
        private bool _hudVisible, _isChallengeFocusMode, _hintStyleCached, _baseVisualsCached;
        private float _defaultHintFontSize = 22f;
        private FontStyles _defaultHintFontStyle = FontStyles.Normal;

        // Состояние плавных анимаций HUD (используют unscaledDeltaTime)
        private float _targetMood;
        private bool _moodInitialized, _moodSliding, _moodPopActive, _progressPopActive, _moodFlashActive;
        private int _lastReportedMood, _lastFoundCount = -1, _lastOffendedCount = -1;
        private int _lastTimerSeconds = -1, _lastTimerLimit = -2;

        private Vector3 _moodSliderBaseScale = Vector3.one;
        private Vector3 _moodLabelBaseScale = Vector3.one;
        private Vector3 _progressBaseScale = Vector3.one;
        private Color _moodLabelBaseColor = new Color(0.16f, 0.14f, 0.18f, 1f);
        private Color _moodFlashColor = new Color(0.16f, 0.14f, 0.18f, 1f);

        private float _moodPopTimer, _progressPopTimer, _moodFlashTimer;
        private const float MoodPopDuration = 0.22f, ProgressPopDuration = 0.25f, MoodFlashDuration = 0.45f;

        private static readonly Color MoodGainColor = new Color(0.12f, 0.62f, 0.34f, 1f);
        private static readonly Color MoodLossColor = new Color(0.86f, 0.22f, 0.28f, 1f);

        private void Awake() => CacheBaseVisuals();
        private void OnDestroy() => Unsubscribe();

        /// <summary>Показывает или скрывает весь игровой HUD.</summary>
        public void SetVisible(bool visible)
        {
            _hudVisible = visible;
            if (topLeftPanel != null) topLeftPanel.SetActive(visible);
            if (topRightPanel != null) topRightPanel.SetActive(visible);
            if (minimapPanel != null) minimapPanel.SetActive(visible && !_isChallengeFocusMode);

            if (!visible)
            {
                ResetHudAnimations();
                SetChallengeFocusMode(false);
            }
        }

        /// <summary>Во время испытания скрывает лишние показатели и увеличивает подсказку для фокуса.</summary>
        public void SetChallengeFocusMode(bool active, bool hideMinimap = false)
        {
            if (!_hintStyleCached && hintText != null)
            {
                _defaultHintFontSize = hintText.fontSize;
                _defaultHintFontStyle = hintText.fontStyle;
                _hintStyleCached = true;
            }

            _isChallengeFocusMode = active;
            if (moodSlider != null) moodSlider.gameObject.SetActive(!active);
            if (moodLabelText != null) moodLabelText.gameObject.SetActive(!active);
            if (progressText != null) progressText.gameObject.SetActive(!active);
            if (minimapPanel != null && _hudVisible) minimapPanel.SetActive(!active || !hideMinimap);

            if (hintText != null && _hintStyleCached)
            {
                hintText.fontSize = active ? Mathf.Max(_defaultHintFontSize + 4f, 28f) : _defaultHintFontSize;
                hintText.fontStyle = active ? FontStyles.Bold : _defaultHintFontStyle;
            }
        }

        /// <summary>Подписывает HUD на события нового экземпляра GameEngine и сбрасывает кеши.</summary>
        public void Bind(GameEngine engine)
        {
            CacheBaseVisuals();
            ResetHudAnimations();
            Unsubscribe();

            _engine = engine;
            _moodInitialized = false;
            _lastFoundCount = engine.FoundCount;
            _lastOffendedCount = engine.OffendedCount;
            _lastTimerSeconds = -1;
            _lastTimerLimit = -2;

            _engine.OnMoodChanged += HandleMoodChanged;
            _engine.OnActiveChubikChanged += HandleActiveChubikChanged;
            _engine.OnCharacterMoodChanged += HandleCharacterMoodChanged;
            _engine.OnChubikFound += HandleChubikChanged;
            _engine.OnChubikOffended += HandleChubikChanged;

            HandleMoodChanged(engine.DisplayedMood, engine.GetDisplayedMoodLabel());
            UpdateProgress(engine.FoundCount, engine.Chubiks.Count, engine.OffendedCount);
        }

        /// <summary>Обновляет текст таймера не чаще 1 раза в секунду (защита от лишних аллокаций и TMP rebuild).</summary>
        public void UpdateTimer(double elapsedSeconds, int? timeLimitSeconds)
        {
            if (timerText == null) return;
            int wholeSec = elapsedSeconds > 0 ? (int)elapsedSeconds : 0;
            int limitKey = timeLimitSeconds ?? -1;
            if (wholeSec == _lastTimerSeconds && limitKey == _lastTimerLimit) return;

            _lastTimerSeconds = wholeSec;
            _lastTimerLimit = limitKey;
            timerText.text = timeLimitSeconds.HasValue
                ? $"{TimeFormatter.FormatDuration(wholeSec)} / {TimeFormatter.FormatDuration(timeLimitSeconds.Value)}"
                : TimeFormatter.FormatDuration(wholeSec);
        }

        public void UpdateHint(string? hint, bool show)
        {
            if (hintText != null)
                hintText.text = show && !string.IsNullOrWhiteSpace(hint) ? hint : string.Empty;
        }

        private void Update()
        {
            if (!_moodSliding && !_moodPopActive && !_moodFlashActive && !_progressPopActive) return;
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0.00001f) return;

            // Плавное скольжение шкалы настроения
            if (_moodSliding && moodSlider != null && _moodInitialized)
            {
                if (Mathf.Abs(moodSlider.value - _targetMood) <= 0.01f)
                {
                    moodSlider.value = _targetMood;
                    _moodSliding = false;
                }
                else
                {
                    moodSlider.value = Mathf.Lerp(moodSlider.value, _targetMood, 1f - Mathf.Exp(-7.5f * dt));
                }
            }

            // Пружинистый pop на слайдере/подписи настроения и счётчике прогресса
            StepScalePop(ref _moodPopTimer, ref _moodPopActive, MoodPopDuration, 0.10f,
                moodSlider != null ? moodSlider.transform : null, _moodSliderBaseScale,
                moodLabelText != null ? moodLabelText.transform : null, _moodLabelBaseScale, dt);

            StepScalePop(ref _progressPopTimer, ref _progressPopActive, ProgressPopDuration, 0.16f,
                progressText != null ? progressText.transform : null, _progressBaseScale, null, Vector3.one, dt);

            // Короткая цветовая вспышка (зелёная при росте, красная при падении)
            if (_moodFlashActive && moodLabelText != null)
            {
                _moodFlashTimer -= dt;
                if (_moodFlashTimer <= 0f)
                {
                    _moodFlashTimer = 0f;
                    _moodFlashActive = false;
                    moodLabelText.color = _moodLabelBaseColor;
                }
                else
                {
                    moodLabelText.color = Color.Lerp(_moodFlashColor, _moodLabelBaseColor, 1f - (_moodFlashTimer / MoodFlashDuration));
                }
            }
        }

        private static void StepScalePop(
            ref float timer, ref bool active, float duration, float strength,
            Transform? primary, Vector3 primaryBase,
            Transform? secondary, Vector3 secondaryBase, float dt)
        {
            if (!active) return;
            timer -= dt;
            if (timer <= 0f)
            {
                timer = 0f;
                active = false;
                if (primary != null) primary.localScale = primaryBase;
                if (secondary != null) secondary.localScale = secondaryBase;
                return;
            }

            float boost = Mathf.Sin((1f - timer / duration) * Mathf.PI) * strength;
            if (primary != null) primary.localScale = primaryBase * (1f + boost);
            if (secondary != null) secondary.localScale = secondaryBase * (1f + boost * 0.8f);
        }

        private void HandleMoodChanged(int mood, string label)
        {
            bool shouldPop = _moodInitialized && mood != _lastReportedMood;
            int delta = shouldPop ? mood - _lastReportedMood : 0;

            _targetMood = mood;
            _lastReportedMood = mood;

            if (moodSlider != null)
            {
                moodSlider.minValue = MoodSystem.MinMood;
                moodSlider.maxValue = MoodSystem.MaxMood;
                if (!_moodInitialized)
                {
                    moodSlider.value = mood;
                    _moodSliding = false;
                }
                else
                {
                    _moodSliding = Mathf.Abs(moodSlider.value - mood) > 0.01f;
                }
            }

            _moodInitialized = true;
            if (shouldPop)
            {
                _moodPopTimer = MoodPopDuration;
                _moodPopActive = true;
                _moodFlashColor = delta > 0 ? MoodGainColor : MoodLossColor;
                _moodFlashTimer = MoodFlashDuration;
                _moodFlashActive = true;
            }

            if (moodLabelText != null)
            {
                string prefix = _engine?.ActiveChubik is not null ? FormatChubikName(_engine.ActiveChubik.Name) : "Общее";
                moodLabelText.text = $"{prefix}: {mood}/100 ({label})";
            }
        }

        private void HandleActiveChubikChanged(CharacterRole? active)
        {
            if (_engine is not null) HandleMoodChanged(_engine.DisplayedMood, _engine.GetDisplayedMoodLabel());
        }

        private void HandleCharacterMoodChanged(CharacterRole chubik, int mood, string label)
        {
            if (_engine is not null && _engine.ActiveChubik == chubik) HandleMoodChanged(mood, label);
        }

        private void HandleChubikChanged(CharacterRole character)
        {
            if (_engine is not null) UpdateProgress(_engine.FoundCount, _engine.Chubiks.Count, _engine.OffendedCount);
        }

        private void UpdateProgress(int found, int total, int offended)
        {
            bool changed = (_lastFoundCount >= 0 && found != _lastFoundCount)
                        || (_lastOffendedCount >= 0 && offended != _lastOffendedCount);
            _lastFoundCount = found;
            _lastOffendedCount = offended;

            if (changed)
            {
                _progressPopTimer = ProgressPopDuration;
                _progressPopActive = true;
            }

            if (progressText != null)
                progressText.text = offended > 0
                    ? $"Чубики: {found}/{total} (обижено: {offended})"
                    : $"Чубики: {found}/{total}";
        }

        private void CacheBaseVisuals()
        {
            if (_baseVisualsCached) return;
            if (moodSlider != null) _moodSliderBaseScale = moodSlider.transform.localScale;
            if (moodLabelText != null)
            {
                _moodLabelBaseScale = moodLabelText.transform.localScale;
                _moodLabelBaseColor = moodLabelText.color;
            }
            if (progressText != null) _progressBaseScale = progressText.transform.localScale;
            _baseVisualsCached = true;
        }

        private void ResetHudAnimations()
        {
            _moodSliding = _moodPopActive = _progressPopActive = _moodFlashActive = false;
            _moodPopTimer = _progressPopTimer = _moodFlashTimer = 0f;

            if (!_baseVisualsCached) return;
            if (moodSlider != null) moodSlider.transform.localScale = _moodSliderBaseScale;
            if (moodLabelText != null)
            {
                moodLabelText.transform.localScale = _moodLabelBaseScale;
                moodLabelText.color = _moodLabelBaseColor;
            }
            if (progressText != null) progressText.transform.localScale = _progressBaseScale;
        }

        private void Unsubscribe()
        {
            if (_engine is null) return;
            _engine.OnMoodChanged -= HandleMoodChanged;
            _engine.OnActiveChubikChanged -= HandleActiveChubikChanged;
            _engine.OnCharacterMoodChanged -= HandleCharacterMoodChanged;
            _engine.OnChubikFound -= HandleChubikChanged;
            _engine.OnChubikOffended -= HandleChubikChanged;
        }

        private static string FormatChubikName(string id) => id.ToLowerInvariant() switch
        {
            "plob" => "Плоб",
            "blim" => "Блим",
            "nano" => "Нано",
            "dap" => "Дап",
            _ => id
        };
    }
}
#endif
