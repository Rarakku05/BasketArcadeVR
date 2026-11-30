using System.Text;
using BasketArcade.Basketball;
using BasketArcade.Player;
using TMPro;
using UnityEngine;

namespace BasketArcade.UI
{
    /// <summary>
    /// World-space readout for the physics test scene: last release speed, angle, spin and the sensitivity setting.
    /// It is a tuning aid for milestone 2, not the game HUD.
    /// </summary>
    public sealed class ThrowDebugDisplay : MonoBehaviour
    {
        [SerializeField] TMP_Text m_Text;
        [SerializeField] BasketballPool m_Pool;

        readonly StringBuilder m_Builder = new StringBuilder(256);
        bool m_HasRelease;
        ReleaseResult m_Last;
        int m_Throws;
        string m_LastImpact = "-";
        float m_LastImpactSpeed;

        void Start()
        {
            if (m_Pool == null)
            {
                Debug.LogError($"{name}: ThrowDebugDisplay has no pool assigned.", this);
                enabled = false;
                return;
            }

            m_Pool.Initialize();
            foreach (var ball in m_Pool.All)
            {
                ball.Released += OnReleased;
                ball.Impacted += OnImpacted;
            }

            ThrowSensitivity.Changed += OnSensitivityChanged;
            Refresh();
        }

        void OnDestroy()
        {
            ThrowSensitivity.Changed -= OnSensitivityChanged;
            if (m_Pool == null)
                return;
            foreach (var ball in m_Pool.All)
            {
                if (ball == null)
                    continue;
                ball.Released -= OnReleased;
                ball.Impacted -= OnImpacted;
            }
        }

        void OnSensitivityChanged(float _) => Refresh();

        void OnReleased(Basketball.Basketball ball, ReleaseResult release)
        {
            m_HasRelease = true;
            m_Last = release;
            if (!release.isDrop)
                m_Throws++;
            m_LastImpact = "-";
            m_LastImpactSpeed = 0f;
            Refresh();
        }

        void OnImpacted(Basketball.Basketball ball, Collision collision, float speed)
        {
            if (speed < 0.5f)
                return;
            m_LastImpact = collision.collider.name;
            m_LastImpactSpeed = speed;
            Refresh();
        }

        void Refresh()
        {
            if (m_Text == null)
                return;

            m_Builder.Clear();
            m_Builder.Append("THROW TEST\n");
            m_Builder.Append("Sensitivity  x").Append(ThrowSensitivity.Value.ToString("F2")).Append('\n');
            m_Builder.Append("Throws       ").Append(m_Throws).Append('\n');
            if (m_HasRelease)
            {
                m_Builder.Append("Speed        ").Append(m_Last.ReleaseSpeed.ToString("F2")).Append(" m/s");
                if (m_Last.wasClamped)
                    m_Builder.Append(" (clamped from ").Append(m_Last.measuredSpeed.ToString("F1")).Append(')');
                m_Builder.Append('\n');
                m_Builder.Append("Angle        ").Append(m_Last.LaunchAngle.ToString("F1")).Append(" deg\n");
                m_Builder.Append("Spin         ").Append(m_Last.SpinRps.ToString("F1")).Append(" rev/s\n");
                m_Builder.Append(m_Last.isDrop ? "Release      drop\n" : "Release      throw\n");
            }
            else
            {
                m_Builder.Append("Grab a ball and throw\n");
            }

            m_Builder.Append("Last hit     ").Append(m_LastImpact);
            if (m_LastImpactSpeed > 0f)
                m_Builder.Append(" @ ").Append(m_LastImpactSpeed.ToString("F1")).Append(" m/s");

            m_Text.SetText(m_Builder);
        }
    }
}
