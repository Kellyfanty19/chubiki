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
            _engine.OnChubikFound += HandleChubikFound;

            HandleMoodChanged(engine.Player.Mood, engine.GetCurrentMoodLabel());
            UpdateProgress(engine.Player.FoundCount, engine.Chubiks.Count);
        }

        private void OnDestroy() => Unsubscribe();

        public void UpdateTimer(double elapsedSeconds, int? timeLimitSeconds)
        {
            if (timerText == null)
            {
                return;
            }

            timerText.text = timeLimitSeconds.HasValue
                ? $"{elapsedSeconds:F0} / {timeLimitSeconds.Value}с"
                : $"{elapsedSeconds:F0}с";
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
                moodLabelText.text = $"{mood}/100 ({label})";
            }
        }

        private void HandleChubikFound(CharacterRole character)
        {
            if (_engine is not null)
            {
                UpdateProgress(_engine.Player.FoundCount, _engine.Chubiks.Count);
            }
        }

        private void UpdateProgress(int found, int total)
        {
            if (progressText != null)
            {
                progressText.text = $"Чубики: {found}/{total}";
            }
        }

        private void Unsubscribe()
        {
            if (_engine is null)
            {
                return;
            }

            _engine.OnMoodChanged -= HandleMoodChanged;
            _engine.OnChubikFound -= HandleChubikFound;
        }
    }
}
#endif
