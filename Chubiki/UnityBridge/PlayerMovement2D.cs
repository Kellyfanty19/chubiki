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
        [SerializeField] private float sprintMultiplier = 1.65f;
        [SerializeField] private float sprintRampUpRate = 3.2f;
        [SerializeField] private float sprintRampDownRate = 5.0f;
        [SerializeField] private SpriteRenderer? spriteRenderer;

        [Header("Player Sprites (auto-loaded from Resources/Sprites)")]
        [SerializeField] private Sprite? standSprite;
        [SerializeField] private Sprite? goSprite;
        [SerializeField] private bool spriteFacesLeft = true;

        [Header("World Bounds")]
        [SerializeField] private bool clampToBounds = true;
        [SerializeField] private Vector2 minBounds = new Vector2(-22f, -22f);
        [SerializeField] private Vector2 maxBounds = new Vector2(22f, 22f);

        private Rigidbody2D? _body;
        private Vector2 _moveInput;
        private Vector3 _baseScale = Vector3.one;
        private float _walkPhase, _sprintBoost;
        private bool _isSprinting;

        public bool CanMove { get; set; } = true;
        public bool IsSprinting => CanMove && _isSprinting && _moveInput.sqrMagnitude > 0.01f;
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
            if (standSprite == null) standSprite = Resources.Load<Sprite>("Sprites/playerstand");
            if (goSprite == null) goSprite = Resources.Load<Sprite>("Sprites/playergo");
            if (spriteRenderer != null && standSprite != null) spriteRenderer.sprite = standSprite;
        }

        private void Update()
        {
            if (!CanMove)
            {
                _moveInput = Vector2.zero;
                _isSprinting = false;
                _sprintBoost = 0f;
                UpdateWalkSprite(false);
                UpdateProceduralMotion(0f, 0f);
                return;
            }

            float x = Input.GetAxisRaw("Horizontal");
            float y = Input.GetAxisRaw("Vertical");
            _moveInput = new Vector2(x, y);
            if (_moveInput.sqrMagnitude > 1f) _moveInput.Normalize();

            bool isMoving = _moveInput.sqrMagnitude > 0.01f;
            _isSprinting = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) && isMoving;
            float sprintRate = _isSprinting ? sprintRampUpRate : sprintRampDownRate;
            _sprintBoost = Mathf.MoveTowards(_sprintBoost, _isSprinting ? 1f : 0f, sprintRate * Time.deltaTime);

            if (_moveInput.sqrMagnitude > 0.001f)
            {
                FacingDirection = _moveInput;
                if (spriteRenderer != null && Mathf.Abs(x) > 0.01f) spriteRenderer.flipX = spriteFacesLeft ? x > 0f : x < 0f;
            }

            UpdateWalkSprite(isMoving);
            UpdateProceduralMotion(_moveInput.x, _moveInput.magnitude);
        }

        /// <summary>Показывает playerstand при стоянии на месте и playergo во время передвижения.</summary>
        private void UpdateWalkSprite(bool isMoving)
        {
            if (spriteRenderer == null || standSprite == null) return;
            Sprite target = isMoving && goSprite != null ? goSprite : standSprite;
            if (spriteRenderer.sprite != target) spriteRenderer.sprite = target;
        }

        private void FixedUpdate()
        {
            if (_body == null) return;

            float currentSpeed = moveSpeed * Mathf.Lerp(1f, sprintMultiplier, _sprintBoost);
            Vector2 targetVel = CanMove ? _moveInput * currentSpeed : Vector2.zero;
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
            _walkPhase += dt * (4f + blend * (6.5f + _sprintBoost * 3.5f));

            float squash = Mathf.Lerp(Mathf.Sin(Time.time * 2.5f) * 0.018f, Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.04f, blend);
            Vector3 targetScale = new(_baseScale.x * (1f - squash * 0.6f), _baseScale.y * (1f + squash), _baseScale.z);
            float smooth = 1f - Mathf.Exp(-10f * dt);

            transform.localScale = Vector3.Lerp(transform.localScale, targetScale, smooth);
            float tiltAngle = Mathf.Lerp(3.5f, 5.5f, _sprintBoost);
            transform.localRotation = Quaternion.Lerp(transform.localRotation, Quaternion.Euler(0f, 0f, -horizontalInput * tiltAngle * blend), smooth);
        }
    }
}
#endif
