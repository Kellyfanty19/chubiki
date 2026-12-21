#if UNITY_5_3_OR_NEWER
#nullable enable
using Chubiki.Models;
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Процедурная 2D-анимация Чубика (без изменения position, чтобы не конфликтовать с движением и испытаниями):
    /// мягкое дыхание, переключение настроения (грустный sad-спрайт ↔ обычный радостный спрайт),
    /// периодическое моргание (Main ↔ Main1 в радостном состоянии), плавное смешивание покоя и шага,
    /// а также однократные реакции: TalkBounce, HappyPop (OutBack) и HurtShiver.
    /// </summary>
    public class ChubikAnimator2D : MonoBehaviour
    {
        [Header("Sprites (Sad default -> Happy on positive choices)")]
        [SerializeField] private Sprite? sadSprite;
        [SerializeField] private Sprite? happySprite;
        [SerializeField] private Sprite? blinkSprite;

        [Header("Idle & Walk Motion")]
        [SerializeField] private float breatheSpeed = 2.4f;
        [SerializeField] private float breatheAmount = 0.035f;
        [SerializeField] private float walkTiltDegrees = 5f;
        [SerializeField] private float walkBounceAmount = 0.06f;

        [Header("Blink Timing")]
        [SerializeField] private float minBlinkInterval = 2.4f;
        [SerializeField] private float maxBlinkInterval = 4.6f;
        [SerializeField] private float blinkDuration = 0.18f;

        private SpriteRenderer? _sr;
        private ChubikNPC2D? _npc;
        private Vector3 _baseScale = Vector3.one, _prevPos;
        private float _phase, _smoothedSpeed, _smoothedDx, _blinkTimer, _popTimer, _popDuration, _popStrength, _shiverTimer;
        private bool _isBlinking, _isHappy;
        private const float ShiverDuration = 0.35f;

        private void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            _npc = GetComponent<ChubikNPC2D>();
            _baseScale = transform.localScale;
            _prevPos = transform.position;
            _phase = Random.Range(0f, Mathf.PI * 2f);
            if (happySprite == null && _sr != null) happySprite = _sr.sprite;
            SetMoodVisual(false);
        }

        private void LateUpdate()
        {
            float rawDt = Time.deltaTime;
            if (rawDt <= 0.00001f) return;

            float dt = Mathf.Min(rawDt, 0.05f);
            Vector3 pos = transform.position;
            float blendK = 1f - Mathf.Exp(-10f * dt);
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, ((Vector2)(pos - _prevPos)).magnitude / rawDt, blendK);
            _smoothedDx = Mathf.Lerp(_smoothedDx, (pos.x - _prevPos.x) / rawDt, blendK);
            _prevPos = pos;

            float walkBlend = Mathf.Clamp01(_smoothedSpeed / 2.2f);
            UpdateBlink(dt);
            _shiverTimer = Mathf.Max(0f, _shiverTimer - dt);
            _popTimer = Mathf.Max(0f, _popTimer - dt);

            float tiltZ = _shiverTimer > 0f
                ? Mathf.Sin(Time.time * 55f) * 9f * (_shiverTimer / ShiverDuration)
                : Mathf.Lerp(
                    Mathf.Sin(Time.time * (breatheSpeed * 0.6f) + _phase) * 1.1f,
                    Mathf.Sin(Time.time * 10.5f + _phase) * walkTiltDegrees - Mathf.Clamp(_smoothedDx * 0.25f, -1f, 1f) * (walkTiltDegrees * 0.45f),
                    walkBlend);

            transform.localRotation = Quaternion.Lerp(transform.localRotation, Quaternion.Euler(0f, 0f, tiltZ), 1f - Mathf.Exp(-12f * dt));

            // Во время активных испытаний Блима и Дапа их масштаб контролирует ChubikChallenge2D
            bool scaleOwnedByChallenge = _npc != null && _npc.CurrentQuestState == QuestState.Active &&
                (_npc.ChubikId.Equals("Blim", System.StringComparison.OrdinalIgnoreCase) ||
                 _npc.ChubikId.Equals("Dap", System.StringComparison.OrdinalIgnoreCase));
            if (scaleOwnedByChallenge) return;

            float breath = Mathf.Sin(Time.time * breatheSpeed + _phase) * breatheAmount;
            float bounce = Mathf.Abs(Mathf.Sin(Time.time * 10.5f + _phase)) * walkBounceAmount;
            float sx = Mathf.Lerp(1f - breath * 0.7f, 1f - bounce * 0.55f, walkBlend);
            float sy = Mathf.Lerp(1f + breath, 1f + bounce, walkBlend);

            if (_popTimer > 0f && _popDuration > 0.001f)
            {
                float p = 1f - _popTimer / _popDuration;
                float u = p - 1f;
                float outBack = 1f + 2.70158f * u * u * u + 1.70158f * u * u;
                float boost = (Mathf.Sin(p * Mathf.PI) * 0.85f + (outBack - p) * 0.65f) * _popStrength;
                sx += boost * 0.9f;
                sy += boost;
            }

            transform.localScale = new Vector3(_baseScale.x * sx, _baseScale.y * sy, _baseScale.z);
        }

        /// <summary>Переключает спрайт Чубика между грустным (sad) и обычным радостным (Main).</summary>
        public void SetMoodVisual(bool happy)
        {
            _isHappy = happy;
            _isBlinking = false;
            if (_sr != null)
            {
                Sprite? target = happy
                    ? (happySprite != null ? happySprite : sadSprite)
                    : (sadSprite != null ? sadSprite : happySprite);
                if (target != null) _sr.sprite = target;
            }
            ScheduleNextBlink();
        }

        public void PlayTalkBounce() { _popDuration = 0.22f; _popTimer = 0.22f; _popStrength = 0.12f; }
        public void PlayHappyPop() { _popDuration = 0.36f; _popTimer = 0.36f; _popStrength = 0.22f; }
        public void PlayHurtShiver() => _shiverTimer = ShiverDuration;

        public void ResetVisuals()
        {
            _popTimer = _shiverTimer = _smoothedSpeed = _smoothedDx = 0f;
            _prevPos = transform.position;
            transform.localScale = _baseScale;
            transform.localRotation = Quaternion.identity;
            SetMoodVisual(false);
        }

        private void UpdateBlink(float dt)
        {
            if (!_isHappy || _sr == null || happySprite == null || blinkSprite == null) return;
            if ((_blinkTimer -= dt) > 0f) return;

            _isBlinking = !_isBlinking;
            _sr.sprite = _isBlinking ? blinkSprite : happySprite;
            if (_isBlinking) _blinkTimer = blinkDuration;
            else ScheduleNextBlink();
        }

        private void ScheduleNextBlink() =>
            _blinkTimer = Random.Range(Mathf.Max(0.8f, minBlinkInterval), Mathf.Max(Mathf.Max(0.8f, minBlinkInterval) + 0.1f, maxBlinkInterval));
    }
}
#endif
