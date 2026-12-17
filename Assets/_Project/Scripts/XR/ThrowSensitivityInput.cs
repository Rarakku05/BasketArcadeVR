using BasketArcade.Basketball;
using BasketArcade.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BasketArcade.XR
{
    /// <summary>
    /// Lets the player adjust throw sensitivity with a thumbstick: one notch per flick up or down.
    /// The value is clamped by the throw settings asset and saved between sessions.
    /// </summary>
    public sealed class ThrowSensitivityInput : MonoBehaviour
    {
        [SerializeField] InputActionReference m_AxisAction;
        [SerializeField] BasketballThrowSettings m_ThrowSettings;
        [SerializeField, Range(0.01f, 0.2f)] float m_Step = 0.05f;
        [Tooltip("Stick deflection needed to register a flick.")]
        [SerializeField, Range(0.3f, 0.95f)] float m_Threshold = 0.7f;

        bool m_Armed = true;

        void Update()
        {
            if (m_AxisAction == null || m_AxisAction.action == null || m_ThrowSettings == null)
                return;

            var stick = m_AxisAction.action.ReadValue<Vector2>();
            var y = stick.y;
            // Up / down only: left / right on the same stick is the snap turn.
            if (m_Armed && Mathf.Abs(y) >= m_Threshold && Mathf.Abs(y) > Mathf.Abs(stick.x) * 1.5f)
            {
                m_Armed = false;
                Step(y > 0f ? 1 : -1);
            }
            else if (Mathf.Abs(y) < m_Threshold * 0.5f)
            {
                m_Armed = true;
            }
        }

        public void Step(int direction)
        {
            var next = m_ThrowSettings.ClampSensitivity(ThrowSensitivity.Value + direction * m_Step);
            ThrowSensitivity.Set(Mathf.Round(next * 100f) / 100f);
        }
    }
}
