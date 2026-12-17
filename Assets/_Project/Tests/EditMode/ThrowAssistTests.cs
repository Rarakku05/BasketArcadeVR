using BasketArcade.Basketball;
using BasketArcade.Game;
using BasketArcade.Player;
using NUnit.Framework;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class PeakReleaseTests
    {
        const double k_Dt = 1.0 / 90.0;

        static void Move(ReleaseVelocityEstimator estimator, ref double t, ref Vector3 position, Vector3 velocity, int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                position += velocity * (float)k_Dt;
                t += k_Dt;
                estimator.AddSample(t, position, Quaternion.identity);
            }
        }

        [Test]
        public void LateRelease_StillUsesThePeakSpeed()
        {
            var estimator = new ReleaseVelocityEstimator(64);
            double t = 0;
            var p = Vector3.zero;
            Move(estimator, ref t, ref p, new Vector3(0f, 4f, 4.5f), 14);  // the throw: ~6 m/s for 0.15 s
            Move(estimator, ref t, ref p, new Vector3(0f, 0.6f, 0.8f), 9); // hand slows down, released 0.1 s late

            Assert.IsTrue(estimator.TryEstimatePeak(0.2f, 0.045f, 3, out var peak, out _, out _));
            Assert.IsTrue(estimator.TryEstimate(0.09f, 3, out var instant, out _, out _));
            Assert.That(peak.magnitude, Is.EqualTo(new Vector3(0f, 4f, 4.5f).magnitude).Within(0.3f), $"peak {peak}");
            Assert.Less(instant.magnitude, peak.magnitude * 0.7f, "the old instant estimate loses most of the speed");
            Assert.Less(Vector3.Angle(peak, new Vector3(0f, 4f, 4.5f)), 5f);
        }

        [Test]
        public void EarlyRelease_UsesTheSpeedSoFar()
        {
            var estimator = new ReleaseVelocityEstimator(64);
            double t = 0;
            var p = Vector3.zero;
            // Accelerating throw, let go while the hand is still speeding up.
            for (var i = 1; i <= 15; i++)
                Move(estimator, ref t, ref p, Vector3.forward * (i * 0.35f), 1);

            Assert.IsTrue(estimator.TryEstimatePeak(0.2f, 0.045f, 3, out var peak, out _, out _));
            Assert.Greater(peak.z, 4.2f, $"peak {peak}");
        }

        [Test]
        public void Backswing_IsNotPickedAsTheThrow()
        {
            var estimator = new ReleaseVelocityEstimator(64);
            double t = 0;
            var p = Vector3.zero;
            Move(estimator, ref t, ref p, Vector3.back * 8f, 8);    // fast wind-up backwards
            Move(estimator, ref t, ref p, Vector3.forward * 5f, 10); // the actual throw

            Assert.IsTrue(estimator.TryEstimatePeak(0.2f, 0.045f, 3, out var peak, out _, out _));
            Assert.That(peak.z, Is.EqualTo(5f).Within(0.3f), $"peak {peak}");
        }

        [Test]
        public void ConstantVelocity_IsRecoveredByPeakToo()
        {
            var estimator = new ReleaseVelocityEstimator(64);
            double t = 0;
            var p = Vector3.zero;
            var v = new Vector3(1.5f, 4f, 5.5f);
            Move(estimator, ref t, ref p, v, 30);
            Assert.IsTrue(estimator.TryEstimatePeak(0.2f, 0.045f, 3, out var peak, out _, out _));
            Assert.That(Vector3.Distance(peak, v), Is.LessThan(1e-2f));
        }

        [Test]
        public void SlowMoveThenHoldStill_IsNotTurnedIntoAThrow()
        {
            var estimator = new ReleaseVelocityEstimator(64);
            double t = 0;
            var p = Vector3.zero;
            Move(estimator, ref t, ref p, Vector3.up * 0.6f, 10); // gentle lift
            Move(estimator, ref t, ref p, Vector3.zero, 9);       // hold still, then let go

            Assert.IsTrue(estimator.TryEstimatePeak(0.2f, 0.045f, 3, out var peak, out _, out _, 1f));
            Assert.Less(peak.magnitude, 0.05f, $"peak {peak}");
        }

        [Test]
        public void TooFewSamples_IsRejected()
        {
            var estimator = new ReleaseVelocityEstimator(8);
            estimator.AddSample(0, Vector3.zero, Quaternion.identity);
            estimator.AddSample(k_Dt, Vector3.one, Quaternion.identity);
            Assert.IsFalse(estimator.TryEstimatePeak(0.2f, 0.045f, 3, out _, out _, out _));
        }
    }

    public class ThrowAssistTests
    {
        static readonly Vector3 k_Gravity = new Vector3(0f, -9.81f, 0f);
        static readonly Vector3 k_From = new Vector3(0.1f, 1.4f, 0.2f);
        static readonly Vector3 k_Target = new Vector3(0f, 2.45f, 2.615f);

        BasketballThrowSettings m_Settings;

        [SetUp]
        public void SetUp()
        {
            m_Settings = ScriptableObject.CreateInstance<BasketballThrowSettings>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(m_Settings);

        static float ClosestApproach(Vector3 from, Vector3 velocity, Vector3 target, Vector3 gravity, float dt)
        {
            // Semi-implicit Euler, like PhysX. dt <= 0 uses the exact parabola.
            var best = float.MaxValue;
            if (dt <= 0f)
            {
                for (var t = 0f; t < 3f; t += 0.0005f)
                    best = Mathf.Min(best, Vector3.Distance(from + velocity * t + 0.5f * t * t * gravity, target));
                return best;
            }
            var p = from;
            var v = velocity;
            for (var i = 0; i < 3f / dt; i++)
            {
                var previous = p;
                v += gravity * dt;
                p += v * dt;
                // Distance to the segment travelled this step (the ball sweeps it).
                var segment = p - previous;
                var k = Mathf.Clamp01(Vector3.Dot(target - previous, segment) / Mathf.Max(1e-8f, segment.sqrMagnitude));
                best = Mathf.Min(best, Vector3.Distance(previous + segment * k, target));
            }
            return best;
        }

        [Test]
        public void FullStrength_PassesThroughTheTarget()
        {
            var raw = new Vector3(0.4f, 3.2f, 3.1f); // a rough, short throw roughly at the hoop
            var assisted = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 1f, 1.2f, 40f, out var didAssist, out _);
            Assert.IsTrue(didAssist);
            Assert.Less(ClosestApproach(k_From, assisted, k_Target, k_Gravity, 0f), 0.05f);
        }

        [Test]
        public void FullStrength_WithStepCompensation_HitsInADiscreteSimulation()
        {
            const float dt = 1f / 72f;
            var raw = new Vector3(0f, 5f, 4.5f);
            var assisted = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 1f, 1.2f, 40f, out var didAssist, out _, dt);
            Assert.IsTrue(didAssist);
            Assert.Less(ClosestApproach(k_From, assisted, k_Target, k_Gravity, dt), 0.05f);
        }

        [Test]
        public void IdealLaunch_IsComingDownAtTheTarget()
        {
            Assert.IsTrue(ThrowAssist.TrySolve(k_From, k_Target, k_Gravity, 52f, out var v, out var time));
            var verticalAtTarget = v.y + k_Gravity.y * time;
            Assert.Less(verticalAtTarget, 0f);
            Assert.That(ThrowAssist.LaunchAngle(v, k_Gravity), Is.InRange(ThrowAssist.MinLaunchAngle, 85f));
        }

        [Test]
        public void ZeroStrength_ReturnsTheRawThrow()
        {
            var raw = new Vector3(0.4f, 3.2f, 3.1f);
            var result = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 0f, 1.2f, 40f, out var didAssist, out _);
            Assert.IsFalse(didAssist);
            Assert.AreEqual(raw, result);
        }

        [Test]
        public void ThrowPointingAway_IsUntouched()
        {
            var sideways = new Vector3(4f, 3f, 0.5f);   // ~83 degrees off to the side
            var backwards = new Vector3(0f, 3f, -4f);
            foreach (var raw in new[] { sideways, backwards })
            {
                var result = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 1f, 1.2f, 40f, out var didAssist, out _);
                Assert.IsFalse(didAssist);
                Assert.AreEqual(raw, result);
            }
        }

        [Test]
        public void SlowToss_IsUntouched()
        {
            var raw = new Vector3(0f, 0.5f, 0.6f);
            var result = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 1f, 1.2f, 40f, out var didAssist, out _);
            Assert.IsFalse(didAssist);
            Assert.AreEqual(raw, result);
        }

        [Test]
        public void PartialStrength_BlendsBetweenRawAndIdeal()
        {
            var raw = new Vector3(0.4f, 3.2f, 3.1f);
            var full = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 1f, 1.2f, 40f, out _, out _);
            var half = ThrowAssist.Apply(raw, k_From, k_Target, k_Gravity, 0.5f, 1.2f, 40f, out _, out _);
            Assert.Less(Vector3.Distance(half, Vector3.Lerp(raw, full, 0.5f)), 1e-3f);
        }

        [Test]
        public void ApplyAssist_LeavesDropsAloneAndCapsSpin()
        {
            var drop = ThrowCalculator.Compute(true, Vector3.forward * 0.05f, Vector3.zero, m_Settings, 1f);
            var dropAfter = ThrowCalculator.ApplyAssist(drop, k_From, _ => k_Target, k_Gravity, 1f, m_Settings);
            Assert.AreEqual(drop.linearVelocity, dropAfter.linearVelocity);
            Assert.IsFalse(dropAfter.wasAssisted);

            var shot = ThrowCalculator.Compute(true, new Vector3(0.3f, 4f, 4f), Vector3.up * 40f, m_Settings, 1f);
            var assisted = ThrowCalculator.ApplyAssist(shot, k_From, _ => k_Target, k_Gravity, 0.8f, m_Settings);
            Assert.IsTrue(assisted.wasAssisted);
            Assert.LessOrEqual(assisted.angularVelocity.magnitude, m_Settings.assistMaxSpin + 1e-3f);
            // Backspin: top of the ball moves back toward the shooter.
            var top = Vector3.Cross(assisted.angularVelocity, Vector3.up * 0.12f);
            Assert.Less(top.z, 0f);
        }

        [Test]
        public void ApplyAssist_LeadsAMovingTarget()
        {
            var shot = ThrowCalculator.Compute(true, new Vector3(0f, 4.5f, 4.2f), Vector3.zero, m_Settings, 1f);
            // Target moving +X at 1 m/s.
            var assisted = ThrowCalculator.ApplyAssist(shot, k_From, s => k_Target + Vector3.right * s, k_Gravity, 1f, m_Settings);
            Assert.IsTrue(assisted.wasAssisted);
            Assert.Greater(assisted.linearVelocity.x, 0.3f, "aims ahead of the moving hoop");
        }

        [Test]
        public void Assist_IsAlwaysEasy_UnlessZoneIsOn()
        {
            ThrowAssistSetting.ResetCache();
            try
            {
                Assert.AreEqual(ThrowAssistLevel.Easy, ThrowAssistSetting.Level);
                Assert.AreEqual(0.8f, ThrowAssistSetting.Strength, 1e-6f);
                Assert.IsFalse(ThrowAssistSetting.IsGodMode);
                ThrowAssistSetting.GodModeArmed = true;
                Assert.AreEqual(ThrowAssistLevel.GodMode, ThrowAssistSetting.Level);
                Assert.IsTrue(ThrowAssistSetting.IsGodMode);
                ThrowAssistSetting.GodModeArmed = false;
                Assert.AreEqual(ThrowAssistLevel.Easy, ThrowAssistSetting.Level, "back to EASY after the ZONE basket");
                Assert.AreEqual(2, System.Enum.GetValues(typeof(ThrowAssistLevel)).Length, "no NORMAL / OFF levels");
            }
            finally
            {
                ThrowAssistSetting.ResetCache();
            }
        }

        [Test]
        public void Grades_FollowTheThresholds()
        {
            var thresholds = new Vector3Int(60, 40, 20);
            Assert.AreEqual("S", QuickPlayGame.GradeFor(60, thresholds));
            Assert.AreEqual("A", QuickPlayGame.GradeFor(45, thresholds));
            Assert.AreEqual("B", QuickPlayGame.GradeFor(20, thresholds));
            Assert.AreEqual("C", QuickPlayGame.GradeFor(3, thresholds));
        }
    }
}
