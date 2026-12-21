#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Тактильный отклик для всех кнопок UI: мягкое масштабирование и звуки hover/click на unscaledDeltaTime.
    /// В покое анимация отключается (_isAnimating = false), чтобы не нагружать Canvas каждый кадр.
    /// </summary>
    public class UiButtonFeel2D : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        [SerializeField] private float hoverScale = 1.02f;
        [SerializeField] private float pressScale = 0.985f;
        [SerializeField] private float speed = 14f;

        private Button? _button;
        private Vector3 _baseScale = Vector3.one;
        private bool _scaleCached, _hovered, _pressed, _isAnimating;

        private void Awake() { _button = GetComponent<Button>(); CacheScale(); }

        private void OnDisable()
        {
            _hovered = _pressed = _isAnimating = false;
            if (_scaleCached) transform.localScale = _baseScale;
        }

        private void Update()
        {
            if (!_isAnimating) return;
            CacheScale();
            float factor = (_button == null || _button.interactable)
                ? (_pressed ? pressScale : (_hovered ? hoverScale : 1f))
                : 1f;
            Vector3 target = _baseScale * factor;

            if ((transform.localScale - target).sqrMagnitude <= 0.000001f)
            {
                transform.localScale = target;
                _isAnimating = false;
                return;
            }
            transform.localScale = Vector3.Lerp(transform.localScale, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
        }

        public void OnPointerEnter(PointerEventData e)
        {
            _hovered = _isAnimating = true;
            if ((_button == null || _button.interactable) && ChubikiAudioManager2D.Instance != null)
                ChubikiAudioManager2D.Instance.PlayUiHover();
        }

        public void OnPointerExit(PointerEventData e) { _hovered = _pressed = false; _isAnimating = true; }
        public void OnPointerDown(PointerEventData e) { _pressed = _isAnimating = true; }
        public void OnPointerUp(PointerEventData e) { _pressed = false; _isAnimating = true; }

        public void OnPointerClick(PointerEventData e)
        {
            if (_button != null && !_button.interactable) return;
            CacheScale();
            transform.localScale = _baseScale * pressScale;
            _isAnimating = true;
            if (ChubikiAudioManager2D.Instance != null) ChubikiAudioManager2D.Instance.PlayUiClick();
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
