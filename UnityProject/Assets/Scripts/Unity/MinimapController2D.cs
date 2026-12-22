#if UNITY_5_3_OR_NEWER
#nullable enable
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// Единая квадратная мини-карта в левом верхнем углу: переводит мировые координаты игрока, подиума,
    /// 4 Чубиков и бабочки в точки внутри UI-квадрата. Обновляет позицию маркера только при сдвиге &gt; 0.25 px,
    /// чтобы не провоцировать лишнюю перерисовку Canvas при покое.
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
            if (mapArea == null) return;
            Vector2 usable = mapArea.rect.size - new Vector2(innerPadding * 2f, innerPadding * 2f);
            if (usable.x <= 1f || usable.y <= 1f) return;

            SyncMarker(podiumWorld, podiumDot, usable);
            SyncMarker(playerTransform, playerDot, usable);
            SyncMarker(plobWorld, plobDot, usable);
            SyncMarker(nanoWorld, nanoDot, usable);
            SyncMarker(dapWorld, dapDot, usable);
            SyncMarker(blimWorld, blimDot, usable);
            SyncMarker(butterflyWorld, butterflyDot, usable);
        }

        private void SyncMarker(Transform? worldTarget, RectTransform? marker, Vector2 usable)
        {
            if (worldTarget == null || marker == null) return;
            bool isActive = worldTarget.gameObject.activeInHierarchy;
            if (marker.gameObject.activeSelf != isActive) marker.gameObject.SetActive(isActive);
            if (!isActive) return;

            Vector2 pos = new(
                (Mathf.InverseLerp(worldMin.x, worldMax.x, worldTarget.position.x) - 0.5f) * usable.x,
                (Mathf.InverseLerp(worldMin.y, worldMax.y, worldTarget.position.y) - 0.5f) * usable.y);
            if ((marker.anchoredPosition - pos).sqrMagnitude > 0.0625f) marker.anchoredPosition = pos;
        }
    }
}
#endif
