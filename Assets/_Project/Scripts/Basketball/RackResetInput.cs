using UnityEngine;
using UnityEngine.InputSystem;

namespace BasketArcade.Basketball
{
    /// <summary>Resets the ball rack from a button (hold A on the right controller for 1 s, since a tap of A jumps; Backspace on the keyboard).</summary>
    public sealed class RackResetInput : MonoBehaviour
    {
        [SerializeField] BasketballRack m_Rack;
        [SerializeField] InputActionReference m_ResetAction;

        void OnEnable()
        {
            if (m_ResetAction != null && m_ResetAction.action != null)
                m_ResetAction.action.performed += OnReset;
        }

        void OnDisable()
        {
            if (m_ResetAction != null && m_ResetAction.action != null)
                m_ResetAction.action.performed -= OnReset;
        }

        void OnReset(InputAction.CallbackContext _)
        {
            if (m_Rack != null)
                m_Rack.ResetRack();
        }
    }
}
