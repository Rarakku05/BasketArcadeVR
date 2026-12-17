using System;
using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// Keeps a short history of a held object's pose and estimates its velocity at release.
    /// Linear velocity is the least-squares slope of position over the window, which is much less
    /// noisy than a single-frame difference. Angular velocity comes from the rotation change across the window.
    /// Plain C# with no allocations after construction, so it can be unit tested directly.
    /// </summary>
    public sealed class ReleaseVelocityEstimator
    {
        struct Sample
        {
            public double time;
            public Vector3 position;
            public Quaternion rotation;
        }

        readonly Sample[] m_Samples;
        int m_Start;
        int m_Count;

        public ReleaseVelocityEstimator(int capacity)
        {
            if (capacity < 2)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Need at least two samples.");
            m_Samples = new Sample[capacity];
        }

        public int Count => m_Count;
        public int Capacity => m_Samples.Length;

        public void Clear()
        {
            m_Start = 0;
            m_Count = 0;
        }

        /// <summary>Adds a pose. Samples with a time not later than the newest one are ignored.</summary>
        public void AddSample(double time, Vector3 position, Quaternion rotation)
        {
            if (m_Count > 0 && time <= Get(m_Count - 1).time)
                return;

            var index = (m_Start + m_Count) % m_Samples.Length;
            m_Samples[index] = new Sample { time = time, position = position, rotation = rotation };
            if (m_Count < m_Samples.Length)
                m_Count++;
            else
                m_Start = (m_Start + 1) % m_Samples.Length;
        }

        Sample Get(int i) => m_Samples[(m_Start + i) % m_Samples.Length];

        /// <summary>
        /// Estimates velocity using the samples within <paramref name="window"/> seconds of the newest sample.
        /// Returns false when there are not enough samples to trust the result.
        /// </summary>
        public bool TryEstimate(float window, int minimumSamples, out Vector3 linearVelocity, out Vector3 angularVelocity, out int usedSamples)
        {
            linearVelocity = Vector3.zero;
            angularVelocity = Vector3.zero;
            usedSamples = 0;

            if (m_Count < 2)
                return false;

            var last = m_Count - 1;
            var first = FirstInWindow(last, window);
            usedSamples = m_Count - first;
            if (usedSamples < Math.Max(2, minimumSamples))
                return false;

            return Regress(first, last, out linearVelocity, out angularVelocity);
        }

        /// <summary>
        /// Lenient release estimate: looks back over <paramref name="peakWindow"/> seconds and returns the velocity of the
        /// fastest part of the motion, each candidate smoothed over <paramref name="smoothing"/> seconds.
        /// Letting go a little after the hand has slowed down still throws at the speed of the real throw;
        /// letting go a little early uses the speed reached so far.
        /// A fast backswing pointing against the current motion is ignored so it cannot be picked as the throw.
        /// </summary>
        public bool TryEstimatePeak(float peakWindow, float smoothing, int minimumSamples,
            out Vector3 linearVelocity, out Vector3 angularVelocity, out int usedSamples, float minPeakSpeed = 0f)
        {
            linearVelocity = Vector3.zero;
            angularVelocity = Vector3.zero;
            usedSamples = 0;

            if (m_Count < 2)
                return false;

            var last = m_Count - 1;
            var minimum = Math.Max(2, minimumSamples);

            // The motion right at release decides which earlier samples point "the same way".
            var latestFirst = FirstInWindow(last, smoothing);
            if (last - latestFirst + 1 < minimum)
                latestFirst = Math.Max(0, last - minimum + 1);
            if (last - latestFirst + 1 < minimum || !Regress(latestFirst, last, out var latestLinear, out var latestAngular))
                return false;

            linearVelocity = latestLinear;
            angularVelocity = latestAngular;
            usedSamples = last - latestFirst + 1;
            var bestSpeedSq = latestLinear.sqrMagnitude;
            var latestSpeed = latestLinear.magnitude;

            var newestTime = Get(last).time;
            var cutoff = newestTime - Math.Max(peakWindow, 1e-4f);
            for (var end = last - 1; end >= 1 && Get(end).time >= cutoff; end--)
            {
                var start = FirstInWindow(end, smoothing);
                if (end - start + 1 < minimum)
                    start = end - minimum + 1;
                if (start < 0)
                    break;
                if (!Regress(start, end, out var linear, out var angular))
                    continue;

                var speedSq = linear.sqrMagnitude;
                if (speedSq <= bestSpeedSq)
                    continue;
                // Once the hand is still clearly moving, a candidate must point roughly the same way (ignores the backswing).
                if (latestSpeed > 0.5f && Vector3.Dot(linear, latestLinear) <= 0f)
                    continue;

                bestSpeedSq = speedSq;
                linearVelocity = linear;
                angularVelocity = angular;
                usedSamples = end - start + 1;
            }

            // Only a real throw earns the lenient timing: a slow move followed by holding still is a gentle drop.
            if (bestSpeedSq < minPeakSpeed * minPeakSpeed)
            {
                linearVelocity = latestLinear;
                angularVelocity = latestAngular;
                usedSamples = last - latestFirst + 1;
            }

            return true;
        }

        int FirstInWindow(int last, float window)
        {
            var cutoff = Get(last).time - Math.Max(window, 1e-4f);
            var first = last;
            while (first > 0 && Get(first - 1).time >= cutoff)
                first--;
            return first;
        }

        bool Regress(int first, int last, out Vector3 linearVelocity, out Vector3 angularVelocity)
        {
            linearVelocity = Vector3.zero;
            angularVelocity = Vector3.zero;
            var newest = Get(last);
            var count = last - first + 1;
            if (count < 2)
                return false;

            // Least-squares slope, with time relative to the newest sample for numeric stability.
            double sumT = 0, sumTT = 0;
            double sumX = 0, sumY = 0, sumZ = 0;
            double sumTX = 0, sumTY = 0, sumTZ = 0;
            for (var i = first; i <= last; i++)
            {
                var s = Get(i);
                var t = s.time - newest.time;
                sumT += t;
                sumTT += t * t;
                sumX += s.position.x;
                sumY += s.position.y;
                sumZ += s.position.z;
                sumTX += t * s.position.x;
                sumTY += t * s.position.y;
                sumTZ += t * s.position.z;
            }

            double n = count;
            var denominator = n * sumTT - sumT * sumT;
            if (denominator <= 1e-12)
                return false;

            linearVelocity = new Vector3(
                (float)((n * sumTX - sumT * sumX) / denominator),
                (float)((n * sumTY - sumT * sumY) / denominator),
                (float)((n * sumTZ - sumT * sumZ) / denominator));

            // Accumulate rotation step by step so turns larger than 180 degrees across the window are not lost.
            var angular = Vector3.zero;
            for (var i = first + 1; i <= last; i++)
            {
                var a = Get(i - 1);
                var b = Get(i);
                var delta = b.rotation * Quaternion.Inverse(a.rotation);
                delta.ToAngleAxis(out var angleDegrees, out var axis);
                if (float.IsNaN(axis.x) || float.IsInfinity(axis.x))
                    continue;
                if (angleDegrees > 180f)
                    angleDegrees -= 360f;
                angular += axis * (angleDegrees * Mathf.Deg2Rad);
            }

            var duration = newest.time - Get(first).time;
            angularVelocity = duration > 1e-6 ? angular / (float)duration : Vector3.zero;
            return true;
        }
    }
}
