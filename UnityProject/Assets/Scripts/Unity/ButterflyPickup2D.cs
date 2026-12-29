#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Коллекционная бабочка для квеста Плоба: мягко трепещет крыльями, подбирается на [E],
    /// плавно следует за игроком (SmoothDamp), а после передачи летает рядом с Плобом на подиуме.
    /// </summary>
    public class ButterflyPickup2D : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform? playerTransform;
        [SerializeField] private StoryController? storyController;

        [Header("Pickup & Follow Settings")]
        [SerializeField] private float pickupDistance = 2.6f;
        [SerializeField] private float followSmoothTime = 0.22f;
        [SerializeField] private float maxFollowSpeed = 12f;
        [SerializeField] private Vector3 followOffset = new Vector3(0.9f, 0.8f, 0f);

        public bool IsPickedUp { get; private set; }
        public bool IsDelivered { get; private set; }
        public Vector3 HomePosition => _homePosition;
        public bool IsInPickupRange => !IsPickedUp && !IsDelivered && playerTransform != null &&
            Vector2.Distance(playerTransform.position, _homePosition) <= pickupDistance;

        private Vector3 _homePosition, _baseScale = Vector3.one, _followVelocity;
        private Transform? _deliveredTarget;
        private SpriteRenderer? _sr;
        private bool _playerInRange;
        private float _popTimer;
        private const float PopDuration = 0.25f;

        private void Awake()
        {
            _homePosition = transform.position;
            _baseScale = transform.localScale;
            _sr = GetComponent<SpriteRenderer>();
            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateWingFlutterAndPop(dt);

            if (IsDelivered)
            {
                FollowTarget(_deliveredTarget, new Vector3(0.9f, 0.6f, 0f), 3f, dt);
                return;
            }

            if (IsPickedUp)
            {
                FollowTarget(playerTransform, followOffset, 4f, dt);
                return;
            }

            // Лёгкое покачивание на месте спавна
            transform.position = _homePosition + new Vector3(0f, Mathf.Sin(Time.time * 3f) * 0.15f, 0f);
            if (playerTransform == null || (storyController != null && (storyController.Engine is null || !storyController.Engine.IsSessionActive)))
                return;

            bool inRange = Vector2.Distance(playerTransform.position, _homePosition) <= pickupDistance;
            if (inRange != _playerInRange)
            {
                _playerInRange = inRange;
                if (storyController != null && !storyController.IsDialogueOpen && !storyController.IsPaused && !storyController.IsTutorialOpen)
                {
                    if (inRange && storyController.CanButterflyHandleInteract(ignoreClosedFrame: true))
                        storyController.ShowInteractionHint("[E] Поймать бабочку для Плоба");
                    else if (!inRange && !storyController.IsAnySpatialChallengeActive)
                        storyController.ClearInteractionHint();
                }
            }

            if (_playerInRange && (storyController == null || storyController.CanButterflyHandleInteract()) && Input.GetKeyDown(KeyCode.E))
            {
                try
                {
                    IsPickedUp = true;
                    _playerInRange = false;
                    _popTimer = PopDuration;
                    if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayPickup();
                    if (storyController != null)
                    {
                        storyController.SaveProgressToSql();
                        storyController.ShowQuestStatus("Бабочка поймана! Отнеси её Плобу и нажми [E] рядом с ним!");
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[ButterflyPickup2D] Ошибка подбора бабочки: {ex.Message}");
                }
            }
        }

        /// <summary>Передаёт бабочку Плобу, чтобы она сопровождала его до подиума.</summary>
        public void DeliverTo(Transform target)
        {
            if (target == null) return;
            IsPickedUp = false;
            IsDelivered = true;
            _deliveredTarget = target;
            _popTimer = PopDuration;
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayPickup();
            transform.position = target.position + new Vector3(0.9f, 0.6f, 0f);
        }

        /// <summary>Тихо восстанавливает уже переданную Плобу бабочку при загрузке сохранения из SQLite.</summary>
        public void RestoreDeliveredTo(Transform target)
        {
            if (target == null) return;
            IsPickedUp = _playerInRange = false;
            IsDelivered = true;
            _deliveredTarget = target;
            _followVelocity = Vector3.zero;
            transform.position = target.position + new Vector3(0.9f, 0.6f, 0f);
        }

        /// <summary>Восстанавливает подобранную бабочку рядом с игроком (при загрузке аккаунта из SQL).</summary>
        public void RestorePickedUp()
        {
            IsPickedUp = true;
            IsDelivered = _playerInRange = false;
            _deliveredTarget = null;
            _followVelocity = Vector3.zero;
            if (playerTransform != null) transform.position = playerTransform.position + followOffset;
        }

        /// <summary>Переносит точку спавна бабочки (и её текущую позицию) в случайные координаты новой игры.</summary>
        public void SetSpawnPosition(Vector3 worldPos)
        {
            _homePosition = new Vector3(worldPos.x, worldPos.y, _homePosition.z);
            transform.position = _homePosition;
        }

        public void ResetButterfly()
        {
            IsPickedUp = IsDelivered = _playerInRange = false;
            _deliveredTarget = null;
            _followVelocity = Vector3.zero;
            _popTimer = 0f;
            transform.position = _homePosition;
            transform.localScale = _baseScale;
            if (_sr != null) _sr.flipX = false;
        }

        private void FollowTarget(Transform? target, Vector3 offset, float hoverFreq, float dt)
        {
            if (target == null) return;
            Vector3 desired = target.position + offset + new Vector3(0f, Mathf.Sin(Time.time * hoverFreq) * 0.12f, 0f);
            float dx = desired.x - transform.position.x;
            if (_sr != null && Mathf.Abs(dx) > 0.04f) _sr.flipX = dx < 0f;
            transform.position = Vector3.SmoothDamp(transform.position, desired, ref _followVelocity, followSmoothTime, maxFollowSpeed, dt);
        }

        private void UpdateWingFlutterAndPop(float dt)
        {
            float flutter = Mathf.Lerp(0.86f, 1.05f, (Mathf.Sin(Time.time * 10f) + 1f) * 0.5f);
            float pop = 1f;
            if (_popTimer > 0f)
            {
                _popTimer = Mathf.Max(0f, _popTimer - dt);
                pop = 1f + Mathf.Sin((1f - _popTimer / PopDuration) * Mathf.PI) * 0.35f;
            }
            transform.localScale = new Vector3(_baseScale.x * flutter * pop, _baseScale.y * pop, _baseScale.z);
        }
    }
}
#endif
