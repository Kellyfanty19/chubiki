#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Frame-rate-independent smooth 2D camera follow in LateUpdate (synced with Rigidbody2D.Interpolate).
    /// </summary>
    public class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Transform? target;
        [SerializeField] private float smoothSpeed = 10f;
        [SerializeField] private Vector3 offset = new Vector3(0f, 0f, -10f);

        [Header("World Bounds (matches MinimapController2D)")]
        [SerializeField] private bool clampToBounds = true;
        [SerializeField] private Vector2 minBounds = new Vector2(-24f, -24f);
        [SerializeField] private Vector2 maxBounds = new Vector2(24f, 24f);

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            Vector3 desired = target.position + offset;
            if (clampToBounds)
            {
                desired.x = Mathf.Clamp(desired.x, minBounds.x, maxBounds.x);
                desired.y = Mathf.Clamp(desired.y, minBounds.y, maxBounds.y);
            }

            desired.z = offset.z;
            float t = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desired, t);
        }

        public void SnapToTarget()
        {
            if (target == null)
            {
                return;
            }

            Vector3 desired = target.position + offset;
            if (clampToBounds)
            {
                desired.x = Mathf.Clamp(desired.x, minBounds.x, maxBounds.x);
                desired.y = Mathf.Clamp(desired.y, minBounds.y, maxBounds.y);
            }

            desired.z = offset.z;
            transform.position = desired;
        }
    }
}
#endif
