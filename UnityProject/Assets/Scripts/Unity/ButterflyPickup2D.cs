#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Collectible butterfly for Plob's quest.
    /// Placed on the right side below Plob; player picks it up with [E],
    /// it smoothly follows the player, and is delivered to Plob_NPC.
    /// </summary>
    public class ButterflyPickup2D : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform? playerTransform;
        [SerializeField] private StoryController? storyController;

        [Header("Pickup & Follow Settings")]
        [SerializeField] private float pickupDistance = 2.4f;
        [SerializeField] private float followSpeed = 6.5f;
        [SerializeField] private Vector3 followOffset = new Vector3(0.9f, 0.8f, 0f);

        public bool IsPickedUp { get; private set; }
        public bool IsDelivered { get; private set; }

        private Vector3 _homePosition;
        private Transform? _deliveredTarget;
        private bool _playerInRange;

        private void Awake()
        {
            _homePosition = transform.position;

            if (playerTransform == null)
            {
                GameObject? p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }
        }

        private void Update()
        {
            if (IsDelivered)
            {
                if (_deliveredTarget != null)
                {
                    float hoverY = Mathf.Sin(Time.time * 3f) * 0.12f;
                    Vector3 targetPos = _deliveredTarget.position + new Vector3(0.9f, 0.6f + hoverY, 0f);
                    float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
                    transform.position = Vector3.Lerp(transform.position, targetPos, t);
                }
                return;
            }

            if (IsPickedUp)
            {
                if (playerTransform != null)
                {
                    float hoverY = Mathf.Sin(Time.time * 4f) * 0.12f;
                    Vector3 targetPos = playerTransform.position + followOffset + new Vector3(0f, hoverY, 0f);
                    float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
                    transform.position = Vector3.Lerp(transform.position, targetPos, t);
                }

                return;
            }

            // Gentle idle hover at spawn location
            float idleY = Mathf.Sin(Time.time * 3f) * 0.15f;
            transform.position = _homePosition + new Vector3(0f, idleY, 0f);

            if (playerTransform == null)
            {
                return;
            }

            if (storyController != null && (storyController.Engine is null || !storyController.Engine.IsSessionActive))
            {
                return;
            }

            float dist = Vector2.Distance(playerTransform.position, _homePosition);
            bool inRange = dist <= pickupDistance;

            if (inRange && !_playerInRange)
            {
                _playerInRange = true;
                if (storyController != null && !storyController.IsDialogueOpen && !storyController.IsPaused)
                {
                    storyController.ShowInteractionHint("[E] Поймать бабочку для Плоба");
                }
            }
            else if (!inRange && _playerInRange)
            {
                _playerInRange = false;
                if (storyController != null && !storyController.IsDialogueOpen && !storyController.IsPaused)
                {
                    storyController.ClearInteractionHint();
                }
            }

            if (_playerInRange && storyController != null && !storyController.IsDialogueOpen && !storyController.IsPaused && !storyController.WasDialogueClosedThisFrame)
            {
                if (Input.GetKeyDown(KeyCode.E))
                {
                    IsPickedUp = true;
                    _playerInRange = false;
                    storyController.ShowQuestStatus("Бабочка поймана! Отнеси её Плобу (снизу слева).");
                }
            }
        }

        public void DeliverTo(Transform target)
        {
            if (target == null)
            {
                return;
            }

            IsPickedUp = false;
            IsDelivered = true;
            _deliveredTarget = target;
            transform.position = target.position + new Vector3(0.9f, 0.6f, 0f);
        }

        public void ResetButterfly()
        {
            IsPickedUp = false;
            IsDelivered = false;
            _deliveredTarget = null;
            _playerInRange = false;
            transform.position = _homePosition;
        }
    }
}
#endif

