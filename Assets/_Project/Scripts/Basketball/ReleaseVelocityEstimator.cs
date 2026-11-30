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

            var newest = Get(m_Count - 1);
            var cutoff = newest.time - Math.Max(window, 1e-4f);

            var first = m_Count - 1;
            while (first > 0 && Get(first - 1).time >= cutoff)
                first--;

            usedSamples = m_Count - first;
            if (usedSamples < Math.Max(2, minimumSamples))
                return false;

            // Least-squares slope, with time relative to the newest sample for numeric stability.
            double sumT = 0, sumTT = 0;
            double sumX = 0, sumY = 0, sumZ = 0;
            double sumTX = 0, sumTY = 0, sumTZ = 0;
            for (var i = first; i < m_Count; i++)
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

            double n = usedSamples;
            var denominator = n * sumTT - sumT * sumT;
            if (denominator <= 1e-12)
                return false;

            linearVelocity = new Vector3(
                (float)((n * sumTX - sumT * sumX) / denominator),
                (float)((n * sumTY - sumT * sumY) / denominator),
                (float)((n * sumTZ - sumT * sumZ) / denominator));

            // Accumulate rotation step by step so turns larger than 180 degrees across the window are not lost.
            var angular = Vector3.zero;
            for (var i = first + 1; i < m_Count; i++)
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
