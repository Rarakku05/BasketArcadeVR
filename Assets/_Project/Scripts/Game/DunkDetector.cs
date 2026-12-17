using System;
using System.Collections;
using System.Collections.Generic;
using BasketArcade.Basketball;
using BasketArcade.Hoop;
using BasketArcade.Player;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Game
{
    /// <summary>The dunk rules, as pure maths so they are unit-tested.</summary>
    public static class DunkRules
    {
        /// <summary>The held ball has to come down through this height above the rim centre (metres).</summary>
        public const float SlamHeight = 0.08f;
        /// <summary>A throw released moving down at most this far above the rim is a dunk too (metres).</summary>
        public const float ReleaseWindow = 0.45f;
        /// <summary>Extra horizontal room around the ring for a dunk (metres).</summary>
        public const float Reach = 0.12f;
        /// <summary>Speed the ball is slammed down through the ring with (m/s).</summary>
        public const float SlamSpeed = 5f;

        static float Horizontal(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>A held ball pushed down through the slam height over the ring.</summary>
        public static bool IsHeldSlam(Vector3 previous, Vector3 current, Vector3 rim, float ringRadius) =>
            previous.y > rim.y + SlamHeight && current.y <= rim.y + SlamHeight && current.y > rim.y - 0.3f &&
            Horizontal(current, rim) < ringRadius + Reach;

        /// <summary>A ball let go just above the ring, not moving up: a dunk when it goes in.</summary>
        public static bool IsDunkRelease(Vector3 position, Vector3 velocity, Vector3 rim, float ringRadius) =>
            position.y >= rim.y - 0.05f && position.y <= rim.y + ReleaseWindow && velocity.y <= 0.5f &&
            Horizontal(position, rim) < ringRadius + Reach;
    }

    /// <summary>
    /// Dunks: jump up and push the ball down through the ring (or let go of it moving down right above the ring).
    /// The ball is slammed through, scores 2 like any basket and is flagged as a DUNK for the show: the rim bends and
    /// springs back, the backboard shakes, a strong haptic hits both hands and the player hangs on the rim for a moment.
    /// </summary>
    public sealed class DunkDetector : MonoBehaviour
    {
        [SerializeField] BasketballPool m_Pool;
        [SerializeField] HoopScoreDetector[] m_Hoops = Array.Empty<HoopScoreDetector>();
        [SerializeField, Range(0.1f, 0.5f)] float m_RingRadius = 0.235f;
        [SerializeField] AudioClip m_SlamClip;
        [Tooltip("The player's jump: after a held slam the player hangs on the rim for a moment.")]
        [SerializeField] XR.PlayerJump m_Jump;
        [SerializeField, Range(0f, 1.5f)] float m_HangTime = 0.6f;

        readonly Dictionary<Ball, Vector3> m_Previous = new Dictionary<Ball, Vector3>();
        readonly Dictionary<Ball, int> m_DunkShots = new Dictionary<Ball, int>();
        readonly List<Ball> m_Scratch = new List<Ball>();
        readonly Dictionary<Transform, Coroutine> m_Bends = new Dictionary<Transform, Coroutine>();
        bool m_Subscribed;

        /// <summary>A held ball was slammed down through a ring.</summary>
        public event Action<Ball, HoopScoreDetector> Slammed;

        /// <summary>True when the ball's current shot is a dunk.</summary>
        public bool IsDunk(Ball ball) => ball != null && m_DunkShots.TryGetValue(ball, out var shot) && shot == ball.ShotId;

        void Start()
        {
            if (m_Pool == null)
                return;
            if (m_Jump == null)
                m_Jump = FindFirstObjectByType<XR.PlayerJump>();
            m_Pool.Initialize();
            foreach (var ball in m_Pool.All)
                ball.Released += OnReleased;
            m_Subscribed = true;
        }

        void OnDestroy()
        {
            if (!m_Subscribed || m_Pool == null)
                return;
            foreach (var ball in m_Pool.All)
            {
                if (ball != null)
                    ball.Released -= OnReleased;
            }
        }

        void OnReleased(Ball ball, ReleaseResult release)
        {
            if (IsDunk(ball))
                return;
            foreach (var hoop in m_Hoops)
            {
                if (hoop != null && hoop.Rim != null &&
                    DunkRules.IsDunkRelease(ball.LastReleasePosition, release.linearVelocity, hoop.Rim.position, m_RingRadius))
                {
                    m_DunkShots[ball] = ball.ShotId;
                    return;
                }
            }
        }

        void FixedUpdate()
        {
            if (m_Pool == null)
                return;
            m_Pool.GetInUse(m_Scratch);
            foreach (var ball in m_Scratch)
            {
                if (ball.State != BasketballState.Held)
                {
                    m_Previous.Remove(ball);
                    continue;
                }
                var position = ball.transform.position;
                if (m_Previous.TryGetValue(ball, out var previous))
                {
                    foreach (var hoop in m_Hoops)
                    {
                        if (hoop == null || hoop.Rim == null)
                            continue;
                        var rim = hoop.Rim.position;
                        if (DunkRules.IsHeldSlam(previous, position, rim, m_RingRadius) && Slam(ball, hoop, rim))
                            break;
                    }
                }
                m_Previous[ball] = position;
            }
        }

        bool Slam(Ball ball, HoopScoreDetector hoop, Vector3 rim)
        {
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            if (grab == null)
                return false;
            // Centre the ball over the ring so it goes cleanly through, then drive it down.
            var over = new Vector3(rim.x, Mathf.Max(ball.transform.position.y, rim.y + DunkRules.SlamHeight), rim.z);
            ball.transform.position = over;
            ball.Body.position = over;
            var release = new ReleaseResult(Vector3.down * DunkRules.SlamSpeed, ball.Body.angularVelocity, DunkRules.SlamSpeed,
                false, false, true, true, ThrowAssistSetting.IsGodMode);
            if (!grab.ReleaseWith(release))
                return false;
            m_Previous.Remove(ball);
            // ShotId goes up by one when the release is applied.
            m_DunkShots[ball] = ball.ShotId + 1;
            if (m_SlamClip != null)
                AudioSource.PlayClipAtPoint(m_SlamClip, rim, 1f);
            // Hang on the rim like a real dunk, then drop.
            if (m_Jump != null)
                m_Jump.HangOnRim(m_HangTime);
            Slammed?.Invoke(ball, hoop);
            return true;
        }

        /// <summary>The rim bends down toward the dunker and springs back; the backboard shakes.</summary>
        public void PlayImpact(HoopScoreDetector hoop, Vector3 from)
        {
            if (hoop == null || hoop.Rim == null)
                return;
            var rim = hoop.Rim;
            if (m_Bends.TryGetValue(rim, out var running) && running != null)
                StopCoroutine(running);
            m_Bends[rim] = StartCoroutine(Bend(rim, FindBoard(rim), from));
        }

        /// <summary>The backboard next to the rim (a sibling named Backboard or Glass), never the hoop root that moves.</summary>
        static Transform FindBoard(Transform rim)
        {
            if (rim.parent == null)
                return null;
            foreach (Transform sibling in rim.parent)
            {
                if (sibling != rim && (sibling.name.Contains("Backboard") || sibling.name.Contains("Glass")))
                    return sibling;
            }
            return null;
        }

        static IEnumerator Bend(Transform rim, Transform board, Vector3 from)
        {
            var rimRest = rim.localRotation;
            var boardRest = board != null ? board.localPosition : Vector3.zero;
            // Bend around the horizontal axis across the dunker's approach.
            var toward = Vector3.ProjectOnPlane(from - rim.position, Vector3.up);
            var axisWorld = toward.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, toward.normalized) : rim.right;
            var axis = rim.parent != null ? rim.parent.InverseTransformDirection(axisWorld) : axisWorld;
            const float duration = 0.9f;
            for (var t = 0f; t < duration; t += Time.deltaTime)
            {
                // A damped spring: 9° down, then wobbles back to rest.
                var angle = -9f * Mathf.Exp(-t * 6f) * Mathf.Cos(t * 26f);
                rim.localRotation = Quaternion.AngleAxis(angle, axis) * rimRest;
                if (board != null)
                    board.localPosition = boardRest + new Vector3(Mathf.Sin(t * 70f), Mathf.Sin(t * 53f), 0f) * (0.012f * Mathf.Exp(-t * 8f));
                yield return null;
            }
            rim.localRotation = rimRest;
            if (board != null)
                board.localPosition = boardRest;
        }
    }
}
