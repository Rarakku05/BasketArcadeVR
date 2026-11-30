using BasketArcade.Basketball;
using NUnit.Framework;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class ReleaseVelocityEstimatorTests
    {
        const double k_Dt = 1.0 / 90.0;

        static ReleaseVelocityEstimator Moving(Vector3 velocity, int frames, Vector3 start = default, double startTime = 0)
        {
            var estimator = new ReleaseVelocityEstimator(64);
            for (var i = 0; i < frames; i++)
            {
                var t = i * k_Dt;
                estimator.AddSample(startTime + t, start + velocity * (float)t, Quaternion.identity);
            }
            return estimator;
        }

        [Test]
        public void ConstantVelocity_IsRecovered()
        {
            var velocity = new Vector3(1.5f, 4f, 5.5f);
            var estimator = Moving(velocity, 30);
            Assert.IsTrue(estimator.TryEstimate(0.09f, 3, out var linear, out _, out var used));
            Assert.GreaterOrEqual(used, 8);
            Assert.That(Vector3.Distance(linear, velocity), Is.LessThan(1e-3f), $"got {linear}");
        }

        [Test]
        public void NoisyTracking_IsSmootherThanFrameDifference()
        {
            var velocity = new Vector3(0f, 3f, 6f);
            var random = new System.Random(1234);
            var estimator = new ReleaseVelocityEstimator(64);
            Vector3 previous = default, last = default;
            for (var i = 0; i < 30; i++)
            {
                var t = i * k_Dt;
                // +-2 mm tracking jitter, typical for inside-out controller tracking.
                var noise = new Vector3((float)(random.NextDouble() - 0.5), (float)(random.NextDouble() - 0.5), (float)(random.NextDouble() - 0.5)) * 0.004f;
                previous = last;
                last = velocity * (float)t + noise;
                estimator.AddSample(t, last, Quaternion.identity);
            }

            Assert.IsTrue(estimator.TryEstimate(0.09f, 3, out var linear, out _, out _));
            var frameDifference = (last - previous) / (float)k_Dt;
            var regressionError = Vector3.Distance(linear, velocity);
            Assert.That(regressionError, Is.LessThan(0.25f), $"regression {linear}");
            Assert.That(regressionError, Is.LessThan(Vector3.Distance(frameDifference, velocity)));
        }

        [Test]
        public void OnlyTheRecentWindowIsUsed()
        {
            var estimator = new ReleaseVelocityEstimator(128);
            var position = Vector3.zero;
            var t = 0.0;
            for (var i = 0; i < 45; i++) // 0.5 s fast wind-up
            {
                position += Vector3.forward * (10f * (float)k_Dt);
                t += k_Dt;
                estimator.AddSample(t, position, Quaternion.identity);
            }
            for (var i = 0; i < 12; i++) // then 2 m/s for the last ~0.13 s
            {
                position += Vector3.forward * (2f * (float)k_Dt);
                t += k_Dt;
                estimator.AddSample(t, position, Quaternion.identity);
            }

            Assert.IsTrue(estimator.TryEstimate(0.08f, 3, out var linear, out _, out _));
            Assert.That(linear.z, Is.EqualTo(2f).Within(0.05f));
        }

        [Test]
        public void ConstantRotation_GivesAngularVelocity()
        {
            var estimator = new ReleaseVelocityEstimator(64);
            const float rate = 5f; // rad/s about +Y
            for (var i = 0; i < 20; i++)
            {
                var t = i * k_Dt;
                estimator.AddSample(t, Vector3.zero, Quaternion.AngleAxis((float)(rate * t) * Mathf.Rad2Deg, Vector3.up));
            }

            Assert.IsTrue(estimator.TryEstimate(0.09f, 3, out _, out var angular, out _));
            Assert.That(Vector3.Distance(angular, new Vector3(0f, rate, 0f)), Is.LessThan(0.01f), $"got {angular}");
        }

        [Test]
        public void TooFewSamples_IsRejected()
        {
            var estimator = Moving(Vector3.one, 2);
            Assert.IsFalse(estimator.TryEstimate(0.09f, 3, out var linear, out _, out _));
            Assert.AreEqual(Vector3.zero, linear);
        }

        [Test]
        public void DuplicateOrOlderTimestamps_AreIgnored()
        {
            var estimator = new ReleaseVelocityEstimator(8);
            estimator.AddSample(1.0, Vector3.zero, Quaternion.identity);
            estimator.AddSample(1.0, Vector3.one * 100f, Quaternion.identity);
            estimator.AddSample(0.5, Vector3.one * 100f, Quaternion.identity);
            Assert.AreEqual(1, estimator.Count);
        }

        [Test]
        public void RingBuffer_WrapsWithoutLosingAccuracy()
        {
            var velocity = new Vector3(-2f, 1f, 3f);
            var estimator = new ReleaseVelocityEstimator(10);
            for (var i = 0; i < 100; i++)
                estimator.AddSample(i * k_Dt, velocity * (float)(i * k_Dt), Quaternion.identity);
            Assert.AreEqual(10, estimator.Count);
            Assert.IsTrue(estimator.TryEstimate(0.2f, 3, out var linear, out _, out var used));
            Assert.AreEqual(10, used);
            Assert.That(Vector3.Distance(linear, velocity), Is.LessThan(1e-3f));
        }
    }

    public class ThrowCalculatorTests
    {
        BasketballThrowSettings m_Settings;

        [SetUp]
        public void SetUp()
        {
            m_Settings = ScriptableObject.CreateInstance<BasketballThrowSettings>();
            m_Settings.velocityScale = 1f;
            m_Settings.sensitivityRange = new Vector2(0.7f, 1.6f);
            m_Settings.maxReleaseSpeed = 14f;
            m_Settings.dropSpeedThreshold = 0.15f;
            m_Settings.controllerSpinTransfer = 0.35f;
            m_Settings.backspinPerMetrePerSecond = 1.8f;
            m_Settings.maxSpin = 30f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Settings);

        [Test]
        public void Velocity_IsScaledBySensitivity()
        {
            var result = ThrowCalculator.Compute(true, new Vector3(0f, 3f, 4f), Vector3.zero, m_Settings, 1.2f);
            Assert.That(result.ReleaseSpeed, Is.EqualTo(6f).Within(1e-4f));
            Assert.IsFalse(result.wasClamped);
            Assert.IsFalse(result.isDrop);
        }

        [Test]
        public void Sensitivity_IsClampedToAllowedRange()
        {
            var high = ThrowCalculator.Compute(true, Vector3.forward * 5f, Vector3.zero, m_Settings, 10f);
            var low = ThrowCalculator.Compute(true, Vector3.forward * 5f, Vector3.zero, m_Settings, 0.01f);
            Assert.That(high.ReleaseSpeed, Is.EqualTo(5f * 1.6f).Within(1e-4f));
            Assert.That(low.ReleaseSpeed, Is.EqualTo(5f * 0.7f).Within(1e-4f));
        }

        [Test]
        public void UnreasonableThrow_IsClampedButKeepsDirection()
        {
            var measured = new Vector3(0f, 20f, 35f);
            var result = ThrowCalculator.Compute(true, measured, Vector3.zero, m_Settings, 1f);
            Assert.IsTrue(result.wasClamped);
            Assert.That(result.ReleaseSpeed, Is.EqualTo(14f).Within(1e-4f));
            Assert.That(Vector3.Angle(result.linearVelocity, measured), Is.LessThan(0.01f));
            Assert.That(result.measuredSpeed, Is.EqualTo(measured.magnitude).Within(1e-4f));
        }

        [Test]
        public void SlowRelease_IsADropWithoutBackspin()
        {
            var result = ThrowCalculator.Compute(true, Vector3.forward * 0.05f, Vector3.zero, m_Settings, 1f);
            Assert.IsTrue(result.isDrop);
            Assert.AreEqual(Vector3.zero, result.angularVelocity);
        }

        [Test]
        public void ForwardThrow_GetsBackspin()
        {
            var result = ThrowCalculator.Compute(true, new Vector3(0f, 4f, 4f), Vector3.zero, m_Settings, 1f);
            // Backspin: the top of the ball moves back toward the shooter (-Z) while the ball flies toward +Z.
            var topSurfaceVelocity = Vector3.Cross(result.angularVelocity, Vector3.up * 0.12f);
            Assert.Less(topSurfaceVelocity.z, 0f);
            var expectedRate = result.ReleaseSpeed * m_Settings.backspinPerMetrePerSecond;
            Assert.That(result.angularVelocity.magnitude, Is.EqualTo(expectedRate).Within(1e-3f));
        }

        [Test]
        public void Spin_IsClamped()
        {
            var result = ThrowCalculator.Compute(true, Vector3.forward * 10f, Vector3.up * 500f, m_Settings, 1f);
            Assert.That(result.angularVelocity.magnitude, Is.EqualTo(30f).Within(1e-3f));
        }

        [Test]
        public void VerticalThrow_HasNoBackspinAxis()
        {
            Assert.AreEqual(Vector3.zero, ThrowCalculator.BackspinAxis(Vector3.up * 5f));
        }

        [Test]
        public void InvalidOrNonFiniteEstimate_ProducesSafeDrop()
        {
            var invalid = ThrowCalculator.Compute(false, Vector3.forward * 5f, Vector3.zero, m_Settings, 1f);
            var nan = ThrowCalculator.Compute(true, new Vector3(float.NaN, 0f, 1f), Vector3.zero, m_Settings, 1f);
            foreach (var result in new[] { invalid, nan })
            {
                Assert.IsTrue(result.isDrop);
                Assert.IsFalse(result.estimateValid);
                Assert.AreEqual(Vector3.zero, result.linearVelocity);
            }
        }

        [Test]
        public void LaunchAngle_IsMeasuredFromHorizontal()
        {
            var result = ThrowCalculator.Compute(true, new Vector3(0f, 5f, 5f), Vector3.zero, m_Settings, 1f);
            Assert.That(result.LaunchAngle, Is.EqualTo(45f).Within(0.01f));
        }

        [Test]
        public void Compute_IsDeterministic()
        {
            var a = ThrowCalculator.Compute(true, new Vector3(0.3f, 4.1f, 5.7f), new Vector3(1f, 2f, 3f), m_Settings, 1.1f);
            var b = ThrowCalculator.Compute(true, new Vector3(0.3f, 4.1f, 5.7f), new Vector3(1f, 2f, 3f), m_Settings, 1.1f);
            Assert.AreEqual(a.linearVelocity, b.linearVelocity);
            Assert.AreEqual(a.angularVelocity, b.angularVelocity);
        }
    }
}
