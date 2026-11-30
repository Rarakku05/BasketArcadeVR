using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// How a release turns controller motion into ball velocity and spin.
    /// </summary>
    [CreateAssetMenu(menuName = "Basket Arcade/Basketball/Throw Settings", fileName = "BasketballThrowSettings")]
    public sealed class BasketballThrowSettings : ScriptableObject
    {
        [Header("Velocity sampling")]
        [Tooltip("How much recent hand motion (seconds) is used to estimate release velocity. " +
                 "Short windows feel responsive, long windows are steadier.")]
        [Range(0.02f, 0.25f)] public float sampleWindow = 0.09f;

        [Tooltip("How many pose samples are kept while the ball is held.")]
        [Range(8, 128)] public int sampleCapacity = 48;

        [Tooltip("Minimum samples inside the window before a throw velocity is trusted.")]
        [Range(2, 10)] public int minimumSamples = 3;

        [Header("Linear velocity")]
        [Tooltip("Base multiplier on the measured hand velocity. 1 = physically exact.")]
        [Range(0.5f, 2f)] public float velocityScale = 1.0f;

        [Tooltip("Allowed range for the player's throw sensitivity option.")]
        public Vector2 sensitivityRange = new Vector2(0.7f, 1.6f);

        [Tooltip("Release speeds above this are clamped. The fastest real basketball throws are around 12-15 m/s.")]
        [Range(4f, 30f)] public float maxReleaseSpeed = 14f;

        [Tooltip("Releases slower than this are treated as a gentle drop instead of a throw.")]
        [Range(0f, 1f)] public float dropSpeedThreshold = 0.15f;

        [Header("Spin")]
        [Tooltip("How much of the controller's own rotation speed is passed to the ball.")]
        [Range(0f, 1.5f)] public float controllerSpinTransfer = 0.35f;

        [Tooltip("Backspin added per m/s of release speed (rad/s). Real shooters flick about 2-3 rev/s.")]
        [Range(0f, 5f)] public float backspinPerMetrePerSecond = 1.8f;

        [Tooltip("Upper limit for the ball's spin after release, in rad/s.")]
        [Range(0f, 80f)] public float maxSpin = 30f;

        [Header("Haptics")]
        [Range(0f, 1f)] public float grabHapticAmplitude = 0.35f;
        [Range(0f, 0.5f)] public float grabHapticDuration = 0.06f;
        [Range(0f, 1f)] public float releaseHapticMaxAmplitude = 0.6f;
        [Range(0f, 0.5f)] public float releaseHapticDuration = 0.05f;

        public float ClampSensitivity(float value) =>
            Mathf.Clamp(value, Mathf.Min(sensitivityRange.x, sensitivityRange.y), Mathf.Max(sensitivityRange.x, sensitivityRange.y));
    }
}
