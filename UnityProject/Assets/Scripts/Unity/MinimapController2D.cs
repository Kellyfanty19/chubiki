#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Top-left unified single-square minimap showing the player's real-time position
    /// and 4 color-coded NPC markers (Blue=Plob, Yellow=Nano, Orange=Dap, Pink=Blim)
    /// synchronized with their live world coordinates. Zero allocations in Update().
    /// </summary>
    public class MinimapController2D : MonoBehaviour
    {
        [Header("Map & Player")]
        [SerializeField] private Transform? playerTransform;
        [SerializeField] private RectTransform? mapArea;
        [SerializeField] private RectTransform? playerDot;

        [Header("NPC World Targets")]
        [SerializeField] private Transform? podiumWorld;
        [SerializeField] private Transform? plobWorld;
        [SerializeField] private Transform? nanoWorld;
        [SerializeField] private Transform? dapWorld;
        [SerializeField] private Transform? blimWorld;
        [SerializeField] private Transform? butterflyWorld;

        [Header("NPC Minimap Markers")]
        [SerializeField] private RectTransform? podiumDot;
        [SerializeField] private RectTransform? plobDot;
        [SerializeField] private RectTransform? nanoDot;
        [SerializeField] private RectTransform? dapDot;
        [SerializeField] private RectTransform? blimDot;
        [SerializeField] private RectTransform? butterflyDot;

        [Header("World Bounds (matches CameraFollow2D & PlayerMovement2D)")]
        [SerializeField] private Vector2 worldMin = new Vector2(-24f, -24f);
        [SerializeField] private Vector2 worldMax = new Vector2(24f, 24f);
        [SerializeField] private float innerPadding = 12f;

        private void LateUpdate()
        {
            if (mapArea == null)
            {
                return;
            }

            Vector2 usableSize = mapArea.rect.size - new Vector2(innerPadding * 2f, innerPadding * 2f);
            if (usableSize.x <= 1f || usableSize.y <= 1f)
            {
                return;
            }

            SyncMarker(podiumWorld, podiumDot, usableSize);
            SyncMarker(playerTransform, playerDot, usableSize);
            SyncMarker(plobWorld, plobDot, usableSize);
            SyncMarker(nanoWorld, nanoDot, usableSize);
            SyncMarker(dapWorld, dapDot, usableSize);
            SyncMarker(blimWorld, blimDot, usableSize);
            SyncMarker(butterflyWorld, butterflyDot, usableSize);
        }

        private void SyncMarker(Transform? worldTarget, RectTransform? marker, Vector2 usableSize)
        {
            if (worldTarget == null || marker == null)
            {
                return;
            }

            bool isActive = worldTarget.gameObject.activeInHierarchy;
            if (marker.gameObject.activeSelf != isActive)
            {
                marker.gameObject.SetActive(isActive);
            }

            if (!isActive)
            {
                return;
            }

            float nx = Mathf.InverseLerp(worldMin.x, worldMax.x, worldTarget.position.x);
            float ny = Mathf.InverseLerp(worldMin.y, worldMax.y, worldTarget.position.y);

            marker.anchoredPosition = new Vector2(
                (nx - 0.5f) * usableSize.x,
                (ny - 0.5f) * usableSize.y);
        }
    }
}
#endif
