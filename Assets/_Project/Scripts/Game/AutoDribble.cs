using System.Collections.Generic;
using BasketArcade.Basketball;
using BasketArcade.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Game
{
    /// <summary>The dribble motion, as pure maths so it is unit-tested (players and bots use the same rules).</summary>
    public static class DribbleMath
    {
        /// <summary>Moving slower than this (m/s) does not dribble.</summary>
        public const float MinSpeed = 0.3f;

        /// <summary>Bounces per second for a walking speed: a slow walk ~1.2, a sprint ~2.2.</summary>
        public static float Frequency(float speed) => Mathf.Clamp(0.9f + 0.45f * speed, 1.1f, 2.2f);

        /// <summary>
        /// Height of the ball centre for a dribble phase (0 = in the hand, 0.5 = on the floor, 1 = back in the hand).
        /// Sharp at the floor like a real bounce, soft at the top where the hand catches it.
        /// </summary>
        public static float Height(float phase, float handHeight, float floor, float radius)
        {
            var u = Mathf.Abs(2f * Mathf.Repeat(phase, 1f) - 1f); // 1 at the hand, 0 at the floor
            var bottom = floor + radius;
            var top = Mathf.Max(bottom, handHeight);
            return bottom + (top - bottom) * (1f - (1f - u) * (1f - u));
        }

        /// <summary>Where the ball is beside and ahead of the hand: forward along the run, a little outside.</summary>
        public static Vector3 Lead(Vector3 hand, Vector3 velocity, Vector3 outward)
        {
            var flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
            var ahead = flat.sqrMagnitude > 1e-4f ? flat.normalized * Mathf.Clamp(flat.magnitude * 0.12f, 0.12f, 0.35f) : Vector3.zero;
            return hand + ahead + Vector3.ProjectOnPlane(outward, Vector3.up).normalized * 0.08f;
        }

        /// <summary>True when the player should be dribbling.</summary>
        public static bool ShouldDribble(bool enabled, bool heldInOneHand, float speed, float handHeight, float headHeight) =>
            enabled && heldInOneHand && speed > MinSpeed && handHeight < headHeight - 0.25f;
    }

    /// <summary>The auto-dribble setting, saved on this machine. On by default.</summary>
    public static class AutoDribbleSetting
    {
        public const string Key = "BasketArcade.AutoDribble";
        static bool? s_Enabled;

        public static bool Enabled
        {
            get
            {
                if (s_Enabled == null)
                {
                    try { s_Enabled = PlayerPrefs.GetInt(Key, 1) != 0; } catch { s_Enabled = true; }
                }
                return s_Enabled.Value;
            }
            set
            {
                s_Enabled = value;
                try { PlayerPrefs.SetInt(Key, value ? 1 : 0); } catch { }
            }
        }
    }

    /// <summary>
    /// Auto dribble: walk while holding the ball low in one hand and it bounces on the floor beside and ahead of the
    /// hand, in rhythm with your speed, with a bounce sound and a haptic tick at each catch. Stop, raise the hand above
    /// your shoulder or throw, and it is back in the hand at once. Only the ball's look moves: the real ball stays in
    /// the hand, so it can never be lost. G toggles it on the keyboard.
    /// </summary>
    public sealed class AutoDribble : MonoBehaviour
    {
        [SerializeField] BasketballPool m_Pool;
        [SerializeField] Transform m_Head;
        [SerializeField] AudioClip m_BounceClip;
        [SerializeField] AudioClip[] m_BounceClips = new AudioClip[0];
        [SerializeField] float m_Floor;

        readonly List<Ball> m_Scratch = new List<Ball>();
        readonly Dictionary<Ball, Transform> m_Visuals = new Dictionary<Ball, Transform>();
        InputAction m_Toggle;
        Vector3 m_LastHead;
        Vector3 m_Velocity;
        float m_Phase;
        float m_Blend;
        Ball m_Dribbling;

        /// <summary>True while a ball is bouncing.</summary>
        public bool IsDribbling => m_Dribbling != null && m_Blend > 0.5f;

        void Awake()
        {
            m_Toggle = new InputAction("Toggle Auto Dribble", InputActionType.Button, "<Keyboard>/g");
            m_Toggle.performed += _ => AutoDribbleSetting.Enabled = !AutoDribbleSetting.Enabled;
        }

        void OnEnable() => m_Toggle.Enable();
        void OnDisable() => m_Toggle.Disable();
        void OnDestroy() => m_Toggle?.Dispose();

        void Start()
        {
            if (m_Head == null && Camera.main != null)
                m_Head = Camera.main.transform;
            if (m_Head != null)
                m_LastHead = m_Head.position;
        }

        Transform Visual(Ball ball)
        {
            if (!m_Visuals.TryGetValue(ball, out var visual))
            {
                visual = ball.transform.Find("Visual");
                m_Visuals[ball] = visual;
            }
            return visual;
        }

        void LateUpdate()
        {
            if (m_Pool == null || m_Head == null || Time.deltaTime <= 0f)
                return;
            var head = m_Head.position;
            var raw = (head - m_LastHead) / Time.deltaTime;
            m_LastHead = head;
            m_Velocity = Vector3.Lerp(m_Velocity, Vector3.ProjectOnPlane(raw, Vector3.up), 1f - Mathf.Exp(-8f * Time.deltaTime));
            var speed = m_Velocity.magnitude;

            // The one ball held in one hand, if any.
            Ball held = null;
            var heldCount = 0;
            m_Pool.GetInUse(m_Scratch);
            foreach (var ball in m_Scratch)
            {
                if (ball.State == BasketballState.Held)
                {
                    held = ball;
                    heldCount++;
                }
            }
            var grab = held != null ? held.GetComponent<BasketballGrabInteractable>() : null;
            var oneHand = heldCount == 1 && grab != null && grab.interactorsSelecting.Count == 1;
            var want = held != null && DribbleMath.ShouldDribble(AutoDribbleSetting.Enabled, oneHand, speed,
                held.transform.position.y, head.y);

            if (m_Dribbling != null && m_Dribbling != held)
                Snap(m_Dribbling);
            if (held == null)
            {
                m_Dribbling = null;
                return;
            }
            m_Dribbling = held;
            m_Blend = Mathf.MoveTowards(m_Blend, want ? 1f : 0f, Time.deltaTime * (want ? 3f : 8f));
            if (m_Blend <= 0f)
            {
                Snap(held);
                m_Phase = 0f;
                return;
            }

            var previous = m_Phase;
            m_Phase += DribbleMath.Frequency(speed) * Time.deltaTime;
            if (previous < 0.5f && m_Phase >= 0.5f)
                Bounce(held);
            if (m_Phase >= 1f)
            {
                m_Phase -= 1f;
                Tick(grab);
            }

            var visual = Visual(held);
            if (visual == null)
                return;
            var hand = held.transform.position;
            var outward = held.transform.position - head;
            var lead = DribbleMath.Lead(hand, m_Velocity, outward);
            var radius = held.Collider != null ? held.Collider.radius : 0.12f;
            var target = new Vector3(lead.x, DribbleMath.Height(m_Phase, hand.y, m_Floor, radius), lead.z);
            visual.position = Vector3.Lerp(hand, target, m_Blend);
            visual.Rotate(Vector3.right, speed * 400f * Time.deltaTime, Space.Self);
        }

        void Snap(Ball ball)
        {
            var visual = ball != null ? Visual(ball) : null;
            if (visual != null)
                visual.localPosition = Vector3.zero;
        }

        void Bounce(Ball ball)
        {
            var visual = Visual(ball);
            BounceSound.Play(m_BounceClips, m_BounceClip, visual != null ? visual.position : ball.transform.position, 0.6f * m_Blend);
        }

        static void Tick(BasketballGrabInteractable grab)
        {
            if (grab == null || grab.interactorsSelecting.Count == 0)
                return;
            var interactor = grab.interactorsSelecting[0] as Component;
            var haptics = interactor != null ? interactor.GetComponentInParent<HapticImpulsePlayer>() : null;
            if (haptics != null)
                haptics.SendHapticImpulse(0.25f, 0.03f);
        }
    }
}
