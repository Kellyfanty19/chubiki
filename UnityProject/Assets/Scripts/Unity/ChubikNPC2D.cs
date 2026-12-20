#if UNITY_5_3_OR_NEWER
using System;
using Chubiki.Models;
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// 2D NPC controller attached to each Chubik (Plob, Blim, Nano, Dap):
    /// - Solid body Collider2D (isTrigger = false) so the Player cannot walk through the NPC
    /// - Interaction radius / Trigger Collider2D (isTrigger = true) showing "[E] Поговорить с ..."
    /// - Press [E] to open the big bottom DialogueBoxPanel (pauses player movement)
    /// - Tracks QuestState (NotStarted -> Active -> Completed) and smoothly returns to registrationSpot
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class ChubikNPC2D : MonoBehaviour
    {
        [Header("Identity (Plob / Blim / Nano / Dap)")]
        [SerializeField] private string chubikId = "Plob";
        [SerializeField] private string displayName = "Плоб";
        [SerializeField] private StoryController? storyController;
        [SerializeField] private Transform? playerTransform;

        [Header("Interaction & Quest")]
        [SerializeField] private KeyCode interactKey = KeyCode.E;
        [SerializeField] private float interactDistance = 2.4f;
        [SerializeField] private string questTitle = "Помочь Чубику";
        [SerializeField] private string completedReaction = "Спасибо ещё раз! Я уже на месте у регистрации!";

        [Header("Solid Body & Return")]
        [SerializeField] private Collider2D? solidBodyCollider;
        [SerializeField] private Transform? registrationSpot;
        [SerializeField] private float returnSpeed = 5f;

        [Header("Optional 2D Visual Helpers")]
        [SerializeField] private GameObject? indicatorArrow;
        [SerializeField] private GameObject? challengePrefab;
        [SerializeField] private ButterflyPickup2D? butterflyItem;
        [SerializeField] private ChubikChallenge2D? challengeController;

        public string ChubikId => chubikId;
        public string DisplayName => displayName;
        public string QuestTitle => questTitle;
        public Transform? RegistrationSpot => registrationSpot;
        public QuestState CurrentQuestState { get; private set; } = QuestState.NotStarted;
        public bool IsReturned { get; private set; }

        public void SetSolidColliderEnabled(bool enabled)
        {
            if (solidBodyCollider != null)
            {
                solidBodyCollider.enabled = enabled;
            }
        }

        private bool _playerInRange;
        private bool _isMovingToRegistration;
        private bool _isRunningOffMap;
        private Vector3 _runOffDir = Vector3.right;
        private bool _pendingNanoRunAway;
        private bool _plobWallPending;
        private Vector3 _initialPosition;
        private Vector3 _initialScale = Vector3.one;

        private void Awake()
        {
            _initialPosition = transform.position;
            _initialScale = transform.localScale;

            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.CompareTag("Player"))
            {
                EnterInteractionRange();
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (other.CompareTag("Player"))
            {
                ExitInteractionRange();
            }
        }

        private void Update()
        {
            if (_isRunningOffMap)
            {
                transform.position += _runOffDir * (10f * Time.deltaTime);
                if (transform.position.magnitude > 28f)
                {
                    _isRunningOffMap = false;
                    gameObject.SetActive(false);
                }
                return;
            }

            if (CurrentQuestState == QuestState.Offended)
            {
                return;
            }

            if (storyController != null && (storyController.Engine is null || !storyController.Engine.IsSessionActive))
            {
                return;
            }

            if (storyController != null && storyController.IsReadyForFinale && CurrentQuestState == QuestState.Completed)
            {
                return;
            }

            // Distance-based proximity check guarantees [E] works reliably even alongside solid body collisions
            if (playerTransform != null)
            {
                float dist = Vector2.Distance(playerTransform.position, transform.position);
                if (dist <= interactDistance && !_playerInRange)
                {
                    EnterInteractionRange();
                }
                else if (dist > interactDistance + 0.35f && _playerInRange)
                {
                    ExitInteractionRange();
                }
            }

            if (_playerInRange && storyController != null && !storyController.IsDialogueOpen && !storyController.IsPaused && !storyController.WasDialogueClosedThisFrame)
            {
                if (Input.GetKeyDown(interactKey))
                {
                    HandlePlayerInteraction();
                }
            }

            if (_isMovingToRegistration && registrationSpot != null)
            {
                transform.position = Vector2.MoveTowards(
                    transform.position,
                    registrationSpot.position,
                    returnSpeed * Time.deltaTime);

                if (Vector2.Distance(transform.position, registrationSpot.position) < 0.05f)
                {
                    _isMovingToRegistration = false;
                    IsReturned = true;
                    if (solidBodyCollider != null) solidBodyCollider.enabled = true;
                }
            }
        }

        private void EnterInteractionRange()
        {
            if (CurrentQuestState == QuestState.Offended)
            {
                return;
            }

            _playerInRange = true;
            ShowInteractPrompt();
        }

        private void ExitInteractionRange()
        {
            _playerInRange = false;
            if (storyController != null && !storyController.IsDialogueOpen)
            {
                storyController.ClearInteractionHint();
            }
        }

        private void HandlePlayerInteraction()
        {
            if (storyController == null)
            {
                return;
            }

            switch (CurrentQuestState)
            {
                case QuestState.NotStarted:
                    if (chubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase) && challengeController != null)
                    {
                        challengeController.ClearPlobWall();
                    }
                    storyController.StartCharacterEncounter(this);
                    break;

                case QuestState.Active:
                    if (chubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase))
                    {
                        if (butterflyItem != null && butterflyItem.IsPickedUp)
                        {
                            butterflyItem.DeliverTo(transform);
                            if (challengeController != null) challengeController.ClearPlobWall();
                            CompleteQuest();
                        }
                        else
                        {
                            storyController.ShowQuickDialogueLine(displayName, "Бабочка где-то справа ниже меня... поймай её на [E] и принеси сюда!");
                        }
                    }
                    else if (challengeController != null)
                    {
                        string reminder = chubikId.ToLowerInvariant() switch
                        {
                            "blim" => "Попадай в стрелки над Блимом (WASD / стрелки), когда они доходят до верхнего ряда!",
                            "nano" => "Иди рядом с Нано и доведи его до точки сбора у регистрации!",
                            "dap" => "Холмы выходят из-под земли! Обходи или расчищай их на [E / Пробел] и веди Дапа к друзьям!",
                            _ => $"Выполни задание для {displayName}!"
                        };
                        storyController.ShowQuestStatus(reminder);
                    }
                    else
                    {
                        CompleteQuest();
                    }
                    break;

                case QuestState.Completed:
                    storyController.ShowQuickDialogueLine(displayName, completedReaction);
                    break;
            }
        }

        public void ActivateQuest()
        {
            if (CurrentQuestState == QuestState.NotStarted)
            {
                if (chubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase) && _plobWallPending)
                {
                    _plobWallPending = false;
                    if (challengeController != null)
                    {
                        challengeController.SpawnPlobWall();
                    }

                    // Keep QuestState.NotStarted so the player navigates around the monoliths and talks to Plob again
                    return;
                }

                CurrentQuestState = QuestState.Active;
                Debug.Log($"[Quest] {displayName}: NotStarted -> Active ({questTitle})");

                if (chubikId.Equals("Plob", StringComparison.OrdinalIgnoreCase))
                {
                    if (storyController != null)
                    {
                        if (butterflyItem != null && butterflyItem.IsPickedUp)
                        {
                            storyController.ShowQuestStatus("Бабочка уже с тобой! Нажми [E] рядом с Плобом, чтобы показать её ему!");
                        }
                        else
                        {
                            storyController.ShowQuestStatus("Найди бабочку (справа снизу рядом с подиумом регистрации) и принеси её Плобу!");
                        }
                    }
                }
                else if (chubikId.Equals("Blim", StringComparison.OrdinalIgnoreCase) && challengeController != null)
                {
                    challengeController.StartBlimGazeChallenge();
                }
                else if (chubikId.Equals("Nano", StringComparison.OrdinalIgnoreCase) && challengeController != null)
                {
                    challengeController.StartNanoEscortChallenge(_pendingNanoRunAway);
                    _pendingNanoRunAway = false;
                }
                else if (chubikId.Equals("Dap", StringComparison.OrdinalIgnoreCase) && challengeController != null)
                {
                    challengeController.StartDapHillsChallenge();
                }
                else if (storyController != null)
                {
                    storyController.ShowQuestStatus($"Квест активен: {questTitle} (подойди к {displayName} и нажми [E])");
                }
            }
        }

        public void CompleteQuest()
        {
            if (CurrentQuestState == QuestState.Completed)
            {
                return;
            }

            CurrentQuestState = QuestState.Completed;
            Debug.Log($"[Quest] {displayName}: Active -> Completed ({questTitle})");

            if (storyController != null)
            {
                storyController.CompleteCharacterQuest(this);
                storyController.ShowQuickDialogueLine(displayName, completedReaction);
            }

            ReturnToRegistrationSpot();
        }

        private void ShowInteractPrompt()
        {
            if (storyController == null || storyController.IsDialogueOpen)
            {
                return;
            }

            string prompt = CurrentQuestState switch
            {
                QuestState.NotStarted => $"[E] Поговорить с {displayName}",
                QuestState.Active => $"[E] Завершить квест: {questTitle} ({displayName})",
                _ => $"[E] {displayName} (квест выполнен)"
            };

            storyController.ShowInteractionHint(prompt);
        }

        public void ReturnToRegistrationSpot()
        {
            if (indicatorArrow != null)
            {
                indicatorArrow.SetActive(false);
            }

            // Temporarily disable solid collider while walking back so NPC doesn't push the Player
            if (solidBodyCollider != null && registrationSpot != null)
            {
                solidBodyCollider.enabled = false;
            }

            _isMovingToRegistration = registrationSpot != null;
            IsReturned = !_isMovingToRegistration;
        }

        public void MarkOffended()
        {
            CurrentQuestState = QuestState.Offended;
            IsReturned = false;
            _isMovingToRegistration = false;
            _playerInRange = false;
            _pendingNanoRunAway = false;
            _plobWallPending = false;
            SetSolidColliderEnabled(false);

            if (indicatorArrow != null)
            {
                indicatorArrow.SetActive(false);
            }

            Vector3 outward = transform.position;
            outward.z = 0f;
            if (outward.sqrMagnitude < 0.001f)
            {
                outward = Vector3.right;
            }

            _runOffDir = outward.normalized;
            _isRunningOffMap = true;
        }

        public void ResetNpcState()
        {
            gameObject.SetActive(true);
            transform.position = _initialPosition;
            transform.localScale = _initialScale;
            CurrentQuestState = QuestState.NotStarted;
            IsReturned = false;
            _isMovingToRegistration = false;
            _isRunningOffMap = false;
            _playerInRange = false;
            _pendingNanoRunAway = false;
            _plobWallPending = false;
            SetSolidColliderEnabled(true);

            if (indicatorArrow != null)
            {
                indicatorArrow.SetActive(false);
            }
        }

        public void StartSpatialChallenge(string challengeId, Action<bool, int> onCompleted)
        {
            if (challengeId == "PlobWall")
            {
                // Defer monolith spawning until the player reads Plob's hurt line and closes the dialogue
                _plobWallPending = true;
                Debug.Log($"[ChubikNPC2D:{chubikId}] Queued dynamic PlobWall monoliths.");
                onCompleted?.Invoke(true, 0);
                return;
            }

            if (challengeId == "PlobCancelWall")
            {
                _plobWallPending = false;
                Debug.Log($"[ChubikNPC2D:{chubikId}] Cancelled PlobWall — player promised the butterfly.");
                onCompleted?.Invoke(true, 0);
                return;
            }

            if (challengeId == "NanoRunAway")
            {
                _pendingNanoRunAway = true;
                Debug.Log($"[ChubikNPC2D:{chubikId}] Queued NanoRunAway challenge.");
                onCompleted?.Invoke(true, 0);
                return;
            }

            if (challengeId == "NanoEscort")
            {
                _pendingNanoRunAway = false;
                Debug.Log($"[ChubikNPC2D:{chubikId}] Queued calm NanoEscort challenge.");
                onCompleted?.Invoke(true, 0);
                return;
            }

            if (indicatorArrow != null && challengeId is "BlimGaze" or "NanoEscort")
            {
                indicatorArrow.SetActive(true);
            }

            if (challengePrefab != null && challengeId is "PlobWall" or "DapHills")
            {
                Instantiate(challengePrefab, transform.position, Quaternion.identity);
            }

            Debug.Log($"[ChubikNPC2D:{chubikId}] Started 2D spatial challenge '{challengeId}'.");
            onCompleted?.Invoke(true, 5);
        }
    }
}
#endif
