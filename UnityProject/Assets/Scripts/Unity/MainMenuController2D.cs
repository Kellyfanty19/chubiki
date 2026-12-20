#if UNITY_5_3_OR_NEWER
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Controls MainMenuPanel, RulesPanel, SavesPanel, IntroRegistrationPanel,
    /// PauseMenuPanel (Esc), and VictoryPanel (completion time + Saves + Main Menu + Quit).
    /// </summary>
    public class MainMenuController2D : MonoBehaviour
    {
        [Header("Core Reference")]
        [SerializeField] private StoryController? storyController;

        [Header("Menu Panels")]
        [SerializeField] private GameObject? mainMenuPanel;
        [SerializeField] private GameObject? difficultySelectPanel;
        [SerializeField] private GameObject? rulesPanel;
        [SerializeField] private GameObject? savesPanel;
        [SerializeField] private GameObject? introRegistrationPanel;
        [SerializeField] private GameObject? loginCard;
        [SerializeField] private GameObject? pauseMenuPanel;
        [SerializeField] private GameObject? victoryPanel;
        [SerializeField] private GameObject? defeatPanel;

        [Header("Victory & Defeat Panel Text")]
        [SerializeField] private TMP_Text? victoryTitleText;
        [SerializeField] private TMP_Text? victoryStatsText;
        [SerializeField] private Transform? victoryChubiksGroup;
        [SerializeField] private TMP_Text? defeatReasonText;

        [Header("Intro Chubiks (UI RectTransform)")]
        [SerializeField] private RectTransform? plob;
        [SerializeField] private RectTransform? blim;
        [SerializeField] private RectTransform? nano;
        [SerializeField] private RectTransform? dap;

        [Header("Scatter Offsets (X < 0 = влево, X > 0 = вправо, Y > 0 = вверх, Y < 0 = вниз)")]
        [SerializeField] private Vector2 plobScatterOffset = new Vector2(-950f, 0f);
        [SerializeField] private Vector2 blimScatterOffset = new Vector2(-850f, -180f);
        [SerializeField] private Vector2 nanoScatterOffset = new Vector2(0f, 1650f);
        [SerializeField] private Vector2 dapScatterOffset = new Vector2(0f, -950f);

        [Header("Intro Hero Lines & Timing")]
        [SerializeField] private GameObject? dialogueBoxPanel;
        [SerializeField] private TMP_Text? heroLineText;
        [SerializeField] private float preScatterPause = 0.6f;
        [SerializeField] private float scatterSpeed = 0.9f;
        [SerializeField] private float lineDelay = 1.6f;

        [Header("Saves / Records Panel")]
        [SerializeField] private TMP_Text? savesListText;

        [Header("Intro Login Input")]
        [SerializeField] private TMP_InputField? loginInput;
        [SerializeField] private TMP_Text? passwordDisplayText;
        [SerializeField] private TMP_Text? loginErrorText;
        [SerializeField] private Button? continueButton;
        [SerializeField] private Button? skipIntroButton;
        [SerializeField] private float autoPasswordCharDelay = 0.06f;

        private Vector2 _plobStart;
        private Vector2 _blimStart;
        private Vector2 _nanoStart;
        private Vector2 _dapStart;
        private bool _positionsCached;

        private Coroutine? _activeIntroRoutine;
        private bool _isSubmittingLogin;
        private bool _isIntroPlaying;
        private GameObject? _returnPanelAfterSaves;

        public bool IsPauseMenuOpen => pauseMenuPanel != null && pauseMenuPanel.activeSelf;
        public bool IsVictoryMenuOpen => victoryPanel != null && victoryPanel.activeSelf;
        public bool IsSavesOpen => savesPanel != null && savesPanel.activeSelf;

        private void Awake()
        {
            CacheChubikStartPositions();

            if (loginInput != null)
            {
                loginInput.onSubmit.AddListener(_ => OnConfirmLoginClicked());
            }
        }

        private void Update()
        {
            if (_isIntroPlaying && !_isSubmittingLogin)
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape))
                {
                    OnSkipIntroClicked();
                }
            }
        }

        private void CacheChubikStartPositions()
        {
            if (_positionsCached)
            {
                return;
            }

            if (plob != null) _plobStart = plob.anchoredPosition;
            if (blim != null) _blimStart = blim.anchoredPosition;
            if (nano != null) _nanoStart = nano.anchoredPosition;
            if (dap != null) _dapStart = dap.anchoredPosition;
            _positionsCached = true;
        }

        public void ShowMainMenu()
        {
            Time.timeScale = 1f;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
            _returnPanelAfterSaves = mainMenuPanel;
            SetActivePanel(mainMenuPanel);
        }

        public void ShowPauseMenu()
        {
            _returnPanelAfterSaves = pauseMenuPanel;
            SetActivePanel(pauseMenuPanel);
        }

        public void HidePauseMenu()
        {
            HideAllPanels();
        }

        public void ShowVictoryMenu(
            GameRecord record,
            string endingTitle = "ВСЕ ЧУБИКИ СОБРАНЫ!",
            string endingDescription = "Все 4 Чубика снова вместе на экране регистрации!",
            int foundCount = 4,
            IReadOnlyList<CharacterRole>? chubiks = null)
        {
            Time.timeScale = 1f;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
            _returnPanelAfterSaves = victoryPanel;

            if (victoryTitleText == null && victoryPanel != null)
            {
                Transform? titleTr = victoryPanel.transform.Find("TitleText");
                if (titleTr != null) victoryTitleText = titleTr.GetComponent<TMP_Text>();
            }

            if (victoryChubiksGroup == null && victoryPanel != null)
            {
                victoryChubiksGroup = victoryPanel.transform.Find("VictoryChubiksGroup");
            }

            if (victoryTitleText != null)
            {
                victoryTitleText.text = endingTitle;
            }

            if (victoryStatsText != null)
            {
                var statsRt = victoryStatsText.GetComponent<RectTransform>();
                if (statsRt != null)
                {
                    statsRt.anchoredPosition = new Vector2(0f, -45f);
                    statsRt.sizeDelta = new Vector2(820f, 175f);
                }

                victoryStatsText.fontSize = 24f;
                victoryStatsText.text =
                    $"{endingDescription}\n\n" +
                    $"Игрок: {record.PlayerName} | Время: {TimeFormatter.FormatDuration(record.TimeSeconds)}\n" +
                    $"Собрано: {foundCount}/4 | Сложность: {record.Difficulty}";
            }

            UpdateVictoryChubiksGroup(foundCount, chubiks);
            SetActivePanel(victoryPanel);
        }

        private void UpdateVictoryChubiksGroup(int foundCount, IReadOnlyList<CharacterRole>? chubiks)
        {
            if (victoryChubiksGroup == null)
            {
                return;
            }

            string[] ids = { "Plob", "Blim", "Nano", "Dap" };
            Vector2[] defaultPositions =
            {
                new Vector2(-150f, 0f),
                new Vector2(-50f, 6f),
                new Vector2(50f, 6f),
                new Vector2(150f, 0f)
            };

            for (int i = 0; i < ids.Length; i++)
            {
                Transform? child = victoryChubiksGroup.Find(ids[i]);
                if (child == null)
                {
                    continue;
                }

                bool visible = true;
                if (chubiks != null)
                {
                    for (int j = 0; j < chubiks.Count; j++)
                    {
                        if (chubiks[j].Name.Equals(ids[i], System.StringComparison.OrdinalIgnoreCase))
                        {
                            visible = chubiks[j].IsFound;
                            break;
                        }
                    }
                }

                child.gameObject.SetActive(visible);
                var rt = child.GetComponent<RectTransform>();
                if (rt != null && visible)
                {
                    rt.anchoredPosition = foundCount == 1
                        ? new Vector2(0f, 6f)
                        : defaultPositions[i];
                }
            }
        }

        public void ShowDefeatMenu(string reason)
        {
            Time.timeScale = 1f;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
            _returnPanelAfterSaves = defeatPanel;

            if (defeatReasonText != null)
            {
                defeatReasonText.text = reason;
            }

            SetActivePanel(defeatPanel);
        }

        public void OnPlayClicked()
        {
            Time.timeScale = 1f;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;

            if (difficultySelectPanel != null)
            {
                SetActivePanel(difficultySelectPanel);
            }
            else
            {
                StartIntroWithDifficulty(DifficultyLevel.Easy);
            }
        }

        public void OnSelectEasyClicked() => StartIntroWithDifficulty(DifficultyLevel.Easy);
        public void OnSelectMediumClicked() => StartIntroWithDifficulty(DifficultyLevel.Medium);
        public void OnSelectHardClicked() => StartIntroWithDifficulty(DifficultyLevel.Hard);

        private void StartIntroWithDifficulty(DifficultyLevel level)
        {
            Time.timeScale = 1f;
            if (storyController != null)
            {
                storyController.SetDifficulty(level);
            }

            CacheChubikStartPositions();
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;

            ResetIntroVisuals();
            SetActivePanel(introRegistrationPanel);
            _activeIntroRoutine = StartCoroutine(PlayIntroSequenceRoutine());
        }

        public void OnRulesClicked()
        {
            _returnPanelAfterSaves = mainMenuPanel;
            SetActivePanel(rulesPanel);
        }

        public void OnSavesClicked()
        {
            if (victoryPanel != null && victoryPanel.activeSelf)
                _returnPanelAfterSaves = victoryPanel;
            else if (pauseMenuPanel != null && pauseMenuPanel.activeSelf)
                _returnPanelAfterSaves = pauseMenuPanel;
            else
                _returnPanelAfterSaves = mainMenuPanel;

            SetActivePanel(savesPanel);
            RefreshSavesList();
        }

        public void OnBackClicked()
        {
            GameObject? target = _returnPanelAfterSaves != null ? _returnPanelAfterSaves : mainMenuPanel;
            SetActivePanel(target);
        }

        public void OnBackToMainMenuClicked()
        {
            if (storyController != null)
            {
                storyController.ReturnToMainMenu();
            }
            else
            {
                ShowMainMenu();
            }
        }

        public void OnResumeClicked()
        {
            if (storyController != null)
            {
                storyController.ResumeFromPause();
            }
            else
            {
                HidePauseMenu();
            }
        }

        public void OnExitClicked()
        {
            Time.timeScale = 1f;
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        public void OnConfirmLoginClicked()
        {
            if (_isSubmittingLogin)
            {
                return;
            }

            string rawLogin = loginInput != null ? loginInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(rawLogin))
            {
                if (loginErrorText != null)
                {
                    loginErrorText.text = "Введите логин (никнейм), чтобы начать!";
                }

                return;
            }

            if (loginErrorText != null)
            {
                loginErrorText.text = string.Empty;
            }

            StopActiveIntroRoutine();
            _isSubmittingLogin = true;
            _activeIntroRoutine = StartCoroutine(AutoTypePasswordAndStartRoutine(rawLogin));
        }

        private void ResetIntroVisuals()
        {
            if (plob != null) plob.anchoredPosition = _plobStart;
            if (blim != null) blim.anchoredPosition = _blimStart;
            if (nano != null) nano.anchoredPosition = _nanoStart;
            if (dap != null) dap.anchoredPosition = _dapStart;

            if (loginCard != null) loginCard.SetActive(false);
            if (loginInput != null)
            {
                loginInput.text = string.Empty;
                loginInput.interactable = loginCard != null;
            }

            if (passwordDisplayText != null) passwordDisplayText.text = string.Empty;
            if (loginErrorText != null) loginErrorText.text = string.Empty;
            if (heroLineText != null) heroLineText.text = string.Empty;
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            if (continueButton != null) continueButton.interactable = false;
            if (skipIntroButton != null) skipIntroButton.gameObject.SetActive(true);
        }

        public void OnSkipIntroClicked()
        {
            if (!_isIntroPlaying && (loginCard == null || loginCard.activeSelf))
            {
                return;
            }

            StopActiveIntroRoutine();
            _isIntroPlaying = false;

            Vector2 effectiveNanoOffset = new Vector2(nanoScatterOffset.x, Mathf.Max(nanoScatterOffset.y, 1650f));
            if (plob != null) plob.anchoredPosition = _plobStart + plobScatterOffset;
            if (blim != null) blim.anchoredPosition = _blimStart + blimScatterOffset;
            if (nano != null) nano.anchoredPosition = _nanoStart + effectiveNanoOffset;
            if (dap != null) dap.anchoredPosition = _dapStart + dapScatterOffset;

            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            if (heroLineText != null) heroLineText.text = string.Empty;
            if (skipIntroButton != null) skipIntroButton.gameObject.SetActive(false);

            if (loginCard != null) loginCard.SetActive(true);
            if (loginInput != null)
            {
                loginInput.interactable = true;
                loginInput.ActivateInputField();
            }

            if (continueButton != null) continueButton.interactable = true;
        }

        private IEnumerator PlayIntroSequenceRoutine()
        {
            _isIntroPlaying = true;
            yield return new WaitForSeconds(preScatterPause);

            if (plob != null || blim != null || nano != null || dap != null)
            {
                Vector2 effectiveNanoOffset = new Vector2(nanoScatterOffset.x, Mathf.Max(nanoScatterOffset.y, 1650f));
                float t = 0f;
                while (t < 1f)
                {
                    t += Time.deltaTime * scatterSpeed;
                    if (plob != null) plob.anchoredPosition = Vector2.Lerp(_plobStart, _plobStart + plobScatterOffset, t);
                    if (blim != null) blim.anchoredPosition = Vector2.Lerp(_blimStart, _blimStart + blimScatterOffset, t);
                    if (nano != null) nano.anchoredPosition = Vector2.Lerp(_nanoStart, _nanoStart + effectiveNanoOffset, Mathf.Clamp01(t * 1.25f));
                    if (dap != null) dap.anchoredPosition = Vector2.Lerp(_dapStart, _dapStart + dapScatterOffset, t);
                    yield return null;
                }
            }

            if (heroLineText != null)
            {
                if (dialogueBoxPanel != null)
                {
                    dialogueBoxPanel.SetActive(true);
                    PrepareDialogueBoxForIntro();
                }

                heroLineText.text = "Стойте, вы куда?";
                yield return new WaitForSeconds(lineDelay);

                heroLineText.text = "*блин, опять разбежались, что-то Claude напутал*";
                yield return new WaitForSeconds(lineDelay);
                if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            }

            _isIntroPlaying = false;
            if (skipIntroButton != null) skipIntroButton.gameObject.SetActive(false);
            if (loginCard != null) loginCard.SetActive(true);
            if (loginInput != null)
            {
                loginInput.interactable = true;
                loginInput.ActivateInputField();
            }

            if (continueButton != null) continueButton.interactable = true;
            _activeIntroRoutine = null;
        }

        private IEnumerator AutoTypePasswordAndStartRoutine(string login)
        {
            if (continueButton != null) continueButton.interactable = false;
            if (loginInput != null) loginInput.interactable = false;

            if (passwordDisplayText != null)
            {
                passwordDisplayText.text = string.Empty;
                const int asteriskCount = 8;

                for (int i = 0; i < asteriskCount; i++)
                {
                    passwordDisplayText.text += "*";
                    yield return new WaitForSeconds(autoPasswordCharDelay);
                }
            }

            yield return new WaitForSeconds(0.2f);

            HideAllPanels();
            _isSubmittingLogin = false;
            _activeIntroRoutine = null;

            bool shouldPlayJsonIntro = heroLineText == null;
            if (storyController != null)
            {
                storyController.BeginGameWithLogin(login, playIntroDialogue: shouldPlayJsonIntro);
            }
        }

        private void PrepareDialogueBoxForIntro()
        {
            if (dialogueBoxPanel == null)
            {
                return;
            }

            Transform? choice0 = dialogueBoxPanel.transform.Find("ChoiceBtn_0");
            if (choice0 != null) choice0.gameObject.SetActive(false);
            Transform? choice1 = dialogueBoxPanel.transform.Find("ChoiceBtn_1");
            if (choice1 != null) choice1.gameObject.SetActive(false);

            Transform? speakerTr = dialogueBoxPanel.transform.Find("DialogueSpeakerText");
            if (speakerTr != null)
            {
                TMP_Text? speakerTmp = speakerTr.GetComponent<TMP_Text>();
                if (speakerTmp != null) speakerTmp.text = "Ты";
            }

            Transform? hintTr = dialogueBoxPanel.transform.Find("DialogueNextHintText");
            if (hintTr != null)
            {
                TMP_Text? hintTmp = hintTr.GetComponent<TMP_Text>();
                if (hintTmp != null) hintTmp.text = "[Space] Пропустить интро";
            }
        }

        private void RefreshSavesList()
        {
            if (savesListText == null)
            {
                return;
            }

            int playerCount = storyController != null ? storyController.GetRegisteredPlayerCount() : 0;
            IReadOnlyList<GameRecord> records = storyController != null
                ? storyController.GetTopRecords()
                : System.Array.Empty<GameRecord>();

            var sb = new StringBuilder();
            if (playerCount > 0)
            {
                sb.AppendLine($"Зарегистрировано игроков в SQL: {playerCount}");
                sb.AppendLine();
            }

            if (records.Count == 0)
            {
                sb.Append("Пока нет сохранённых рекордов.\nПройдите игру, чтобы стать первым!");
                savesListText.text = sb.ToString();
                return;
            }

            for (int i = 0; i < records.Count; i++)
            {
                GameRecord r = records[i];
                sb.AppendLine($"{i + 1}. {r.PlayerName} — {TimeFormatter.FormatDuration(r.TimeSeconds)} | Настроение: {r.FinalMood} | {r.Difficulty}");
            }

            savesListText.text = sb.ToString();
        }

        private void SetActivePanel(GameObject? targetPanel)
        {
            if (mainMenuPanel != null) mainMenuPanel.SetActive(targetPanel == mainMenuPanel);
            if (difficultySelectPanel != null) difficultySelectPanel.SetActive(targetPanel == difficultySelectPanel);
            if (rulesPanel != null) rulesPanel.SetActive(targetPanel == rulesPanel);
            if (savesPanel != null) savesPanel.SetActive(targetPanel == savesPanel);
            if (introRegistrationPanel != null) introRegistrationPanel.SetActive(targetPanel == introRegistrationPanel);
            if (pauseMenuPanel != null) pauseMenuPanel.SetActive(targetPanel == pauseMenuPanel);
            if (victoryPanel != null) victoryPanel.SetActive(targetPanel == victoryPanel);
            if (defeatPanel != null) defeatPanel.SetActive(targetPanel == defeatPanel);
        }

        private void HideAllPanels()
        {
            SetActivePanel(null);
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
        }

        private void StopActiveIntroRoutine()
        {
            _isIntroPlaying = false;
            if (_activeIntroRoutine != null)
            {
                StopCoroutine(_activeIntroRoutine);
                _activeIntroRoutine = null;
            }
        }
    }
}
#endif
