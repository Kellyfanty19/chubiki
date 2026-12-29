#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Fungus;
using Chubiki.Exceptions;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Главный контроллер игровой сцены Unity 2D: связывает Pure C# GameEngine с диалоговым окном,
    /// печатной машинкой, цветами/плашкой говорящего, меню паузы, финалом на подиуме, звуком [M] и Fungus.
    /// </summary>
    public class StoryController : MonoBehaviour, IChallengePrompt
    {
        [Header("Scene References")]
        [SerializeField] private Flowchart? flowchart;
        [SerializeField] private HudController2D? hud;
        [SerializeField] private GameObject? hudRoot;
        [SerializeField] private MainMenuController2D? mainMenu;
        [SerializeField] private PlayerMovement2D? playerMovement;
        [SerializeField] private CameraFollow2D? cameraFollow;
        [SerializeField] private ChubikChallenge2D? challengeController;
        [SerializeField] private ButterflyPickup2D? butterflyItem;
        [SerializeField] private Transform? playerTransform;
        [SerializeField] private ChubikNPC2D[]? allNpcs;
        [SerializeField] private Transform? registrationPodiumTransform;
        [SerializeField] private Transform? dapFlowerMeadow;
        [SerializeField] private Sprite? finaleArrowSprite;

        [Header("Big Bottom Dialogue Box UI")]
        [SerializeField] private GameObject? dialogueBoxPanel;
        [SerializeField] private Image? dialogueSpeakerBadge;
        [SerializeField] private TMP_Text? dialogueSpeakerText;
        [SerializeField] private TMP_Text? dialogueBodyText;
        [SerializeField] private TMP_Text? dialogueNextHintText;
        [SerializeField] private Button? choiceButton0;
        [SerializeField] private TMP_Text? choiceButton0Text;
        [SerializeField] private Button? choiceButton1;
        [SerializeField] private TMP_Text? choiceButton1Text;
        [SerializeField] private Button? choiceButton2;
        [SerializeField] private TMP_Text? choiceButton2Text;

        [Header("Tutorial Overlay")]
        [SerializeField] private GameObject? tutorialPanel;
        [SerializeField] private Button? tutorialStartButton;

        [Header("Session Settings")]
        [SerializeField] private string defaultPlayerName = "Игрок";
        [SerializeField] private DifficultyLevel initialDifficulty = DifficultyLevel.Easy;

        public GameEngine? Engine { get; private set; }
        public bool IsDialogueOpen { get; private set; }
        public bool IsTutorialOpen { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsReadyForFinale { get; private set; }
        public bool IsAnySpatialChallengeActive => challengeController != null && challengeController.IsAnySpatialChallengeActive;
        public bool WasDialogueClosedThisFrame => Time.frameCount <= _dialogueClosedFrame;

        private CharacterRole? _activeCharacter;
        private ChubikNPC2D? _activeNpc;
        private bool _isQuickLineMode, _waitingForLinearAdvance, _challengeMovementLocked, _isPlayingFinaleOutro, _inFinaleRange, _isHelperDialogueMode, _pendingIntroDialogueAfterTutorial, _butterflySpawnedOnDapFlowers, _suppressGenericOffendLine;
        private GameObject? _finaleBeaconGo;
        private int _dialogueClosedFrame = -1, _dialogueOpenedFrame = -1, _tutorialOpenedFrame = -1, _lastDialogueActionFrame = -1, _selectedChoiceIndex, _activeChoiceCount, _lastChoiceMoodDelta;
        private readonly (Image? Bg, Image? Border)[] _choiceVisuals = new (Image?, Image?)[3];
        private Vector3 _playerSpawnPosition = new Vector3(4.5f, -13.5f, 0f);
        private Vector3 _dapMeadowInitialPosition;
        private Vector3 _dapMeadowOffsetFromDap = new Vector3(-20.5f, 0f, 0f);
        private GameRecord? _pendingVictoryRecord;

        // Печатная машинка (использует maxVisibleCharacters и не пересобирает меш впустую)
        private bool _isTyping;
        private float _typeProgress;
        private int _typeTotalChars, _lastVisibleChars = -1;
        private string _currentSpeakerKey = "narrator", _currentTypingText = string.Empty;
        private const float TypeCharsPerSecond = 52f;

        private void Awake()
        {
#if !UNITY_EDITOR
            ApplyStartupResolution();
#endif
            // Синхронизируем физику и рендер на 60 Гц, чтобы убрать микрорывки при ходьбе
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 60;
            Time.fixedDeltaTime = 1f / 60f;

            string dialoguesDir = Path.Combine(Application.streamingAssetsPath, "Dialogues");
            string recordsPath = Path.Combine(Application.persistentDataPath, "records.txt");
            string sqliteDbPath = Path.Combine(Application.persistentDataPath, "chubiki.db");

            Engine = new GameEngine(dialoguesDir, recordsPath, sqliteDbPath);
            Engine.OnChubikOffended += HandleChubikOffended;
            if (Engine.SqliteStore is not null)
                Debug.Log($"[SQL] База данных ({(Engine.SqliteStore.IsSqliteActive ? "SQLite активна" : "резерв records.txt")}): {sqliteDbPath}");

            if (choiceButton2 == null && dialogueBoxPanel != null)
            {
                Transform? b2 = dialogueBoxPanel.transform.Find("ChoiceBtn_2");
                if (b2 != null)
                {
                    choiceButton2 = b2.GetComponent<Button>();
                    Transform? l2 = b2.Find("Label");
                    if (l2 != null) choiceButton2Text = l2.GetComponent<TMP_Text>();
                }
            }
            if (choiceButton0 != null) { DisableButtonNavigation(choiceButton0); choiceButton0.onClick.AddListener(() => SelectChoice(0)); }
            if (choiceButton1 != null) { DisableButtonNavigation(choiceButton1); choiceButton1.onClick.AddListener(() => SelectChoice(1)); }
            if (choiceButton2 != null) { DisableButtonNavigation(choiceButton2); choiceButton2.onClick.AddListener(() => SelectChoice(2)); }
            CacheChoiceVisuals();

            if (challengeController == null) challengeController = FindAnyObjectByType<ChubikChallenge2D>();
            if (cameraFollow == null) cameraFollow = FindAnyObjectByType<CameraFollow2D>();
            if (butterflyItem == null) butterflyItem = FindAnyObjectByType<ButterflyPickup2D>();
            if (playerTransform == null && playerMovement != null) playerTransform = playerMovement.transform;
            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
            if (playerTransform != null) _playerSpawnPosition = playerTransform.position;
            if (allNpcs == null || allNpcs.Length == 0)
                allNpcs = FindObjectsByType<ChubikNPC2D>(FindObjectsInactive.Include);
            if (registrationPodiumTransform == null)
            {
                GameObject? regObj = GameObject.Find("RegistrationSpots");
                if (regObj != null) registrationPodiumTransform = regObj.transform;
            }
            if (dapFlowerMeadow == null)
            {
                GameObject? meadowObj = GameObject.Find("DapFlowerMeadow");
                if (meadowObj != null) dapFlowerMeadow = meadowObj.transform;
            }
            if (dapFlowerMeadow != null)
            {
                _dapMeadowInitialPosition = dapFlowerMeadow.position;
                ChubikNPC2D? dapNpc = FindNpcById("Dap");
                if (dapNpc != null)
                    _dapMeadowOffsetFromDap = dapFlowerMeadow.position - dapNpc.transform.position;
            }
            if (dialogueSpeakerBadge == null && dialogueBoxPanel != null)
            {
                Transform? badgeTr = dialogueBoxPanel.transform.Find("SpeakerBadge");
                if (badgeTr != null) dialogueSpeakerBadge = badgeTr.GetComponent<Image>();
            }

            if (tutorialPanel == null)
            {
                GameObject? canvas = GameObject.Find("Canvas");
                Transform? tutTr = canvas != null ? canvas.transform.Find("TutorialPanel") : null;
                if (tutTr != null) tutorialPanel = tutTr.gameObject;
            }
            if (tutorialStartButton == null && tutorialPanel != null)
                tutorialStartButton = tutorialPanel.GetComponentInChildren<Button>(includeInactive: true);
            if (tutorialStartButton != null) tutorialStartButton.onClick.AddListener(CloseTutorialPanel);

            // Гарантируем чистое состояние UI уже в кадре 0 (без мелькания панелей)
            SetDialogueBoxVisible(false);
            if (tutorialPanel != null) tutorialPanel.SetActive(false);
            SetHudVisible(false);
            if (mainMenu != null) mainMenu.PrepareInitialPanelState();
        }

        private void OnDestroy() { if (Engine is not null) Engine.OnChubikOffended -= HandleChubikOffended; }
        private void OnApplicationQuit() => SaveProgressToSql();

        /// <summary>Сохраняет текущее состояние сессии (Чубиков, бабочки, таймера и всех координат) в SQLite.</summary>
        public void SaveProgressToSql()
        {
            if (Engine is null || !Engine.IsSessionActive || Engine.IsDefeat) return;
            try
            {
                var (bfPicked, bfDelivered, worldPos) = CaptureSaveSnapshot();
                Engine.SaveProgressToSql(bfPicked, bfDelivered, worldPos);
            }
            catch (Exception ex) { Debug.LogWarning($"[SQL] Ошибка автосохранения: {ex.Message}"); }
        }

        private (bool ButterflyPickedUp, bool ButterflyDelivered, string WorldPositions) CaptureSaveSnapshot()
        {
            bool plobFound = Engine?.GetChubikByName("Plob")?.IsFound == true;
            bool bfPicked = butterflyItem != null && butterflyItem.IsPickedUp && !plobFound;
            bool bfDelivered = (butterflyItem != null && butterflyItem.IsDelivered) || plobFound;
            return (bfPicked, bfDelivered, CaptureWorldPositions());
        }

        private string CaptureWorldPositions()
        {
            var parts = new List<string>(8);
            void Add(string key, Vector3 pos) => parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1:F2},{2:F2}", key, pos.x, pos.y));
            if (playerTransform != null) Add("Player", playerTransform.position);
            if (dapFlowerMeadow != null) Add("DapMeadow", dapFlowerMeadow.position);
            if (butterflyItem != null) Add("Butterfly", butterflyItem.HomePosition);
            if (allNpcs != null)
                for (int i = 0; i < allNpcs.Length; i++)
                    if (allNpcs[i] != null && !string.IsNullOrWhiteSpace(allNpcs[i].ChubikId))
                        Add(allNpcs[i].ChubikId, allNpcs[i].transform.position);
            return string.Join("|", parts);
        }

        private static Dictionary<string, Vector2> ParseWorldPositions(string raw)
        {
            var map = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(raw)) return map;
            foreach (string entry in raw.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = entry.IndexOf(':');
                if (colon <= 0 || colon >= entry.Length - 1) continue;
                string[] xy = entry.Substring(colon + 1).Split(',');
                if (xy.Length == 2 &&
                    float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
                    map[entry.Substring(0, colon)] = new Vector2(x, y);
            }
            return map;
        }

        private void Start()
        {
            SetMovementLocked(true);
            SetHudVisible(false);
            SetDialogueBoxVisible(false);

            if (mainMenu != null) mainMenu.ShowMainMenu();
            else BeginGameWithLogin(defaultPlayerName);
        }

        private void Update()
        {
#if !UNITY_EDITOR
            // Переключение между полным экраном (родное разрешение) и окном 16:9 по F11 или Alt+Enter
            if (Input.GetKeyDown(KeyCode.F11) ||
                ((Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) && Input.GetKeyDown(KeyCode.Return)))
            {
                ToggleFullscreenMode();
            }
#endif
            // Пауза по Esc (если открыто обучение — Esc просто закрывает его)
            if (Input.GetKeyDown(KeyCode.Escape) && Engine is not null && Engine.IsSessionActive)
            {
                if (IsTutorialOpen) { CloseTutorialPanel(); return; }
                if (mainMenu != null && mainMenu.IsSavesOpen) mainMenu.OnBackClicked();
                else if (IsPaused) ResumeFromPause();
                else PauseGame();
                return;
            }

            // Переключение звука по [M]
            if (Input.GetKeyDown(KeyCode.M) && Engine is not null && Engine.IsSessionActive && ChubikiAudioManager2D.Instance != null)
            {
                bool muted = ChubikiAudioManager2D.Instance.ToggleMute();
                ShowQuestStatus(muted ? "Звук: ВЫКЛ ([M])" : "Звук: ВКЛ ([M])");
            }

            if (IsPaused) return;

            if (IsTutorialOpen)
            {
                if (Time.frameCount > _tutorialOpenedFrame &&
                    (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) ||
                     Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.E)))
                {
                    CloseTutorialPanel();
                }
                return;
            }

            UpdateTypewriter();

            // Анти-софтлок сторож: если диалог остался открытым без окна/режима или управление случайно заблокировалось — восстанавливаем
            if (IsDialogueOpen)
            {
                if (!_isQuickLineMode && !_waitingForLinearAdvance && _activeChoiceCount <= 0)
                {
                    ForceRecoverFromDialogueError("Watchdog: empty dialogue state");
                }
                else if (dialogueBoxPanel != null && !dialogueBoxPanel.activeSelf)
                {
                    dialogueBoxPanel.SetActive(true);
                }
            }
            else if (!IsTutorialOpen && !_challengeMovementLocked && Engine is not null && Engine.IsSessionActive &&
                     playerMovement != null && !playerMovement.CanMove)
            {
                playerMovement.CanMove = true;
            }

            // Защита _dialogueOpenedFrame не даёт тому же нажатию [E] закрыть диалог в кадр открытия
            if (IsDialogueOpen && Time.frameCount > _dialogueOpenedFrame)
            {
                if (_isQuickLineMode || _waitingForLinearAdvance)
                {
                    if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.E))
                    {
                        if (_isTyping) FinishTyping();
                        else if (_isQuickLineMode) CloseQuickLine();
                        else AdvanceLinearNode();
                        return;
                    }
                }
                else if (_activeChoiceCount > 0)
                {
                    if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) ||
                        Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
                    {
                        _selectedChoiceIndex = (_selectedChoiceIndex - 1 + _activeChoiceCount) % _activeChoiceCount;
                        HighlightSelectedChoice();
                        if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayUiHover();
                        return;
                    }
                    if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S) ||
                        Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
                    {
                        _selectedChoiceIndex = (_selectedChoiceIndex + 1) % _activeChoiceCount;
                        HighlightSelectedChoice();
                        if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayUiHover();
                        return;
                    }
                    if (Input.GetKeyDown(KeyCode.Space) && _isTyping)
                    {
                        FinishTyping();
                        return;
                    }
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    {
                        if (_isTyping) FinishTyping();
                        else SelectChoice(_selectedChoiceIndex);
                        return;
                    }
                }
            }

            if (Engine is null || !Engine.IsSessionActive) return;
            if (hud != null) hud.UpdateTimer(Engine.ElapsedSeconds, Engine.Difficulty.TimeLimitSeconds);
            if (Engine.IsDefeat) { TriggerDefeatScreen(); return; }

            if (IsReadyForFinale && !IsDialogueOpen && !_isPlayingFinaleOutro && registrationPodiumTransform != null && playerTransform != null)
                UpdateFinaleBeacon();
        }

        // --- Управление игровой сессией, паузой и концовками ---

        public void SetDifficulty(DifficultyLevel level) => initialDifficulty = level;

        public void SetChallengeFocusHud(bool active, bool hideMinimap = false)
        {
            if (hud != null) hud.SetChallengeFocusMode(active, hideMinimap);
        }

        public UserAccount? CurrentAccount { get; private set; }

        /// <summary>Проверяет логин/пароль в SQLite и возвращает найденное сохранение (если есть), не запуская партию до выбора игрока.</summary>
        public (AuthResult Auth, GameSaveData? ExistingSave) AuthenticateAccount(string login, string password, bool isRegisterMode)
        {
            if (Engine is null) return (AuthResult.Fail("Игровое ядро не инициализировано."), null);
            AuthResult auth = isRegisterMode
                ? Engine.RegisterAccount(login, password)
                : Engine.LoginAccount(login, password);
            if (!auth.Success || auth.Account is null) return (auth, null);

            CurrentAccount = auth.Account;
            GameSaveData? existing = !isRegisterMode && auth.Account.Id > 0 ? Engine.PeekSavedGame(auth.Account.Id) : null;
            return (auth, existing);
        }

        /// <summary>Запускает выбранный режим для вошедшего аккаунта: продолжить сохранение или начать новую партию.</summary>
        public void BeginSessionForAccount(UserAccount account, bool resumeSave, bool playIntroDialogue = true)
        {
            CurrentAccount = account;
            BeginGameForAuthenticatedAccount(account, resumeSave, playIntroDialogue);
        }

        public PlayerStats? GetCurrentPlayerStats() =>
            Engine is not null && CurrentAccount is not null && CurrentAccount.Id > 0
                ? Engine.GetPlayerStats(CurrentAccount.Id)
                : null;

        /// <summary>Выполняет вход или регистрацию с проверкой пароля SHA-256 и при успехе запускает игру.</summary>
        public AuthResult AuthenticateAndBeginGame(string login, string password, bool isRegisterMode, bool playIntroDialogue = true)
        {
            var (auth, existing) = AuthenticateAccount(login, password, isRegisterMode);
            if (!auth.Success || auth.Account is null) return auth;
            BeginGameForAuthenticatedAccount(auth.Account, existing is not null, playIntroDialogue);
            return auth;
        }

        private void BeginGameForAuthenticatedAccount(UserAccount account, bool resumeSave, bool playIntroDialogue)
        {
            if (Engine is null) return;
            GameSaveData? resumed = resumeSave ? Engine.TryResumeAccount(account) : null;
            ResetWorldForNewSession(randomizePositions: resumed is null);
            SetHudVisible(true);

            if (resumed is not null)
            {
                ApplyLoadedSaveToWorld(resumed);
                if (hud != null)
                {
                    hud.Bind(Engine);
                    hud.UpdateHint($"С возвращением, {Engine.Player.Name}! Прогресс загружен из SQLite ({Engine.FoundCount}/4).", show: true);
                }
                IsDialogueOpen = IsTutorialOpen = false;
                SetMovementLocked(false);
                if (Engine.IsVictory) EnterFinaleStage();
                return;
            }

            Engine.StartNewSessionForAccount(account, initialDifficulty);
            SaveProgressToSql();
            if (hud != null)
            {
                hud.Bind(Engine);
                hud.UpdateHint(Engine.IsReturningPlayer
                    ? $"С возвращением, {Engine.Player.Name}! Начинаем новую игру — найди всех 4 Чубиков!"
                    : "Найди всех 4 Чубиков! Подойди к любому и нажми [E].", show: true);
            }

            Engine.PauseTimer();
            _pendingIntroDialogueAfterTutorial = playIntroDialogue;
            ShowTutorialPanel();
        }

        public bool BeginGameWithLogin(string login, bool playIntroDialogue = true)
        {
            if (Engine is null) return false;
            string cleanLogin = string.IsNullOrWhiteSpace(login) ? defaultPlayerName : login.Trim();
            GameSaveData? resumed = Engine.TryResumeAccountSession(cleanLogin);
            ResetWorldForNewSession(randomizePositions: resumed is null);
            SetHudVisible(true);

            if (resumed is not null)
            {
                ApplyLoadedSaveToWorld(resumed);
                if (hud != null)
                {
                    hud.Bind(Engine);
                    hud.UpdateHint($"С возвращением, {Engine.Player.Name}! Прогресс загружен из SQL ({Engine.FoundCount}/4).", show: true);
                }
                IsDialogueOpen = IsTutorialOpen = false;
                SetMovementLocked(false);
                if (Engine.IsVictory) EnterFinaleStage();
                return true;
            }

            Engine.StartNewSession(cleanLogin, initialDifficulty);
            SaveProgressToSql();
            if (hud != null)
            {
                hud.Bind(Engine);
                hud.UpdateHint(Engine.IsReturningPlayer
                    ? $"С возвращением, {Engine.Player.Name}! Начинаем новую игру — найди всех 4 Чубиков!"
                    : "Найди всех 4 Чубиков! Подойди к любому и нажми [E].", show: true);
            }

            Engine.PauseTimer();
            _pendingIntroDialogueAfterTutorial = playIntroDialogue;
            ShowTutorialPanel();
            return true;
        }

        private void ApplyLoadedSaveToWorld(GameSaveData save)
        {
            if (Engine is null) return;
            var savedPos = ParseWorldPositions(save.WorldPositions);
            bool hasSavedMeadow = savedPos.TryGetValue("DapMeadow", out Vector2 meadowPos);

            ChubikNPC2D? plobNpc = FindNpcById("Plob");
            if (allNpcs != null)
            {
                for (int i = 0; i < allNpcs.Length; i++)
                {
                    ChubikNPC2D? npc = allNpcs[i];
                    if (npc == null) continue;
                    CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
                    if (role is null) continue;
                    if (role.IsFound) { npc.RestoreAsCompletedOnPodium(); continue; }
                    if (role.IsOffended) { npc.RestoreAsOffended(); continue; }

                    if (savedPos.TryGetValue(npc.ChubikId, out Vector2 npcPos))
                    {
                        Vector3 prevPos = npc.transform.position;
                        npc.SetSpawnPosition(new Vector3(npcPos.x, npcPos.y, prevPos.z));
                    }
                }
            }

            if (dapFlowerMeadow != null)
            {
                dapFlowerMeadow.gameObject.SetActive(true);
                Vector2 savedCenter = meadowPos - (Vector2)_dapMeadowOffsetFromDap;
                bool validSavedMeadow = hasSavedMeadow && Mathf.Abs(savedCenter.x) <= 22f && Mathf.Abs(savedCenter.y) <= 22f;
                ChubikNPC2D? dapNpc = FindNpcById("Dap");
                CharacterRole? dapRole = Engine.GetChubikByName("Dap");

                if (dapNpc != null && dapRole is not null && !dapRole.IsFound && !dapRole.IsOffended)
                {
                    if (validSavedMeadow && Vector2.Distance(savedCenter, dapNpc.transform.position) <= 12f)
                        dapFlowerMeadow.position = new Vector3(meadowPos.x, meadowPos.y, _dapMeadowInitialPosition.z);
                    else
                        MoveDapMeadowTo(dapNpc.transform.position);
                }
                else
                {
                    dapFlowerMeadow.position = validSavedMeadow
                        ? new Vector3(meadowPos.x, meadowPos.y, _dapMeadowInitialPosition.z)
                        : _dapMeadowInitialPosition;
                }
            }

            if (savedPos.TryGetValue("Player", out Vector2 pPos) && playerTransform != null)
            {
                playerTransform.position = new Vector3(pPos.x, pPos.y, playerTransform.position.z);
                Rigidbody2D? rb = playerTransform.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = Vector2.zero;
                if (cameraFollow != null) cameraFollow.SnapToTarget();
            }

            if (butterflyItem != null)
            {
                if (savedPos.TryGetValue("Butterfly", out Vector2 bfPos))
                    butterflyItem.SetSpawnPosition(new Vector3(bfPos.x, bfPos.y, butterflyItem.transform.position.z));

                bool plobAlreadyFound = Engine.GetChubikByName("Plob")?.IsFound == true;
                if ((save.ButterflyDelivered || plobAlreadyFound) && plobNpc != null)
                    butterflyItem.RestoreDeliveredTo(plobNpc.transform);
                else if (save.ButterflyPickedUp)
                    butterflyItem.RestorePickedUp();

                _butterflySpawnedOnDapFlowers = dapFlowerMeadow != null &&
                    !butterflyItem.IsPickedUp && !butterflyItem.IsDelivered &&
                    Vector2.Distance(butterflyItem.HomePosition, GetDapMeadowWorldCenter()) <= 6.5f;
            }
        }

        private void ShowTutorialPanel()
        {
            if (tutorialPanel == null) tutorialPanel = CreateFallbackTutorialPanel();
            IsTutorialOpen = true;
            _tutorialOpenedFrame = Time.frameCount;
            SetMovementLocked(true);
            if (tutorialPanel != null) tutorialPanel.SetActive(true);
        }

        /// <summary>Закрывает экран предтуториала, запускает таймер и передаёт управление игроку (или интро-диалогу).</summary>
        public void CloseTutorialPanel()
        {
            if (!IsTutorialOpen) return;
            IsTutorialOpen = false;
            _dialogueClosedFrame = Time.frameCount;
            if (tutorialPanel != null) tutorialPanel.SetActive(false);

            Engine?.ResumeTimer();
            if (_pendingIntroDialogueAfterTutorial)
            {
                _pendingIntroDialogueAfterTutorial = false;
                StartDialogueScene("00_intro.json");
            }
            else
            {
                IsDialogueOpen = false;
                SetMovementLocked(false);
            }
        }

        /// <summary>Резервное создание панели обучения в рантайме (компактный стиль без дублирования).</summary>
        private GameObject? CreateFallbackTutorialPanel()
        {
            GameObject? canvas = GameObject.Find("Canvas");
            if (canvas == null) return null;
            TMP_FontAsset? font = dialogueBodyText != null ? dialogueBodyText.font : null;

            GameObject MakePanel(string name, Transform parent, Color col, Vector2 size, bool stretch = false)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                if (stretch) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
                else rt.sizeDelta = size;
                go.GetComponent<Image>().color = col;
                return go;
            }
            TMP_Text MakeText(string name, Transform parent, string txt, float sz, Color col, TextAlignmentOptions align, bool bold)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                go.transform.SetParent(parent, false);
                var tmp = go.GetComponent<TextMeshProUGUI>();
                tmp.richText = true; tmp.text = txt; tmp.fontSize = sz; tmp.color = col; tmp.alignment = align;
                tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
                if (font != null) tmp.font = font;
                return tmp;
            }

            var overlay = MakePanel("TutorialPanel", canvas.transform, new Color(0.985f, 0.91f, 0.93f, 0.88f), Vector2.zero, true);
            overlay.AddComponent<CanvasGroup>(); overlay.AddComponent<UiPanelTransition2D>();
            var card = MakePanel("TutorialCard", overlay.transform, new Color(0.925f, 0.431f, 0.498f, 0.98f), new Vector2(1020f, 620f));
            var tRt = MakeText("TitleText", card.transform, "КАК ИГРАТЬ", 36f, Color.white, TextAlignmentOptions.Center, true).GetComponent<RectTransform>();
            tRt.anchoredPosition = new Vector2(0f, 250f); tRt.sizeDelta = new Vector2(920f, 56f);

            var bodyBox = MakePanel("TutorialBodyBox", card.transform, new Color(1f, 0.976f, 0.969f, 0.96f), new Vector2(920f, 360f));
            bodyBox.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 16f);
            var bTmp = MakeText("TutorialBodyText", bodyBox.transform, GetTutorialBodyRichText(), 24f, new Color(0.149f, 0.122f, 0.169f, 1f), TextAlignmentOptions.MidlineLeft, false);
            bTmp.lineSpacing = 12f;
            var bRt = bTmp.GetComponent<RectTransform>();
            bRt.anchorMin = Vector2.zero; bRt.anchorMax = Vector2.one; bRt.offsetMin = new Vector2(36f, 20f); bRt.offsetMax = new Vector2(-36f, -20f);

            var btnGo = MakePanel("Btn_StartTutorial", card.transform, new Color(0.839f, 0.329f, 0.408f, 1f), new Vector2(360f, 66f));
            btnGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -234f);
            btnGo.AddComponent<UiButtonFeel2D>();
            var btn = btnGo.AddComponent<Button>(); btn.onClick.AddListener(CloseTutorialPanel);
            tutorialStartButton = btn;
            var lRt = MakeText("Label", btnGo.transform, "Понятно, поехали!", 26f, Color.white, TextAlignmentOptions.Center, true).GetComponent<RectTransform>();
            lRt.anchorMin = Vector2.zero; lRt.anchorMax = Vector2.one; lRt.offsetMin = lRt.offsetMax = Vector2.zero;
            return overlay;
        }

        public static string GetTutorialBodyRichText() =>
            "<color=#D64568><b>Движение</b></color>\n" +
            "• <b>WASD / стрелки</b> — ходить по карте и ловить стрелки в ритм-игре Блима.\n" +
            "• <b>[Shift]</b> — разгон (удерживай, чтобы бежать быстрее).\n\n" +
            "<color=#D64568><b>Действия</b></color>\n" +
            "• <b>[E]</b> — поговорить с Чубиком, поймать бабочку или опустить холм Дапа.\n" +
            "• <b>↑/↓ (или ←/→) и Enter</b> — листать и выбирать ответы в диалоге.\n\n" +
            "<color=#D64568><b>Ориентация</b></color>\n" +
            "• <b>Мини-карта</b> — цветные точки Чубиков и голубая точка бабочки.\n" +
            "• <b>Шкала настроения</b> — следи за реакцией героев.   <b>[Esc]</b> — пауза.   <b>[M]</b> — звук.";

        public void PauseGame()
        {
            if (Engine is null || !Engine.IsSessionActive || IsPaused) return;
            IsPaused = true;
            Engine.PauseTimer();
            SaveProgressToSql();
            ChubikiAudioManager2D.Instance?.StopChubikVoice();
            SetMovementLocked(true);
            Time.timeScale = 0f;
            if (mainMenu != null) mainMenu.ShowPauseMenu();
        }

        public void ResumeFromPause()
        {
            if (!IsPaused) return;
            IsPaused = false;
            Time.timeScale = 1f;
            Engine?.ResumeTimer();
            if (mainMenu != null) mainMenu.HidePauseMenu();
            if (IsDialogueOpen && dialogueBoxPanel != null && !dialogueBoxPanel.activeSelf)
                dialogueBoxPanel.SetActive(true);
            if (!IsDialogueOpen && !_challengeMovementLocked) SetMovementLocked(false);
        }

        public void ReturnToMainMenu()
        {
            if (Engine is not null)
            {
                var (bfPicked, bfDelivered, worldPos) = CaptureSaveSnapshot();
                Engine.QuitSession(bfPicked, bfDelivered, worldPos);
            }
            ChubikiAudioManager2D.Instance?.StopChubikVoice();
            ResetSessionFlags(stopEngine: true);
            SetDialogueBoxVisible(false);
            SetMovementLocked(true);
            SetHudVisible(false);
            if (mainMenu != null) mainMenu.ShowMainMenu();
        }

        public void ApplyChallengeMoodPenalty(int delta, string? chubikId = null)
        {
            if (Engine is null) return;
            CharacterRole? target = !string.IsNullOrWhiteSpace(chubikId) ? Engine.GetChubikByName(chubikId) : Engine.ActiveChubik;
            Engine.ApplyMoodChange(delta, target);
            if (Engine.IsDefeat) TriggerDefeatScreen();
        }

        public void TriggerDefeatScreen()
        {
            if (Engine is null) return;
            string reason = Engine.GetDefeatReason() ?? "Ты обидел всех Чубиков, они больше не вернутся.";
            ResetSessionFlags(stopEngine: false);
            try { Engine.FinalizeDefeatRecord(); }
            catch (ChubikiGameException) { Engine.StopSession(); }

            SetMovementLocked(true);
            SetHudVisible(false);
            SetDialogueBoxVisible(false);
            if (ChubikiAudioManager2D.Instance != null)
            {
                ChubikiAudioManager2D.Instance.StopChubikVoice();
                ChubikiAudioManager2D.Instance.PlayOffended();
            }
            if (mainMenu != null) mainMenu.ShowDefeatMenu(reason);
            if (flowchart != null) flowchart.ExecuteIfHasBlock("OnDefeat");
        }

        public IReadOnlyList<GameRecord> GetTopRecords(int limit = 100)
        {
            if (Engine is null) return Array.Empty<GameRecord>();
            try { return Engine.LoadTopRecords(limit); }
            catch (ChubikiGameException ex)
            {
                Debug.LogWarning($"[StoryController] Failed to load records: {ex.Message}");
                return Array.Empty<GameRecord>();
            }
        }

        public int GetRegisteredPlayerCount() => Engine?.GetRegisteredPlayerCount() ?? 0;

        // --- Финальный этап на сером подиуме ---

        private void EnterFinaleStage()
        {
            if (Engine is null) return;
            IsReadyForFinale = true;
            _isPlayingFinaleOutro = false;
            _inFinaleRange = false;
            EnsureFinaleBeacon();
            ShowFinaleReminderHint();
        }

        private void ShowFinaleReminderHint()
        {
            if (Engine is null) return;
            ShowQuestStatus(Engine.FoundCount >= 4
                ? "Все 4 Чубика на подиуме! Подойди к серому подиуму регистрации и нажми [E], чтобы завершить игру!"
                : $"Оставшиеся Чубики ({Engine.FoundCount}/4) ждут на подиуме! Подойди к серому подиуму регистрации и нажми [E]!");
        }

        private void EnsureFinaleBeacon()
        {
            if (registrationPodiumTransform == null) return;
            if (_finaleBeaconGo == null)
            {
                _finaleBeaconGo = new GameObject("FinaleBeacon", typeof(SpriteRenderer));
                _finaleBeaconGo.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
                var sr = _finaleBeaconGo.GetComponent<SpriteRenderer>();
                sr.sprite = finaleArrowSprite;
                sr.color = new Color(0.95f, 0.36f, 0.52f, 1f);
                sr.sortingOrder = 12;
            }
            _finaleBeaconGo.SetActive(true);
            _finaleBeaconGo.transform.position = registrationPodiumTransform.position + new Vector3(0f, 2.5f, 0f);
        }

        private void HideFinaleBeacon() { if (_finaleBeaconGo != null) _finaleBeaconGo.SetActive(false); }

        private void UpdateFinaleBeacon()
        {
            if (registrationPodiumTransform == null || playerTransform == null) return;
            if (_finaleBeaconGo != null)
            {
                _finaleBeaconGo.SetActive(true);
                _finaleBeaconGo.transform.position = registrationPodiumTransform.position + new Vector3(0f, 2.5f + Mathf.Sin(Time.time * 4f) * 0.18f, 0f);
            }

            if (Vector2.Distance(playerTransform.position, registrationPodiumTransform.position) <= 4.5f)
            {
                if (!_inFinaleRange)
                {
                    _inFinaleRange = true;
                    ShowInteractionHint(Engine is not null && Engine.FoundCount == 1
                        ? "[E] Подойти к подиуму и завершить игру"
                        : "[E] Завершить игру с компанией на подиуме");
                }
                if (!WasDialogueClosedThisFrame && Input.GetKeyDown(KeyCode.E)) TriggerFinaleReunion();
            }
            else if (_inFinaleRange)
            {
                _inFinaleRange = false;
                ShowFinaleReminderHint();
            }
        }

        private void TriggerFinaleReunion()
        {
            if (Engine is null) return;
            IsReadyForFinale = false;
            _isPlayingFinaleOutro = true;
            _inFinaleRange = false;
            HideFinaleBeacon();
            _pendingVictoryRecord = Engine.FinalizeVictoryRecord();

            if (Engine.FoundCount >= 4)
            {
                StartDialogueScene("05_outro.json");
                return;
            }

            string line = Engine.FoundCount switch
            {
                3 => "Трое Чубиков собрались на подиуме, но одного места не хватает...",
                2 => "На подиуме только двое. Половины компании больше нет...",
                1 => $"На всём подиуме остался один-единственный Чубик - {GetFavoriteRussianName()}.",
                _ => "Подиум опустел..."
            };
            ShowQuickDialogueLine("Рассказчик", line);
        }

        private string GetFavoriteRussianName()
        {
            if (Engine is null) return "Чубик";
            for (int i = 0; i < Engine.Chubiks.Count; i++)
                if (Engine.Chubiks[i].IsFound) return FormatSpeaker(Engine.Chubiks[i].Name);
            return "Чубик";
        }

        // --- Диалоги, выборы, печатная машинка и цвета говорящих ---

        public void ShowInteractionHint(string text) { if (hud != null) hud.UpdateHint(text, true); }
        public void ShowQuestStatus(string statusText) { if (hud != null) hud.UpdateHint(statusText, true); }
        public void ClearInteractionHint() { if (hud != null) hud.UpdateHint("Ищи Чубиков по мини-карте и нажимай [E] рядом с ними.", true); }

        private static void DisableButtonNavigation(Button? btn)
        {
            if (btn == null) return;
            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
        }

        /// <summary>Аварийно сбрасывает диалог и гарантированно возвращает управление игроку при любом сбое.</summary>
        private void ForceRecoverFromDialogueError(string context, Exception? ex = null)
        {
            Debug.LogWarning(ex is not null
                ? $"[StoryController] Восстановление после ошибки в {context}: {ex.Message}"
                : $"[StoryController] Восстановление после сбоя состояния в {context}.");

            FinishTyping();
            IsDialogueOpen = false;
            _isQuickLineMode = false;
            _waitingForLinearAdvance = false;
            _isHelperDialogueMode = false;
            _activeChoiceCount = 0;
            _selectedChoiceIndex = 0;
            _activeNpc = null;
            _activeCharacter = null;
            _dialogueClosedFrame = Time.frameCount;
            _lastDialogueActionFrame = Time.frameCount;
            _lastChoiceMoodDelta = 0;

            SetDialogueBoxVisible(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            Engine?.SetActiveChubik(null);
            SetMovementLocked(_challengeMovementLocked);
        }

        public void ShowQuickDialogueLine(string speaker, string message, ChubikVoiceMood voiceMood = ChubikVoiceMood.Normal)
        {
            try
            {
                IsDialogueOpen = true;
                _dialogueOpenedFrame = Time.frameCount;
                _lastDialogueActionFrame = Time.frameCount;
                _isQuickLineMode = true;
                _waitingForLinearAdvance = false;
                _activeChoiceCount = 0;
                SetMovementLocked(true);

                SetDialogueBoxVisible(true);
                if (dialogueSpeakerText != null) dialogueSpeakerText.text = speaker;
                ApplySpeakerStyle(speaker);
                StartTypewriter(message);
                ChubikiAudioManager2D.Instance?.PlayChubikVoice(speaker, voiceMood);
                if (dialogueNextHintText != null) dialogueNextHintText.text = "[E / Пробел] Закрыть";
                SetChoiceButtonsVisible(false, false, false);
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError("ShowQuickDialogueLine", ex);
            }
        }

        public void StartCharacterEncounter(ChubikNPC2D npc)
        {
            if (Engine is null || IsDialogueOpen || npc == null) return;
            try
            {
                CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
                if (role is null) return;

                _activeNpc = npc;
                _activeCharacter = role;
                Engine.SetActiveChubik(role);
                StartDialogueScene(role.DialogueFile);
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError("StartCharacterEncounter", ex);
            }
        }

        public void CompleteCharacterQuest(ChubikNPC2D npc)
        {
            if (Engine is null || npc == null) return;
            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null || role.IsFound) return;

            Engine.MarkCharacterFound(role);
            Engine.SetActiveChubik(null);
            SaveProgressToSql();
            if (Engine.IsVictory) EnterFinaleStage();
        }

        public void StartDialogueScene(string sceneFileName)
        {
            if (Engine is null) return;
            try
            {
                DialogueNode startNode = Engine.DialogueManager.LoadScene(sceneFileName);
                IsDialogueOpen = true;
                _dialogueOpenedFrame = Time.frameCount;
                _lastDialogueActionFrame = Time.frameCount;
                _isQuickLineMode = false;
                _isHelperDialogueMode = false;
                _lastChoiceMoodDelta = 0;
                SetMovementLocked(true);
                DisplayNode(startNode);
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError($"StartDialogueScene({sceneFileName})", ex);
            }
        }

        /// <summary>Открывает вспомогательный мини-диалог (например, подсказку Плоба о цветах друзей) без повторной активации квеста.</summary>
        public void StartNpcHelperScene(ChubikNPC2D npc, string sceneFileName)
        {
            if (Engine is null || IsDialogueOpen || npc == null) return;
            try
            {
                CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
                if (role is null) return;

                DialogueNode startNode = Engine.DialogueManager.LoadScene(sceneFileName);
                _activeNpc = npc;
                _activeCharacter = role;
                Engine.SetActiveChubik(role);
                IsDialogueOpen = true;
                _dialogueOpenedFrame = Time.frameCount;
                _lastDialogueActionFrame = Time.frameCount;
                _isQuickLineMode = false;
                _isHelperDialogueMode = true;
                _lastChoiceMoodDelta = 0;
                SetMovementLocked(true);
                DisplayNode(startNode);
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError($"StartNpcHelperScene({sceneFileName})", ex);
            }
        }

        /// <summary>Запускает сюжетный уход Чубика с карты после обиды в диалоге.</summary>
        public void OffendChubik(ChubikNPC2D npc)
        {
            if (Engine is null || npc == null) return;
            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null) return;
            _suppressGenericOffendLine = true;
            try { Engine.ForceOffendCharacter(role); }
            catch (Exception ex) { ForceRecoverFromDialogueError("OffendChubik", ex); }
            finally { _suppressGenericOffendLine = false; }
        }

        public void AdvanceLinearNode()
        {
            if (!IsDialogueOpen || _isQuickLineMode || !_waitingForLinearAdvance || Time.frameCount <= _lastDialogueActionFrame) return;
            _lastDialogueActionFrame = Time.frameCount;
            try
            {
                if (Engine?.DialogueManager.CurrentNode is null) { CloseCurrentDialogue(); return; }
                HandleNextNode(Engine.DialogueManager.AdvanceToNode(Engine.DialogueManager.CurrentNode.NextNodeId));
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError("AdvanceLinearNode", ex);
            }
        }

        public void SelectChoice(int choiceIndex)
        {
            if (Engine is null || !IsDialogueOpen || _isQuickLineMode || _waitingForLinearAdvance || _activeChoiceCount <= 0) return;
            if (Time.frameCount <= _lastDialogueActionFrame) return;

            DialogueNode? cur = Engine.DialogueManager.CurrentNode;
            if (cur is null || !cur.HasChoices || choiceIndex < 0 || choiceIndex >= cur.Choices.Count)
            {
                CloseCurrentDialogue(activateQuest: false);
                return;
            }

            _lastDialogueActionFrame = Time.frameCount;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            try
            {
                FinishTyping();
                CharacterRole? currentRole = _activeCharacter;
                var (nextNode, choice, actualMoodDelta, triggerChallenge, psychologyNote) = Engine.ResolveDialogueChoice(choiceIndex);
                _lastChoiceMoodDelta = actualMoodDelta;

                // Положительный выбор переключает Чубика на обычный радостный спрайт, отрицательный — на грустный (sad)
                if (_activeNpc != null)
                {
                    if (actualMoodDelta > 0) _activeNpc.ReactToMoodChoice(true);
                    else if (actualMoodDelta < 0) _activeNpc.ReactToMoodChoice(false);
                }

                if (!string.IsNullOrWhiteSpace(psychologyNote)) ShowQuestStatus(psychologyNote);
                if (Engine.IsDefeat) { TriggerDefeatScreen(); return; }
                if (currentRole is not null && currentRole.IsOffended) return;

                if (triggerChallenge && !string.IsNullOrWhiteSpace(choice.TriggerChallengeId) && _activeNpc != null)
                    _activeNpc.StartSpatialChallenge(choice.TriggerChallengeId, OnSpatialChallengeFinished);

                HandleNextNode(nextNode);
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError("SelectChoice", ex);
            }
        }

        private bool IsWorldInteractBlocked(bool ignoreClosedFrame) =>
            IsDialogueOpen || IsPaused || IsTutorialOpen || (!ignoreClosedFrame && WasDialogueClosedThisFrame);

        /// <summary>Высший приоритет [E] — подбор бабочки (если не финал, не идёт ритм-игра и игрок не опускает холм Дапа).</summary>
        public bool CanButterflyHandleInteract(bool ignoreClosedFrame = false)
        {
            if (IsReadyForFinale || IsWorldInteractBlocked(ignoreClosedFrame) || butterflyItem == null || !butterflyItem.IsInPickupRange) return false;
            if (challengeController != null && (challengeController.IsBlimChallengeActive || challengeController.HasDapHillInClearRange())) return false;
            return true;
        }

        /// <summary>
        /// Единый арбитр взаимодействия [E] для всех Чубиков:
        /// 1) Бабочка всегда главнее любого NPC;
        /// 2) Во время активного испытания Дапа/Блима/Нано другие Чубики не мешают;
        /// 3) Сдача бабочки Плобу главнее всех, а его подсказка о цветах — самый низкий приоритет.
        /// </summary>
        public bool CanNpcHandleInteract(ChubikNPC2D npc, bool ignoreClosedFrame = false)
        {
            if (IsWorldInteractBlocked(ignoreClosedFrame) || npc == null || playerTransform == null || npc.CurrentQuestState == QuestState.Offended)
                return false;
            if (IsReadyForFinale && npc.CurrentQuestState == QuestState.Completed) return false;
            if (CanButterflyHandleInteract(ignoreClosedFrame)) return false;

            if (challengeController != null)
            {
                if (challengeController.HasDapHillInClearRange()) return false;
                if (!ignoreClosedFrame && challengeController.LastHillClearedFrame == Time.frameCount) return false;
                if (challengeController.IsAnySpatialChallengeActive)
                {
                    if (challengeController.IsPlobWallActive)
                    {
                        if (!npc.ChubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase)) return false;
                    }
                    else if (!challengeController.IsChallengeActiveFor(npc.ChubikId))
                    {
                        return false;
                    }
                }
            }

            if (allNpcs == null || allNpcs.Length == 0) return true;

            ChubikNPC2D? best = null;
            int bestPriority = int.MaxValue;
            float bestDistSqr = float.MaxValue;
            bool hasButterfly = butterflyItem != null && butterflyItem.IsPickedUp;
            Vector2 pPos = playerTransform.position;

            for (int i = 0; i < allNpcs.Length; i++)
            {
                ChubikNPC2D? cand = allNpcs[i];
                if (cand == null || !cand.gameObject.activeInHierarchy || cand.CurrentQuestState == QuestState.Offended) continue;
                if (IsReadyForFinale && cand.CurrentQuestState == QuestState.Completed) continue;

                float distSqr = ((Vector2)cand.transform.position - pPos).sqrMagnitude;
                if (distSqr > cand.InteractDistance * cand.InteractDistance) continue;

                if (challengeController != null && challengeController.IsAnySpatialChallengeActive)
                {
                    if (challengeController.IsPlobWallActive)
                    {
                        if (!cand.ChubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase)) continue;
                    }
                    else if (!challengeController.IsChallengeActiveFor(cand.ChubikId))
                    {
                        continue;
                    }
                }

                bool isPlob = cand.ChubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase);
                int priority = cand.CurrentQuestState switch
                {
                    QuestState.Active when isPlob && hasButterfly => 0,
                    QuestState.NotStarted => 1,
                    QuestState.Active when isPlob => 3,
                    _ => 2
                };

                if (priority < bestPriority || (priority == bestPriority && distSqr < bestDistSqr))
                {
                    best = cand;
                    bestPriority = priority;
                    bestDistSqr = distSqr;
                }
            }

            return best == npc;
        }

        private void HandleChubikOffended(CharacterRole offendedRole)
        {
            if (challengeController != null) challengeController.CancelChallengeFor(offendedRole.Name);
            if (challengeController == null || !challengeController.IsAnySpatialChallengeActive)
            {
                SetChallengeFocusHud(false);
                SetChallengeMovementLock(false);
            }

            if (allNpcs != null)
            {
                for (int i = 0; i < allNpcs.Length; i++)
                {
                    if (allNpcs[i] != null && allNpcs[i].ChubikId.Equals(offendedRole.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        allNpcs[i].MarkOffended();
                        break;
                    }
                }
            }

            _activeNpc = null;
            _activeCharacter = null;
            _waitingForLinearAdvance = false;
            _dialogueClosedFrame = Time.frameCount;
            IsDialogueOpen = false;
            SetDialogueBoxVisible(false);
            Engine?.SetActiveChubik(null);

            if (Engine is not null && Engine.IsDefeat) { TriggerDefeatScreen(); return; }
            SaveProgressToSql();
            if (Engine is not null && Engine.IsVictory) EnterFinaleStage();
            if (_suppressGenericOffendLine)
            {
                SetMovementLocked(_challengeMovementLocked);
                if (Engine is null || !Engine.IsVictory)
                    ShowQuestStatus($"{FormatSpeaker(offendedRole.Name)} обиделся и ушёл с карты...");
                return;
            }
            ShowQuickDialogueLine(FormatSpeaker(offendedRole.Name), "Мне слишком обидно... Я ухожу и больше не вернусь.", ChubikVoiceMood.Sad);
        }

        private void OnSpatialChallengeFinished(bool success, int moodDelta)
        {
            Engine?.ApplyMoodChange(moodDelta);
            if (_activeNpc != null && (moodDelta != 0 || !success)) _activeNpc.ReactToMoodChoice(success && moodDelta >= 0);
            if (!success) CloseCurrentDialogue(activateQuest: false);
        }

        private void HandleNextNode(DialogueNode? nextNode)
        {
            if (nextNode is not null) DisplayNode(nextNode);
            else CloseCurrentDialogue(activateQuest: _activeNpc != null);
        }

        private void DisplayNode(DialogueNode node)
        {
            if (Engine is null) return;
            if (node.MoodDelta != 0) Engine.ApplyMoodChange(node.MoodDelta);
            var (resolvedText, resolvedHint) = ResolveDynamicNodeContent(node);
            if (hud != null) hud.UpdateHint(resolvedHint, Engine.ShouldShowHint());

            SetDialogueBoxVisible(true);
            if (dialogueSpeakerText != null) dialogueSpeakerText.text = FormatSpeaker(node.Speaker);
            ApplySpeakerStyle(node.Speaker);
            StartTypewriter(resolvedText);
            ChubikiAudioManager2D.Instance?.PlayChubikVoice(node.Speaker, ResolveChubikVoiceMood(node));
            _lastChoiceMoodDelta = 0;

            if (node.HasChoices)
            {
                _waitingForLinearAdvance = false;
                _activeChoiceCount = Mathf.Min(node.Choices.Count, 3);
                _selectedChoiceIndex = 0;
                if (dialogueNextHintText != null)
                    dialogueNextHintText.text = _activeChoiceCount == 3 ? "←/→ выбор · Enter подтвердить" : "↑/↓ выбор · Enter подтвердить";
                SetupChoiceButton(choiceButton0, choiceButton0Text, node.Choices, 0);
                SetupChoiceButton(choiceButton1, choiceButton1Text, node.Choices, 1);
                SetupChoiceButton(choiceButton2, choiceButton2Text, node.Choices, 2);
                LayoutActiveChoiceButtons(_activeChoiceCount);
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                HighlightSelectedChoice();
            }
            else
            {
                _waitingForLinearAdvance = true;
                _activeChoiceCount = 0;
                if (dialogueNextHintText != null) dialogueNextHintText.text = "[E / Пробел] Далее";
                SetChoiceButtonsVisible(false, false, false);
            }

            if (flowchart != null)
            {
                flowchart.SetStringVariable("CurrentSpeaker", node.Speaker);
                flowchart.SetStringVariable("CurrentText", resolvedText);
                flowchart.SetIntegerVariable("PlayerMood", Engine.Player.Mood);
            }
        }

        /// <summary>Подстраивает пространственные и статусные реплики Плоба под реальную расстановку на карте.</summary>
        private (string Text, string? Hint) ResolveDynamicNodeContent(DialogueNode node)
        {
            const string bfAlreadyText = "Погоди... Так вот же она - прямо рядом с тобой летает! Нажми [E] рядом со мной, чтобы показать её поближе.";
            const string bfAlreadyHint = "Бабочка уже с тобой! Нажми [E] рядом с Плобом.";
            bool hasBf = butterflyItem != null && butterflyItem.IsPickedUp;

            return node.Id switch
            {
                "plob_hint_dap" when hasBf => (bfAlreadyText, bfAlreadyHint),
                "plob_hint_dap" when IsButterflyNearDap() => (node.Text, node.Hint),
                "plob_hint_dap" when IsButterflyNearNpc("Nano") => ("Хорошо. Кажется, она улетела куда-то в сторону Нано. Я буду ждать здесь.", "Ищи бабочку рядом с Нано (или голубую точку на мини-карте)."),
                "plob_hint_dap" when IsButterflyNearNpc("Blim") => ("Хорошо. Кажется, она улетела куда-то в сторону Блима. Я буду ждать здесь.", "Ищи бабочку рядом с Блимом (или голубую точку на мини-карте)."),
                "plob_hint_dap" => ("Хорошо. Я совсем потерял её из виду - она улетела куда-то по поляне. Я буду ждать здесь.", "Ищи голубую точку бабочки на мини-карте!"),
                "plob_wait_or_follow" or "plob_follow" when hasBf => (bfAlreadyText, bfAlreadyHint),
                "plob_help_dap" => ResolveHelpNode("Dap", "Дап", "оранжевый", "Дап оранжевый - на мини-карте он оранжевая точка. Сидит среди своих цветочков.", true, node.Hint),
                "plob_help_nano" => ResolveHelpNode("Nano", "Нано", "жёлтый", node.Text, false, node.Hint),
                "plob_help_blim" => ResolveHelpNode("Blim", "Блим", "розовый", node.Text, false, node.Hint),
                _ => (node.Text, node.Hint)
            };
        }

        private (string Text, string? Hint) ResolveHelpNode(string id, string ru, string color, string baseText, bool isDap, string? defaultHint)
        {
            CharacterRole? role = Engine?.GetChubikByName(id);
            bool bfNear = isDap ? IsButterflyNearDap() : IsButterflyNearNpc(id);
            if (role is not null && role.IsFound)
                return ($"{ru} {color} - он уже вернулся на подиум{(bfNear ? ". Но на его поляне цветов, кажется, всё ещё кружится бабочка." : " регистрации.")}", $"{ru} уже на подиуме.");
            if (role is not null && role.IsOffended)
                return ($"{ru} {color}... {(bfNear ? "он обиделся и ушёл. Но возле его цветочков, кажется, кружится бабочка." : "но он обиделся и ушёл с карты.")}", $"{ru} покинул карту.");
            if (!bfNear) return (baseText, defaultHint);
            return (isDap
                ? "Дап оранжевый - на мини-карте он оранжевая точка. Сидит на поляне цветов, и бабочка, кажется, где-то там."
                : $"{baseText} Кстати, кажется, бабочка кружилась где-то рядом с ним.", defaultHint);
        }

        private bool IsButterflyNearDap()
        {
            if (butterflyItem == null || butterflyItem.IsPickedUp || butterflyItem.IsDelivered) return false;
            if (_butterflySpawnedOnDapFlowers) return true;
            if (dapFlowerMeadow != null && Vector2.Distance(butterflyItem.transform.position, GetDapMeadowWorldCenter()) <= 6.5f)
                return true;

            ChubikNPC2D? dapNpc = FindNpcById("Dap");
            CharacterRole? dapRole = Engine?.GetChubikByName("Dap");
            return dapNpc != null && (dapRole is null || (!dapRole.IsFound && !dapRole.IsOffended)) &&
                   Vector2.Distance(butterflyItem.transform.position, dapNpc.transform.position) <= 6.5f;
        }

        private bool IsButterflyNearNpc(string chubikId)
        {
            if (butterflyItem == null || butterflyItem.IsPickedUp || butterflyItem.IsDelivered) return false;
            ChubikNPC2D? npc = FindNpcById(chubikId);
            if (npc == null) return false;
            CharacterRole? role = Engine?.GetChubikByName(chubikId);
            if (role is not null && (role.IsFound || role.IsOffended)) return false;
            return Vector2.Distance(butterflyItem.transform.position, npc.transform.position) <= 6.5f;
        }

        private ChubikNPC2D? FindNpcById(string chubikId)
        {
            if (allNpcs == null) return null;
            for (int i = 0; i < allNpcs.Length; i++)
                if (allNpcs[i] != null && allNpcs[i].ChubikId.Equals(chubikId, StringComparison.OrdinalIgnoreCase))
                    return allNpcs[i];
            return null;
        }

        private void CloseQuickLine()
        {
            if (!IsDialogueOpen || !_isQuickLineMode || Time.frameCount <= _lastDialogueActionFrame) return;
            _lastDialogueActionFrame = Time.frameCount;
            try
            {
                FinishTyping();
                _isQuickLineMode = false;
                _dialogueClosedFrame = Time.frameCount;
                IsDialogueOpen = false;
                SetDialogueBoxVisible(false);

                if (_pendingVictoryRecord is not null)
                {
                    _isPlayingFinaleOutro = false;
                    GameRecord rec = _pendingVictoryRecord;
                    _pendingVictoryRecord = null;
                    ShowVictoryScreen(rec);
                    return;
                }
                SetMovementLocked(_challengeMovementLocked);
            }
            catch (Exception ex)
            {
                ForceRecoverFromDialogueError("CloseQuickLine", ex);
            }
        }

        private void CloseCurrentDialogue(bool activateQuest = false)
        {
            bool wasHelper = _isHelperDialogueMode;
            ChubikNPC2D? npcToActivate = (activateQuest && !wasHelper) ? _activeNpc : null;

            // Сначала полностью освобождаем диалоговое состояние и возвращаем управление игроку
            FinishTyping();
            _isHelperDialogueMode = false;
            _activeCharacter = null;
            _activeNpc = null;
            _waitingForLinearAdvance = false;
            _activeChoiceCount = 0;
            _selectedChoiceIndex = 0;
            _dialogueClosedFrame = Time.frameCount;
            _lastDialogueActionFrame = Time.frameCount;
            _lastChoiceMoodDelta = 0;
            IsDialogueOpen = false;
            SetDialogueBoxVisible(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            if (wasHelper) Engine?.SetActiveChubik(null);

            if (_isPlayingFinaleOutro && _pendingVictoryRecord is not null)
            {
                _isPlayingFinaleOutro = false;
                GameRecord rec = _pendingVictoryRecord;
                _pendingVictoryRecord = null;
                ShowVictoryScreen(rec);
                return;
            }
            SetMovementLocked(_challengeMovementLocked);

            if (npcToActivate != null)
            {
                try { npcToActivate.ActivateQuest(); }
                catch (Exception ex) { Debug.LogWarning($"[StoryController] Ошибка активации квеста {npcToActivate.ChubikId}: {ex.Message}"); }
            }
        }

        private void ShowVictoryScreen(GameRecord record)
        {
            IsPaused = false;
            Time.timeScale = 1f;
            SetMovementLocked(true);
            SetHudVisible(false);
            SetDialogueBoxVisible(false);

            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayVictoryFanfare();
            if (mainMenu != null)
            {
                var (title, desc) = Engine is not null
                    ? Engine.GetEndingSummary()
                    : ("ВСЕ ЧУБИКИ СОБРАНЫ!", "Все 4 Чубика снова вместе на экране регистрации!");
                mainMenu.ShowVictoryMenu(record, title, desc, Engine?.FoundCount ?? 4, Engine?.Chubiks);
            }
            if (flowchart != null) flowchart.ExecuteIfHasBlock("OnVictory");
        }

        private void UpdateTypewriter()
        {
            if (!IsDialogueOpen || !_isTyping || dialogueBodyText == null) return;
            float speed = GetTypeCharsPerSecond(_currentSpeakerKey);
            bool isPlob = _currentSpeakerKey.Equals("plob", StringComparison.OrdinalIgnoreCase) || _currentSpeakerKey.Equals("плоб", StringComparison.OrdinalIgnoreCase);
            if (isPlob && _lastVisibleChars > 0 && _lastVisibleChars <= _currentTypingText.Length && _currentTypingText[_lastVisibleChars - 1] == '.')
                speed *= 0.35f;

            _typeProgress += Time.unscaledDeltaTime * speed;
            int visible = Mathf.Min(_typeTotalChars, Mathf.FloorToInt(_typeProgress));
            if (visible == _lastVisibleChars) return;

            _lastVisibleChars = visible;
            dialogueBodyText.maxVisibleCharacters = visible;
            if (visible > 0 && visible % 3 == 0 && visible <= _currentTypingText.Length && !char.IsWhiteSpace(_currentTypingText[visible - 1]))
            {
                if (ChubikiAudioManager2D.Instance != null && !ChubikiAudioManager2D.Instance.IsChubikVoicePlaying)
                    ChubikiAudioManager2D.Instance.PlayTypeBlip(_currentSpeakerKey);
            }
            if (visible >= _typeTotalChars) FinishTyping();
        }

        private ChubikVoiceMood ResolveChubikVoiceMood(DialogueNode node)
        {
            string id = (node.Id ?? string.Empty).ToLowerInvariant();
            bool isHurtLeave = id.Contains("_hurt_leave");

            if (id.Contains("_offended") || id.Contains("_refused_wall") || id.Contains("_gaze_tense")
                || (!isHurtLeave && _activeCharacter is not null && (_activeCharacter.IsOffended || _activeCharacter.Mood <= 25))
                || _lastChoiceMoodDelta <= -20)
                return ChubikVoiceMood.Angry;

            if (isHurtLeave || id.Contains("_persuade") || id.Contains("_feelings_guarded") || id.Contains("_hills_warn")
                || _lastChoiceMoodDelta < 0
                || (_activeCharacter is not null && _activeCharacter.Mood <= 42))
                return ChubikVoiceMood.Sad;

            return ChubikVoiceMood.Normal;
        }

        /// <summary>Темп печати реплики: Плоб говорит медленно и с паузами, Нано - быстро и бойко.</summary>
        private static float GetTypeCharsPerSecond(string speaker) => speaker.ToLowerInvariant() switch
        {
            "plob" or "плоб" => 22f,
            "nano" or "нано" => 74f,
            _ => TypeCharsPerSecond
        };

        private void StartTypewriter(string text)
        {
            if (dialogueBodyText == null) { _isTyping = false; return; }
            dialogueBodyText.text = text;
            _currentTypingText = text;
            _typeTotalChars = text.Length;
            if (_typeTotalChars <= 0)
            {
                _isTyping = false;
                _lastVisibleChars = int.MaxValue;
                dialogueBodyText.maxVisibleCharacters = int.MaxValue;
                return;
            }
            _typeProgress = 0f;
            _isTyping = true;
            _lastVisibleChars = 0;
            dialogueBodyText.maxVisibleCharacters = 0;
        }

        private void FinishTyping()
        {
            _isTyping = false;
            _typeProgress = 0f;
            _typeTotalChars = 0;
            _lastVisibleChars = int.MaxValue;
            if (dialogueBodyText != null) dialogueBodyText.maxVisibleCharacters = int.MaxValue;
            ChubikiAudioManager2D.Instance?.StopChubikVoice();
        }

        private void ApplySpeakerStyle(string speaker)
        {
            _currentSpeakerKey = speaker;
            var (textColor, badgeColor) = GetSpeakerPalette(speaker);
            if (dialogueSpeakerText != null) dialogueSpeakerText.color = textColor;
            if (dialogueSpeakerBadge != null) dialogueSpeakerBadge.color = badgeColor;
        }

        // --- Вспомогательные методы сброса и UI ---

        private void ResetSessionFlags(bool stopEngine)
        {
            IsPaused = false;
            Time.timeScale = 1f;
            if (challengeController != null) challengeController.ResetAllChallenges();
            SetChallengeFocusHud(false);
            Engine?.SetActiveChubik(null);
            if (stopEngine) Engine?.StopSession();

            _activeCharacter = null;
            _activeNpc = null;
            _pendingVictoryRecord = null;
            _isQuickLineMode = _waitingForLinearAdvance = _challengeMovementLocked = _isHelperDialogueMode = _pendingIntroDialogueAfterTutorial = false;
            _activeChoiceCount = 0;
            _selectedChoiceIndex = 0;
            _lastChoiceMoodDelta = 0;
            IsReadyForFinale = _isPlayingFinaleOutro = _inFinaleRange = IsDialogueOpen = IsTutorialOpen = false;
            if (tutorialPanel != null) tutorialPanel.SetActive(false);
            HideFinaleBeacon();
        }

        private void ResetWorldForNewSession(bool randomizePositions = true)
        {
            _challengeMovementLocked = IsReadyForFinale = _isPlayingFinaleOutro = _inFinaleRange = false;
            HideFinaleBeacon();
            SetChallengeFocusHud(false);
            if (challengeController != null) challengeController.ResetAllChallenges();
            if (butterflyItem != null) butterflyItem.ResetButterfly();

            if (allNpcs != null)
                for (int i = 0; i < allNpcs.Length; i++)
                    if (allNpcs[i] != null) allNpcs[i].ResetNpcState();

            if (randomizePositions) RandomizeChubikPositions();
            else if (FindNpcById("Dap") is ChubikNPC2D dapNpc) MoveDapMeadowTo(dapNpc.transform.position);

            if (playerTransform != null)
            {
                playerTransform.position = _playerSpawnPosition;
                Rigidbody2D? rb = playerTransform.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = Vector2.zero;
            }
            if (cameraFollow != null) cameraFollow.SnapToTarget();
        }

        private Vector3 GetDapMeadowWorldCenter() =>
            dapFlowerMeadow != null ? dapFlowerMeadow.position - _dapMeadowOffsetFromDap : Vector3.zero;

        private void MoveDapMeadowTo(Vector3 dapWorldPos)
        {
            if (dapFlowerMeadow == null) return;
            dapFlowerMeadow.gameObject.SetActive(true);
            dapFlowerMeadow.position = new Vector3(
                dapWorldPos.x + _dapMeadowOffsetFromDap.x,
                dapWorldPos.y + _dapMeadowOffsetFromDap.y,
                _dapMeadowInitialPosition.z);
        }

        /// <summary>Случайно распределяет Чубиков по карте для новой игры; полянка цветов Дапа переезжает вместе с ним.</summary>
        private void RandomizeChubikPositions()
        {
            if (allNpcs == null || allNpcs.Length == 0) return;
            var placed = new List<Vector2>(allNpcs.Length);
            Vector2[] fallbacks = { new(-13f, -13f), new(13f, 13f), new(-13f, 13f), new(13f, -13f) };
            for (int i = fallbacks.Length - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); (fallbacks[i], fallbacks[j]) = (fallbacks[j], fallbacks[i]); }

            Vector2? podiumPos = registrationPodiumTransform != null ? (Vector2)registrationPodiumTransform.position : null;
            Vector2? spawnPos = playerTransform != null ? (Vector2)_playerSpawnPosition : null;

            Vector2 PickFree(Vector2 fallback, int attempts, float minPodium, float minOthers)
            {
                for (int a = 0; a < attempts; a++)
                {
                    Vector2 c = new(UnityEngine.Random.Range(-17f, 17f), UnityEngine.Random.Range(-17f, 17f));
                    if ((podiumPos.HasValue && Vector2.Distance(c, podiumPos.Value) < minPodium) ||
                        (spawnPos.HasValue && Vector2.Distance(c, spawnPos.Value) < minPodium)) continue;
                    bool clash = false;
                    for (int p = 0; p < placed.Count; p++) if (Vector2.Distance(c, placed[p]) < minOthers) { clash = true; break; }
                    if (!clash) return c;
                }
                return fallback;
            }

            for (int i = 0; i < allNpcs.Length; i++)
            {
                ChubikNPC2D? npc = allNpcs[i];
                if (npc == null) continue;
                Vector2 chosen = PickFree(fallbacks[i % fallbacks.Length], 40, 7.5f, 9.0f);
                Vector3 prevPos = npc.transform.position;
                npc.SetSpawnPosition(new Vector3(chosen.x, chosen.y, prevPos.z));
                placed.Add(chosen);
                if (npc.ChubikId.Equals("Dap", StringComparison.OrdinalIgnoreCase))
                    MoveDapMeadowTo(npc.transform.position);
            }

            _butterflySpawnedOnDapFlowers = false;
            if (butterflyItem == null) return;
            if (dapFlowerMeadow != null && dapFlowerMeadow.childCount > 0 && UnityEngine.Random.value < 0.5f)
            {
                butterflyItem.SetSpawnPosition(dapFlowerMeadow.GetChild(UnityEngine.Random.Range(0, dapFlowerMeadow.childCount)).position + new Vector3(0f, 0.25f, 0f));
                _butterflySpawnedOnDapFlowers = true;
            }
            else
            {
                Vector2 chosen = PickFree(new Vector2(9f, -14f), 30, 5.5f, 3.5f);
                butterflyItem.SetSpawnPosition(new Vector3(chosen.x, chosen.y, butterflyItem.transform.position.z));
            }
        }

        private void SetHudVisible(bool visible) { if (hudRoot != null) hudRoot.SetActive(visible); if (hud != null) hud.SetVisible(visible); }
        private void SetDialogueBoxVisible(bool visible) { if (!visible) FinishTyping(); if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(visible); }
        private void SetChoiceButtonsVisible(bool s0, bool s1, bool s2 = false)
        {
            if (choiceButton0 != null) choiceButton0.gameObject.SetActive(s0);
            if (choiceButton1 != null) choiceButton1.gameObject.SetActive(s1);
            if (choiceButton2 != null) choiceButton2.gameObject.SetActive(s2);
        }

        private void LayoutActiveChoiceButtons(int count)
        {
            if (count == 3 && choiceButton0 != null && choiceButton1 != null && choiceButton2 != null)
            {
                RectTransform? r0 = choiceButton0.GetComponent<RectTransform>(), r1 = choiceButton1.GetComponent<RectTransform>(), r2 = choiceButton2.GetComponent<RectTransform>();
                if (r0 == null || r1 == null || r2 == null) return;
                const float gap = 28f, rowY = 48f;
                float x = -(r0.sizeDelta.x + r1.sizeDelta.x + r2.sizeDelta.x + gap * 2f) * 0.5f;
                r0.anchoredPosition = new Vector2(x + r0.sizeDelta.x * 0.5f, rowY); x += r0.sizeDelta.x + gap;
                r1.anchoredPosition = new Vector2(x + r1.sizeDelta.x * 0.5f, rowY); x += r1.sizeDelta.x + gap;
                r2.anchoredPosition = new Vector2(x + r2.sizeDelta.x * 0.5f, rowY);
                return;
            }
            if (choiceButton0 != null) { RectTransform? b0 = choiceButton0.GetComponent<RectTransform>(); if (b0 != null) b0.anchoredPosition = new Vector2(0f, count == 1 ? 52f : 92f); }
            if (choiceButton1 != null) { RectTransform? b1 = choiceButton1.GetComponent<RectTransform>(); if (b1 != null) b1.anchoredPosition = new Vector2(0f, 22f); }
        }

        private static void SetupChoiceButton(Button? btn, TMP_Text? label, List<DialogueChoice> choices, int index)
        {
            if (btn == null) return;
            bool hasChoice = index < choices.Count;
            btn.gameObject.SetActive(hasChoice);
            if (!hasChoice || label == null) return;
            label.text = choices[index].Text;
            var rt = btn.GetComponent<RectTransform>();
            if (rt == null) return;
            float maxW = rt.parent is RectTransform pr && pr != null && pr.rect.width > 200f ? pr.rect.width - 96f : 1500f;
            rt.sizeDelta = new Vector2(Mathf.Clamp(label.GetPreferredValues(label.text, maxW - 56f, rt.sizeDelta.y).x + 64f, 260f, maxW), rt.sizeDelta.y);
        }

        private void CacheChoiceVisuals()
        {
            Button?[] btns = { choiceButton0, choiceButton1, choiceButton2 };
            for (int i = 0; i < btns.Length; i++)
            {
                Button? btn = btns[i];
                if (btn == null) continue;
                Transform? bt = btn.transform.Find("BorderFrame");
                _choiceVisuals[i] = (btn.GetComponent<Image>(), bt != null ? bt.GetComponent<Image>() : null);
            }
        }

        private void HighlightSelectedChoice()
        {
            for (int i = 0; i < _choiceVisuals.Length; i++)
            {
                bool selected = _selectedChoiceIndex == i;
                var (img, bi) = _choiceVisuals[i];
                if (img != null) img.color = selected ? Color.white : new Color(0.84f, 0.84f, 0.84f, 0.90f);
                if (bi != null) bi.color = selected ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            }
        }

        private static string FormatSpeaker(string speaker) => speaker.ToLowerInvariant() switch
        {
            "plob" => "Плоб", "blim" => "Блим", "nano" => "Нано", "dap" => "Дап", "player" => "Ты", "narrator" => "Рассказчик", _ => speaker
        };

        /// <summary>Цвета текста и плашки SpeakerBadge под полностью розовое диалоговое окно.</summary>
        private static (Color TextColor, Color BadgeColor) GetSpeakerPalette(string speaker) => speaker.ToLowerInvariant() switch
        {
            "plob" or "плоб" => (new Color(0.36f, 0.24f, 0.96f, 1f), Color.white),
            "blim" or "блим" or "player" or "ты" => (new Color(0.90f, 0.15f, 0.42f, 1f), Color.white),
            "nano" or "нано" => (new Color(0.88f, 0.64f, 0.00f, 1f), Color.white),
            "dap" or "дап" => (new Color(0.91f, 0.32f, 0.04f, 1f), Color.white),
            _ => (new Color(0.12f, 0.10f, 0.14f, 1f), Color.white)
        };

        public void SetChallengeMovementLock(bool locked) { _challengeMovementLocked = locked; SetMovementLocked(locked || IsDialogueOpen || IsPaused); }
        private void SetMovementLocked(bool locked) { if (playerMovement != null) playerMovement.CanMove = !locked; }
#if !UNITY_EDITOR
        /// <summary>Выставляет родное разрешение монитора (FullScreenWindow), перебивая старый кеш окна Unity.</summary>
        private static void ApplyStartupResolution()
        {
            int w = Display.main != null && Display.main.systemWidth > 0 ? Display.main.systemWidth : Screen.currentResolution.width;
            int h = Display.main != null && Display.main.systemHeight > 0 ? Display.main.systemHeight : Screen.currentResolution.height;
            if (w <= 0 || h <= 0) { w = 1920; h = 1080; }
            Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
        }

        private static void ToggleFullscreenMode()
        {
            if (Screen.fullScreenMode != FullScreenMode.Windowed)
            {
                int nativeW = Display.main != null && Display.main.systemWidth > 0 ? Display.main.systemWidth : 1920;
                int winW = Mathf.Clamp(nativeW - 160, 960, 1600);
                int winH = Mathf.RoundToInt(winW * 9f / 16f);
                Screen.SetResolution(winW, winH, FullScreenMode.Windowed);
            }
            else
            {
                ApplyStartupResolution();
            }
        }
#endif

        public void ShowChallengeBanner(string title, string description) { if (hud != null) hud.UpdateHint($"{title}: {description}", true); }
        public void ShowChallengeMessage(string message, string? hint = null) { if (hud != null) hud.UpdateHint(hint ?? message, true); }
        public int AskChallengeOption(string prompt, IReadOnlyList<string> options) => 0;
    }
}
#endif
