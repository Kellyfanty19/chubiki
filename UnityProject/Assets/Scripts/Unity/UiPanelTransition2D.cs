#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Плавное появление любой UI-панели (fade + мягкий масштаб OutCubic).
    /// Работает на Time.unscaledDeltaTime, поэтому меню паузы анимируется даже при timeScale = 0.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class UiPanelTransition2D : MonoBehaviour
    {
        [SerializeField] private float duration = 0.24f;
        [SerializeField] private float startScale = 0.975f;

        private CanvasGroup? _canvasGroup;
        private Vector3 _baseScale = Vector3.one;
        private bool _scaleCached, _animating;
        private float _elapsed;

        private void Awake() { _canvasGroup = GetComponent<CanvasGroup>(); CacheScale(); }

        private void OnEnable()
        {
            if (_canvasGroup == null) _canvasGroup = GetComponent<CanvasGroup>();
            CacheScale();
            _elapsed = 0f;
            _animating = true;
            Apply(0f);
        }

        private void OnDisable()
        {
            _animating = false;
            if (_scaleCached) transform.localScale = _baseScale;
            if (_canvasGroup != null) _canvasGroup.alpha = 1f;
        }

        private void Update()
        {
            if (!_animating) return;
            _elapsed += Time.unscaledDeltaTime;
            float t = duration > 0.001f ? Mathf.Clamp01(_elapsed / duration) : 1f;
            Apply(t);
            if (t >= 1f) _animating = false;
        }

        private void Apply(float t)
        {
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv; // OutCubic
            if (_canvasGroup != null) _canvasGroup.alpha = eased;
            transform.localScale = _baseScale * Mathf.Lerp(startScale, 1f, eased);
        }

        private void CacheScale()
        {
            if (_scaleCached) return;
            _baseScale = transform.localScale;
            _scaleCached = true;
        }
    }
}
#endif
