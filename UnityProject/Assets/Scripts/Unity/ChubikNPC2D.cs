#if UNITY_5_3_OR_NEWER
using System;
using UnityEngine;

namespace Chubiki.UnityBridge
{
    /// <summary>
    /// 2D NPC controller attached to each Chubik prefab (Plob, Blim, Nano, Dap).
    /// Handles trigger interaction, smooth return to the registration spot, and 2D challenge hooks.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class ChubikNPC2D : MonoBehaviour
    {
        [Header("Identity (Plob / Blim / Nano / Dap)")]
        [SerializeField] private string chubikId = "Plob";
        [SerializeField] private StoryController? storyController;

        [Header("Return to Registration")]
        [SerializeField] private Transform? registrationSpot;
        [SerializeField] private float returnSpeed = 4.5f;

        [Header("Optional 2D Visual Helpers")]
        [SerializeField] private GameObject? indicatorArrow;
        [SerializeField] private GameObject? challengePrefab;

        public string ChubikId => chubikId;
        public bool IsReturned { get; private set; }

        private bool _isMovingToRegistration;

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsReturned && other.CompareTag("Player"))
            {
                storyController?.StartCharacterEncounter(this);
            }
        }

        private void Update()
        {
            if (!_isMovingToRegistration || registrationSpot is null)
            {
                return;
            }

            transform.position = Vector2.MoveTowards(
                transform.position,
                registrationSpot.position,
                returnSpeed * Time.deltaTime);

            if (Vector2.Distance(transform.position, registrationSpot.position) < 0.05f)
            {
                _isMovingToRegistration = false;
                IsReturned = true;
            }
        }

        public void ReturnToRegistrationSpot()
        {
            if (indicatorArrow is not null)
            {
                indicatorArrow.SetActive(false);
            }

            _isMovingToRegistration = registrationSpot is not null;
            IsReturned = !_isMovingToRegistration;
        }

        /// <summary>
        /// Entry point for character-specific 2D spatial challenges:
        /// - PlobWall: spawn blue Plob copy obstacles
        /// - BlimGaze: enable gaze arrow & compare PlayerMovement2D.FacingDirection
        /// - NanoEscort: follow player or show tracking arrow until Nano runs back
        /// - DapHills: spawn rising hill prefabs along the path
        /// </summary>
        public void StartSpatialChallenge(string challengeId, Action<bool, int> onCompleted)
        {
            if (indicatorArrow is not null && challengeId is "BlimGaze" or "NanoEscort")
            {
                indicatorArrow.SetActive(true);
            }

            if (challengePrefab is not null && challengeId is "PlobWall" or "DapHills")
            {
                Instantiate(challengePrefab, transform.position, Quaternion.identity);
            }

            Debug.Log($"[ChubikNPC2D:{chubikId}] Started 2D spatial challenge '{challengeId}'.");
            onCompleted?.Invoke(true, 5);
        }
    }
}
#endif

