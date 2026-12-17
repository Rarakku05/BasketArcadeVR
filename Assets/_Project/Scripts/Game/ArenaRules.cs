using System.Globalization;
using UnityEngine;

namespace BasketArcade.Game
{
    /// <summary>
    /// The 24-second shot clock: resets to 24 on every release and basket, counts down only while a ball is held,
    /// and reports a violation once when it reaches 0 (it then stays at 0 until the next reset).
    /// </summary>
    public sealed class ShotClock
    {
        public const float Length = 24f;

        public float Remaining { get; private set; } = Length;
        public bool Expired => Remaining <= 0f;

        public void Reset() => Remaining = Length;

        /// <summary>Advances the clock; returns true on the step it reaches 0 (the violation).</summary>
        public bool Tick(float deltaTime, bool running)
        {
            if (!running || Expired || deltaTime <= 0f)
                return false;
            Remaining = Mathf.Max(0f, Remaining - deltaTime);
            return Expired;
        }

        public string Display => Format(Remaining);

        /// <summary>Whole seconds (rounded up, like a real shot clock), tenths under 5 s, "0" at the end.</summary>
        public static string Format(float seconds)
        {
            if (seconds <= 0f)
                return "0";
            if (seconds < 5f)
                return (Mathf.Ceil(seconds * 10f - 1e-4f) / 10f).ToString("0.0", CultureInfo.InvariantCulture);
            return Mathf.CeilToInt(seconds - 1e-4f).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Game clock text for the arena screens.</summary>
    public static class GameClock
    {
        /// <summary>Countdown as mm:ss.t (tenths cut, never rounded up past the real time): 60 → "01:00.0", 9.47 → "00:09.4".</summary>
        public static string Format(float seconds)
        {
            var tenths = Mathf.FloorToInt(Mathf.Max(0f, seconds) * 10f + 1e-3f);
            var minutes = tenths / 600;
            var secs = tenths / 10 % 60;
            return $"{minutes:00}:{secs:00}.{tenths % 10}";
        }

        /// <summary>Elapsed time as mm:ss (free play session clock).</summary>
        public static string FormatElapsed(float seconds)
        {
            var whole = Mathf.FloorToInt(Mathf.Max(0f, seconds));
            return $"{whole / 60:00}:{whole % 60:00}";
        }
    }

    /// <summary>A shot in the air when the buzzer sounds still counts if it goes in shortly after.</summary>
    public static class BuzzerBeater
    {
        public const float Grace = 3f;

        /// <summary>
        /// True when a basket scored at <paramref name="scoredAt"/> beats the buzzer: the ball was released before the
        /// round ended at <paramref name="roundEnd"/> and goes in after it, within <paramref name="grace"/> seconds.
        /// </summary>
        public static bool Counts(float releasedAt, float roundEnd, float scoredAt, float grace = Grace) =>
            releasedAt < roundEnd && scoredAt >= roundEnd && scoredAt - roundEnd <= grace;
    }
}
