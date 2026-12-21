#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using Chubiki.Models;
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Контроллер каждого Чубика (NPC) в 2D-мире: хранит состояние квеста (NotStarted → Active → Completed / Offended),
    /// отслеживает дистанцию до игрока для подсказки [E], запускает диалоги/испытания,
    /// плавно возвращает героя на подиум (SmoothDamp) или уводит с карты при обиде.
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
        [SerializeField] private string completedReaction = "Спасибо!";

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

        public void SetSolidColliderEnabled(bool enabled) { if (solidBodyCollider != null) solidBodyCollider.enabled = enabled; }

        private bool _playerInRange, _isMovingToRegistration, _isRunningOffMap, _pendingNanoRunAway, _plobWallPending;
        private Vector3 _runOffDir = Vector3.right, _returnVelocity, _initialPosition, _initialScale = Vector3.one;
        private float _runOffSpeed;
        private ChubikAnimator2D? _animator;

        private void Awake()
        {
            _initialPosition = transform.position;
            _initialScale = transform.localScale;
            _animator = GetComponent<ChubikAnimator2D>();
            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
        }

        private void OnTriggerEnter2D(Collider2D other) { if (other.CompareTag("Player")) EnterInteractionRange(); }
        private void OnTriggerExit2D(Collider2D other) { if (other.CompareTag("Player")) ExitInteractionRange(); }

        private void Update()
        {
            // Обиженный Чубик плавно разгоняется и уходит за край карты
            if (_isRunningOffMap)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                _runOffSpeed = Mathf.MoveTowards(_runOffSpeed, 10f, 18f * dt);
                transform.position += _runOffDir * (_runOffSpeed * dt);
                if (transform.position.magnitude > 28f) { _isRunningOffMap = false; gameObject.SetActive(false); }
                return;
            }

            if (CurrentQuestState == QuestState.Offended || (storyController != null && (storyController.Engine is null || !storyController.Engine.IsSessionActive)))
                return;

            if (storyController != null && storyController.IsReadyForFinale && CurrentQuestState == QuestState.Completed)
            {
                _playerInRange = false;
                return;
            }

            // Проверка дистанции страхует триггер, чтобы [E] срабатывало надёжно даже рядом с твёрдым коллайдером
            if (playerTransform != null)
            {
                float dist = Vector2.Distance(playerTransform.position, transform.position);
                if (dist <= interactDistance && !_playerInRange) EnterInteractionRange();
                else if (dist > interactDistance + 0.35f && _playerInRange) ExitInteractionRange();
            }

            if (_playerInRange && storyController != null && !storyController.IsDialogueOpen && !storyController.IsPaused &&
                !storyController.WasDialogueClosedThisFrame && Input.GetKeyDown(interactKey))
            {
                HandlePlayerInteraction();
            }

            // Плавный возврат к месту на подиуме регистрации
            if (_isMovingToRegistration && registrationSpot != null)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                Vector3 target = new(registrationSpot.position.x, registrationSpot.position.y, transform.position.z);
                transform.position = Vector3.SmoothDamp(transform.position, target, ref _returnVelocity, 0.35f, returnSpeed, dt);

                if (Vector2.Distance(transform.position, target) < 0.05f)
                {
                    transform.position = target;
                    _returnVelocity = Vector3.zero;
                    _isMovingToRegistration = false;
                    IsReturned = true;
                    SetSolidColliderEnabled(true);
                }
            }
        }

        private void EnterInteractionRange()
        {
            if (CurrentQuestState == QuestState.Offended) return;
            _playerInRange = true;
            if (storyController == null || storyController.IsDialogueOpen) return;

            storyController.ShowInteractionHint(CurrentQuestState switch
            {
                QuestState.NotStarted => $"[E] Поговорить с {displayName}",
                QuestState.Active => $"[E] Завершить квест: {questTitle} ({displayName})",
                _ => $"[E] {displayName} (квест выполнен)"
            });
        }

        private void ExitInteractionRange()
        {
            _playerInRange = false;
            if (storyController != null && !storyController.IsDialogueOpen) storyController.ClearInteractionHint();
        }

        private void HandlePlayerInteraction()
        {
            if (storyController == null) return;
            switch (CurrentQuestState)
            {
                case QuestState.NotStarted:
                    if (_animator != null) _animator.PlayTalkBounce();
                    if (IsId("Plob") && challengeController != null) challengeController.ClearPlobWall();
                    storyController.StartCharacterEncounter(this);
                    break;

                case QuestState.Active:
                    if (IsId("Plob"))
                    {
                        if (butterflyItem != null && butterflyItem.IsPickedUp)
                        {
                            butterflyItem.DeliverTo(transform);
                            if (challengeController != null) challengeController.ClearPlobWall();
                            CompleteQuest();
                        }
                        else storyController.ShowQuickDialogueLine(displayName, "Бабочка где-то на карте (часто сидит на цветочках)... поймай её на [E] и принеси сюда!");
                    }
                    else if (challengeController != null)
                    {
                        storyController.ShowQuestStatus(chubikId.ToLowerInvariant() switch
                        {
                            "blim" => "Попадай в стрелки над Блимом (WASD / стрелки), когда они доходят до верхнего ряда!",
                            "nano" => "Иди рядом с Нано и доведи его до точки сбора у регистрации!",
                            "dap" => "Холмы выходят из-под земли! Обходи или расчищай их на [E / Пробел] и веди Дапа к друзьям!",
                            _ => $"Выполни задание для {displayName}!"
                        });
                    }
                    else CompleteQuest();
                    break;

                case QuestState.Completed:
                    storyController.ShowQuickDialogueLine(displayName, completedReaction);
                    break;
            }
        }

        /// <summary>Переводит квест в Active и запускает соответствующее испытание (или монолиты Плоба).</summary>
        public void ActivateQuest()
        {
            if (CurrentQuestState != QuestState.NotStarted) return;

            if (IsId("Plob") && _plobWallPending)
            {
                _plobWallPending = false;
                if (challengeController != null) challengeController.SpawnPlobWall();
                return; // остаёмся в NotStarted, чтобы после обхода монолитов игрок снова поговорил с Плобом
            }

            CurrentQuestState = QuestState.Active;
            Debug.Log($"[Quest] {displayName}: NotStarted -> Active ({questTitle})");

            if (IsId("Plob") && storyController != null)
            {
                storyController.ShowQuestStatus(butterflyItem != null && butterflyItem.IsPickedUp
                    ? "Бабочка уже с тобой! Нажми [E] рядом с Плобом, чтобы показать её ему!"
                    : "Найди бабочку на карте (она любит сидеть на цветочках!) и принеси её Плобу!");
            }
            else if (IsId("Blim") && challengeController != null) challengeController.StartBlimGazeChallenge();
            else if (IsId("Nano") && challengeController != null) { challengeController.StartNanoEscortChallenge(_pendingNanoRunAway); _pendingNanoRunAway = false; }
            else if (IsId("Dap") && challengeController != null) challengeController.StartDapHillsChallenge();
            else if (storyController != null) storyController.ShowQuestStatus($"Квест активен: {questTitle} (подойди к {displayName} и нажми [E])");
        }

        /// <summary>Реагирует на положительный или отрицательный ответ игрока: меняет спрайт (sad ↔ happy) и анимацию.</summary>
        public void ReactToMoodChoice(bool positive)
        {
            if (_animator == null) return;
            _animator.SetMoodVisual(positive);
            if (positive) _animator.PlayTalkBounce();
            else _animator.PlayHurtShiver();
        }

        /// <summary>Завершает квест, проигрывает радостную анимацию + звук и отправляет Чубика на подиум.</summary>
        public void CompleteQuest()
        {
            if (CurrentQuestState == QuestState.Completed) return;
            CurrentQuestState = QuestState.Completed;
            _playerInRange = false;
            Debug.Log($"[Quest] {displayName}: Active -> Completed ({questTitle})");

            if (_animator != null) { _animator.SetMoodVisual(true); _animator.PlayHappyPop(); }
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayQuestComplete();
            if (storyController != null)
            {
                storyController.CompleteCharacterQuest(this);
                storyController.ShowQuickDialogueLine(displayName, completedReaction);
            }
            ReturnToRegistrationSpot();
        }

        public void ReturnToRegistrationSpot()
        {
            if (indicatorArrow != null) indicatorArrow.SetActive(false);
            if (registrationSpot != null) SetSolidColliderEnabled(false);
            _returnVelocity = Vector3.zero;
            _isMovingToRegistration = registrationSpot != null;
            IsReturned = !_isMovingToRegistration;
        }

        /// <summary>Переводит Чубика в состояние обиды: дрожь, грустный звук и уход с карты.</summary>
        public void MarkOffended()
        {
            CurrentQuestState = QuestState.Offended;
            IsReturned = _isMovingToRegistration = _playerInRange = _pendingNanoRunAway = _plobWallPending = false;
            _returnVelocity = Vector3.zero; _runOffSpeed = 0f;
            SetSolidColliderEnabled(false);
            if (_animator != null) { _animator.SetMoodVisual(false); _animator.PlayHurtShiver(); }
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayOffended();
            if (indicatorArrow != null) indicatorArrow.SetActive(false);

            Vector3 outward = new(transform.position.x, transform.position.y, 0f);
            _runOffDir = outward.sqrMagnitude < 0.001f ? Vector3.right : outward.normalized;
            _isRunningOffMap = true;
        }

        /// <summary>Переносит точку спавна Чубика (и его текущую позицию) в случайные координаты новой игры.</summary>
        public void SetSpawnPosition(Vector3 worldPos)
        {
            _initialPosition = new Vector3(worldPos.x, worldPos.y, _initialPosition.z);
            transform.position = _initialPosition;
        }

        public void ResetNpcState()
        {
            gameObject.SetActive(true);
            transform.position = _initialPosition;
            transform.localScale = _initialScale;
            CurrentQuestState = QuestState.NotStarted;
            IsReturned = _isMovingToRegistration = _isRunningOffMap = _playerInRange = _pendingNanoRunAway = _plobWallPending = false;
            _returnVelocity = Vector3.zero; _runOffSpeed = 0f;
            SetSolidColliderEnabled(true);
            if (_animator != null) _animator.ResetVisuals();
            if (indicatorArrow != null) indicatorArrow.SetActive(false);
        }

        /// <summary>Вызывается из диалога по triggerChallengeId (PlobWall, PlobCancelWall, NanoRunAway, NanoEscort и др.).</summary>
        public void StartSpatialChallenge(string challengeId, Action<bool, int> onCompleted)
        {
            switch (challengeId)
            {
                case "PlobWall": _plobWallPending = true; onCompleted?.Invoke(true, 0); return;
                case "PlobCancelWall": _plobWallPending = false; onCompleted?.Invoke(true, 0); return;
                case "NanoRunAway": _pendingNanoRunAway = true; onCompleted?.Invoke(true, 0); return;
                case "NanoEscort": _pendingNanoRunAway = false; onCompleted?.Invoke(true, 0); return;
            }

            if (indicatorArrow != null && challengeId is "BlimGaze" or "NanoEscort") indicatorArrow.SetActive(true);
            if (challengePrefab != null && challengeId is "PlobWall" or "DapHills") Instantiate(challengePrefab, transform.position, Quaternion.identity);
            onCompleted?.Invoke(true, 5);
        }

        private bool IsId(string id) => chubikId.Equals(id, StringComparison.OrdinalIgnoreCase);
    }
}
#endif
