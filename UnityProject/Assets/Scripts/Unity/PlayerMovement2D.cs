#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Top-down 2D player movement inside the white space (WASD / Arrow keys).
    /// Exposes FacingDirection for Blim's gaze-matching mechanic and locks during dialogues.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerMovement2D : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private SpriteRenderer? spriteRenderer;

        private Rigidbody2D? _body;
        private Vector2 _moveInput;

        public bool CanMove { get; set; } = true;
        public Vector2 FacingDirection { get; private set; } = Vector2.right;

        private void Awake() => _body = GetComponent<Rigidbody2D>();

        private void Update()
        {
            if (!CanMove)
            {
                _moveInput = Vector2.zero;
                return;
            }

            float x = Input.GetAxisRaw("Horizontal");
            float y = Input.GetAxisRaw("Vertical");
            _moveInput = new Vector2(x, y).normalized;

            if (_moveInput.sqrMagnitude > 0.01f)
            {
                FacingDirection = _moveInput;
                if (spriteRenderer is not null && Mathf.Abs(x) > 0.01f)
                {
                    spriteRenderer.flipX = x < 0f;
                }
            }
        }

        private void FixedUpdate()
        {
            if (_body is not null)
            {
                _body.linearVelocity = CanMove ? _moveInput * moveSpeed : Vector2.zero;
            }
        }
    }
}
#endif

