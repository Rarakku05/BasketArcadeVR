using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>Something the throw assist can aim at (the hoop). Registered while it is active.</summary>
    public interface IThrowAssistTarget
    {
        /// <summary>World point the ball should pass through, <paramref name="secondsAhead"/> from now (moving hoops predict).</summary>
        Vector3 AimPoint(float secondsAhead);

        /// <summary>Exact centre of the hoop ring, <paramref name="secondsAhead"/> from now (God Mode aims here).</summary>
        Vector3 CentrePoint(float secondsAhead);
    }

    /// <summary>
    /// Pure throw-assist maths: solves the ballistic launch that drops into the hoop and blends the player's throw toward it.
    /// Throws that are slow (drops, tosses) or that point away from the hoop are left untouched.
    /// </summary>
    public static class ThrowAssist
    {
        /// <summary>Launch angles the assist chooses between (degrees above horizontal). ~52 degrees drops in nicely.</summary>
        public const float MinLaunchAngle = 45f;
        public const float MaxLaunchAngle = 62f;
        public const float DefaultLaunchAngle = 52f;

        static readonly List<IThrowAssistTarget> s_Targets = new List<IThrowAssistTarget>();

        /// <summary>The most recently registered target, or null when the scene has no hoop.</summary>
        public static IThrowAssistTarget Target => s_Targets.Count > 0 ? s_Targets[s_Targets.Count - 1] : null;

        public static void Register(IThrowAssistTarget target)
        {
            if (target != null && !s_Targets.Contains(target))
                s_Targets.Add(target);
        }

        public static void Unregister(IThrowAssistTarget target) => s_Targets.Remove(target);

        /// <summary>Half-angle of the cone used to decide which hoop a throw is meant for.</summary>
        public const float TargetConeAngle = 40f;

        /// <summary>
        /// The hoop a throw from <paramref name="from"/> is meant for: the nearest one within 40° of the throw's
        /// horizontal direction; if none, the nearest within 40° of <paramref name="fallbackDirection"/> (where the
        /// player looks); otherwise the one most in front. Null when the scene has no hoop.
        /// </summary>
        public static IThrowAssistTarget TargetFor(Vector3 from, Vector3 direction, Vector3 fallbackDirection) =>
            PickTarget(s_Targets, from, direction, fallbackDirection);

        public static IThrowAssistTarget PickTarget(IReadOnlyList<IThrowAssistTarget> targets, Vector3 from, Vector3 direction,
            Vector3 fallbackDirection)
        {
            if (targets == null || targets.Count == 0)
                return null;
            if (targets.Count == 1)
                return targets[0];
            return NearestInCone(targets, from, direction) ?? NearestInCone(targets, from, fallbackDirection)
                ?? MostInFront(targets, from, direction.sqrMagnitude > 1e-4f ? direction : fallbackDirection);
        }

        static IThrowAssistTarget NearestInCone(IReadOnlyList<IThrowAssistTarget> targets, Vector3 from, Vector3 direction)
        {
            var flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 1e-4f)
                return null;
            IThrowAssistTarget best = null;
            var bestDistance = float.MaxValue;
            foreach (var target in targets)
            {
                var to = target.CentrePoint(0f) - from;
                to.y = 0f;
                if (Vector3.Angle(flat, to) > TargetConeAngle)
                    continue;
                if (to.sqrMagnitude < bestDistance)
                {
                    bestDistance = to.sqrMagnitude;
                    best = target;
                }
            }
            return best;
        }

        static IThrowAssistTarget MostInFront(IReadOnlyList<IThrowAssistTarget> targets, Vector3 from, Vector3 direction)
        {
            var flat = new Vector3(direction.x, 0f, direction.z);
            IThrowAssistTarget best = targets[0];
            var bestAngle = float.MaxValue;
            foreach (var target in targets)
            {
                var to = target.CentrePoint(0f) - from;
                to.y = 0f;
                var angle = flat.sqrMagnitude > 1e-4f ? Vector3.Angle(flat, to) : to.magnitude;
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = target;
                }
            }
            return best;
        }

        /// <summary>
        /// Launch velocity from <paramref name="from"/> that passes through <paramref name="target"/> while falling.
        /// The angle is the preferred one clamped to a range that drops into a hoop, and raised if needed so the ball
        /// is coming down at the target. <paramref name="fixedDeltaTime"/> &gt; 0 compensates for the physics engine's
        /// step integration (which lands lower than the exact parabola by ½·g·dt·t); <paramref name="linearDamping"/>
        /// compensates for air drag.
        /// </summary>
        public static bool TrySolve(Vector3 from, Vector3 target, Vector3 gravity, float preferredAngle,
            out Vector3 velocity, out float flightTime, float fixedDeltaTime = 0f, float linearDamping = 0f)
        {
            velocity = Vector3.zero;
            flightTime = 0f;

            var g = gravity.magnitude;
            if (g < 1e-4f || !IsFinite(from) || !IsFinite(target))
                return false;
            var up = -gravity / g;

            if (!SolveExact(from, target, up, g, preferredAngle, out velocity, out flightTime))
                return false;

            if (fixedDeltaTime > 0f)
            {
                // Two passes are plenty: the correction is a few centimetres and changes the flight time very little.
                for (var pass = 0; pass < 2; pass++)
                {
                    var raised = target + up * (0.5f * g * fixedDeltaTime * flightTime);
                    if (!SolveExact(from, raised, up, g, preferredAngle, out velocity, out flightTime))
                        return false;
                }
            }

            if (linearDamping > 0f)
                velocity *= 1f + linearDamping * flightTime * 0.5f;
            return true;
        }

        static bool SolveExact(Vector3 from, Vector3 target, Vector3 up, float g, float preferredAngle,
            out Vector3 velocity, out float flightTime)
        {
            velocity = Vector3.zero;
            flightTime = 0f;

            var delta = target - from;
            var dy = Vector3.Dot(delta, up);
            var horizontal = delta - up * dy;
            var d = horizontal.magnitude;
            if (d < 0.1f)
                return false;
            var direction = horizontal / d;

            // Coming down at the target needs tan(angle) > 2·dy/d; keep a few degrees of margin.
            var descending = Mathf.Atan2(2f * dy, d) * Mathf.Rad2Deg + 4f;
            var angle = Mathf.Max(Mathf.Clamp(preferredAngle, MinLaunchAngle, MaxLaunchAngle), descending);
            if (angle >= 85f)
                return false;

            var radians = angle * Mathf.Deg2Rad;
            var cos = Mathf.Cos(radians);
            var sin = Mathf.Sin(radians);
            var denominator = 2f * cos * cos * (d * Mathf.Tan(radians) - dy);
            if (denominator <= 1e-5f)
                return false;

            var speed = Mathf.Sqrt(g * d * d / denominator);
            velocity = direction * (speed * cos) + up * (speed * sin);
            flightTime = d / (speed * cos);
            return IsFinite(velocity);
        }

        /// <summary>True when the throw's horizontal direction is within <paramref name="maxAngle"/> degrees of the target.</summary>
        public static bool IsAimedAt(Vector3 velocity, Vector3 from, Vector3 target, Vector3 gravity, float maxAngle)
        {
            var up = gravity.sqrMagnitude > 1e-8f ? -gravity.normalized : Vector3.up;
            var throwHorizontal = Vector3.ProjectOnPlane(velocity, up);
            var targetHorizontal = Vector3.ProjectOnPlane(target - from, up);
            if (throwHorizontal.sqrMagnitude < 1e-6f || targetHorizontal.sqrMagnitude < 1e-6f)
                return false;
            return Vector3.Angle(throwHorizontal, targetHorizontal) <= maxAngle;
        }

        /// <summary>Launch angle above the horizontal, in degrees.</summary>
        public static float LaunchAngle(Vector3 velocity, Vector3 gravity)
        {
            var up = gravity.sqrMagnitude > 1e-8f ? -gravity.normalized : Vector3.up;
            var vertical = Vector3.Dot(velocity, up);
            var horizontal = Vector3.ProjectOnPlane(velocity, up).magnitude;
            return Mathf.Atan2(vertical, horizontal) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Blends <paramref name="raw"/> toward the ideal launch: Lerp(raw, ideal, strength).
        /// Returns <paramref name="raw"/> unchanged when strength is 0, the throw is slower than <paramref name="minSpeed"/>,
        /// points more than <paramref name="maxHorizontalAngle"/> away from the target, or no launch reaches it.
        /// </summary>
        public static Vector3 Apply(Vector3 raw, Vector3 from, Vector3 target, Vector3 gravity, float strength,
            float minSpeed, float maxHorizontalAngle, out bool assisted, out float flightTime,
            float fixedDeltaTime = 0f, float linearDamping = 0f)
        {
            assisted = false;
            flightTime = 0f;
            strength = Mathf.Clamp01(strength);
            if (strength <= 0f || !IsFinite(raw) || raw.magnitude < minSpeed)
                return raw;
            if (!IsAimedAt(raw, from, target, gravity, maxHorizontalAngle))
                return raw;
            if (!TrySolve(from, target, gravity, LaunchAngle(raw, gravity), out var ideal, out flightTime, fixedDeltaTime, linearDamping))
                return raw;

            assisted = true;
            return Vector3.Lerp(raw, ideal, strength);
        }

        // ---------- God Mode ----------

        /// <summary>Throws slower than this are left alone in God Mode (drops, little tosses).</summary>
        public const float GodModeMinSpeed = 0.8f;

        /// <summary>
        /// God Mode launch: the velocity from <paramref name="from"/> that drops through the hoop centre on a high arc.
        /// The apex sits <c>Clamp(0.3·distance, 0.5, 1.8)</c> m above the higher of the two points, which gives a
        /// launch of roughly 58-68° and a steep entry, from any distance and any side (straight under the hoop too).
        /// <paramref name="centre"/> gives the hoop centre some seconds ahead, so a moving hoop is led.
        /// <paramref name="fixedDeltaTime"/> and <paramref name="linearDamping"/> compensate for physics stepping and drag.
        /// </summary>
        public static bool TrySolveGodMode(Vector3 from, System.Func<float, Vector3> centre, Vector3 gravity,
            out Vector3 velocity, out float flightTime, float fixedDeltaTime = 0f, float linearDamping = 0f)
        {
            velocity = Vector3.zero;
            flightTime = 0f;
            if (centre == null)
                return false;
            var g = gravity.magnitude;
            if (g < 1e-4f || !IsFinite(from))
                return false;
            var up = -gravity / g;

            var target = centre(0f);
            for (var lead = 0; lead < 4; lead++)
            {
                if (!SolveApex(from, target, up, g, 0f, out velocity, out flightTime))
                    return false;
                var next = centre(flightTime);
                if ((next - target).sqrMagnitude < 1e-8f)
                    break;
                target = next;
            }
            if (!SolveApex(from, target, up, g, 0f, out velocity, out flightTime))
                return false;
            if (fixedDeltaTime <= 0f && linearDamping <= 0f)
                return IsFinite(velocity);

            // Physics steps and drag bend the path a little: fly it the way the physics engine does and move the aim
            // point by the miss until the ball really drops through the centre.
            var aim = target;
            for (var pass = 0; pass < 6; pass++)
            {
                if (!SimulateCrossing(from, velocity, gravity, up, Vector3.Dot(target, up), fixedDeltaTime, linearDamping,
                        out var crossing, out var time))
                    break;
                var miss = Vector3.ProjectOnPlane(crossing - target, up);
                if (miss.sqrMagnitude < 1e-6f)
                    break;
                aim -= miss;
                if (!SolveApex(from, aim, up, g, 0f, out velocity, out _))
                    return false;
                flightTime = time;
            }
            return IsFinite(velocity);
        }

        /// <summary>
        /// Flies a launch like PhysX (gravity, then damping, then move, every fixed step) and returns where the centre
        /// crosses the height <paramref name="planeHeight"/> coming down.
        /// </summary>
        static bool SimulateCrossing(Vector3 from, Vector3 velocity, Vector3 gravity, Vector3 up, float planeHeight,
            float fixedDeltaTime, float linearDamping, out Vector3 crossing, out float time)
        {
            crossing = from;
            time = 0f;
            var dt = fixedDeltaTime > 0f ? fixedDeltaTime : 1f / 240f;
            var drag = 1f / (1f + linearDamping * dt);
            var p = from;
            var v = velocity;
            for (var i = 0; i < 2000; i++)
            {
                var previous = p;
                v = (v + gravity * dt) * drag;
                p += v * dt;
                var hPrev = Vector3.Dot(previous, up);
                var hNow = Vector3.Dot(p, up);
                if (hPrev > planeHeight && hNow <= planeHeight && Vector3.Dot(v, up) < 0f)
                {
                    var k = (hPrev - planeHeight) / Mathf.Max(1e-6f, hPrev - hNow);
                    crossing = Vector3.Lerp(previous, p, k);
                    time = (i + k) * dt;
                    return true;
                }
            }
            return false;
        }

        static bool SolveApex(Vector3 from, Vector3 target, Vector3 up, float g, float fixedDeltaTime,
            out Vector3 velocity, out float flightTime)
        {
            velocity = Vector3.zero;
            flightTime = 0f;
            if (!IsFinite(target))
                return false;

            var aim = target;
            // Physics steps land lower than the exact parabola by ½·g·dt·t: aim that much higher (two passes).
            var passes = fixedDeltaTime > 0f ? 3 : 1;
            for (var pass = 0; pass < passes; pass++)
            {
                var delta = aim - from;
                var dy = Vector3.Dot(delta, up);
                var horizontal = delta - up * dy;
                var d = horizontal.magnitude;

                var rise = Mathf.Clamp(0.3f * d, 0.5f, 1.8f);
                var apex = Mathf.Max(0f, dy) + rise;          // apex height above the release point
                var upSpeed = Mathf.Sqrt(2f * g * apex);
                var fall = apex - dy;                         // apex height above the target, always >= rise
                flightTime = upSpeed / g + Mathf.Sqrt(2f * fall / g);
                var direction = d > 1e-5f ? horizontal / d : Vector3.zero;
                velocity = direction * (d / flightTime) + up * upSpeed;

                if (fixedDeltaTime > 0f)
                    aim = target + up * (0.5f * g * fixedDeltaTime * flightTime);
            }
            return IsFinite(velocity);
        }

        static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
              float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
