using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BasketArcade.XR
{
    /// <summary>
    /// Standing / seated height support without any artificial camera motion.
    /// Calibrate while standing to store the player's eye height. In seated mode the whole rig
    /// (head and hands together) is raised so a seated player sees and reaches as if standing.
    /// The offset changes only on an explicit button press, never during play.
    /// </summary>
    public sealed class PlayerHeightCalibrator : MonoBehaviour
    {
        const string k_EyeHeightKey = "BasketArcade.StandingEyeHeight";
        const string k_SeatedKey = "BasketArcade.SeatedMode";

        [SerializeField] XROrigin m_Origin;
        [SerializeField] InputActionReference m_CalibrateAction;
        [SerializeField] InputActionReference m_ToggleSeatedAction;

        [Tooltip("Eye height used for seated mode before the player has calibrated.")]
        [SerializeField, Range(1.2f, 2.0f)] float m_DefaultStandingEyeHeight = 1.6f;
        [Tooltip("Calibration is ignored if the measured eye height is outside this range (e.g. headset on the floor).")]
        [SerializeField] Vector2 m_PlausibleEyeHeight = new Vector2(0.9f, 2.2f);

        float m_BaseOriginY;
        float m_StandingEyeHeight;

        public bool IsSeated { get; private set; }
        public float StandingEyeHeight => m_StandingEyeHeight;
        public float CurrentOffset { get; private set; }

        public event Action<bool, float> HeightModeChanged;

        void Awake()
        {
            if (m_Origin == null)
                m_Origin = GetComponentInParent<XROrigin>();
            if (m_Origin == null)
            {
                Debug.LogError($"{name}: PlayerHeightCalibrator needs an XROrigin.", this);
                enabled = false;
                return;
            }

            m_BaseOriginY = m_Origin.transform.position.y;
            m_StandingEyeHeight = PlayerPrefs.GetFloat(k_EyeHeightKey, m_DefaultStandingEyeHeight);
            IsSeated = PlayerPrefs.GetInt(k_SeatedKey, 0) == 1;
        }

        void OnEnable()
        {
            Subscribe(m_CalibrateAction, OnCalibrate, true);
            Subscribe(m_ToggleSeatedAction, OnToggleSeated, true);
        }

        void OnDisable()
        {
            Subscribe(m_CalibrateAction, OnCalibrate, false);
            Subscribe(m_ToggleSeatedAction, OnToggleSeated, false);
        }

        static void Subscribe(InputActionReference reference, Action<InputAction.CallbackContext> handler, bool add)
        {
            if (reference == null || reference.action == null)
                return;
            if (add)
                reference.action.performed += handler;
            else
                reference.action.performed -= handler;
        }

        System.Collections.IEnumerator Start()
        {
            if (!IsSeated)
                yield break;

            // Seated offset needs a tracked head height, which is only known once tracking starts.
            var giveUpAt = Time.realtimeSinceStartup + 5f;
            while (RawEyeHeight < 0.3f && Time.realtimeSinceStartup < giveUpAt)
                yield return null;
            SetSeated(true);
        }

        void OnCalibrate(InputAction.CallbackContext _) => CalibrateStanding();
        void OnToggleSeated(InputAction.CallbackContext _) => SetSeated(!IsSeated);

        /// <summary>Eye height above the play-space floor, ignoring any offset this component applied.</summary>
        public float RawEyeHeight => m_Origin.CameraInOriginSpaceHeight;

        /// <summary>Stores the current eye height as the standing height. Call while the player stands upright.</summary>
        public bool CalibrateStanding()
        {
            var measured = RawEyeHeight;
            if (measured < m_PlausibleEyeHeight.x || measured > m_PlausibleEyeHeight.y)
            {
                Debug.LogWarning($"Height calibration ignored: measured eye height {measured:F2} m is not plausible.");
                return false;
            }

            m_StandingEyeHeight = measured;
            PlayerPrefs.SetFloat(k_EyeHeightKey, measured);
            PlayerPrefs.Save();

            if (IsSeated)
                SetSeated(false);
            HeightModeChanged?.Invoke(IsSeated, CurrentOffset);
            return true;
        }

        public void SetSeated(bool seated)
        {
            IsSeated = seated;
            PlayerPrefs.SetInt(k_SeatedKey, seated ? 1 : 0);
            PlayerPrefs.Save();

            CurrentOffset = seated ? Mathf.Max(0f, m_StandingEyeHeight - RawEyeHeight) : 0f;
            var position = m_Origin.transform.position;
            position.y = m_BaseOriginY + CurrentOffset;
            m_Origin.transform.position = position;
            HeightModeChanged?.Invoke(IsSeated, CurrentOffset);
        }
    }
}
