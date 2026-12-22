#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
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

        [Header("Session Settings")]
        [SerializeField] private string defaultPlayerName = "Игрок";
        [SerializeField] private DifficultyLevel initialDifficulty = DifficultyLevel.Easy;

        public GameEngine? Engine { get; private set; }
        public bool IsDialogueOpen { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsReadyForFinale { get; private set; }
        public bool WasDialogueClosedThisFrame => Time.frameCount <= _dialogueClosedFrame;

        private CharacterRole? _activeCharacter;
        private ChubikNPC2D? _activeNpc;
        private bool _isQuickLineMode, _waitingForLinearAdvance, _challengeMovementLocked, _isPlayingFinaleOutro, _inFinaleRange, _isHelperDialogueMode;
        private GameObject? _finaleBeaconGo;
        private int _dialogueClosedFrame = -1, _dialogueOpenedFrame = -1, _selectedChoiceIndex, _activeChoiceCount;
        private Vector3 _playerSpawnPosition = new Vector3(4.5f, -13.5f, 0f);
        private GameRecord? _pendingVictoryRecord;

        // Печатная машинка (использует maxVisibleCharacters и не пересобирает меш впустую)
        private bool _isTyping;
        private float _typeProgress;
        private int _typeTotalChars, _lastVisibleChars = -1;
        private string _currentSpeakerKey = "narrator", _currentTypingText = string.Empty;
        private const float TypeCharsPerSecond = 52f;

        private void Awake()
        {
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
            if (choiceButton0 != null) choiceButton0.onClick.AddListener(() => SelectChoice(0));
            if (choiceButton1 != null) choiceButton1.onClick.AddListener(() => SelectChoice(1));
            if (choiceButton2 != null) choiceButton2.onClick.AddListener(() => SelectChoice(2));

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
            if (dialogueSpeakerBadge == null && dialogueBoxPanel != null)
            {
                Transform? badgeTr = dialogueBoxPanel.transform.Find("SpeakerBadge");
                if (badgeTr != null) dialogueSpeakerBadge = badgeTr.GetComponent<Image>();
            }
        }

        private void OnDestroy()
        {
            if (Engine is not null) Engine.OnChubikOffended -= HandleChubikOffended;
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
            // Пауза по Esc
            if (Input.GetKeyDown(KeyCode.Escape) && Engine is not null && Engine.IsSessionActive)
            {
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

            UpdateTypewriter();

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

        public bool BeginGameWithLogin(string login, bool playIntroDialogue = true)
        {
            if (Engine is null) return false;
            ResetWorldForNewSession();
            Engine.StartNewSession(string.IsNullOrWhiteSpace(login) ? defaultPlayerName : login.Trim(), initialDifficulty);
            SetHudVisible(true);

            if (hud != null)
            {
                hud.Bind(Engine);
                hud.UpdateHint("Найди всех 4 Чубиков! Подойди к любому и нажми [E].", show: true);
            }

            if (playIntroDialogue) StartDialogueScene("00_intro.json");
            else
            {
                IsDialogueOpen = false;
                SetMovementLocked(false);
            }
            return true;
        }

        public void PauseGame()
        {
            if (Engine is null || !Engine.IsSessionActive || IsPaused) return;
            IsPaused = true;
            Engine.PauseTimer();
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
            if (!IsDialogueOpen && !_challengeMovementLocked) SetMovementLocked(false);
        }

        public void ReturnToMainMenu()
        {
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
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayOffended();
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
                ? "Все 4 Чубика на подиуме! Подойди к компании рядом с бабочкой и нажми [E], чтобы завершить игру!"
                : $"Оставшиеся Чубики ({Engine.FoundCount}/4) ждут на подиуме! Подойди к подиуму рядом с бабочкой и нажми [E]!");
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
                    ShowInteractionHint("[E] Завершить игру с компанией на подиуме");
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
                1 => $"На всём подиуме остался один-единственный Чубик — {GetFavoriteRussianName()}.",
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

        public void ShowQuickDialogueLine(string speaker, string message)
        {
            IsDialogueOpen = true;
            _dialogueOpenedFrame = Time.frameCount;
            _isQuickLineMode = true;
            _waitingForLinearAdvance = false;
            SetMovementLocked(true);

            SetDialogueBoxVisible(true);
            if (dialogueSpeakerText != null) dialogueSpeakerText.text = speaker;
            ApplySpeakerStyle(speaker);
            StartTypewriter(message);
            if (dialogueNextHintText != null) dialogueNextHintText.text = "[E / Пробел] Закрыть";
            SetChoiceButtonsVisible(false, false);
        }

        public void StartCharacterEncounter(ChubikNPC2D npc)
        {
            if (Engine is null || IsDialogueOpen || npc == null) return;
            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null) return;

            _activeNpc = npc;
            _activeCharacter = role;
            Engine.SetActiveChubik(role);
            StartDialogueScene(role.DialogueFile);
        }

        public void CompleteCharacterQuest(ChubikNPC2D npc)
        {
            if (Engine is null || npc == null) return;
            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null || role.IsFound) return;

            Engine.MarkCharacterFound(role);
            Engine.SetActiveChubik(null);
            if (Engine.IsVictory) EnterFinaleStage();
        }

        public void StartDialogueScene(string sceneFileName)
        {
            if (Engine is null) return;
            IsDialogueOpen = true;
            _dialogueOpenedFrame = Time.frameCount;
            _isQuickLineMode = false;
            _isHelperDialogueMode = false;
            SetMovementLocked(true);
            DisplayNode(Engine.DialogueManager.LoadScene(sceneFileName));
        }

        /// <summary>Открывает вспомогательный мини-диалог (например, подсказку Плоба о цветах друзей) без повторной активации квеста.</summary>
        public void StartNpcHelperScene(ChubikNPC2D npc, string sceneFileName)
        {
            if (Engine is null || IsDialogueOpen || npc == null) return;
            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null) return;

            _activeNpc = npc;
            _activeCharacter = role;
            Engine.SetActiveChubik(role);
            IsDialogueOpen = true;
            _dialogueOpenedFrame = Time.frameCount;
            _isQuickLineMode = false;
            _isHelperDialogueMode = true;
            SetMovementLocked(true);
            DisplayNode(Engine.DialogueManager.LoadScene(sceneFileName));
        }

        /// <summary>Запускает сюжетный уход Чубика с карты после обиды в диалоге.</summary>
        public void OffendChubik(ChubikNPC2D npc)
        {
            if (Engine is null || npc == null) return;
            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is not null) Engine.ForceOffendCharacter(role);
        }

        public void AdvanceLinearNode()
        {
            if (Engine?.DialogueManager.CurrentNode is null) { CloseCurrentDialogue(); return; }
            HandleNextNode(Engine.DialogueManager.AdvanceToNode(Engine.DialogueManager.CurrentNode.NextNodeId));
        }

        public void SelectChoice(int choiceIndex)
        {
            if (Engine is null || !IsDialogueOpen || _isQuickLineMode) return;
            FinishTyping();
            CharacterRole? currentRole = _activeCharacter;
            var (nextNode, choice, actualMoodDelta, triggerChallenge, psychologyNote) = Engine.ResolveDialogueChoice(choiceIndex);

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

        private void HandleChubikOffended(CharacterRole offendedRole)
        {
            if (challengeController != null) challengeController.ResetAllChallenges();
            SetChallengeFocusHud(false);
            SetChallengeMovementLock(false);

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
            if (Engine is not null && Engine.IsVictory) EnterFinaleStage();
            ShowQuickDialogueLine(FormatSpeaker(offendedRole.Name), "Мне слишком обидно... Я ухожу и больше не вернусь.");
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
            if (hud != null) hud.UpdateHint(node.Hint, Engine.ShouldShowHint());

            SetDialogueBoxVisible(true);
            if (dialogueSpeakerText != null) dialogueSpeakerText.text = FormatSpeaker(node.Speaker);
            ApplySpeakerStyle(node.Speaker);
            StartTypewriter(node.Text);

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
                flowchart.SetStringVariable("CurrentText", node.Text);
                flowchart.SetIntegerVariable("PlayerMood", Engine.Player.Mood);
            }
        }

        private void CloseQuickLine()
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

        private void CloseCurrentDialogue(bool activateQuest = false)
        {
            FinishTyping();
            bool wasHelper = _isHelperDialogueMode;
            _isHelperDialogueMode = false;
            if (activateQuest && !wasHelper && _activeNpc != null) _activeNpc.ActivateQuest();
            _activeCharacter = null;
            _activeNpc = null;
            _waitingForLinearAdvance = false;
            _activeChoiceCount = 0;
            _selectedChoiceIndex = 0;
            _dialogueClosedFrame = Time.frameCount;
            IsDialogueOpen = false;
            SetDialogueBoxVisible(false);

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
                if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayTypeBlip(_currentSpeakerKey);
            }
            if (visible >= _typeTotalChars) FinishTyping();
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
            _isQuickLineMode = _waitingForLinearAdvance = _challengeMovementLocked = _isHelperDialogueMode = false;
            _activeChoiceCount = 0;
            _selectedChoiceIndex = 0;
            IsReadyForFinale = _isPlayingFinaleOutro = _inFinaleRange = IsDialogueOpen = false;
            HideFinaleBeacon();
        }

        private void ResetWorldForNewSession()
        {
            _challengeMovementLocked = IsReadyForFinale = _isPlayingFinaleOutro = _inFinaleRange = false;
            HideFinaleBeacon();
            SetChallengeFocusHud(false);
            if (challengeController != null) challengeController.ResetAllChallenges();
            if (butterflyItem != null) butterflyItem.ResetButterfly();

            if (allNpcs != null)
                for (int i = 0; i < allNpcs.Length; i++)
                    if (allNpcs[i] != null) allNpcs[i].ResetNpcState();

            RandomizeChubikPositions();

            if (playerTransform != null)
            {
                playerTransform.position = _playerSpawnPosition;
                Rigidbody2D? rb = playerTransform.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = Vector2.zero;
            }
            if (cameraFollow != null) cameraFollow.SnapToTarget();
        }

        /// <summary>Случайно распределяет Чубиков по карте для новой игры; полянка цветов Дапа переезжает вместе с ним.</summary>
        private void RandomizeChubikPositions()
        {
            if (allNpcs == null || allNpcs.Length == 0) return;

            var placed = new List<Vector2>(allNpcs.Length);
            Vector2[] fallbackQuadrants = { new(-13f, -13f), new(13f, 13f), new(-13f, 13f), new(13f, -13f) };
            // Перемешиваем резервные квадранты (Фишер — Йетс)
            for (int i = fallbackQuadrants.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (fallbackQuadrants[i], fallbackQuadrants[j]) = (fallbackQuadrants[j], fallbackQuadrants[i]);
            }

            Vector2? podiumPos = registrationPodiumTransform != null ? (Vector2)registrationPodiumTransform.position : null;
            Vector2? spawnPos = playerTransform != null ? (Vector2)_playerSpawnPosition : null;

            for (int i = 0; i < allNpcs.Length; i++)
            {
                ChubikNPC2D? npc = allNpcs[i];
                if (npc == null) continue;

                Vector2 chosen = fallbackQuadrants[i % fallbackQuadrants.Length];
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    Vector2 candidate = new(UnityEngine.Random.Range(-17f, 17f), UnityEngine.Random.Range(-17f, 17f));
                    if (podiumPos.HasValue && Vector2.Distance(candidate, podiumPos.Value) < 7.5f) continue;
                    if (spawnPos.HasValue && Vector2.Distance(candidate, spawnPos.Value) < 7.5f) continue;

                    bool tooClose = false;
                    for (int p = 0; p < placed.Count; p++)
                    {
                        if (Vector2.Distance(candidate, placed[p]) < 9.0f) { tooClose = true; break; }
                    }
                    if (!tooClose) { chosen = candidate; break; }
                }

                Vector3 prevPos = npc.transform.position;
                npc.SetSpawnPosition(new Vector3(chosen.x, chosen.y, prevPos.z));
                placed.Add(chosen);

                if (npc.ChubikId.Equals("Dap", StringComparison.OrdinalIgnoreCase) && dapFlowerMeadow != null)
                    dapFlowerMeadow.position += npc.transform.position - prevPos;
            }

            // Случайный спавн бабочки: 50% шанс сесть на один из цветков на полянке Дапа
            if (butterflyItem != null)
            {
                if (dapFlowerMeadow != null && dapFlowerMeadow.childCount > 0 && UnityEngine.Random.value < 0.5f)
                {
                    Transform flower = dapFlowerMeadow.GetChild(UnityEngine.Random.Range(0, dapFlowerMeadow.childCount));
                    butterflyItem.SetSpawnPosition(flower.position + new Vector3(0f, 0.25f, 0f));
                }
                else
                {
                    Vector2 chosen = new(9f, -14f);
                    for (int attempt = 0; attempt < 30; attempt++)
                    {
                        Vector2 candidate = new(UnityEngine.Random.Range(-17f, 17f), UnityEngine.Random.Range(-17f, 17f));
                        if (podiumPos.HasValue && Vector2.Distance(candidate, podiumPos.Value) < 5.5f) continue;
                        if (spawnPos.HasValue && Vector2.Distance(candidate, spawnPos.Value) < 5.5f) continue;

                        bool tooClose = false;
                        for (int p = 0; p < placed.Count; p++)
                        {
                            if (Vector2.Distance(candidate, placed[p]) < 3.5f) { tooClose = true; break; }
                        }
                        if (!tooClose) { chosen = candidate; break; }
                    }
                    butterflyItem.SetSpawnPosition(new Vector3(chosen.x, chosen.y, butterflyItem.transform.position.z));
                }
            }
        }

        private void SetHudVisible(bool visible)
        {
            if (hudRoot != null) hudRoot.SetActive(visible);
            if (hud != null) hud.SetVisible(visible);
        }

        private void SetDialogueBoxVisible(bool visible)
        {
            if (!visible) FinishTyping();
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(visible);
        }

        private void SetChoiceButtonsVisible(bool show0, bool show1, bool show2 = false)
        {
            if (choiceButton0 != null) choiceButton0.gameObject.SetActive(show0);
            if (choiceButton1 != null) choiceButton1.gameObject.SetActive(show1);
            if (choiceButton2 != null) choiceButton2.gameObject.SetActive(show2);
        }

        private void LayoutActiveChoiceButtons(int count)
        {
            if (count == 3 && choiceButton0 != null && choiceButton1 != null && choiceButton2 != null)
            {
                RectTransform? r0 = choiceButton0.GetComponent<RectTransform>();
                RectTransform? r1 = choiceButton1.GetComponent<RectTransform>();
                RectTransform? r2 = choiceButton2.GetComponent<RectTransform>();
                if (r0 == null || r1 == null || r2 == null) return;

                const float gap = 28f, rowY = 48f;
                float totalW = r0.sizeDelta.x + r1.sizeDelta.x + r2.sizeDelta.x + gap * 2f;
                float x = -totalW * 0.5f;
                r0.anchoredPosition = new Vector2(x + r0.sizeDelta.x * 0.5f, rowY); x += r0.sizeDelta.x + gap;
                r1.anchoredPosition = new Vector2(x + r1.sizeDelta.x * 0.5f, rowY); x += r1.sizeDelta.x + gap;
                r2.anchoredPosition = new Vector2(x + r2.sizeDelta.x * 0.5f, rowY);
                return;
            }

            if (choiceButton0 != null)
            {
                var r0 = choiceButton0.GetComponent<RectTransform>();
                if (r0 != null) r0.anchoredPosition = new Vector2(0f, count == 1 ? 52f : 92f);
            }
            if (choiceButton1 != null)
            {
                var r1 = choiceButton1.GetComponent<RectTransform>();
                if (r1 != null) r1.anchoredPosition = new Vector2(0f, 22f);
            }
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

            var parentRt = rt.parent as RectTransform;
            float maxW = parentRt != null && parentRt.rect.width > 200f ? parentRt.rect.width - 96f : 1500f;
            float prefW = label.GetPreferredValues(label.text, maxW - 56f, rt.sizeDelta.y).x;
            rt.sizeDelta = new Vector2(Mathf.Clamp(prefW + 64f, 260f, maxW), rt.sizeDelta.y);
        }

        private void HighlightSelectedChoice()
        {
            ApplyChoiceHighlight(choiceButton0, _selectedChoiceIndex == 0);
            ApplyChoiceHighlight(choiceButton1, _selectedChoiceIndex == 1);
            ApplyChoiceHighlight(choiceButton2, _selectedChoiceIndex == 2);
        }

        private static void ApplyChoiceHighlight(Button? btn, bool selected)
        {
            if (btn == null) return;
            var img = btn.GetComponent<Image>();
            if (img != null) img.color = selected ? Color.white : new Color(0.84f, 0.84f, 0.84f, 0.90f);

            Transform? borderTr = btn.transform.Find("BorderFrame");
            if (borderTr != null)
            {
                var borderImg = borderTr.GetComponent<Image>();
                if (borderImg != null) borderImg.color = selected ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            }
        }

        private static string FormatSpeaker(string speaker) => speaker.ToLowerInvariant() switch
        {
            "plob" => "Плоб",
            "blim" => "Блим",
            "nano" => "Нано",
            "dap" => "Дап",
            "player" => "Ты",
            "narrator" => "Рассказчик",
            _ => speaker
        };

        /// <summary>Цвета текста и плашки SpeakerBadge под полностью розовое диалоговое окно.</summary>
        private static (Color TextColor, Color BadgeColor) GetSpeakerPalette(string speaker) => speaker.ToLowerInvariant() switch
        {
            "plob" or "плоб" => (new Color(0.36f, 0.24f, 0.96f, 1f), Color.white),
            "blim" or "блим" => (new Color(0.90f, 0.15f, 0.42f, 1f), Color.white),
            "nano" or "нано" => (new Color(0.88f, 0.64f, 0.00f, 1f), Color.white),
            "dap" or "дап" => (new Color(0.91f, 0.32f, 0.04f, 1f), Color.white),
            "player" or "ты" => (new Color(0.90f, 0.15f, 0.42f, 1f), Color.white),
            _ => (new Color(0.12f, 0.10f, 0.14f, 1f), Color.white)
        };

        public void SetChallengeMovementLock(bool locked)
        {
            _challengeMovementLocked = locked;
            SetMovementLocked(locked || IsDialogueOpen || IsPaused);
        }

        private void SetMovementLocked(bool locked) { if (playerMovement != null) playerMovement.CanMove = !locked; }

        public void ShowChallengeBanner(string title, string description) { if (hud != null) hud.UpdateHint($"{title}: {description}", true); }
        public void ShowChallengeMessage(string message, string? hint = null) { if (hud != null) hud.UpdateHint(hint ?? message, true); }
        public int AskChallengeOption(string prompt, IReadOnlyList<string> options) => 0;
    }
}
#endif
