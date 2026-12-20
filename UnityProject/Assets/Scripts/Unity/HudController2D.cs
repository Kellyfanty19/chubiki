#if UNITY_5_3_OR_NEWER
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Event-driven Unity 6 (2D) HUD controller using TextMeshProUGUI (TMP_Text) and Unity-safe `!= null` checks.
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

        public void SetVisible(bool visible)
        {
            if (topLeftPanel != null) topLeftPanel.SetActive(visible);
            if (topRightPanel != null) topRightPanel.SetActive(visible);
            if (minimapPanel != null) minimapPanel.SetActive(visible);
        }

        public void Bind(GameEngine engine)
        {
            Unsubscribe();
            _engine = engine;

            _engine.OnMoodChanged += HandleMoodChanged;
            _engine.OnActiveChubikChanged += HandleActiveChubikChanged;
            _engine.OnCharacterMoodChanged += HandleCharacterMoodChanged;
            _engine.OnChubikFound += HandleChubikFound;
            _engine.OnChubikOffended += HandleChubikOffended;

            HandleMoodChanged(engine.DisplayedMood, engine.GetDisplayedMoodLabel());
            UpdateProgress(engine.FoundCount, engine.Chubiks.Count, engine.OffendedCount);
        }

        private void OnDestroy() => Unsubscribe();

        public void UpdateTimer(double elapsedSeconds, int? timeLimitSeconds)
        {
            if (timerText == null)
            {
                return;
            }

            timerText.text = timeLimitSeconds.HasValue
                ? $"{TimeFormatter.FormatDuration(elapsedSeconds)} / {TimeFormatter.FormatDuration(timeLimitSeconds.Value)}"
                : TimeFormatter.FormatDuration(elapsedSeconds);
        }

        public void UpdateHint(string? hint, bool show)
        {
            if (hintText == null)
            {
                return;
            }

            hintText.text = show && !string.IsNullOrWhiteSpace(hint)
                ? hint
                : string.Empty;
        }

        private void HandleMoodChanged(int mood, string label)
        {
            if (moodSlider != null)
            {
                moodSlider.minValue = MoodSystem.MinMood;
                moodSlider.maxValue = MoodSystem.MaxMood;
                moodSlider.value = mood;
            }

            if (moodLabelText != null)
            {
                string prefix = "Общее";
                if (_engine is not null && _engine.ActiveChubik is not null)
                {
                    prefix = FormatChubikName(_engine.ActiveChubik.Name);
                }

                moodLabelText.text = $"{prefix}: {mood}/100 ({label})";
            }
        }

        private void HandleActiveChubikChanged(CharacterRole? active)
        {
            if (_engine is not null)
            {
                HandleMoodChanged(_engine.DisplayedMood, _engine.GetDisplayedMoodLabel());
            }
        }

        private void HandleCharacterMoodChanged(CharacterRole chubik, int mood, string label)
        {
            if (_engine is not null && _engine.ActiveChubik == chubik)
            {
                HandleMoodChanged(mood, label);
            }
        }

        private static string FormatChubikName(string id) =>
            id.ToLowerInvariant() switch
            {
                "plob" => "Плоб",
                "blim" => "Блим",
                "nano" => "Нано",
                "dap" => "Дап",
                _ => id
            };

        private void HandleChubikFound(CharacterRole character)
        {
            if (_engine is not null)
            {
                UpdateProgress(_engine.FoundCount, _engine.Chubiks.Count, _engine.OffendedCount);
            }
        }

        private void HandleChubikOffended(CharacterRole character)
        {
            if (_engine is not null)
            {
                UpdateProgress(_engine.FoundCount, _engine.Chubiks.Count, _engine.OffendedCount);
            }
        }

        private void UpdateProgress(int found, int total, int offended)
        {
            if (progressText != null)
            {
                progressText.text = offended > 0
                    ? $"Чубики: {found}/{total} (обижено: {offended})"
                    : $"Чубики: {found}/{total}";
            }
        }

        private void Unsubscribe()
        {
            if (_engine is null)
            {
                return;
            }

            _engine.OnMoodChanged -= HandleMoodChanged;
            _engine.OnActiveChubikChanged -= HandleActiveChubikChanged;
            _engine.OnCharacterMoodChanged -= HandleCharacterMoodChanged;
            _engine.OnChubikFound -= HandleChubikFound;
            _engine.OnChubikOffended -= HandleChubikOffended;
        }
    }
}
#endif
