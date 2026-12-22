#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Плавное top-down движение игрока (WASD / стрелки) через Rigidbody2D с интерполяцией в FixedUpdate.
    /// Использует экспоненциальный разгон/торможение, ограничение по границам карты и непрерывную анимацию шага.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerMovement2D : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 6f;
        [SerializeField] private float acceleration = 16f;
        [SerializeField] private float deceleration = 14f;
        [SerializeField] private SpriteRenderer? spriteRenderer;

        [Header("World Bounds")]
        [SerializeField] private bool clampToBounds = true;
        [SerializeField] private Vector2 minBounds = new Vector2(-22f, -22f);
        [SerializeField] private Vector2 maxBounds = new Vector2(22f, 22f);

        private Rigidbody2D? _body;
        private Vector2 _moveInput;
        private Vector3 _baseScale = Vector3.one;
        private float _walkPhase;

        public bool CanMove { get; set; } = true;
        public Vector2 FacingDirection { get; private set; } = Vector2.right;

        private void Awake()
        {
            _baseScale = transform.localScale;
            _body = GetComponent<Rigidbody2D>();
            if (_body != null)
            {
                _body.gravityScale = 0f;
                _body.freezeRotation = true;
                _body.interpolation = RigidbodyInterpolation2D.Interpolate;
                _body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        }

        private void Update()
        {
            if (!CanMove)
            {
                _moveInput = Vector2.zero;
                UpdateProceduralMotion(0f, 0f);
                return;
            }

            float x = Input.GetAxisRaw("Horizontal");
            float y = Input.GetAxisRaw("Vertical");
            _moveInput = new Vector2(x, y);
            if (_moveInput.sqrMagnitude > 1f) _moveInput.Normalize();

            if (_moveInput.sqrMagnitude > 0.001f)
            {
                FacingDirection = _moveInput;
                if (spriteRenderer != null && Mathf.Abs(x) > 0.01f) spriteRenderer.flipX = x < 0f;
            }

            UpdateProceduralMotion(_moveInput.x, _moveInput.magnitude);
        }

        private void FixedUpdate()
        {
            if (_body == null) return;

            Vector2 targetVel = CanMove ? _moveInput * moveSpeed : Vector2.zero;
            float rate = CanMove && _moveInput.sqrMagnitude > 0.01f ? acceleration : deceleration;
            Vector2 nextVel = Vector2.Lerp(_body.linearVelocity, targetVel, 1f - Mathf.Exp(-rate * Time.fixedDeltaTime));
            if (targetVel.sqrMagnitude < 0.0001f && nextVel.sqrMagnitude < 0.0004f) nextVel = Vector2.zero;

            if (clampToBounds)
            {
                Vector2 pos = _body.position;
                float cx = Mathf.Clamp(pos.x, minBounds.x, maxBounds.x);
                float cy = Mathf.Clamp(pos.y, minBounds.y, maxBounds.y);
                // Гасим только выходящую за край компоненту скорости, чтобы не дёргаться об границу
                if ((pos.x <= minBounds.x && nextVel.x < 0f) || (pos.x >= maxBounds.x && nextVel.x > 0f)) nextVel.x = 0f;
                if ((pos.y <= minBounds.y && nextVel.y < 0f) || (pos.y >= maxBounds.y && nextVel.y > 0f)) nextVel.y = 0f;
                if (!Mathf.Approximately(cx, pos.x) || !Mathf.Approximately(cy, pos.y)) _body.position = new Vector2(cx, cy);
            }

            _body.linearVelocity = nextVel;
        }

        /// <summary>Мягко смешивает дыхание в покое и пружинистый шаг с наклоном при ходьбе.</summary>
        private void UpdateProceduralMotion(float horizontalInput, float speedRatio)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float actualSpeed = _body != null ? _body.linearVelocity.magnitude : speedRatio * moveSpeed;
            float blend = Mathf.Clamp01(actualSpeed / Mathf.Max(0.5f, moveSpeed * 0.65f));
            _walkPhase += dt * (4f + blend * 6.5f);

            float squash = Mathf.Lerp(Mathf.Sin(Time.time * 2.5f) * 0.018f, Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.04f, blend);
            Vector3 targetScale = new(_baseScale.x * (1f - squash * 0.6f), _baseScale.y * (1f + squash), _baseScale.z);
            float smooth = 1f - Mathf.Exp(-10f * dt);

            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, smooth);
            transform.localRotation = Quaternion.Lerp(transform.localRotation, Quaternion.Euler(0f, 0f, -horizontalInput * 3.5f * blend), smooth);
        }
    }
}
#endif
