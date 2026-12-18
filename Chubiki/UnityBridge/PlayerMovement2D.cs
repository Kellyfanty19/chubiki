#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Smooth top-down 2D player movement (WASD / Arrow keys) using Rigidbody2D interpolation in FixedUpdate.
    /// Zero per-frame allocations, zero Find/GetComponent in Update, clamped inside white-space bounds.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerMovement2D : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 6f;
        [SerializeField] private SpriteRenderer? spriteRenderer;

        [Header("World Bounds")]
        [SerializeField] private bool clampToBounds = true;
        [SerializeField] private Vector2 minBounds = new Vector2(-22f, -22f);
        [SerializeField] private Vector2 maxBounds = new Vector2(22f, 22f);

        private Rigidbody2D? _body;
        private Vector2 _moveInput;

        public bool CanMove { get; set; } = true;
        public Vector2 FacingDirection { get; private set; } = Vector2.right;

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            if (_body != null)
            {
                _body.gravityScale = 0f;
                _body.freezeRotation = true;
                _body.interpolation = RigidbodyInterpolation2D.Interpolate;
                _body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }

            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponent<SpriteRenderer>();
            }
        }

        private void Update()
        {
            if (!CanMove)
            {
                _moveInput = Vector2.zero;
                return;
            }

            float x = Input.GetAxisRaw("Horizontal");
            float y = Input.GetAxisRaw("Vertical");
            _moveInput = new Vector2(x, y);
            if (_moveInput.sqrMagnitude > 1f)
            {
                _moveInput.Normalize();
            }

            if (_moveInput.sqrMagnitude > 0.001f)
            {
                FacingDirection = _moveInput;
                if (spriteRenderer != null && Mathf.Abs(x) > 0.01f)
                {
                    spriteRenderer.flipX = x < 0f;
                }
            }
        }

        private void FixedUpdate()
        {
            if (_body == null)
            {
                return;
            }

            if (!CanMove)
            {
                _body.linearVelocity = Vector2.zero;
                return;
            }

            _body.linearVelocity = _moveInput * moveSpeed;

            if (clampToBounds)
            {
                Vector2 pos = _body.position;
                float cx = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
                float cy = Mathf.Clamp(pos.y, minBounds.y, maxBounds.y);
                if (!Mathf.Approximately(cx, pos.x) || !Mathf.Approximately(cy, pos.y))
                {
                    _body.position = new Vector2(cx, cy);
                }
            }
        }
    }
}
#endif
