using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BasketArcade.XR
{
    /// <summary>
    /// The jump arc, as pure maths so it is unit-tested: a fast take-off, a short hang near the top (gravity eased off
    /// while the body is nearly still) and a quick fall. About 1.1 m high so a player can reach over the rim and dunk.
    /// </summary>
    [Serializable]
    public struct JumpArc
    {
        public float height;
        public float gravity;
        [Tooltip("Gravity multiplier near the top of the jump (the hang).")]
        public float hangGravity;
        [Tooltip("Vertical speed below which the hang applies (m/s).")]
        public float hangSpeed;

        public static JumpArc Default => new JumpArc { height = 1.1f, gravity = 22f, hangGravity = 0.35f, hangSpeed = 1.6f };

        /// <summary>Take-off speed whose peak (hang included) is exactly <see cref="height"/>.</summary>
        public float TakeOffSpeed
        {
            get
            {
                var hangG = gravity * Mathf.Max(0.01f, hangGravity);
                var hangRise = hangSpeed * hangSpeed / (2f * hangG);
                if (height <= hangRise)
                    return Mathf.Sqrt(2f * hangG * Mathf.Max(0.01f, height));
                return Mathf.Sqrt(2f * gravity * (height - hangRise) + hangSpeed * hangSpeed);
            }
        }

        /// <summary>
        /// Advances the jump one step. <paramref name="offset"/> is the height above the take-off floor.
        /// Returns true on the step the player lands (offset back to 0).
        /// </summary>
        public bool Step(ref float offset, ref float velocity, float deltaTime)
        {
            if (deltaTime <= 0f)
                return false;
            var g = Mathf.Abs(velocity) < hangSpeed ? gravity * hangGravity : gravity;
            // Average of the start and end speed: exact for a constant pull, so the peak doesn't depend on frame rate.
            var start = velocity;
            velocity -= g * deltaTime;
            offset += (start + velocity) * 0.5f * deltaTime;
            if (offset > 0f)
                return false;
            offset = 0f;
            velocity = 0f;
            return true;
        }
    }

    /// <summary>
    /// Jump on A (right controller) or Space: lifts the XR Origin along the jump arc and lands it back on the floor.
    /// No double jumps. Raises <see cref="Jumped"/> and <see cref="Landed"/> for sounds, haptics and the dunk.
    /// </summary>
    public sealed class PlayerJump : MonoBehaviour
    {
        [SerializeField] XROrigin m_Origin;
        [SerializeField] JumpArc m_Arc = JumpArc.Default;
        [SerializeField] AudioClip m_JumpClip;
        [SerializeField] AudioClip m_LandClip;
        [SerializeField] AudioClip[] m_LandClips = new AudioClip[0];

        InputAction m_Action;
        float m_Offset, m_Velocity, m_FloorY, m_HangLeft;
        bool m_Airborne;
        AudioSource m_Audio;

        public event Action Jumped;
        /// <summary>Landing with the speed of the fall (m/s).</summary>
        public event Action<float> Landed;

        public bool IsAirborne => m_Airborne;
        /// <summary>True while hanging on the rim after a dunk.</summary>
        public bool IsHanging => m_Airborne && m_HangLeft > 0f;

        /// <summary>After a dunk: hang on the rim for <paramref name="seconds"/>, then drop from there.</summary>
        public void HangOnRim(float seconds)
        {
            if (!m_Airborne)
                return;
            m_HangLeft = Mathf.Max(m_HangLeft, seconds);
            m_Velocity = 0f;
        }
        /// <summary>Height above the floor the jump started from (metres).</summary>
        public float Height => m_Offset;
        public JumpArc Arc => m_Arc;

        void Awake()
        {
            if (m_Origin == null)
                m_Origin = GetComponent<XROrigin>();
            m_Action = new InputAction("Jump", InputActionType.Button);
            m_Action.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
            m_Action.AddBinding("<Keyboard>/space");
            m_Action.performed += _ => TryJump();
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
        }

        void OnEnable() => m_Action.Enable();
        void OnDisable() => m_Action.Disable();
        void OnDestroy() => m_Action?.Dispose();

        /// <summary>Starts a jump if on the floor. Public for tests and bots.</summary>
        public bool TryJump()
        {
            if (m_Airborne || m_Origin == null)
                return false;
            m_Airborne = true;
            m_FloorY = m_Origin.transform.position.y;
            m_Offset = 0f;
            m_Velocity = m_Arc.TakeOffSpeed;
            if (m_JumpClip != null)
                m_Audio.PlayOneShot(m_JumpClip, 0.7f);
            Jumped?.Invoke();
            return true;
        }

        void Update() => Tick(Time.deltaTime);

        /// <summary>Moves the rig one step of the jump. Public for tests.</summary>
        public void Tick(float deltaTime)
        {
            if (!m_Airborne || m_Origin == null)
                return;
            if (m_HangLeft > 0f)
            {
                m_HangLeft -= deltaTime;
                m_Velocity = 0f;
                return;
            }
            var fall = -m_Velocity;
            var landed = m_Arc.Step(ref m_Offset, ref m_Velocity, deltaTime);
            var position = m_Origin.transform.position;
            position.y = m_FloorY + m_Offset;
            m_Origin.transform.position = position;
            if (!landed)
                return;
            m_Airborne = false;
            var land = BasketArcade.Game.BounceSound.Pick(m_LandClips, m_LandClip);
            if (land != null)
                m_Audio.PlayOneShot(land, Mathf.Clamp01(fall / 6f));
            Landed?.Invoke(fall);
        }
    }
}
