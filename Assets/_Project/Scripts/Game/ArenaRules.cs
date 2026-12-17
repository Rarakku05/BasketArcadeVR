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

    /// <summary>
    /// The final 10 seconds of a timed game: tells when each number (10 .. 1) is reached and when the buzzer (0) goes.
    /// It resets if time is added back (a +5 s bonus) and only advances while the clock runs.
    /// </summary>
    public sealed class FinalCountdown
    {
        public const int From = 10;

        /// <summary>The number on show (10 .. 0), or -1 before the last 10 seconds.</summary>
        public int Current { get; private set; } = -1;

        /// <summary>The number to show for a time left: 10 from 10.0 s down to 9.0 s, ... 1, then 0 at the buzzer.</summary>
        public static int NumberFor(float timeLeft)
        {
            if (timeLeft > From)
                return -1;
            return timeLeft <= 0f ? 0 : Mathf.Min(From, Mathf.CeilToInt(timeLeft - 1e-4f));
        }

        public void Reset() => Current = -1;

        /// <summary>Returns the number just reached (10 .. 0) on the frame it is reached, otherwise -1.</summary>
        public int Update(float timeLeft, bool running)
        {
            var number = NumberFor(timeLeft);
            if (number < 0)
            {
                Current = -1;
                return -1;
            }
            if (!running || number == Current)
                return -1;
            if (Current >= 0 && number > Current)
            {
                // Time went back up inside the last 10 s: show the new number without counting it as a tick.
                Current = number;
                return -1;
            }
            Current = number;
            return number;
        }
    }
}