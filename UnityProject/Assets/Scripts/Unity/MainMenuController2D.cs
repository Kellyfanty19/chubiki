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
        [SerializeField] private Button? loginTabButton;
        [SerializeField] private Button? registerTabButton;
        [SerializeField] private Button? passwordEyeButton;
        [SerializeField] private Button? skipIntroButton;

        private Image? _loginTabBg, _registerTabBg;
        private TMP_Text? _loginTabText, _registerTabText, _submitButtonText;
        private Slider? _masterVolSlider, _voiceVolSlider, _sfxVolSlider, _musicVolSlider;
        private TMP_Text? _masterVolLabel, _voiceVolLabel, _sfxVolLabel, _musicVolLabel, _muteBtnText;
        private GameObject? _resumePromptCard;
        private TMP_Text? _resumePromptDetailsText;
        private UserAccount? _pendingAuthAccount;
        private Vector2 _plobStart, _blimStart, _nanoStart, _dapStart;
        private bool _positionsCached, _isSubmittingLogin, _isIntroPlaying, _isRegisterMode, _showPasswordPlain;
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
            EnsurePauseAudioSettingsUi();
            EnsureMainMenuCreditsLabel();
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

        /// <summary>Привязывает вкладки «Вход» / «Регистрация», поля логина/пароля, глазик и кнопку подтверждения поверх карточки Registration.png.</summary>
        private void EnsureAuthUiControls()
        {
            if (passwordDisplayText != null) passwordDisplayText.gameObject.SetActive(false);
            if (loginInput == null) return;

            Transform parent = loginInput.transform.parent;
            if (parent == null) return;

            // Удаляем старую кнопку переключения под паролем, если она осталась на сцене
            Transform? oldToggle = parent.Find("AuthModeToggleButton");
            if (oldToggle != null) oldToggle.gameObject.SetActive(false);

            // Выравниваем поле логина строго по белой строке «Email или телефон» на карточке
            StyleFlatField(loginInput, new Vector2(575.5f, 59.5f), new Vector2(480f, 38f), "Введите логин...");

            // Создаём/выравниваем поле пароля строго по белой строке «Пароль» на карточке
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
                if (passwordInput != null)
                {
                    passwordInput.text = string.Empty;
                    passwordInput.onSubmit.RemoveAllListeners();
                }
            }
            if (passwordInput != null)
            {
                StyleFlatField(passwordInput, new Vector2(552f, -30f), new Vector2(432f, 38f), "Пароль...");
                passwordInput.asteriskChar = '*';
                ApplyPasswordVisibility();
            }

            // Рабочие вкладки «Вход» и «Регистрация» прямо поверх верхних кнопок карточки
            (loginTabButton, _loginTabBg, _loginTabText) = EnsureCardButton(parent, "TabLoginButton", "Вход", new Vector2(443.7f, 204.4f), new Vector2(252f, 46f), 20f, () => SetAuthMode(false));
            (registerTabButton, _registerTabBg, _registerTabText) = EnsureCardButton(parent, "TabRegisterButton", "Регистрация", new Vector2(707.3f, 204.4f), new Vector2(252f, 46f), 20f, () => SetAuthMode(true));

            // Рабочая нижняя белая кнопка «Войти» / «Зарегистрироваться»
            if (continueButton == null)
            {
                (continueButton, _, _submitButtonText) = EnsureCardButton(parent, "CardSubmitButton", "Войти", new Vector2(575.5f, -171.4f), new Vector2(516f, 48f), 22f, OnConfirmLoginClicked);
            }
            else
            {
                _submitButtonText = continueButton.GetComponentInChildren<TMP_Text>();
                continueButton.onClick.RemoveAllListeners();
                continueButton.onClick.AddListener(OnConfirmLoginClicked);
            }

            // Прозрачная кнопка поверх иконки глаза справа от поля пароля
            if (passwordEyeButton == null)
            {
                Transform? existingEye = parent.Find("PasswordEyeButton");
                if (existingEye != null) passwordEyeButton = existingEye.GetComponent<Button>();
                else
                {
                    var eyeGo = new GameObject("PasswordEyeButton", typeof(RectTransform), typeof(Image), typeof(Button));
                    eyeGo.transform.SetParent(parent, false);
                    var rt = eyeGo.GetComponent<RectTransform>();
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2(803f, -30f);
                    rt.sizeDelta = new Vector2(44f, 44f);
                    var img = eyeGo.GetComponent<Image>();
                    img.color = Color.clear;
                    passwordEyeButton = eyeGo.GetComponent<Button>();
                    passwordEyeButton.targetGraphic = img;
                }
            }
            if (passwordEyeButton != null)
            {
                passwordEyeButton.onClick.RemoveAllListeners();
                passwordEyeButton.onClick.AddListener(TogglePasswordVisibility);
            }

            // Отодвигаем текст ошибок под красную карточку, чтобы не перекрывал чекбоксы и кнопку
            if (loginErrorText != null)
            {
                RectTransform errRt = loginErrorText.rectTransform;
                errRt.anchorMin = errRt.anchorMax = errRt.pivot = new Vector2(0.5f, 0.5f);
                errRt.anchoredPosition = new Vector2(575.5f, -295f);
                errRt.sizeDelta = new Vector2(540f, 48f);
                loginErrorText.alignment = TextAlignmentOptions.Center;
                loginErrorText.fontSize = 20f;
            }
        }

        private static void StyleFlatField(TMP_InputField field, Vector2 pos, Vector2 size, string placeholderText)
        {
            var rt = field.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
            }
            Image? bg = field.GetComponent<Image>();
            if (bg != null) { bg.sprite = null; bg.color = Color.clear; }
            if (field.textComponent != null)
            {
                field.textComponent.color = new Color(0.14f, 0.12f, 0.16f, 1f);
                field.textComponent.fontSize = 21f;
            }
            if (field.placeholder is TMP_Text ph)
            {
                ph.text = placeholderText;
                ph.color = new Color(0.52f, 0.46f, 0.48f, 0.85f);
                ph.fontSize = 20f;
            }
        }

        private (Button Btn, Image Bg, TMP_Text Label) EnsureCardButton(
            Transform parent, string name, string label, Vector2 pos, Vector2 size, float fontSize, UnityEngine.Events.UnityAction onClick)
        {
            Transform? existing = parent.Find(name);
            GameObject go;
            Image bg;
            Button btn;
            TMP_Text txt;
            if (existing != null)
            {
                go = existing.gameObject;
                bg = go.GetComponent<Image>() ?? go.AddComponent<Image>();
                btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
                txt = go.GetComponentInChildren<TMP_Text>() ?? CreateButtonLabel(go.transform, label, fontSize);
            }
            else
            {
                go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(parent, false);
                bg = go.GetComponent<Image>();
                bg.color = Color.white;
                btn = go.GetComponent<Button>();
                btn.targetGraphic = bg;
                txt = CreateButtonLabel(go.transform, label, fontSize);
            }

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            txt.text = label;
            txt.fontSize = fontSize;
            btn.onClick.RemoveAllListeners();
            btn.onClick.AddListener(onClick);
            return (btn, bg, txt);
        }

        private TMP_Text CreateButtonLabel(Transform parent, string text, float fontSize)
        {
            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(parent, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero; txtRt.offsetMax = Vector2.zero;
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.14f, 0.12f, 0.16f, 1f);
            tmp.raycastTarget = false;
            if (savesTableFont != null) tmp.font = savesTableFont;
            return tmp;
        }

        public void SetAuthMode(bool registerMode)
        {
            _isRegisterMode = registerMode;
            if (loginErrorText != null) loginErrorText.text = string.Empty;
            UpdateAuthModeLabels();
            if (loginInput != null) loginInput.ActivateInputField();
        }

        private void TogglePasswordVisibility()
        {
            _showPasswordPlain = !_showPasswordPlain;
            ApplyPasswordVisibility();
            if (passwordInput != null) passwordInput.ActivateInputField();
        }

        private void ApplyPasswordVisibility()
        {
            if (passwordInput == null) return;
            passwordInput.contentType = _showPasswordPlain ? TMP_InputField.ContentType.Standard : TMP_InputField.ContentType.Password;
            passwordInput.ForceLabelUpdate();
        }

        private void UpdateAuthModeLabels()
        {
            Color activeBg = Color.white;
            Color inactiveBg = new Color(1f, 0.855f, 0.835f, 0.96f);
            Color activeTxt = new Color(0.12f, 0.10f, 0.14f, 1f);
            Color inactiveTxt = new Color(0.29f, 0.21f, 0.23f, 1f);

            if (_loginTabBg != null) _loginTabBg.color = _isRegisterMode ? inactiveBg : activeBg;
            if (_registerTabBg != null) _registerTabBg.color = _isRegisterMode ? activeBg : inactiveBg;
            if (_loginTabText != null) { _loginTabText.color = _isRegisterMode ? inactiveTxt : activeTxt; _loginTabText.fontStyle = _isRegisterMode ? FontStyles.Normal : FontStyles.Bold; }
            if (_registerTabText != null) { _registerTabText.color = _isRegisterMode ? activeTxt : inactiveTxt; _registerTabText.fontStyle = _isRegisterMode ? FontStyles.Bold : FontStyles.Normal; }
            if (_submitButtonText != null) _submitButtonText.text = _isRegisterMode ? "Зарегистрироваться" : "Войти";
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
            EnsureMainMenuCreditsLabel();
            _returnPanelAfterSaves = mainMenuPanel;
            SetActivePanel(mainMenuPanel);
        }

        /// <summary>Добавляет аккуратную подпись названия, версии v1.0 и автора внизу главного меню.</summary>
        private void EnsureMainMenuCreditsLabel()
        {
            if (mainMenuPanel == null) return;
            Transform root = mainMenuPanel.transform;
            if (root.Find("MainMenuCreditsText") != null) return;

            var pillGo = new GameObject("MainMenuCreditsText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            pillGo.transform.SetParent(root, false);
            var rt = pillGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.03f, 0f);
            rt.anchorMax = new Vector2(0.03f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(0f, 22f);
            rt.sizeDelta = new Vector2(590f, 36f);
            var img = pillGo.GetComponent<Image>();
            img.color = new Color(1f, 0.96f, 0.975f, 0.82f);
            img.raycastTarget = false;

            CreateUiText(
                pillGo.transform, "Label",
                "Чубики (Chubiki) · v1.0 · Автор: Булишева Элиф (ПО25-К)",
                Vector2.zero, new Vector2(570f, 32f), 17f,
                new Color(0.42f, 0.20f, 0.30f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
        }

        public void ShowPauseMenu()
        {
            _returnPanelAfterSaves = pauseMenuPanel;
            SetActivePanel(pauseMenuPanel);
            SyncPauseAudioSliders();
        }

        /// <summary>Добавляет панель настроек звука (общий, голос «блюм», SFX, музыка, Mute) в правую часть меню паузы Esc.</summary>
        private void EnsurePauseAudioSettingsUi()
        {
            if (pauseMenuPanel == null) return;
            Transform root = pauseMenuPanel.transform;
            if (root.Find("AudioSettingsBox") != null) return;

            // Аккуратно смещаем существующие кнопки паузы в левую колонку, сохраняя все их ссылки
            string[] leftBtns = { "Btn_Resume", "Btn_Saves", "Btn_MainMenu", "Btn_Quit" };
            float[] leftYs = { 90f, 20f, -50f, -120f };
            for (int i = 0; i < leftBtns.Length; i++)
            {
                RectTransform? rt = root.Find(leftBtns[i])?.GetComponent<RectTransform>();
                if (rt != null) rt.anchoredPosition = new Vector2(-215f, leftYs[i]);
            }
            RectTransform? titleRt = root.Find("TitleText")?.GetComponent<RectTransform>();
            if (titleRt != null) titleRt.anchoredPosition = new Vector2(0f, 212f);

            var boxGo = new GameObject("AudioSettingsBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            boxGo.transform.SetParent(root, false);
            var boxRt = boxGo.GetComponent<RectTransform>();
            boxRt.anchorMin = boxRt.anchorMax = boxRt.pivot = new Vector2(0.5f, 0.5f);
            boxRt.anchoredPosition = new Vector2(175f, -18f);
            boxRt.sizeDelta = new Vector2(430f, 345f);
            var boxImg = boxGo.GetComponent<Image>();
            boxImg.color = new Color(1f, 0.945f, 0.96f, 0.96f);

            var header = CreateUiText(boxGo.transform, "Header", "НАСТРОЙКИ ЗВУКА", new Vector2(0f, 134f), new Vector2(390f, 36f), 22f, new Color(0.84f, 0.22f, 0.44f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
            header.raycastTarget = false;

            (_masterVolSlider, _masterVolLabel) = CreateAudioSliderRow(boxGo.transform, "MasterRow", "Общий звук", 78f, false, v => { ChubikiAudioManager2D.Instance?.SetMasterVolume(v); UpdatePercentLabel(_masterVolLabel, v); });
            (_voiceVolSlider, _voiceVolLabel) = CreateAudioSliderRow(boxGo.transform, "VoiceRow", "Голос («блюм»)", 16f, true, v => { ChubikiAudioManager2D.Instance?.SetVoiceVolume(v); UpdatePercentLabel(_voiceVolLabel, v); });
            (_sfxVolSlider, _sfxVolLabel) = CreateAudioSliderRow(boxGo.transform, "SfxRow", "Эффекты (SFX)", -46f, false, v => { ChubikiAudioManager2D.Instance?.SetSfxVolume(v); UpdatePercentLabel(_sfxVolLabel, v); });
            (_musicVolSlider, _musicVolLabel) = CreateAudioSliderRow(boxGo.transform, "MusicRow", "Музыка", -108f, false, v => { ChubikiAudioManager2D.Instance?.SetMusicVolumeNormalized(v); UpdatePercentLabel(_musicVolLabel, v); });

            var (muteBtn, muteBg, muteTxt) = EnsureCardButton(boxGo.transform, "Btn_MuteToggle", "Звук: ВКЛ [M]", new Vector2(0f, -148f), new Vector2(240f, 38f), 18f, () =>
            {
                if (ChubikiAudioManager2D.Instance == null) return;
                ChubikiAudioManager2D.Instance.ToggleMute();
                SyncPauseAudioSliders();
            });
            muteBg.color = new Color(0.95f, 0.42f, 0.59f, 1f);
            muteTxt.color = Color.white;
            _muteBtnText = muteTxt;
            _ = muteBtn;

            SyncPauseAudioSliders();
        }

        private (Slider Slider, TMP_Text Percent) CreateAudioSliderRow(
            Transform parent, string name, string title, float y, bool withPreviewButton, UnityEngine.Events.UnityAction<float> onChanged)
        {
            var rowGo = new GameObject(name, typeof(RectTransform));
            rowGo.transform.SetParent(parent, false);
            var rowRt = rowGo.GetComponent<RectTransform>();
            rowRt.anchorMin = rowRt.anchorMax = rowRt.pivot = new Vector2(0.5f, 0.5f);
            rowRt.anchoredPosition = new Vector2(0f, y);
            rowRt.sizeDelta = new Vector2(390f, 52f);

            CreateUiText(rowGo.transform, "Title", title, new Vector2(-50f, 15f), new Vector2(290f, 22f), 17f, new Color(0.24f, 0.16f, 0.21f, 1f), FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            TMP_Text pct = CreateUiText(rowGo.transform, "Percent", "100%", new Vector2(150f, 15f), new Vector2(82f, 22f), 16f, new Color(0.45f, 0.30f, 0.38f, 1f), FontStyles.Normal, TextAlignmentOptions.MidlineRight);

            float sliderWidth = withPreviewButton ? 316f : 366f;
            float sliderX = withPreviewButton ? -25f : 0f;

            var sGo = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            sGo.transform.SetParent(rowGo.transform, false);
            var sRt = sGo.GetComponent<RectTransform>();
            sRt.anchorMin = sRt.anchorMax = sRt.pivot = new Vector2(0.5f, 0.5f);
            sRt.anchoredPosition = new Vector2(sliderX, -11f);
            sRt.sizeDelta = new Vector2(sliderWidth, 22f);

            var bgGo = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bgGo.transform.SetParent(sGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.25f); bgRt.anchorMax = new Vector2(1f, 0.75f);
            bgRt.offsetMin = Vector2.zero; bgRt.offsetMax = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.90f, 0.78f, 0.83f, 1f);

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(sGo.transform, false);
            var faRt = fillArea.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0f, 0.25f); faRt.anchorMax = new Vector2(1f, 0.75f);
            faRt.offsetMin = Vector2.zero; faRt.offsetMax = new Vector2(-8f, 0f);

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(fillArea.transform, false);
            var fRt = fillGo.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero; fRt.offsetMax = Vector2.zero;
            fillGo.GetComponent<Image>().color = new Color(0.92f, 0.34f, 0.53f, 1f);

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(sGo.transform, false);
            var haRt = handleArea.GetComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero; haRt.anchorMax = Vector2.one;
            haRt.offsetMin = new Vector2(8f, 0f); haRt.offsetMax = new Vector2(-8f, 0f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            handleGo.transform.SetParent(handleArea.transform, false);
            var hRt = handleGo.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(18f, 22f);
            var hImg = handleGo.GetComponent<Image>();
            hImg.color = Color.white;

            var slider = sGo.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.fillRect = fRt;
            slider.handleRect = hRt;
            slider.targetGraphic = hImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.onValueChanged.AddListener(onChanged);

            if (withPreviewButton)
            {
                var (_, prevBg, prevTxt) = EnsureCardButton(rowGo.transform, "PreviewBtn", "▶", new Vector2(165f, -11f), new Vector2(36f, 28f), 16f, () => ChubikiAudioManager2D.Instance?.PlayVoicePreview());
                prevBg.color = new Color(0.95f, 0.42f, 0.59f, 1f);
                prevTxt.color = Color.white;
            }

            return (slider, pct);
        }

        private TMP_Text CreateUiText(Transform parent, string name, string text, Vector2 pos, Vector2 size, float fontSize, Color color, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            if (savesTableFont != null) tmp.font = savesTableFont;
            return tmp;
        }

        private void SyncPauseAudioSliders()
        {
            var audio = ChubikiAudioManager2D.Instance;
            float master = audio != null ? audio.MasterVolume : 1f;
            float voice = audio != null ? audio.VoiceVolume : 0.95f;
            float sfx = audio != null ? audio.SfxVolume : 0.55f;
            float music = audio != null ? audio.MusicVolumeNormalized : 0.45f;
            bool muted = audio != null && audio.IsMuted;

            if (_masterVolSlider != null) _masterVolSlider.SetValueWithoutNotify(master);
            if (_voiceVolSlider != null) _voiceVolSlider.SetValueWithoutNotify(voice);
            if (_sfxVolSlider != null) _sfxVolSlider.SetValueWithoutNotify(sfx);
            if (_musicVolSlider != null) _musicVolSlider.SetValueWithoutNotify(music);
            UpdatePercentLabel(_masterVolLabel, master);
            UpdatePercentLabel(_voiceVolLabel, voice);
            UpdatePercentLabel(_sfxVolLabel, sfx);
            UpdatePercentLabel(_musicVolLabel, music);
            if (_muteBtnText != null) _muteBtnText.text = muted ? "Звук: ВЫКЛ [M]" : "Звук: ВКЛ [M]";
        }

        private static void UpdatePercentLabel(TMP_Text? label, float v)
        {
            if (label != null) label.text = $"{Mathf.RoundToInt(Mathf.Clamp01(v) * 100f)}%";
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
                var (auth, existingSave) = storyController.AuthenticateAccount(rawLogin, rawPassword, _isRegisterMode);
                if (!auth.Success || auth.Account is null)
                {
                    if (loginErrorText != null) loginErrorText.text = auth.ErrorMessage;
                    return;
                }

                if (loginErrorText != null) loginErrorText.text = string.Empty;
                StopActiveIntroRoutine();
                _isSubmittingLogin = false;

                if (existingSave is not null)
                {
                    ShowResumePromptCard(auth.Account, existingSave);
                    return;
                }

                HideAllPanels();
                storyController.BeginSessionForAccount(auth.Account, resumeSave: false, playIntroDialogue: heroLineText == null);
                return;
            }

            if (loginErrorText != null) loginErrorText.text = string.Empty;
            StopActiveIntroRoutine();
            _isSubmittingLogin = false;
            HideAllPanels();
        }

        /// <summary>Показывает выбор «Продолжить / Новая игра», если у аккаунта найдено незавершённое сохранение.</summary>
        private void ShowResumePromptCard(UserAccount account, GameSaveData save)
        {
            _pendingAuthAccount = account;
            if (introRegistrationPanel == null)
            {
                HideAllPanels();
                storyController?.BeginSessionForAccount(account, resumeSave: true, playIntroDialogue: heroLineText == null);
                return;
            }

            if (_resumePromptCard == null)
            {
                _resumePromptCard = new GameObject("ResumePromptCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                _resumePromptCard.transform.SetParent(introRegistrationPanel.transform, false);
                var rt = _resumePromptCard.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(575.5f, 0f);
                rt.sizeDelta = new Vector2(520f, 250f);
                _resumePromptCard.GetComponent<Image>().color = new Color(1f, 0.94f, 0.96f, 0.98f);

                CreateUiText(_resumePromptCard.transform, "Title", "НАЙДЕНО СОХРАНЕНИЕ", new Vector2(0f, 76f), new Vector2(460f, 40f), 26f, new Color(0.84f, 0.22f, 0.44f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
                _resumePromptDetailsText = CreateUiText(_resumePromptCard.transform, "Details", "", new Vector2(0f, 18f), new Vector2(460f, 64f), 20f, new Color(0.22f, 0.16f, 0.20f, 1f), FontStyles.Normal, TextAlignmentOptions.Center);

                var (_, contBg, contTxt) = EnsureCardButton(_resumePromptCard.transform, "Btn_ResumeSave", "Продолжить", new Vector2(-120f, -66f), new Vector2(215f, 52f), 20f, () => ResolveResumePrompt(true));
                contBg.color = new Color(0.92f, 0.34f, 0.53f, 1f);
                contTxt.color = Color.white;

                var (_, newBg, newTxt) = EnsureCardButton(_resumePromptCard.transform, "Btn_StartFresh", "Новая игра", new Vector2(120f, -66f), new Vector2(215f, 52f), 20f, () => ResolveResumePrompt(false));
                newBg.color = Color.white;
                newTxt.color = new Color(0.22f, 0.16f, 0.20f, 1f);
            }

            int found = 0;
            foreach (var st in save.Chubiks.Values) if (st.IsFound) found++;
            if (_resumePromptDetailsText != null)
                _resumePromptDetailsText.text = $"Игрок: {account.Nickname}\nСобрано: {found}/4 • Сложность: {save.Difficulty}";

            SetAuthCardButtonsVisible(false);
            if (loginInput != null) loginInput.gameObject.SetActive(false);
            if (passwordInput != null) passwordInput.gameObject.SetActive(false);
            _resumePromptCard.SetActive(true);
        }

        private void ResolveResumePrompt(bool resumeSave)
        {
            UserAccount? acc = _pendingAuthAccount;
            _pendingAuthAccount = null;
            if (_resumePromptCard != null) _resumePromptCard.SetActive(false);
            HideAllPanels();
            if (acc is not null && storyController != null)
                storyController.BeginSessionForAccount(acc, resumeSave, playIntroDialogue: heroLineText == null);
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
            if (_resumePromptCard != null) _resumePromptCard.SetActive(false);
            if (loginCard != null) loginCard.SetActive(true);
            if (passwordDisplayText != null) passwordDisplayText.gameObject.SetActive(false);
            if (loginInput != null)
            {
                loginInput.gameObject.SetActive(true);
                loginInput.interactable = true;
                loginInput.ActivateInputField();
            }
            if (passwordInput != null)
            {
                passwordInput.gameObject.SetActive(true);
                passwordInput.interactable = true;
                ApplyPasswordVisibility();
            }
            SetAuthCardButtonsVisible(true);
            UpdateAuthModeLabels();
            if (continueButton != null) continueButton.interactable = true;
        }

        private void ResetIntroVisuals()
        {
            if (plob != null) plob.anchoredPosition = _plobStart;
            if (blim != null) blim.anchoredPosition = _blimStart;
            if (nano != null) nano.anchoredPosition = _nanoStart;
            if (dap != null) dap.anchoredPosition = _dapStart;

            bool cardVisible = loginCard != null;
            _showPasswordPlain = false;
            _pendingAuthAccount = null;
            if (_resumePromptCard != null) _resumePromptCard.SetActive(false);
            if (loginCard != null) loginCard.SetActive(false);
            if (loginInput != null)
            {
                loginInput.text = string.Empty;
                loginInput.interactable = cardVisible;
                loginInput.gameObject.SetActive(cardVisible);
            }
            if (passwordInput != null)
            {
                passwordInput.text = string.Empty;
                passwordInput.interactable = cardVisible;
                passwordInput.gameObject.SetActive(cardVisible);
                ApplyPasswordVisibility();
            }
            if (passwordDisplayText != null)
            {
                passwordDisplayText.text = string.Empty;
                passwordDisplayText.gameObject.SetActive(false);
            }
            SetAuthCardButtonsVisible(cardVisible);
            if (loginErrorText != null) loginErrorText.text = string.Empty;
            if (heroLineText != null) heroLineText.text = string.Empty;
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(false);
            if (continueButton != null) continueButton.interactable = false;
            if (skipIntroButton != null) skipIntroButton.gameObject.SetActive(true);
        }

        private void SetAuthCardButtonsVisible(bool visible)
        {
            if (loginTabButton != null) { loginTabButton.gameObject.SetActive(visible); loginTabButton.interactable = visible; }
            if (registerTabButton != null) { registerTabButton.gameObject.SetActive(visible); registerTabButton.interactable = visible; }
            if (passwordEyeButton != null) { passwordEyeButton.gameObject.SetActive(visible); passwordEyeButton.interactable = visible; }
            if (continueButton != null) continueButton.gameObject.SetActive(visible);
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

            PlayerStats? stats = storyController != null ? storyController.GetCurrentPlayerStats() : null;
            if (savesMetaText != null)
            {
                string topLine = playerCount > 0
                    ? $"Игроков в SQL: {playerCount} • Лучший результат каждого (GROUP BY): {records.Count} (до 100)"
                    : $"Показано записей: {records.Count} (до 100)";
                string statsLine = stats is not null
                    ? $"\nМоя статистика ({stats.Nickname}): партий {stats.TotalSessions} • побед {stats.Wins} • пораж. {stats.Losses} • выходов {stats.Quits} • рекорд {stats.BestFoundCount}/4"
                    : string.Empty;
                savesMetaText.rectTransform.sizeDelta = new Vector2(1080f, stats is not null ? 54f : 34f);
                savesMetaText.enableAutoSizing = true;
                savesMetaText.fontSizeMin = 15f;
                savesMetaText.fontSizeMax = 20f;
                savesMetaText.text = topLine + statsLine;
            }

            if (savesContent != null)
            {
                if (savesListText != null) savesListText.gameObject.SetActive(false);
                var vlg = savesContent.GetComponent<VerticalLayoutGroup>();
                if (vlg != null) vlg.childControlHeight = true;
                // Отцепляем старые строки до Destroy, чтобы ContentSizeFitter не считал их высоту в этом кадре
                for (int i = savesContent.childCount - 1; i >= 0; i--)
                {
                    Transform child = savesContent.GetChild(i);
                    child.SetParent(null, false);
                    Destroy(child.gameObject);
                }

                TMP_FontAsset? font = savesTableFont != null ? savesTableFont : (savesListText != null ? savesListText.font : null);
                if (records.Count == 0) CreateEmptyRecordsRow(font);
                else for (int i = 0; i < records.Count; i++) CreateRecordRow(i, records[i], font);

                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(savesContent);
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
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, height);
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
