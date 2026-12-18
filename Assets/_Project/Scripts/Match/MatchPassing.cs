using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Match
{
    /// <summary>
    /// Passing to teammates, as pure maths so it is unit-tested. A throw roughly toward a teammate (not at the hoop)
    /// is helped to their hands; the quick pass picks the teammate you are looking at.
    /// </summary>
    public static class MatchPassing
    {
        /// <summary>A throw within this angle of a teammate is helped to them (degrees).</summary>
        public const float AssistCone = 25f;
        /// <summary>The quick pass goes to the teammate within this angle of where you look (degrees).</summary>
        public const float LookCone = 35f;
        public const float MinDistance = 1.2f;
        public const float MaxDistance = 15f;
        /// <summary>Slower throws are drops, not passes (m/s, along the floor).</summary>
        public const float MinSpeed = 1.5f;
        /// <summary>A teammate with no opponent this close is open and calls for the ball (metres).</summary>
        public const float OpenDistance = 2f;

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// The teammate in <paramref name="mates"/> closest to <paramref name="direction"/> within <paramref name="cone"/>
        /// degrees and in passing range, or -1. All on the floor plane.
        /// </summary>
        public static int PickInCone(Vector3 from, Vector3 direction, IReadOnlyList<Vector3> mates, float cone)
        {
            var dir = Flat(direction);
            if (dir.sqrMagnitude < 1e-4f || mates == null)
                return -1;
            var best = -1;
            var bestAngle = float.MaxValue;
            for (var i = 0; i < mates.Count; i++)
            {
                var to = Flat(mates[i] - from);
                var distance = to.magnitude;
                if (distance < MinDistance || distance > MaxDistance)
                    continue;
                var angle = Vector3.Angle(dir, to);
                // Nearer teammates win when two are nearly in line (1 m counts like 1°).
                var score = angle + distance;
                if (angle <= cone && score < bestAngle)
                {
                    bestAngle = score;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Flight time of a pass over <paramref name="distance"/> metres: quick and flat, a little lob when far.</summary>
        public static float FlightTime(float distance) => Mathf.Clamp(distance / 9f + 0.15f, 0.3f, 1.25f);

        /// <summary>The launch velocity that lands the ball at <paramref name="target"/> after <see cref="FlightTime"/>.</summary>
        public static Vector3 Velocity(Vector3 from, Vector3 target, Vector3 gravity, out float time)
        {
            time = FlightTime(Vector3.Distance(from, target));
            return (target - from) / time - 0.5f * gravity * time;
        }

        /// <summary>
        /// True when no opponent stands within <paramref name="width"/> metres of the floor line from the passer to the
        /// receiver. The first 0.4 m and the last 0.3 m are not checked, so a defender right on the passer or tight
        /// beside the receiver does not count as blocking the lane.
        /// </summary>
        public static bool LaneOpen(Vector3 from, Vector3 to, IReadOnlyList<Vector3> opponents, float width = 0.8f)
        {
            var a = Flat(from);
            var b = Flat(to);
            var ab = b - a;
            var length = ab.magnitude;
            if (length < 1e-3f || opponents == null)
                return true;
            var dir = ab / length;
            foreach (var o in opponents)
            {
                var p = Flat(o) - a;
                var along = Vector3.Dot(p, dir);
                if (along < 0.4f || along > length - 0.3f)
                    continue;
                if ((p - dir * along).magnitude < width)
                    return false;
            }
            return true;
        }

        /// <summary>A teammate calls for the ball when no opponent is within <see cref="OpenDistance"/>.</summary>
        public static bool IsOpen(float nearestOpponent) => nearestOpponent > OpenDistance;

        /// <summary>
        /// The bot with the ball passes to the player who called for it, unless it is right under the hoop (layup), the
        /// player is too close or too far, or a defender is in the lane.
        /// </summary>
        public static bool ShouldPassToCaller(bool calling, float holderToRim, float holderToCaller, bool laneOpen) =>
            calling && laneOpen && holderToRim >= 1.7f && holderToCaller >= MinDistance && holderToCaller <= MaxDistance;

        /// <summary>A pass is a throw that is fast enough along the floor.</summary>
        public static bool IsPassSpeed(Vector3 velocity) => Flat(velocity).magnitude >= MinSpeed;
    }
}
