using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BasketArcade.Player
{
    /// <summary>
    /// Animates a jointed hand model from the controller: GRIP curls the middle, ring and little fingers and the thumb,
    /// TRIGGER curls the index finger, and holding a ball spreads the fingers into a ball-holding cup. Joints are
    /// ordered per finger from the knuckle out; each joint bends around its local X axis.
    /// </summary>
    public sealed class HandPose : MonoBehaviour
    {
        [SerializeField] InputActionReference m_Grip;
        [SerializeField] InputActionReference m_Trigger;
        [SerializeField] XRBaseInteractor m_Interactor;
        [Tooltip("Index, middle, ring, little, thumb: 3 joints each, knuckle first.")]
        [SerializeField] Transform[] m_Joints = new Transform[15];
        [SerializeField] float m_Speed = 18f;

        /// <summary>Degrees per joint (knuckle, middle, tip) for a fully closed fist.</summary>
        static readonly Vector3 k_Fist = new Vector3(80f, 95f, 70f);
        /// <summary>The cup around a 24 cm ball: fingers bent a little and spread.</summary>
        static readonly Vector3 k_Cup = new Vector3(28f, 22f, 14f);
        static readonly Vector3 k_ThumbFist = new Vector3(35f, 40f, 45f);
        static readonly Vector3 k_ThumbCup = new Vector3(10f, 15f, 10f);

        Quaternion[] m_Rest;
        float m_GripValue, m_TriggerValue, m_Hold;

        /// <summary>0 open .. 1 closed, smoothed. Exposed for tests.</summary>
        public float GripValue => m_GripValue;
        public float TriggerValue => m_TriggerValue;
        public float Hold => m_Hold;

        void Awake()
        {
            m_Rest = new Quaternion[m_Joints.Length];
            for (var i = 0; i < m_Joints.Length; i++)
                m_Rest[i] = m_Joints[i] != null ? m_Joints[i].localRotation : Quaternion.identity;
        }

        static float Read(InputActionReference reference)
        {
            var action = reference != null ? reference.action : null;
            return action != null && action.enabled ? Mathf.Clamp01(action.ReadValue<float>()) : 0f;
        }

        void Update()
        {
            var holding = m_Interactor != null && m_Interactor.hasSelection;
            Apply(Read(m_Grip), Read(m_Trigger), holding, Time.deltaTime);
        }

        /// <summary>Moves the pose toward the given inputs. Public so tests and previews can drive it.</summary>
        public void Apply(float grip, float trigger, bool holding, float deltaTime)
        {
            var k = deltaTime <= 0f ? 1f : 1f - Mathf.Exp(-m_Speed * deltaTime);
            m_GripValue = Mathf.Lerp(m_GripValue, grip, k);
            m_TriggerValue = Mathf.Lerp(m_TriggerValue, trigger, k);
            m_Hold = Mathf.Lerp(m_Hold, holding ? 1f : 0f, k);
            if (m_Rest == null)
                Awake();

            for (var finger = 0; finger < 5; finger++)
            {
                var thumb = finger == 4;
                var amount = finger == 0 ? Mathf.Max(m_TriggerValue, m_GripValue * 0.25f) : m_GripValue;
                var closed = thumb ? k_ThumbFist : k_Fist;
                var cup = thumb ? k_ThumbCup : k_Cup;
                for (var joint = 0; joint < 3; joint++)
                {
                    var index = finger * 3 + joint;
                    if (index >= m_Joints.Length || m_Joints[index] == null)
                        continue;
                    var bend = Mathf.Lerp(closed[joint] * amount, cup[joint], m_Hold);
                    // Holding a ball: fingers spread slightly away from the middle finger.
                    var spread = joint == 0 && !thumb ? (finger - 1.5f) * 6f * m_Hold : 0f;
                    m_Joints[index].localRotation = m_Rest[index] * Quaternion.Euler(bend, spread, 0f);
                }
            }
        }
    }
}
