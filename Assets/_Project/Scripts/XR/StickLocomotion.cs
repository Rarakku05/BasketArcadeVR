using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BasketArcade.XR
{
    /// <summary>
    /// Pure locomotion maths (no Unity objects), so the rules are unit-tested.
    /// Positions are on the floor plane: x = world X, y = world Z.
    /// </summary>
    public static class LocomotionMath
    {
        /// <summary>Applies a radial deadzone and rescales the rest to 0-1 so movement starts smoothly.</summary>
        public static Vector2 ApplyDeadzone(Vector2 stick, float deadzone)
        {
            var magnitude = stick.magnitude;
            if (magnitude <= deadzone || magnitude < 1e-5f)
                return Vector2.zero;
            var scaled = Mathf.Clamp01((magnitude - deadzone) / Mathf.Max(1e-5f, 1f - deadzone));
            return stick / magnitude * scaled;
        }

        /// <summary>Stick input turned into a floor-plane direction relative to where the head looks (yaw only).</summary>
        public static Vector2 HeadRelative(Vector2 stick, float headYawDegrees)
        {
            var radians = headYawDegrees * Mathf.Deg2Rad;
            var forward = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            var right = new Vector2(Mathf.Cos(radians), -Mathf.Sin(radians));
            return forward * stick.y + right * stick.x;
        }

        /// <summary>
        /// Where the head may go when it tries to move by <paramref name="delta"/> from <paramref name="from"/>:
        /// it stays inside <paramref name="bounds"/> and out of every obstacle, sliding along edges.
        /// Only movement deeper into a blocked area is stopped, so a player who leans into one is never pushed.
        /// </summary>
        public static Vector2 Constrain(Vector2 from, Vector2 delta, Rect bounds, IReadOnlyList<Rect> obstacles)
        {
            var to = from + delta;

            if (delta.x < 0f && to.x < bounds.xMin) to.x = Mathf.Min(from.x, bounds.xMin);
            if (delta.x > 0f && to.x > bounds.xMax) to.x = Mathf.Max(from.x, bounds.xMax);
            if (delta.y < 0f && to.y < bounds.yMin) to.y = Mathf.Min(from.y, bounds.yMin);
            if (delta.y > 0f && to.y > bounds.yMax) to.y = Mathf.Max(from.y, bounds.yMax);

            if (obstacles == null)
                return to;
            foreach (var obstacle in obstacles)
            {
                if (!obstacle.Contains(to) || obstacle.Contains(from))
                    continue;
                // Slide: keep whichever single axis of the move stays outside the obstacle.
                var alongX = new Vector2(to.x, from.y);
                var alongY = new Vector2(from.x, to.y);
                if (!obstacle.Contains(alongX))
                    to = alongX;
                else if (!obstacle.Contains(alongY))
                    to = alongY;
                else
                    to = from;
            }
            return to;
        }

        /// <summary>Snap turn direction for a stick value: -1 / +1 once per flick, 0 otherwise. Horizontal only.</summary>
        public static int SnapTurn(Vector2 stick, float threshold, ref bool armed)
        {
            var x = Mathf.Abs(stick.x);
            if (armed && x >= threshold && x > Mathf.Abs(stick.y) * 1.5f)
            {
                armed = false;
                return stick.x > 0f ? 1 : -1;
            }
            if (x < threshold * 0.5f)
                armed = true;
            return 0;
        }
    }

    /// <summary>
    /// Smooth head-relative walking on the left thumbstick (WASD in the Editor with a headset on) and 45° snap turns
    /// on the right thumbstick (left / right only; up / down stays the throw sensitivity). Moves the XR Origin and keeps
    /// the player's head inside the room and out of the ball rack and the hoop.
    /// </summary>
    public sealed class StickLocomotion : MonoBehaviour
    {
        [SerializeField] XROrigin m_Origin;
        [SerializeField, Range(0.5f, 5f)] float m_Speed = 2f;
        [SerializeField, Range(0f, 0.5f)] float m_Deadzone = 0.15f;
        [SerializeField, Range(0f, 90f)] float m_SnapAngle = 45f;
        [SerializeField, Range(0.5f, 0.95f)] float m_SnapThreshold = 0.75f;
        [Tooltip("Floor area the head may walk in (x = world X, y = world Z): the room's walls less a margin, " +
                 "and stopping in front of the hoop.")]
        [SerializeField] Rect m_Bounds = Rect.MinMaxRect(-4.65f, -2.65f, 4.65f, 2.2f);
        [Tooltip("Floor areas the head can't walk into (the ball rack and its pedestal, with a margin).")]
        [SerializeField] Rect[] m_Obstacles = { Rect.MinMaxRect(-0.95f, 0.15f, 0.95f, 0.85f) };

        InputAction m_Move, m_KeyboardMove, m_Turn;
        bool m_TurnArmed = true;

        public Rect Bounds => m_Bounds;

        void Awake()
        {
            if (m_Origin == null)
                m_Origin = GetComponent<XROrigin>();

            m_Move = new InputAction("Move", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
            m_KeyboardMove = new InputAction("Move (keyboard)", InputActionType.Value);
            m_KeyboardMove.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            m_Turn = new InputAction("Snap Turn", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}");
        }

        void OnEnable()
        {
            m_Move.Enable();
            m_KeyboardMove.Enable();
            m_Turn.Enable();
        }

        void OnDisable()
        {
            m_Move.Disable();
            m_KeyboardMove.Disable();
            m_Turn.Disable();
        }

        void OnDestroy()
        {
            m_Move?.Dispose();
            m_KeyboardMove?.Dispose();
            m_Turn?.Dispose();
        }

        void Update()
        {
            if (m_Origin == null || m_Origin.Camera == null)
                return;

            var stick = m_Move.ReadValue<Vector2>();
            // Without a headset the XR Device Simulator already uses WASD, so the keyboard only walks with one on.
            if (stick.sqrMagnitude < 1e-4f && DeviceSimulatorBootstrap.IsHeadsetRunning())
                stick = m_KeyboardMove.ReadValue<Vector2>();
            Walk(stick, Time.deltaTime);

            var turn = LocomotionMath.SnapTurn(m_Turn.ReadValue<Vector2>(), m_SnapThreshold, ref m_TurnArmed);
            if (turn != 0)
                m_Origin.RotateAroundCameraUsingOriginUp(turn * m_SnapAngle);
        }

        /// <summary>Moves the rig for one frame of stick input. Public for tests.</summary>
        public void Walk(Vector2 stick, float deltaTime)
        {
            var input = LocomotionMath.ApplyDeadzone(stick, m_Deadzone);
            if (input == Vector2.zero || deltaTime <= 0f)
                return;

            var head = m_Origin.Camera.transform;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.ProjectOnPlane(head.up, Vector3.up); // looking straight down
            var yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            var delta = LocomotionMath.HeadRelative(input, yaw) * (m_Speed * deltaTime);
            var from = new Vector2(head.position.x, head.position.z);
            var to = LocomotionMath.Constrain(from, delta, m_Bounds, m_Obstacles);
            var move = to - from;
            m_Origin.transform.position += new Vector3(move.x, 0f, move.y);
        }
    }
}
