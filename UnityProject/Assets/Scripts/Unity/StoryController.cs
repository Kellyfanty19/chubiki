#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fungus;
using Chubiki.Exceptions;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Main Unity 2D scene controller connecting Pure C# GameEngine & DialogueManager
    /// to the big bottom DialogueBoxPanel, MainMenuController2D, Fungus Flowchart,
    /// 2D player movement, NPC quests, and persistent records.
    /// </summary>
    public class StoryController : MonoBehaviour, IChallengePrompt
    {
        [Header("Scene References")]
        [SerializeField] private Flowchart? flowchart;
        [SerializeField] private HudController2D? hud;
        [SerializeField] private GameObject? hudRoot;
        [SerializeField] private MainMenuController2D? mainMenu;
        [SerializeField] private PlayerMovement2D? playerMovement;

        [Header("Big Bottom Dialogue Box UI")]
        [SerializeField] private GameObject? dialogueBoxPanel;
        [SerializeField] private TMP_Text? dialogueSpeakerText;
        [SerializeField] private TMP_Text? dialogueBodyText;
        [SerializeField] private TMP_Text? dialogueNextHintText;
        [SerializeField] private Button? choiceButton0;
        [SerializeField] private TMP_Text? choiceButton0Text;
        [SerializeField] private Button? choiceButton1;
        [SerializeField] private TMP_Text? choiceButton1Text;

        [Header("Session Settings")]
        [SerializeField] private string defaultPlayerName = "Игрок";
        [SerializeField] private DifficultyLevel initialDifficulty = DifficultyLevel.Easy;

        public GameEngine? Engine { get; private set; }
        public bool IsDialogueOpen { get; private set; }
        public bool IsPaused { get; private set; }

        private CharacterRole? _activeCharacter;
        private ChubikNPC2D? _activeNpc;
        private bool _isQuickLineMode;
        private bool _waitingForLinearAdvance;
        private GameRecord? _pendingVictoryRecord;

        private void Awake()
        {
            string dialoguesDir = Path.Combine(Application.streamingAssetsPath, "Dialogues");
            string recordsPath = Path.Combine(Application.persistentDataPath, "records.txt");
            Engine = new GameEngine(dialoguesDir, recordsPath);

            if (choiceButton0 != null) choiceButton0.onClick.AddListener(() => SelectChoice(0));
            if (choiceButton1 != null) choiceButton1.onClick.AddListener(() => SelectChoice(1));
        }

        private void Start()
        {
            SetMovementLocked(true);
            SetHudVisible(false);
            SetDialogueBoxVisible(false);

            if (mainMenu != null)
            {
                mainMenu.ShowMainMenu();
            }
            else
            {
                BeginGameWithLogin(defaultPlayerName);
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && Engine is not null && Engine.IsSessionActive)
            {
                if (mainMenu != null && mainMenu.IsSavesOpen)
                {
                    mainMenu.OnBackClicked();
                    return;
                }

                if (IsPaused)
                {
                    ResumeFromPause();
                }
                else
                {
                    PauseGame();
                }

                return;
            }

            if (IsPaused)
            {
                return;
            }

            if (IsDialogueOpen && (_isQuickLineMode || _waitingForLinearAdvance))
            {
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.E))
                {
                    if (_isQuickLineMode)
                    {
                        CloseQuickLine();
                    }
                    else
                    {
                        AdvanceLinearNode();
                    }

                    return;
                }
            }

            if (Engine is null || !Engine.IsSessionActive)
            {
                return;
            }

            if (hud != null)
            {
                hud.UpdateTimer(Engine.ElapsedSeconds, Engine.Difficulty.TimeLimitSeconds);
            }

            if (Engine.IsDefeat)
            {
                TriggerDefeatScreen();
            }
        }

        public void SetDifficulty(DifficultyLevel level) => initialDifficulty = level;

        public void ApplyChallengeMoodPenalty(int delta)
        {
            if (Engine is null)
            {
                return;
            }

            Engine.ApplyMoodChange(delta);
            if (Engine.IsDefeat)
            {
                TriggerDefeatScreen();
            }
        }

        public void TriggerDefeatScreen()
        {
            if (Engine is null)
            {
                return;
            }

            string reason = Engine.GetDefeatReason() ?? "Ты обидел всех Чубиков, они больше не вернутся.";
            Engine.StopSession();

            IsPaused = false;
            Time.timeScale = 1f;
            _activeCharacter = null;
            _activeNpc = null;
            _pendingVictoryRecord = null;
            _isQuickLineMode = false;
            _waitingForLinearAdvance = false;
            IsDialogueOpen = false;

            SetMovementLocked(true);
            SetHudVisible(false);
            SetDialogueBoxVisible(false);

            if (mainMenu != null)
            {
                mainMenu.ShowDefeatMenu(reason);
            }

            if (flowchart != null)
            {
                flowchart.ExecuteIfHasBlock("OnDefeat");
            }
        }

        public bool BeginGameWithLogin(string login, bool playIntroDialogue = true)
        {
            if (Engine is null)
            {
                return false;
            }

            string cleanLogin = string.IsNullOrWhiteSpace(login) ? defaultPlayerName : login.Trim();

            Engine.StartNewSession(cleanLogin, initialDifficulty);
            SetHudVisible(true);
            if (hud != null)
            {
                hud.Bind(Engine);
                hud.UpdateHint("Найди всех 4 Чубиков! Подойди к любому и нажми [E].", show: true);
            }

            if (playIntroDialogue)
            {
                StartDialogueScene("00_intro.json");
            }
            else
            {
                IsDialogueOpen = false;
                SetMovementLocked(false);
            }

            return true;
        }

        public void PauseGame()
        {
            if (Engine is null || !Engine.IsSessionActive || IsPaused)
            {
                return;
            }

            IsPaused = true;
            Engine.PauseTimer();
            SetMovementLocked(true);
            Time.timeScale = 0f;

            if (mainMenu != null)
            {
                mainMenu.ShowPauseMenu();
            }
        }

        public void ResumeFromPause()
        {
            if (!IsPaused)
            {
                return;
            }

            IsPaused = false;
            Time.timeScale = 1f;
            Engine?.ResumeTimer();

            if (mainMenu != null)
            {
                mainMenu.HidePauseMenu();
            }

            if (!IsDialogueOpen)
            {
                SetMovementLocked(false);
            }
        }

        public void ReturnToMainMenu()
        {
            IsPaused = false;
            Time.timeScale = 1f;
            Engine?.StopSession();
            _activeCharacter = null;
            _activeNpc = null;
            _pendingVictoryRecord = null;
            _isQuickLineMode = false;
            _waitingForLinearAdvance = false;
            IsDialogueOpen = false;

            SetDialogueBoxVisible(false);
            SetMovementLocked(true);
            SetHudVisible(false);
            if (mainMenu != null)
            {
                mainMenu.ShowMainMenu();
            }
        }

        public IReadOnlyList<GameRecord> GetTopRecords()
        {
            if (Engine is null)
            {
                return Array.Empty<GameRecord>();
            }

            try
            {
                return Engine.RecordManager.LoadTopRecords();
            }
            catch (ChubikiGameException ex)
            {
                Debug.LogWarning($"[StoryController] Failed to load records: {ex.Message}");
                return Array.Empty<GameRecord>();
            }
        }

        public void ShowInteractionHint(string text)
        {
            if (hud != null) hud.UpdateHint(text, show: true);
        }

        public void ShowQuestStatus(string statusText)
        {
            if (hud != null) hud.UpdateHint(statusText, show: true);
        }

        public void ClearInteractionHint()
        {
            if (hud != null) hud.UpdateHint("Ищи Чубиков по мини-карте и нажимай [E] рядом с ними.", show: true);
        }

        public void ShowQuickDialogueLine(string speaker, string message)
        {
            IsDialogueOpen = true;
            _isQuickLineMode = true;
            _waitingForLinearAdvance = false;
            SetMovementLocked(true);

            SetDialogueBoxVisible(true);
            if (dialogueSpeakerText != null) dialogueSpeakerText.text = speaker;
            if (dialogueBodyText != null) dialogueBodyText.text = message;
            if (dialogueNextHintText != null) dialogueNextHintText.text = "[E / Пробел] Закрыть";
            SetChoiceButtonsVisible(false, false);
        }

        private void CloseQuickLine()
        {
            _isQuickLineMode = false;
            IsDialogueOpen = false;
            SetDialogueBoxVisible(false);

            if (_pendingVictoryRecord is not null)
            {
                GameRecord victoryRecord = _pendingVictoryRecord;
                _pendingVictoryRecord = null;
                ShowVictoryScreen(victoryRecord);
                return;
            }

            SetMovementLocked(false);
        }

        private void ShowVictoryScreen(GameRecord record)
        {
            IsPaused = false;
            Time.timeScale = 1f;
            SetMovementLocked(true);
            SetHudVisible(false);
            SetDialogueBoxVisible(false);

            if (mainMenu != null)
            {
                mainMenu.ShowVictoryMenu(record);
            }

            if (flowchart != null)
            {
                flowchart.ExecuteIfHasBlock("OnVictory");
            }
        }

        public void StartCharacterEncounter(ChubikNPC2D npc)
        {
            if (Engine is null || IsDialogueOpen || npc == null)
            {
                return;
            }

            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null)
            {
                return;
            }

            _activeNpc = npc;
            _activeCharacter = role;
            StartDialogueScene(role.DialogueFile);
        }

        public void CompleteCharacterQuest(ChubikNPC2D npc)
        {
            if (Engine is null || npc == null)
            {
                return;
            }

            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is not null && !role.IsFound)
            {
                Engine.MarkCharacterFound(role);

                if (Engine.IsVictory)
                {
                    _pendingVictoryRecord = Engine.FinalizeVictoryRecord();
                    ShowQuestStatus("Все 4 Чубика собраны! Нажми [E / Пробел], чтобы увидеть итоги!");
                }
            }
        }

        public void StartDialogueScene(string sceneFileName)
        {
            if (Engine is null)
            {
                return;
            }

            IsDialogueOpen = true;
            _isQuickLineMode = false;
            SetMovementLocked(true);

            DialogueNode startNode = Engine.DialogueManager.LoadScene(sceneFileName);
            DisplayNode(startNode);
        }

        public void AdvanceLinearNode()
        {
            if (Engine?.DialogueManager.CurrentNode is null)
            {
                CloseCurrentDialogue();
                return;
            }

            DialogueNode? next = Engine.DialogueManager.AdvanceToNode(Engine.DialogueManager.CurrentNode.NextNodeId);
            HandleNextNode(next);
        }

        public void SelectChoice(int choiceIndex)
        {
            if (Engine is null || !IsDialogueOpen || _isQuickLineMode)
            {
                return;
            }

            var (nextNode, choice, _, triggerChallenge, psychologyNote) = Engine.ResolveDialogueChoice(choiceIndex);

            if (!string.IsNullOrWhiteSpace(psychologyNote))
            {
                ShowQuestStatus(psychologyNote);
            }

            if (Engine.IsDefeat)
            {
                TriggerDefeatScreen();
                return;
            }

            if (triggerChallenge && !string.IsNullOrWhiteSpace(choice.TriggerChallengeId) && _activeNpc != null)
            {
                _activeNpc.StartSpatialChallenge(choice.TriggerChallengeId, OnSpatialChallengeFinished);
            }

            HandleNextNode(nextNode);
        }

        private void OnSpatialChallengeFinished(bool success, int moodDelta)
        {
            Engine?.ApplyMoodChange(moodDelta);
            if (!success)
            {
                CloseCurrentDialogue(activateQuest: false);
            }
        }

        private void HandleNextNode(DialogueNode? nextNode)
        {
            if (nextNode is not null)
            {
                DisplayNode(nextNode);
            }
            else
            {
                CloseCurrentDialogue(activateQuest: _activeNpc != null);
            }
        }

        private void DisplayNode(DialogueNode node)
        {
            if (Engine is null)
            {
                return;
            }

            if (node.MoodDelta != 0)
            {
                Engine.ApplyMoodChange(node.MoodDelta);
            }

            if (hud != null)
            {
                hud.UpdateHint(node.Hint, Engine.ShouldShowHint());
            }

            // Render directly in the big bottom DialogueBoxPanel
            SetDialogueBoxVisible(true);
            if (dialogueSpeakerText != null) dialogueSpeakerText.text = FormatSpeaker(node.Speaker);
            if (dialogueBodyText != null) dialogueBodyText.text = node.Text;

            if (node.HasChoices)
            {
                _waitingForLinearAdvance = false;
                if (dialogueNextHintText != null) dialogueNextHintText.text = "Выбери ответ:";
                SetupChoiceButton(choiceButton0, choiceButton0Text, node.Choices, 0);
                SetupChoiceButton(choiceButton1, choiceButton1Text, node.Choices, 1);
            }
            else
            {
                _waitingForLinearAdvance = true;
                if (dialogueNextHintText != null) dialogueNextHintText.text = "[E / Пробел] Далее";
                SetChoiceButtonsVisible(false, false);
            }

            // Optional Fungus variable sync
            if (flowchart != null)
            {
                flowchart.SetStringVariable("CurrentSpeaker", node.Speaker);
                flowchart.SetStringVariable("CurrentText", node.Text);
                flowchart.SetIntegerVariable("PlayerMood", Engine.Player.Mood);
            }
        }

        private void CloseCurrentDialogue(bool activateQuest = false)
        {
            if (activateQuest && _activeNpc != null)
            {
                _activeNpc.ActivateQuest();
            }

            _activeCharacter = null;
            _activeNpc = null;
            _waitingForLinearAdvance = false;
            IsDialogueOpen = false;
            SetDialogueBoxVisible(false);
            SetMovementLocked(false);
        }

        private void SetHudVisible(bool visible)
        {
            if (hudRoot != null) hudRoot.SetActive(visible);
            if (hud != null) hud.SetVisible(visible);
        }

        private void SetDialogueBoxVisible(bool visible)
        {
            if (dialogueBoxPanel != null) dialogueBoxPanel.SetActive(visible);
        }

        private void SetChoiceButtonsVisible(bool show0, bool show1)
        {
            if (choiceButton0 != null) choiceButton0.gameObject.SetActive(show0);
            if (choiceButton1 != null) choiceButton1.gameObject.SetActive(show1);
        }

        private static void SetupChoiceButton(Button? btn, TMP_Text? label, List<DialogueChoice> choices, int index)
        {
            if (btn == null)
            {
                return;
            }

            bool hasChoice = index < choices.Count;
            btn.gameObject.SetActive(hasChoice);
            if (hasChoice && label != null)
            {
                label.text = choices[index].Text;
            }
        }

        private static string FormatSpeaker(string speaker) =>
            speaker.ToLowerInvariant() switch
            {
                "plob" => "Плоб",
                "blim" => "Блим",
                "nano" => "Нано",
                "dap" => "Дап",
                "player" => "Ты",
                "narrator" => "Рассказчик",
                _ => speaker
            };

        private void SetMovementLocked(bool locked)
        {
            if (playerMovement != null)
            {
                playerMovement.CanMove = !locked;
            }
        }

        public void ShowChallengeBanner(string title, string description)
        {
            if (hud != null) hud.UpdateHint($"{title}: {description}", show: true);
        }

        public void ShowChallengeMessage(string message, string? hint = null)
        {
            if (hud != null) hud.UpdateHint(hint ?? message, show: true);
        }

        public int AskChallengeOption(string prompt, IReadOnlyList<string> options) => 0;
    }
}
#endif
