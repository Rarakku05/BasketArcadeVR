using UnityEngine;

namespace BasketArcade.Hoop
{
    /// <summary>
    /// Slides the whole hoop (board, rim, net, detector) side to side on a sine wave while active,
    /// then eases it back to its start. Moves a kinematic rigidbody so the ball collides with it properly.
    /// </summary>
    public sealed class HoopMover : MonoBehaviour
    {
        [Tooltip("Side-to-side distance from the centre (metres).")]
        [SerializeField, Range(0f, 3f)] float m_Amplitude = 1.2f;
        [Tooltip("Full left-right-left cycles per second.")]
        [SerializeField, Range(0.05f, 1f)] float m_Frequency = 0.3f;
        [Tooltip("How fast the motion fades in and out (amplitude per second).")]
        [SerializeField, Range(0.1f, 5f)] float m_Ease = 0.8f;

        Rigidbody m_Body;
        Vector3 m_Home;
        Vector3 m_Axis = Vector3.right;
        bool m_Active;
        float m_Weight;
        float m_StartTime;

        public bool IsMoving => m_Active || m_Weight > 0f;

        void Awake()
        {
            m_Home = transform.position;
            m_Body = GetComponent<Rigidbody>();
            // Slides along the hoop's own side axis (parallel to the baseline), whichever way the court runs.
            var axis = Vector3.ProjectOnPlane(transform.right, Vector3.up);
            if (axis.sqrMagnitude > 1e-4f)
                m_Axis = axis.normalized;
        }

        public void StartMoving()
        {
            if (m_Active)
                return;
            m_Active = true;
            if (m_Weight <= 0f)
                m_StartTime = Time.fixedTime;
        }

        public void StopMoving() => m_Active = false;

        /// <summary>Snaps back home immediately (round reset).</summary>
        public void ResetHome()
        {
            m_Active = false;
            m_Weight = 0f;
            Place(m_Home);
        }

        Vector3 Offset(float time) =>
            m_Axis * (m_Amplitude * m_Weight * Mathf.Sin(2f * Mathf.PI * m_Frequency * (time - m_StartTime)));

        /// <summary>How far the hoop will have moved <paramref name="secondsAhead"/> from now.</summary>
        public Vector3 PredictOffset(float secondsAhead)
        {
            if (!IsMoving)
                return Vector3.zero;
            var now = Time.fixedTime;
            return Offset(now + secondsAhead) - Offset(now);
        }

        void FixedUpdate()
        {
            var target = m_Active ? 1f : 0f;
            if (Mathf.Approximately(m_Weight, target) && !m_Active)
                return;
            m_Weight = Mathf.MoveTowards(m_Weight, target, m_Ease * Time.fixedDeltaTime);
            Place(m_Home + Offset(Time.fixedTime));
        }

        void Place(Vector3 position)
        {
            if (m_Body != null && m_Body.isKinematic)
                m_Body.MovePosition(position);
            else
                transform.position = position;
        }
    }
}
