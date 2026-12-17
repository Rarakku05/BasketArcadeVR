using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>Result of turning a measured hand motion into a ball launch.</summary>
    public readonly struct ReleaseResult
    {
        public readonly Vector3 linearVelocity;
        public readonly Vector3 angularVelocity;
        public readonly float measuredSpeed;
        public readonly bool wasClamped;
        public readonly bool isDrop;
        public readonly bool estimateValid;
        /// <summary>True when the throw assist bent this throw toward the hoop.</summary>
        public readonly bool wasAssisted;
        /// <summary>True when God Mode replaced this throw with a perfect one.</summary>
        public readonly bool wasGodMode;

        public ReleaseResult(Vector3 linearVelocity, Vector3 angularVelocity, float measuredSpeed, bool wasClamped, bool isDrop, bool estimateValid)
            : this(linearVelocity, angularVelocity, measuredSpeed, wasClamped, isDrop, estimateValid, false)
        {
        }

        public ReleaseResult(Vector3 linearVelocity, Vector3 angularVelocity, float measuredSpeed, bool wasClamped, bool isDrop,
            bool estimateValid, bool wasAssisted, bool wasGodMode = false)
        {
            this.wasGodMode = wasGodMode;
            this.linearVelocity = linearVelocity;
            this.angularVelocity = angularVelocity;
            this.measuredSpeed = measuredSpeed;
            this.wasClamped = wasClamped;
            this.isDrop = isDrop;
            this.estimateValid = estimateValid;
            this.wasAssisted = wasAssisted;
        }

        public float ReleaseSpeed => linearVelocity.magnitude;

        /// <summary>Launch angle above the horizontal plane, in degrees.</summary>
        public float LaunchAngle
        {
            get
            {
                var horizontal = new Vector2(linearVelocity.x, linearVelocity.z).magnitude;
                return horizontal < 1e-5f && Mathf.Abs(linearVelocity.y) < 1e-5f
                    ? 0f
                    : Mathf.Atan2(linearVelocity.y, horizontal) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Spin rate in revolutions per second.</summary>
        public float SpinRps => angularVelocity.magnitude / (2f * Mathf.PI);
    }

    /// <summary>
    /// Pure, deterministic throw maths: scaling, clamping and spin. No Unity objects are touched,
    /// which keeps the rules unit-testable and identical for every hand.
    /// </summary>
    public static class ThrowCalculator
    {
        public static ReleaseResult Compute(bool estimateValid, Vector3 measuredLinear, Vector3 measuredAngular,
            BasketballThrowSettings settings, float sensitivity)
        {
            if (settings == null)
                throw new System.ArgumentNullException(nameof(settings));

            if (!estimateValid || !IsFinite(measuredLinear))
                return new ReleaseResult(Vector3.zero, Vector3.zero, 0f, false, true, false);

            if (!IsFinite(measuredAngular))
                measuredAngular = Vector3.zero;

            var measuredSpeed = measuredLinear.magnitude;
            var scale = settings.velocityScale * settings.ClampSensitivity(sensitivity);
            var linear = measuredLinear * scale;

            var clamped = false;
            if (linear.magnitude > settings.maxReleaseSpeed)
            {
                linear = linear.normalized * settings.maxReleaseSpeed;
                clamped = true;
            }

            var speed = linear.magnitude;
            var isDrop = speed < settings.dropSpeedThreshold;

            var angular = measuredAngular * settings.controllerSpinTransfer;
            if (!isDrop)
                angular += BackspinAxis(linear) * (speed * settings.backspinPerMetrePerSecond);

            if (angular.magnitude > settings.maxSpin)
                angular = angular.normalized * settings.maxSpin;

            return new ReleaseResult(linear, angular, measuredSpeed, clamped, isDrop, true);
        }

        /// <summary>
        /// Applies the throw assist to a computed release. <paramref name="aimPoint"/> returns where the hoop will be
        /// after the given number of seconds (a moving hoop predicts; a fixed one ignores it).
        /// Drops, slow tosses and throws pointing away are returned unchanged.
        /// </summary>
        public static ReleaseResult ApplyAssist(ReleaseResult release, Vector3 releasePosition, System.Func<float, Vector3> aimPoint,
            Vector3 gravity, float strength, BasketballThrowSettings settings, float fixedDeltaTime = 0f, float linearDamping = 0f)
        {
            if (settings == null)
                throw new System.ArgumentNullException(nameof(settings));
            if (aimPoint == null || release.isDrop || !release.estimateValid || strength <= 0f)
                return release;

            var target = aimPoint(0f);
            var linear = ThrowAssist.Apply(release.linearVelocity, releasePosition, target, gravity, strength,
                settings.assistMinSpeed, settings.assistMaxAngle, out var assisted, out var flightTime, fixedDeltaTime, linearDamping);
            if (!assisted)
                return release;

            // Lead a moving hoop: aim where it will be when the ball arrives.
            var predicted = aimPoint(flightTime);
            if ((predicted - target).sqrMagnitude > 1e-6f)
            {
                var led = ThrowAssist.Apply(release.linearVelocity, releasePosition, predicted, gravity, strength,
                    settings.assistMinSpeed, 180f, out var ledAssisted, out _, fixedDeltaTime, linearDamping);
                if (ledAssisted)
                    linear = led;
            }

            var clamped = release.wasClamped;
            if (linear.magnitude > settings.maxReleaseSpeed)
            {
                linear = linear.normalized * settings.maxReleaseSpeed;
                clamped = true;
            }

            // A small, steady backspin: looks right and softens rim bounces. The controller's own twist is dropped.
            var spin = Mathf.Min(linear.magnitude * settings.backspinPerMetrePerSecond, settings.assistMaxSpin);
            var angular = BackspinAxis(linear) * spin;
            return new ReleaseResult(linear, angular, release.measuredSpeed, clamped, false, true, true);
        }

        /// <summary>
        /// God Mode: any real throw (faster than <see cref="ThrowAssist.GodModeMinSpeed"/>, any direction) is replaced with
        /// the exact launch that drops through the hoop centre. <paramref name="centre"/> gives the hoop centre some seconds
        /// ahead. The speed is not capped (a perfect shot from far away needs it). Drops and slow tosses stay as they are.
        /// </summary>
        public static ReleaseResult ApplyGodMode(ReleaseResult release, Vector3 releasePosition, System.Func<float, Vector3> centre,
            Vector3 gravity, BasketballThrowSettings settings, float fixedDeltaTime = 0f, float linearDamping = 0f)
        {
            if (settings == null)
                throw new System.ArgumentNullException(nameof(settings));
            if (centre == null || !release.estimateValid || release.linearVelocity.magnitude < ThrowAssist.GodModeMinSpeed)
                return release;
            if (!ThrowAssist.TrySolveGodMode(releasePosition, centre, gravity, out var linear, out _, fixedDeltaTime, linearDamping))
                return release;

            var spin = Mathf.Min(linear.magnitude * settings.backspinPerMetrePerSecond, settings.assistMaxSpin);
            return new ReleaseResult(linear, BackspinAxis(linear) * spin, release.measuredSpeed, false, false, true, true, true);
        }

        /// <summary>
        /// Axis that makes the ball spin backwards relative to its direction of travel
        /// (top of the ball moving back toward the shooter). Zero for near-vertical throws.
        /// </summary>
        public static Vector3 BackspinAxis(Vector3 velocity)
        {
            var horizontal = new Vector3(velocity.x, 0f, velocity.z);
            if (horizontal.sqrMagnitude < 1e-6f)
                return Vector3.zero;
            return Vector3.Cross(horizontal, Vector3.up).normalized;
        }

        static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
              float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
