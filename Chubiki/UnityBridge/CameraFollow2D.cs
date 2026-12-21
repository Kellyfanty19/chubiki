#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Плавное 2D-следование камеры за игроком через SmoothDamp в LateUpdate (синхронизировано с Rigidbody2D.Interpolate).
    /// </summary>
    public class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform? target;
        [SerializeField] private float smoothTime = 0.14f;
        [SerializeField] private Vector3 offset = new Vector3(0f, 0f, -10f);

        [Header("World Bounds (matches MinimapController2D)")]
        [SerializeField] private bool clampToBounds = true;
        [SerializeField] private Vector2 minBounds = new Vector2(-24f, -24f);
        [SerializeField] private Vector2 maxBounds = new Vector2(24f, 24f);

        private Vector3 _velocity;

        private void LateUpdate()
        {
            if (target == null) return;
            transform.position = Vector3.SmoothDamp(transform.position, ComputeDesired(), ref _velocity, smoothTime, Mathf.Infinity, Mathf.Min(Time.deltaTime, 0.05f));
        }

        /// <summary>Мгновенно переносит камеру к игроку и сбрасывает инерцию (при рестарте сессии).</summary>
        public void SnapToTarget()
        {
            if (target == null) return;
            _velocity = Vector3.zero;
            transform.position = ComputeDesired();
        }

        private Vector3 ComputeDesired()
        {
            Vector3 desired = target!.position + offset;
            if (clampToBounds)
            {
                desired.x = Mathf.Clamp(desired.x, minBounds.x, maxBounds.x);
                desired.y = Mathf.Clamp(desired.y, minBounds.y, maxBounds.y);
            }
            desired.z = offset.z;
            return desired;
        }
    }
}
#endif
