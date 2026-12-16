#if UNITY_5_3_OR_NEWER
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Chubiki.Models;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Controls MainMenuPanel (Play / Rules / Saves / Exit), RulesPanel, SavesPanel,
    /// and IntroRegistrationPanel (5-second intro + Login TMP_InputField + decorative "********" password).
    /// </summary>
    public class MainMenuController2D : MonoBehaviour
    {
        [Header("Core Reference")]
        [SerializeField] private StoryController? storyController;

        [Header("Menu Panels")]
        [SerializeField] private GameObject? mainMenuPanel;
        [SerializeField] private GameObject? rulesPanel;
        [SerializeField] private GameObject? savesPanel;
        [SerializeField] private GameObject? introRegistrationPanel;

        [Header("Saves / Records Panel")]
        [SerializeField] private TMP_Text? savesListText;

        [Header("Intro Registration Panel")]
        [SerializeField] private TMP_InputField? loginInput;
        [SerializeField] private TMP_Text? passwordDisplayText;
        [SerializeField] private TMP_Text? loginErrorText;
        [SerializeField] private TMP_Text? introCountdownText;
        [SerializeField] private Button? continueButton;
        [SerializeField] private float introWaitSeconds = 5f;
        [SerializeField] private float autoPasswordCharDelay = 0.06f;

        private Coroutine? _activeIntroRoutine;
        private bool _isSubmittingLogin;

        public void ShowMainMenu()
        {
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
            SetActivePanel(mainMenuPanel);
        }

        /// <summary>
        /// Button: Play -> hides MainMenuPanel and opens IntroRegistrationPanel.
        /// </summary>
        public void OnPlayClicked()
        {
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;

            if (loginInput is not null)
            {
                loginInput.text = string.Empty;
            }

            if (passwordDisplayText is not null)
            {
                passwordDisplayText.text = string.Empty;
            }

            if (loginErrorText is not null)
            {
                loginErrorText.text = string.Empty;
            }

            SetActivePanel(introRegistrationPanel);

            if (introWaitSeconds > 0f)
            {
                _activeIntroRoutine = StartCoroutine(RunIntroCountdownRoutine());
            }
            else if (continueButton is not null)
            {
                continueButton.interactable = true;
            }
        }

        /// <summary>
        /// Button: Rules -> opens RulesPanel with world description and Back button.
        /// </summary>
        public void OnRulesClicked() => SetActivePanel(rulesPanel);

        /// <summary>
        /// Button: Saves -> opens SavesPanel and displays Top-5 records from RecordManager (later SQL).
        /// </summary>
        public void OnSavesClicked()
        {
            SetActivePanel(savesPanel);
            RefreshSavesList();
        }

        /// <summary>
        /// Button: Back -> returns from Rules/Saves/Intro to MainMenuPanel.
        /// </summary>
        public void OnBackToMainMenuClicked() => ShowMainMenu();

        /// <summary>
        /// Button: Exit -> quits application (and stops Play Mode in Unity Editor).
        /// </summary>
        public void OnExitClicked()
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        /// <summary>
        /// Button: Continue / Forward on IntroRegistrationPanel.
        /// Validates Login, plays decorative "********" password animation, then starts the game.
        /// </summary>
        public void OnConfirmLoginClicked()
        {
            if (_isSubmittingLogin)
            {
                return;
            }

            string rawLogin = loginInput is not null ? loginInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(rawLogin))
            {
                if (loginErrorText is not null)
                {
                    loginErrorText.text = "Введите логин (никнейм), чтобы начать!";
                }

                return;
            }

            if (loginErrorText is not null)
            {
                loginErrorText.text = string.Empty;
            }

            StopActiveIntroRoutine();
            _isSubmittingLogin = true;
            _activeIntroRoutine = StartCoroutine(AutoTypePasswordAndStartRoutine(rawLogin));
        }

        private IEnumerator RunIntroCountdownRoutine()
        {
            if (continueButton is not null)
            {
                continueButton.interactable = false;
            }

            float remaining = introWaitSeconds;
            while (remaining > 0f)
            {
                if (introCountdownText is not null)
                {
                    introCountdownText.text = $"Чубики разбегаются... ({Mathf.CeilToInt(remaining)}с)";
                }

                yield return null;
                remaining -= Time.deltaTime;
            }

            if (introCountdownText is not null)
            {
                introCountdownText.text = "Введите логин и нажмите «Вперёд»!";
            }

            if (continueButton is not null)
            {
                continueButton.interactable = true;
            }

            _activeIntroRoutine = null;
        }

        private IEnumerator AutoTypePasswordAndStartRoutine(string login)
        {
            if (continueButton is not null)
            {
                continueButton.interactable = false;
            }

            if (passwordDisplayText is not null)
            {
                passwordDisplayText.text = string.Empty;
                const int asteriskCount = 8;

                for (int i = 0; i < asteriskCount; i++)
                {
                    passwordDisplayText.text += "*";
                    yield return new WaitForSeconds(autoPasswordCharDelay);
                }
            }

            HideAllPanels();
            _isSubmittingLogin = false;
            _activeIntroRoutine = null;

            storyController?.BeginGameWithLogin(login);
        }

        private void RefreshSavesList()
        {
            if (savesListText is null)
            {
                return;
            }

            IReadOnlyList<GameRecord> records = storyController?.GetTopRecords()
                ?? System.Array.Empty<GameRecord>();

            if (records.Count == 0)
            {
                savesListText.text = "Пока нет сохранённых рекордов.\nПройдите игру, чтобы стать первым!";
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < records.Count; i++)
            {
                GameRecord r = records[i];
                sb.AppendLine($"{i + 1}. {r.PlayerName} — {r.TimeSeconds:F1}с | Настроение: {r.FinalMood} | {r.Difficulty}");
            }

            savesListText.text = sb.ToString();
        }

        private void SetActivePanel(GameObject? targetPanel)
        {
            if (mainMenuPanel is not null) mainMenuPanel.SetActive(targetPanel == mainMenuPanel);
            if (rulesPanel is not null) rulesPanel.SetActive(targetPanel == rulesPanel);
            if (savesPanel is not null) savesPanel.SetActive(targetPanel == savesPanel);
            if (introRegistrationPanel is not null) introRegistrationPanel.SetActive(targetPanel == introRegistrationPanel);
        }

        private void HideAllPanels() => SetActivePanel(null);

        private void StopActiveIntroRoutine()
        {
            if (_activeIntroRoutine is not null)
            {
                StopCoroutine(_activeIntroRoutine);
                _activeIntroRoutine = null;
            }
        }
    }
}
#endif

