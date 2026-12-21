#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Радостное покачивание и мягкий squash-stretch для маскотов, отображаемых на экране победы.
    /// </summary>
    public class UiMascotBounce2D : MonoBehaviour
    {
        [SerializeField] private float bounceHeight = 6f;
        [SerializeField] private float bounceSpeed = 3.2f;
        [SerializeField] private float squashAmount = 0.03f;

        private RectTransform? _rt;
        private Vector2 _basePos;
        private Vector3 _baseScale = Vector3.one;
        private bool _cached;
        private float _phase;

        private void Awake()
        {
            _rt = GetComponent<RectTransform>();
            _phase = transform.GetSiblingIndex() * 0.85f + Random.Range(0f, 0.4f);
        }

        private void OnEnable()
        {
            if (_rt == null) _rt = GetComponent<RectTransform>();
            if (!_cached) { _baseScale = transform.localScale; _cached = true; }
            // Всегда перехватываем актуальную позицию (например, по центру для концовки 1/4 «Любимчик!»)
            if (_rt != null) _basePos = _rt.anchoredPosition;
        }

        private void OnDisable()
        {
            if (!_cached) return;
            if (_rt != null) _rt.anchoredPosition = _basePos;
            transform.localScale = _baseScale;
        }

        private void Update()
        {
            float s = Mathf.Sin(Time.unscaledTime * bounceSpeed + _phase);
            if (_rt != null) _rt.anchoredPosition = new Vector2(_basePos.x, _basePos.y + Mathf.Abs(s) * bounceHeight);
            transform.localScale = new Vector3(_baseScale.x * (1f - s * squashAmount * 0.7f), _baseScale.y * (1f + s * squashAmount), _baseScale.z);
        }
    }
}
#endif
