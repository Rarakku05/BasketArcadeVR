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

        public ReleaseResult(Vector3 linearVelocity, Vector3 angularVelocity, float measuredSpeed, bool wasClamped, bool isDrop, bool estimateValid)
        {
            this.linearVelocity = linearVelocity;
            this.angularVelocity = angularVelocity;
            this.measuredSpeed = measuredSpeed;
            this.wasClamped = wasClamped;
            this.isDrop = isDrop;
            this.estimateValid = estimateValid;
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
