using System;
using System.Collections.Generic;
using BasketArcade.Basketball;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Hoop
{
    /// <summary>
    /// Counts a basket when a released ball's centre crosses the rim plane going down, inside the ring.
    /// Works from rigidbody positions every physics step, so it needs no trigger colliders or layers.
    /// Each throw (<see cref="Ball.ShotId"/>) can score only once.
    /// </summary>
    public sealed class HoopScoreDetector : MonoBehaviour, IThrowAssistTarget
    {
        [SerializeField] BasketballPool m_Pool;
        [Tooltip("Rim centre. Its position is the hoop centre and world up is the hoop axis.")]
        [SerializeField] Transform m_Rim;
        [Tooltip("Rim ring radius to the tube centre (metres).")]
        [SerializeField, Range(0.1f, 0.5f)] float m_RingRadius = 0.235f;
        [Tooltip("Throws released at least this far (horizontally) from the hoop are worth 3 points.")]
        [SerializeField, Range(1f, 10f)] float m_ThreePointDistance = 3.5f;

        readonly Dictionary<Ball, Vector3> m_Previous = new Dictionary<Ball, Vector3>();
        readonly Dictionary<Ball, int> m_CountedShot = new Dictionary<Ball, int>();
        readonly List<Ball> m_Scratch = new List<Ball>();

        public float ThreePointDistance => m_ThreePointDistance;
        public Transform Rim => m_Rim;

        /// <summary>Raised once per basket with the points it is worth (2 or 3).</summary>
        public event Action<Ball, int> Scored;

        public bool HasScored(Ball ball) => m_CountedShot.TryGetValue(ball, out var shot) && shot == ball.ShotId;

        [Tooltip("Height above the rim centre the throw assist aims at (metres).")]
        [SerializeField, Range(0f, 0.3f)] float m_AimHeight = 0.05f;

        [Tooltip("Share of the ball's rebound speed (away from the rim) removed after a rim hit. 0.33 = a third less bouncy. " +
                 "Done here because the ball's physics material uses the Maximum bounce combine, so a rim material cannot lower it.")]
        [SerializeField, Range(0f, 0.9f)] float m_RimReboundReduction = 0.33f;

        HoopMover m_Mover;
        bool m_MoverSearched;
        bool m_Subscribed;

        void OnEnable() => ThrowAssist.Register(this);

        void OnDisable() => ThrowAssist.Unregister(this);

        void Start()
        {
            if (m_Pool == null)
                return;
            m_Pool.Initialize();
            foreach (var ball in m_Pool.All)
            {
                ball.Impacted += OnBallImpacted;
                ball.Released += OnBallReleased;
            }
            m_Subscribed = true;
        }

        void OnDestroy()
        {
            if (!m_Subscribed || m_Pool == null)
                return;
            foreach (var ball in m_Pool.All)
            {
                if (ball == null)
                    continue;
                ball.Impacted -= OnBallImpacted;
                ball.Released -= OnBallReleased;
            }
        }

        /// <summary>Softens rim rebounds so near misses lose energy and drop in more often.</summary>
        void OnBallImpacted(Ball ball, Collision collision, float speed)
        {
            if (m_Rim == null || m_RimReboundReduction <= 0f || collision.collider == null || collision.contactCount == 0)
                return;
            if (!collision.collider.transform.IsChildOf(m_Rim))
                return;

            var body = ball.Body;
            if (body.isKinematic)
                return;
            var away = body.worldCenterOfMass - collision.GetContact(0).point;
            if (away.sqrMagnitude < 1e-8f)
                return;
            away.Normalize();
            var velocity = body.linearVelocity;
            var rebound = Vector3.Dot(velocity, away);
            if (rebound > 0f)
                body.linearVelocity = velocity - away * (rebound * m_RimReboundReduction);
        }

        /// <summary>Throw assist aim point, predicted ahead when the hoop is moving.</summary>
        public Vector3 AimPoint(float secondsAhead) => CentrePoint(secondsAhead) + Vector3.up * m_AimHeight;

        /// <summary>Exact ring centre, predicted ahead when the hoop is moving (God Mode aims here).</summary>
        public Vector3 CentrePoint(float secondsAhead)
        {
            if (m_Rim == null)
                return transform.position;
            if (!m_MoverSearched)
            {
                m_Mover = GetComponentInParent<HoopMover>();
                m_MoverSearched = true;
            }
            var point = m_Rim.position;
            if (m_Mover != null && secondsAhead > 0f)
                point += m_Mover.PredictOffset(secondsAhead);
            return point;
        }

        // ---------- God Mode: a perfect shot can't touch the hoop ----------

        sealed class GodShot
        {
            public int shotId;
            public float expires;
            public bool wasAbove;
        }

        const float GodShotSeconds = 3f;
        readonly Dictionary<Ball, GodShot> m_GodShots = new Dictionary<Ball, GodShot>();
        readonly List<Ball> m_GodScratch = new List<Ball>();
        Collider[] m_HoopColliders;

        /// <summary>Every collider of the hoop (board, frame, arm, pole, bracket, rim): the rim's parent and below.</summary>
        Collider[] HoopColliders
        {
            get
            {
                if (m_HoopColliders == null && m_Rim != null)
                    m_HoopColliders = (m_Rim.parent != null ? m_Rim.parent : m_Rim).GetComponentsInChildren<Collider>(true);
                return m_HoopColliders ?? System.Array.Empty<Collider>();
            }
        }

        /// <summary>True while a God Mode shot from this ball passes through the hoop without touching it.</summary>
        public bool IsGodShotActive(Ball ball) => ball != null && m_GodShots.ContainsKey(ball);

        void OnBallReleased(Ball ball, ReleaseResult release)
        {
            if (release.wasGodMode)
            {
                SetHoopCollision(ball, false);
                m_GodShots[ball] = new GodShot { shotId = ball.ShotId, expires = Time.time + GodShotSeconds };
            }
            else if (m_GodShots.ContainsKey(ball))
            {
                EndGodShot(ball);
            }
        }

        void SetHoopCollision(Ball ball, bool collide)
        {
            var ballCollider = ball.Collider;
            if (ballCollider == null)
                return;
            foreach (var hoopCollider in HoopColliders)
            {
                if (hoopCollider != null && !hoopCollider.isTrigger)
                    Physics.IgnoreCollision(ballCollider, hoopCollider, !collide);
            }
        }

        void EndGodShot(Ball ball)
        {
            if (ball != null)
                SetHoopCollision(ball, true);
            m_GodShots.Remove(ball);
        }

        /// <summary>Gives the hoop back its collisions once the ball has dropped below the rim, is caught, or 3 s pass.</summary>
        void UpdateGodShots(float rimY)
        {
            if (m_GodShots.Count == 0)
                return;
            m_GodScratch.Clear();
            foreach (var pair in m_GodShots)
            {
                var ball = pair.Key;
                var shot = pair.Value;
                if (ball == null || ball.State != BasketballState.Free || ball.ShotId != shot.shotId || Time.time > shot.expires)
                {
                    m_GodScratch.Add(ball);
                    continue;
                }
                var y = ball.Body.position.y;
                var clearance = ball.Collider.radius + 0.12f;
                if (y > rimY + 0.05f)
                    shot.wasAbove = true;
                else if (shot.wasAbove && y < rimY - clearance)
                    m_GodScratch.Add(ball);
            }
            foreach (var ball in m_GodScratch)
                EndGodShot(ball);
        }

        void FixedUpdate()
        {
            if (m_Pool == null || m_Rim == null)
                return;

            var centre = m_Rim.position;
            UpdateGodShots(centre.y);
            m_Pool.GetInUse(m_Scratch);
            foreach (var ball in m_Scratch)
            {
                var position = ball.Body.position;
                if (ball.State != BasketballState.Free)
                {
                    m_Previous.Remove(ball);
                    continue;
                }

                if (m_Previous.TryGetValue(ball, out var previous) &&
                    previous.y > centre.y && position.y <= centre.y && ball.Body.linearVelocity.y < 0f &&
                    !HasScored(ball))
                {
                    var t = (previous.y - centre.y) / Mathf.Max(1e-5f, previous.y - position.y);
                    var crossing = Vector3.Lerp(previous, position, t);
                    var offset = new Vector2(crossing.x - centre.x, crossing.z - centre.z).magnitude;
                    // Forgiving: any crossing inside the full ring radius counts (a ball that far out is
                    // already resting on the rim and almost always drops in).
                    if (offset < m_RingRadius)
                        Count(ball);
                }

                m_Previous[ball] = position;
            }
        }

        [Tooltip("Corner threes: releases at least this far to the side of the rim centre (along the baseline) are worth " +
                 "3 points even inside the arc, like the straight corner lines 0.9 m from the sideline. 0 = no corners.")]
        [SerializeField, Range(0f, 10f)] float m_CornerThreeOffset;

        void Count(Ball ball)
        {
            m_CountedShot[ball] = ball.ShotId;
            var release = ball.LastReleasePosition;
            var centre = m_Rim.position;
            var delta = release - centre;
            var distance = new Vector2(delta.x, delta.z).magnitude;
            var side = Vector3.ProjectOnPlane(m_Rim.right, Vector3.up).normalized;
            var lateral = Mathf.Abs(Vector3.Dot(delta, side));
            Scored?.Invoke(ball, IsThreePoint(distance, lateral, m_ThreePointDistance, m_CornerThreeOffset) ? 3 : 2);
        }

        /// <summary>
        /// The 3-point rule: released outside the arc, or (with corner lines) further to the side than the corner lines.
        /// </summary>
        public static bool IsThreePoint(float distance, float lateral, float arcRadius, float cornerOffset) =>
            distance >= arcRadius || (cornerOffset > 0f && Mathf.Abs(lateral) >= cornerOffset);
    }
}
