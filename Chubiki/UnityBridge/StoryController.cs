#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Fungus;
using Chubiki.Models;
using Chubiki.Systems;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Main Unity 2D scene controller connecting Pure C# GameEngine & DialogueManager
    /// to Fungus Flowchart/SayDialog, 2D player movement, and persistent records.
    /// </summary>
    public class StoryController : MonoBehaviour, IChallengePrompt
    {
        [Header("Scene References")]
        [SerializeField] private Flowchart? flowchart;
        [SerializeField] private HudController2D? hud;
        [SerializeField] private PlayerMovement2D? playerMovement;

        [Header("Session Settings")]
        [SerializeField] private string defaultPlayerName = "Игрок";
        [SerializeField] private DifficultyLevel initialDifficulty = DifficultyLevel.Easy;

        public GameEngine? Engine { get; private set; }
        public bool IsDialogueOpen { get; private set; }

        private CharacterRole? _activeCharacter;
        private ChubikNPC2D? _activeNpc;

        private void Awake()
        {
            string dialoguesDir = Path.Combine(Application.streamingAssetsPath, "Dialogues");
            string recordsPath = Path.Combine(Application.persistentDataPath, "records.txt");
            Engine = new GameEngine(dialoguesDir, recordsPath);
        }

        private void Start()
        {
            if (Engine is null)
            {
                return;
            }

            Engine.StartNewSession(defaultPlayerName, initialDifficulty);
            hud?.Bind(Engine);

            // Launch intro dialogue when entering the white website space
            StartDialogueScene("00_intro.json");
        }

        private void Update()
        {
            if (Engine is null || !Engine.IsSessionActive)
            {
                return;
            }

            hud?.UpdateTimer(Engine.ElapsedSeconds, Engine.Difficulty.TimeLimitSeconds);

            if (Engine.IsDefeat)
            {
                Engine.StopSession();
                SetMovementLocked(true);
                flowchart?.ExecuteBlock("OnDefeat");
            }
        }

        /// <summary>
        /// Called by ChubikNPC2D when the 2D player approaches a Chubik in the white space.
        /// </summary>
        public void StartCharacterEncounter(ChubikNPC2D npc)
        {
            if (Engine is null || IsDialogueOpen || npc.IsReturned)
            {
                return;
            }

            CharacterRole? role = Engine.GetChubikByName(npc.ChubikId);
            if (role is null || role.IsFound)
            {
                return;
            }

            _activeNpc = npc;
            _activeCharacter = role;
            StartDialogueScene(role.DialogueFile);
        }

        public void StartDialogueScene(string sceneFileName)
        {
            if (Engine is null)
            {
                return;
            }

            IsDialogueOpen = true;
            SetMovementLocked(true);

            DialogueNode startNode = Engine.DialogueManager.LoadScene(sceneFileName);
            DisplayNode(startNode);
        }

        /// <summary>
        /// Invoked by Fungus Menu/Choice buttons or Unity UI buttons.
        /// </summary>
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

        /// <summary>
        /// Invoked when the player picks a dialogue choice (0-based index).
        /// </summary>
        public void SelectChoice(int choiceIndex)
        {
            if (Engine is null)
            {
                return;
            }

            var (nextNode, choice) = Engine.DialogueManager.SelectChoice(choiceIndex);

            if (choice.MoodDelta != 0)
            {
                Engine.ApplyMoodChange(choice.MoodDelta);
            }

            if (!string.IsNullOrWhiteSpace(choice.TriggerChallengeId) && _activeNpc is not null)
            {
                // Hand off to the 2D spatial mini-challenge on the Chubik NPC
                _activeNpc.StartSpatialChallenge(choice.TriggerChallengeId, OnSpatialChallengeFinished);
            }

            HandleNextNode(nextNode);
        }

        private void OnSpatialChallengeFinished(bool success, int moodDelta)
        {
            Engine?.ApplyMoodChange(moodDelta);
            if (!success)
            {
                CloseCurrentDialogue(markFound: false);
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
                CloseCurrentDialogue(markFound: _activeCharacter is not null);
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

            hud?.UpdateHint(node.Hint, Engine.ShouldShowHint());

            if (flowchart is not null)
            {
                flowchart.SetStringVariable("CurrentSpeaker", node.Speaker);
                flowchart.SetStringVariable("CurrentText", node.Text);
                flowchart.SetIntegerVariable("PlayerMood", Engine.Player.Mood);
                flowchart.ExecuteBlock("ShowDialogueNode");
            }
            else
            {
                Debug.Log($"[{node.Speaker}]: {node.Text}");
            }
        }

        private void CloseCurrentDialogue(bool markFound = false)
        {
            if (markFound && Engine is not null && _activeCharacter is not null)
            {
                Engine.MarkCharacterFound(_activeCharacter);
                _activeNpc?.ReturnToRegistrationSpot();

                if (Engine.IsVictory)
                {
                    Engine.FinalizeVictoryRecord();
                    StartDialogueScene("05_outro.json");
                    return;
                }
            }

            _activeCharacter = null;
            _activeNpc = null;
            IsDialogueOpen = false;
            SetMovementLocked(false);
        }

        private void SetMovementLocked(bool locked)
        {
            if (playerMovement is not null)
            {
                playerMovement.CanMove = !locked;
            }
        }

        // IChallengePrompt fallback hooks for UI-driven challenges
        public void ShowChallengeBanner(string title, string description) =>
            hud?.UpdateHint($"{title}: {description}", show: true);

        public void ShowChallengeMessage(string message, string? hint = null) =>
            hud?.UpdateHint(hint ?? message, show: true);

        public int AskChallengeOption(string prompt, IReadOnlyList<string> options) => 0;
    }
}
#endif

