#if UNITY_5_3_OR_NEWER
#nullable enable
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
    /// Управляет всеми экранами меню: главное меню, выбор сложности, интро с разлётом 4 Чубиков и авто-паролем,
    /// правила, пауза (Esc), экраны победы/поражения и прокручиваемая таблица рекордов (до 100 записей).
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
        [SerializeField] private ScrollRect? savesScrollRect;
        [SerializeField] private RectTransform? savesContent;
        [SerializeField] private TMP_Text? savesMetaText;
        [SerializeField] private TMP_FontAsset? savesTableFont;

        [Header("Intro Login Input")]
        [SerializeField] private TMP_InputField? loginInput;
        [SerializeField] private TMP_InputField? passwordInput;
        [SerializeField] private TMP_Text? passwordDisplayText;
        [SerializeField] private TMP_Text? loginErrorText;
        [SerializeField] private Button? continueButton;
        [SerializeField] private Button? authModeToggleButton;
        [SerializeField] private TMP_Text? authModeToggleText;
        [SerializeField] private Button? skipIntroButton;

        private Vector2 _plobStart, _blimStart, _nanoStart, _dapStart;
        private bool _positionsCached, _isSubmittingLogin, _isIntroPlaying, _isRegisterMode = true;
        private Coroutine? _activeIntroRoutine;
        private GameObject? _returnPanelAfterSaves;

        public readonly struct FixedButtonRect
        {
            public readonly string Name;
            public readonly Vector2 AnchorMin;
            public readonly Vector2 AnchorMax;

            public FixedButtonRect(string name, Vector2 anchorMin, Vector2 anchorMax)
            {
                Name = name;
                AnchorMin = anchorMin;
                AnchorMax = anchorMax;
            }
        }

        /// <summary>Константные пропорциональные координаты кнопок главного меню (не съезжают на любом соотношении сторон).</summary>
        public static readonly FixedButtonRect[] MainMenuButtonLayout =
        {
            new("Btn_Play",  new Vector2(0.048f, 0.568f), new Vector2(0.353f, 0.726f)),
            new("Btn_Rules", new Vector2(0.055f, 0.470f), new Vector2(0.345f, 0.585f)),
            new("Btn_Saves", new Vector2(0.055f, 0.372f), new Vector2(0.345f, 0.487f)),
            new("Btn_Exit",  new Vector2(0.055f, 0.274f), new Vector2(0.345f, 0.389f))
        };

        /// <summary>Жёстко закрепляет 4 кнопки главного меню на их константных якорях.</summary>
        public static void ApplyFixedMainMenuButtonLayout(Transform? mainMenuTransform)
        {
            if (mainMenuTransform == null) return;
            for (int i = 0; i < MainMenuButtonLayout.Length; i++)
            {
                FixedButtonRect spec = MainMenuButtonLayout[i];
                Transform? child = mainMenuTransform.Find(spec.Name);
                if (child == null) continue;
                RectTransform? rt = child.GetComponent<RectTransform>();
                if (rt == null) continue;

                rt.anchorMin = spec.AnchorMin;
                rt.anchorMax = spec.AnchorMax;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one;
            }
        }

        public bool IsPauseMenuOpen => pauseMenuPanel != null && pauseMenuPanel.activeSelf;
        public bool IsVictoryMenuOpen => victoryPanel != null && victoryPanel.activeSelf;
        public bool IsSavesOpen => savesPanel != null && savesPanel.activeSelf;

        private void Awake()
        {
            CacheChubikStartPositions();
            ApplyFixedMainMenuButtonLayout(mainMenuPanel != null ? mainMenuPanel.transform : null);
            EnsureAuthUiControls();
            PrepareInitialPanelState();
            if (loginInput != null)
            {
                loginInput.onSubmit.AddListener(_ =>
                {
                    if (passwordInput != null && string.IsNullOrEmpty(passwordInput.text))
                        passwordInput.ActivateInputField();
                    else
                        OnConfirmLoginClicked();
                });
            }
            if (passwordInput != null) passwordInput.onSubmit.AddListener(_ => OnConfirmLoginClicked());
            UpdateAuthModeLabels();
        }

        /// <summary>Заменяет декоративный автопароль на реальное поле ввода TMP_InputField (Password) и добавляет кнопку режима Вход/Регистрация.</summary>
        private void EnsureAuthUiControls()
        {
            if (passwordDisplayText != null) passwordDisplayText.gameObject.SetActive(false);
            if (loginInput == null) return;

            Transform parent = loginInput.transform.parent;
            RectTransform? loginRt = loginInput.GetComponent<RectTransform>();
            if (passwordInput == null)
            {
                Transform? existing = parent.Find("PasswordInputField");
                if (existing != null) passwordInput = existing.GetComponent<TMP_InputField>();
            }

            if (passwordInput == null)
            {
                GameObject passGo = Instantiate(loginInput.gameObject, parent);
                passGo.name = "PasswordInputField";
                passwordInput = passGo.GetComponent<TMP_InputField>();
                RectTransform? passRt = passGo.GetComponent<RectTransform>();
                if (passRt != null && loginRt != null)
                {
                    passRt.anchorMin = loginRt.anchorMin;
                    passRt.anchorMax = loginRt.anchorMax;
                    passRt.pivot = loginRt.pivot;
                    passRt.sizeDelta = loginRt.sizeDelta;
                    float y = passwordDisplayText != null ? passwordDisplayText.rectTransform.anchoredPosition.y : loginRt.anchoredPosition.y - 77f;
                    passRt.anchoredPosition = new Vector2(loginRt.anchoredPosition.x, y);
                }
                if (passwordInput != null)
                {
                    passwordInput.text = string.Empty;
                    if (passwordInput.placeholder is TMP_Text ph) ph.text = "Пароль...";
                    passwordInput.onSubmit.RemoveAllListeners();
                }
            }

            if (passwordInput != null)
            {
                passwordInput.contentType = TMP_InputField.ContentType.Password;
                passwordInput.asteriskChar = '*';
                passwordInput.ForceLabelUpdate();
            }

            if (authModeToggleButton == null && parent != null && loginRt != null)
            {
                Transform? existingBtn = parent.Find("AuthModeToggleButton");
                if (existingBtn != null)
                {
                    authModeToggleButton = existingBtn.GetComponent<Button>();
                    authModeToggleText = existingBtn.GetComponentInChildren<TMP_Text>();
                }
                else
                {
                    var btnGo = new GameObject("AuthModeToggleButton", typeof(RectTransform), typeof(Image), typeof(Button));
                    btnGo.transform.SetParent(parent, false);
                    var rt = btnGo.GetComponent<RectTransform>();
                    rt.anchorMin = loginRt.anchorMin;
                    rt.anchorMax = loginRt.anchorMax;
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(Mathf.Max(220f, loginRt.sizeDelta.x), 34f);
                    float passY = passwordInput != null ? passwordInput.GetComponent<RectTransform>().anchoredPosition.y : loginRt.anchoredPosition.y - 77f;
                    rt.anchoredPosition = new Vector2(loginRt.anchoredPosition.x, passY - 48f);

                    var img = btnGo.GetComponent<Image>();
                    img.color = new Color(1f, 0.90f, 0.94f, 0.96f);
                    authModeToggleButton = btnGo.GetComponent<Button>();
                    authModeToggleButton.targetGraphic = img;

                    var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                    txtGo.transform.SetParent(btnGo.transform, false);
                    var txtRt = txtGo.GetComponent<RectTransform>();
                    txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
                    txtRt.offsetMin = Vector2.zero; txtRt.offsetMax = Vector2.zero;
                    authModeToggleText = txtGo.GetComponent<TextMeshProUGUI>();
                    authModeToggleText.alignment = TextAlignmentOptions.Center;
                    authModeToggleText.fontSize = 18f;
                    authModeToggleText.color = new Color(0.75f, 0.16f, 0.40f, 1f);
                    if (savesTableFont != null) authModeToggleText.font = savesTableFont;
                }
            }

            if (authModeToggleButton != null)
            {
                authModeToggleButton.onClick.RemoveAllListeners();
                authModeToggleButton.onClick.AddListener(ToggleAuthMode);
            }
        }

        public void ToggleAuthMode()
        {
            _isRegisterMode = !_isRegisterMode;
            if (loginErrorText != null) loginErrorText.text = string.Empty;
            UpdateAuthModeLabels();
        }

        private void UpdateAuthModeLabels()
        {
            if (authModeToggleText != null)
                authModeToggleText.text = _isRegisterMode ? "Режим: Регистрация (перекл. на Вход)" : "Режим: Вход (перекл. на Регистрацию)";
            if (continueButton != null)
            {
                TMP_Text? btnText = continueButton.GetComponentInChildren<TMP_Text>();
                if (btnText != null) btnText.text = _isRegisterMode ? "Создать" : "Войти";
            }
        }

        /// <summary>Гарантирует чистое состояние UI в кадре 0 без мелькания лишних панелей и кнопок.</summary>
        public void PrepareInitialPanelState()
        {
            ApplyFixedMainMenuButtonLayout(mainMenuPanel != null ? mainMenuPanel.transform : null);
            SetActivePanel(mainMenuPanel);
            if (loginCard != null) loginCard.SetActive(false);
            if (dialogueBoxPanel != null)
            {
                dialogueBoxPanel.SetActive(false);
                HideDialogueChoiceButtons();
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Tab) && introRegistrationPanel != null && introRegistrationPanel.activeSelf && !_isIntroPlaying && !_isSubmittingLogin)
            {
                if (loginInput != null && loginInput.isFocused && passwordInput != null) passwordInput.ActivateInputField();
                else if (passwordInput != null && passwordInput.isFocused && loginInput != null) loginInput.ActivateInputField();
            }

            if (!_isIntroPlaying || _isSubmittingLogin) return;
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Escape))
                OnSkipIntroClicked();
        }

        // --- Переключение экранов меню ---

        public void ShowMainMenu()
        {
            ResetMenuFlowState();
            ApplyFixedMainMenuButtonLayout(mainMenuPanel != null ? mainMenuPanel.transform : null);
            _returnPanelAfterSaves = mainMenuPanel;
            SetActivePanel(mainMenuPanel);
        }

        public void ShowPauseMenu()
        {
            _returnPanelAfterSaves = pauseMenuPanel;
            SetActivePanel(pauseMenuPanel);
        }

        public void HidePauseMenu() => SetActivePanel(null);

        /// <summary>Показывает экран концовки (4/4, 3/4, 2/4 или 1/4 «Любимчик!») и оставляет только найденных маскотов.</summary>
        public void ShowVictoryMenu(
            GameRecord record,
            string endingTitle = "ВСЕ ЧУБИКИ СОБРАНЫ!",
            string endingDescription = "Все 4 Чубика снова вместе на экране регистрации!",
            int foundCount = 4,
            IReadOnlyList<CharacterRole>? chubiks = null)
        {
            ResetMenuFlowState();
            _returnPanelAfterSaves = victoryPanel;

            if (victoryTitleText == null && victoryPanel != null)
            {
                Transform? titleTr = victoryPanel.transform.Find("TitleText");
                if (titleTr != null) victoryTitleText = titleTr.GetComponent<TMP_Text>();
            }
            if (victoryChubiksGroup == null && victoryPanel != null)
                victoryChubiksGroup = victoryPanel.transform.Find("VictoryChubiksGroup");

            if (victoryTitleText != null) victoryTitleText.text = endingTitle;
            if (victoryStatsText != null)
            {
                var rt = victoryStatsText.GetComponent<RectTransform>();
                if (rt != null)
                {
                    rt.anchoredPosition = new Vector2(0f, -45f);
                    rt.sizeDelta = new Vector2(860f, 200f);
                }
                victoryStatsText.fontSize = 28f;
                victoryStatsText.text =
                    $"{endingDescription}\n\n" +
                    $"Игрок: {record.PlayerName} | Время: {TimeFormatter.FormatDuration(record.TimeSeconds)}\n" +
                    $"Собрано: {foundCount}/4 | Сложность: {record.Difficulty}";
            }

            UpdateVictoryChubiksGroup(foundCount, chubiks);
            SetActivePanel(victoryPanel);
        }

        public void ShowDefeatMenu(string reason)
        {
            ResetMenuFlowState();
            _returnPanelAfterSaves = defeatPanel;
            if (defeatReasonText != null) defeatReasonText.text = reason;
            SetActivePanel(defeatPanel);
        }

        public void OnPlayClicked()
        {
            ResetMenuFlowState();
            if (difficultySelectPanel != null) SetActivePanel(difficultySelectPanel);
            else StartIntroWithDifficulty(DifficultyLevel.Easy);
        }

        public void OnSelectEasyClicked() => StartIntroWithDifficulty(DifficultyLevel.Easy);
        public void OnSelectMediumClicked() => StartIntroWithDifficulty(DifficultyLevel.Medium);
        public void OnSelectHardClicked() => StartIntroWithDifficulty(DifficultyLevel.Hard);

        public void OnRulesClicked()
        {
            _returnPanelAfterSaves = mainMenuPanel;
            SetActivePanel(rulesPanel);
        }

        public void OnSavesClicked()
        {
            if (victoryPanel != null && victoryPanel.activeSelf) _returnPanelAfterSaves = victoryPanel;
            else if (pauseMenuPanel != null && pauseMenuPanel.activeSelf) _returnPanelAfterSaves = pauseMenuPanel;
            else _returnPanelAfterSaves = mainMenuPanel;

            SetActivePanel(savesPanel);
            RefreshSavesList();
        }

        public void OnBackClicked() =>
            SetActivePanel(_returnPanelAfterSaves != null ? _returnPanelAfterSaves : mainMenuPanel);

        public void OnBackToMainMenuClicked()
        {
            if (storyController != null) storyController.ReturnToMainMenu();
            else ShowMainMenu();
        }

        public void OnResumeClicked()
        {
            if (storyController != null) storyController.ResumeFromPause();
            else HidePauseMenu();
        }

        public void OnExitClicked()
        {
            Time.timeScale = 1f;
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        // --- Интро-сцена регистрации и авто-печать пароля ---

        public void OnConfirmLoginClicked()
        {
            if (_isSubmittingLogin) return;
            string rawLogin = loginInput != null ? loginInput.text.Trim() : string.Empty;
            string rawPassword = passwordInput != null ? passwordInput.text : string.Empty;

            if (string.IsNullOrWhiteSpace(rawLogin))
            {
                if (loginErrorText != null) loginErrorText.text = "Введите логин (3–20 символов без пробелов)!";
                return;
            }
            if (rawPassword.Length < 4)
            {
                if (loginErrorText != null) loginErrorText.text = "Пароль должен содержать минимум 4 символа!";
                if (passwordInput != null) passwordInput.ActivateInputField();
                return;
            }

            if (storyController != null)
            {
                AuthResult auth = storyController.AuthenticateAndBeginGame(
                    rawLogin, rawPassword, _isRegisterMode, playIntroDialogue: heroLineText == null);
                if (!auth.Success)
                {
                    if (loginErrorText != null) loginErrorText.text = auth.ErrorMessage;
                    return;
                }
            }

            if (loginErrorText != null) loginErrorText.text = string.Empty;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
            HideAllPanels();
        }

        public void OnSkipIntroClicked()
        {
            if (!_isIntroPlaying && (loginCard == null || loginCard.activeSelf)) return;

            StopActiveIntroRoutine();
            ApplyScatterProgress(1f);

            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            if (heroLineText != null) heroLineText.text = string.Empty;
            ShowLoginCard();
        }

        private void StartIntroWithDifficulty(DifficultyLevel level)
        {
            ResetMenuFlowState();
            if (storyController != null) storyController.SetDifficulty(level);
            CacheChubikStartPositions();
            ResetIntroVisuals();
            SetActivePanel(introRegistrationPanel);
            _activeIntroRoutine = StartCoroutine(PlayIntroSequenceRoutine());
        }

        private IEnumerator PlayIntroSequenceRoutine()
        {
            _isIntroPlaying = true;
            yield return new WaitForSeconds(preScatterPause);

            if (plob != null || blim != null || nano != null || dap != null)
            {
                for (float t = 0f; t < 1f; t += Time.deltaTime * scatterSpeed)
                {
                    ApplyScatterProgress(t);
                    yield return null;
                }
                ApplyScatterProgress(1f);
            }

            if (heroLineText != null)
            {
                heroLineText.maxVisibleCharacters = int.MaxValue;
                if (dialogueBoxPanel != null)
                {
                    PrepareDialogueBoxForIntro();
                    dialogueBoxPanel.SetActive(true);
                }

                heroLineText.text = "Стойте, вы куда?";
                yield return new WaitForSeconds(lineDelay);
                heroLineText.text = "*блин, опять разбежались, что-то Claude напутал*";
                yield return new WaitForSeconds(lineDelay);
                if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            }

            _isIntroPlaying = false;
            ShowLoginCard();
            _activeIntroRoutine = null;
        }

        /// <summary>Плавно раскладывает 4 маскотов в интро (SmoothStep; Нано улетает выше остальных).</summary>
        private void ApplyScatterProgress(float t)
        {
            float ct = Mathf.Clamp01(t);
            float eased = ct * ct * (3f - 2f * ct);
            float pt = Mathf.Pow(ct, 1.65f);
            float plobEased = pt * pt * (3f - 2f * pt);
            float nt = Mathf.Clamp01(t * 1.85f);
            float nanoEased = nt * nt * (3f - 2f * nt);
            Vector2 nanoOffset = new Vector2(nanoScatterOffset.x, Mathf.Max(nanoScatterOffset.y, 1650f));

            if (plob != null) plob.anchoredPosition = Vector2.Lerp(_plobStart, _plobStart + plobScatterOffset, plobEased);
            if (blim != null) blim.anchoredPosition = Vector2.Lerp(_blimStart, _blimStart + blimScatterOffset, eased);
            if (nano != null) nano.anchoredPosition = Vector2.Lerp(_nanoStart, _nanoStart + nanoOffset, nanoEased);
            if (dap != null) dap.anchoredPosition = Vector2.Lerp(_dapStart, _dapStart + dapScatterOffset, eased);
        }

        private void ShowLoginCard()
        {
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            if (skipIntroButton != null) skipIntroButton.gameObject.SetActive(false);
            if (loginCard != null) loginCard.SetActive(true);
            if (passwordDisplayText != null) passwordDisplayText.gameObject.SetActive(false);
            if (loginInput != null)
            {
                loginInput.interactable = true;
                loginInput.ActivateInputField();
            }
            if (passwordInput != null)
            {
                passwordInput.gameObject.SetActive(true);
                passwordInput.interactable = true;
            }
            if (authModeToggleButton != null)
            {
                authModeToggleButton.gameObject.SetActive(true);
                authModeToggleButton.interactable = true;
            }
            UpdateAuthModeLabels();
            if (continueButton != null) continueButton.interactable = true;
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
            if (passwordInput != null)
            {
                passwordInput.text = string.Empty;
                passwordInput.interactable = loginCard != null;
                passwordInput.gameObject.SetActive(loginCard != null);
            }
            if (passwordDisplayText != null)
            {
                passwordDisplayText.text = string.Empty;
                passwordDisplayText.gameObject.SetActive(false);
            }
            if (authModeToggleButton != null) authModeToggleButton.gameObject.SetActive(loginCard != null);
            if (loginErrorText != null) loginErrorText.text = string.Empty;
            if (heroLineText != null) heroLineText.text = string.Empty;
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            if (continueButton != null) continueButton.interactable = false;
            if (skipIntroButton != null) skipIntroButton.gameObject.SetActive(true);
        }

        private void PrepareDialogueBoxForIntro()
        {
            if (dialogueBoxPanel == null) return;
            HideDialogueChoiceButtons();
            if (heroLineText != null) heroLineText.maxVisibleCharacters = int.MaxValue;

            Transform? speakerTr = dialogueBoxPanel.transform.Find("SpeakerNameText");
            if (speakerTr == null) speakerTr = dialogueBoxPanel.transform.Find("DialogueSpeakerText");
            if (speakerTr != null)
            {
                TMP_Text? speakerTmp = speakerTr.GetComponent<TMP_Text>();
                if (speakerTmp != null)
                {
                    speakerTmp.text = "Ты";
                    speakerTmp.color = new Color(0.90f, 0.15f, 0.42f, 1f);
                }
            }

            Transform? badgeTr = dialogueBoxPanel.transform.Find("SpeakerBadge");
            if (badgeTr != null)
            {
                Image? badgeImg = badgeTr.GetComponent<Image>();
                if (badgeImg != null) badgeImg.color = Color.white;
            }

            Transform? hintTr = dialogueBoxPanel.transform.Find("DialogueNextHintText");
            if (hintTr != null)
            {
                TMP_Text? hintTmp = hintTr.GetComponent<TMP_Text>();
                if (hintTmp != null) hintTmp.text = "[Space] Пропустить интро";
            }
        }

        private void UpdateVictoryChubiksGroup(int foundCount, IReadOnlyList<CharacterRole>? chubiks)
        {
            if (victoryChubiksGroup == null) return;

            string[] ids = { "Plob", "Blim", "Nano", "Dap" };
            Vector2[] positions = { new(-150f, 0f), new(-50f, 6f), new(50f, 6f), new(150f, 0f) };

            for (int i = 0; i < ids.Length; i++)
            {
                Transform? child = victoryChubiksGroup.Find(ids[i]);
                if (child == null) continue;

                bool visible = true;
                if (chubiks is not null)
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
                if (rt != null && visible) rt.anchoredPosition = foundCount == 1 ? new Vector2(0f, 6f) : positions[i];
            }
        }

        // --- Прокручиваемая таблица рекордов (до 100 записей) ---

        private void RefreshSavesList()
        {
            int playerCount = storyController != null ? storyController.GetRegisteredPlayerCount() : 0;
            IReadOnlyList<GameRecord> records = storyController != null
                ? storyController.GetTopRecords(100)
                : System.Array.Empty<GameRecord>();

            if (savesMetaText != null)
                savesMetaText.text = playerCount > 0
                    ? $"Игроков в SQL: {playerCount}   •   Показано записей: {records.Count} (до 100)"
                    : $"Показано записей: {records.Count} (до 100)";

            if (savesContent != null)
            {
                if (savesListText != null) savesListText.gameObject.SetActive(false);
                // Очищаем старые строки перед повторным открытием, чтобы не было дублей
                for (int i = savesContent.childCount - 1; i >= 0; i--) Destroy(savesContent.GetChild(i).gameObject);

                TMP_FontAsset? font = savesTableFont != null ? savesTableFont : (savesListText != null ? savesListText.font : null);
                if (records.Count == 0) CreateEmptyRecordsRow(font);
                else for (int i = 0; i < records.Count; i++) CreateRecordRow(i, records[i], font);

                Canvas.ForceUpdateCanvases();
                if (savesScrollRect != null) savesScrollRect.verticalNormalizedPosition = 1f;
                return;
            }

            // Резервный текстовый вывод, если сцена ещё не пересобиралась через ChubikiSceneSetup
            if (savesListText == null) return;
            var sb = new StringBuilder();
            if (playerCount > 0) sb.AppendLine($"Зарегистрировано игроков в SQL: {playerCount}\n");
            if (records.Count == 0)
                sb.Append("Пока нет сохранённых рекордов.\nПройдите игру, чтобы стать первым!");
            else
                for (int i = 0; i < records.Count; i++)
                    sb.AppendLine($"{i + 1}. {records[i].PlayerName} — {records[i].EndingTitle} ({records[i].FoundCount}/4) • {TimeFormatter.FormatDuration(records[i].TimeSeconds)} • {records[i].Difficulty}");
            savesListText.text = sb.ToString();
        }

        private void CreateEmptyRecordsRow(TMP_FontAsset? font)
        {
            if (savesContent == null) return;
            var row = CreateRowBox("EmptyRow", 90f, new Color(1f, 0.976f, 0.969f, 0.94f));
            CreateRowCell(row, "Message", "Пока нет сохранённых рекордов.\nПройди игру, чтобы появиться в таблице!",
                0.04f, 0.96f, TextAlignmentOptions.Center, new Color(0.28f, 0.22f, 0.26f, 1f), font, false, 23f);
        }

        private void CreateRecordRow(int index, GameRecord r, TMP_FontAsset? font)
        {
            if (savesContent == null) return;
            Color bg = index == 0
                ? new Color(1.00f, 0.961f, 0.839f, 1f)
                : (index % 2 == 0 ? new Color(1.00f, 0.976f, 0.969f, 1f) : new Color(1.00f, 0.922f, 0.906f, 1f));
            Color mainText = new Color(0.14f, 0.12f, 0.16f, 1f);
            Color foundColor = r.FoundCount switch
            {
                >= 4 => new Color(0.11f, 0.54f, 0.29f, 1f),
                >= 2 => new Color(0.77f, 0.46f, 0.00f, 1f),
                1 => new Color(0.85f, 0.17f, 0.42f, 1f),
                _ => new Color(0.48f, 0.42f, 0.45f, 1f)
            };

            Transform row = CreateRowBox($"RecordRow_{index + 1}", 48f, bg);
            CreateRowCell(row, "Rank", (index + 1).ToString(), 0.00f, 0.06f, TextAlignmentOptions.Center,
                index == 0 ? new Color(0.75f, 0.45f, 0.00f, 1f) : mainText, font, true, 21f);
            CreateRowCell(row, "Player", r.PlayerName, 0.06f, 0.25f, TextAlignmentOptions.MidlineLeft, mainText, font, true, 21f);
            CreateRowCell(row, "Ending", r.EndingTitle, 0.25f, 0.57f, TextAlignmentOptions.MidlineLeft, mainText, font, false, 20f);
            CreateRowCell(row, "Found", $"{r.FoundCount}/4", 0.57f, 0.70f, TextAlignmentOptions.Center, foundColor, font, true, 21f);
            CreateRowCell(row, "Time", TimeFormatter.FormatDuration(r.TimeSeconds), 0.70f, 0.85f, TextAlignmentOptions.Center, mainText, font, true, 21f);
            CreateRowCell(row, "Diff", r.Difficulty.ToString(), 0.85f, 1.00f, TextAlignmentOptions.Center, new Color(0.38f, 0.30f, 0.35f, 1f), font, false, 20f);
        }

        private Transform CreateRowBox(string name, float height, Color bgColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(savesContent, worldPositionStays: false);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            var img = go.GetComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = false;
            return go.transform;
        }

        private static void CreateRowCell(
            Transform parent, string name, string text, float minX, float maxX,
            TextAlignmentOptions align, Color color, TMP_FontAsset? font, bool bold, float maxSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, worldPositionStays: false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(minX, 0f);
            rt.anchorMax = new Vector2(maxX, 1f);
            rt.offsetMin = new Vector2(6f, 2f);
            rt.offsetMax = new Vector2(-6f, -2f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontSize = maxSize;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 15f;
            tmp.fontSizeMax = maxSize;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            if (font != null) tmp.font = font;
        }

        // --- Общие утилиты меню ---

        private void CacheChubikStartPositions()
        {
            if (_positionsCached) return;
            if (plob != null) _plobStart = plob.anchoredPosition;
            if (blim != null) _blimStart = blim.anchoredPosition;
            if (nano != null) _nanoStart = nano.anchoredPosition;
            if (dap != null) _dapStart = dap.anchoredPosition;
            _positionsCached = true;
        }

        private void ResetMenuFlowState()
        {
            Time.timeScale = 1f;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
        }

        private void SetActivePanel(GameObject? target)
        {
            TogglePanel(mainMenuPanel, target);
            TogglePanel(difficultySelectPanel, target);
            TogglePanel(rulesPanel, target);
            TogglePanel(savesPanel, target);
            TogglePanel(introRegistrationPanel, target);
            TogglePanel(pauseMenuPanel, target);
            TogglePanel(victoryPanel, target);
            TogglePanel(defeatPanel, target);
        }

        private static void TogglePanel(GameObject? panel, GameObject? target)
        {
            if (panel != null) panel.SetActive(panel == target);
        }

        private void HideDialogueChoiceButtons()
        {
            if (dialogueBoxPanel == null) return;
            for (int i = 0; i < 3; i++)
            {
                Transform? choice = dialogueBoxPanel.transform.Find($"ChoiceBtn_{i}");
                if (choice != null) choice.gameObject.SetActive(false);
            }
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
