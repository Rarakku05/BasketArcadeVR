using BasketArcade.Basketball;
using BasketArcade.Hoop;
using NUnit.Framework;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    /// <summary>FIBA 3-point rule and "which hoop is this throw for" on the two-hoop court.</summary>
    public class CourtRulesTests
    {
        const float Arc = 6.75f;
        const float Corner = 6.6f;

        [TestCase(6.80f, 0f, true)]    // top of the key, behind the arc
        [TestCase(6.70f, 0f, false)]   // just inside the arc
        [TestCase(5.80f, 0f, false)]   // free throw
        [TestCase(6.65f, 6.62f, true)] // corner: inside the arc radius but past the corner line
        [TestCase(6.65f, -6.62f, true)]
        [TestCase(6.65f, 6.50f, false)]
        public void ThreePointRule(float distance, float lateral, bool expected) =>
            Assert.AreEqual(expected, HoopScoreDetector.IsThreePoint(distance, lateral, Arc, Corner));

        [Test]
        public void NoCornerRuleWhenCornerOffsetIsZero() =>
            Assert.IsFalse(HoopScoreDetector.IsThreePoint(6.7f, 6.7f, Arc, 0f));

        sealed class FakeHoop : IThrowAssistTarget
        {
            readonly Vector3 m_Centre;
            public FakeHoop(Vector3 centre) => m_Centre = centre;
            public Vector3 AimPoint(float secondsAhead) => m_Centre;
            public Vector3 CentrePoint(float secondsAhead) => m_Centre;
        }

        static readonly FakeHoop k_Main = new FakeHoop(new Vector3(0f, 3.05f, 12.425f));
        static readonly FakeHoop k_Far = new FakeHoop(new Vector3(0f, 3.05f, -12.425f));
        static readonly IThrowAssistTarget[] k_Both = { k_Main, k_Far };

        [Test]
        public void ThrowTowardAHoopPicksThatHoop()
        {
            var from = new Vector3(0f, 1.5f, 0f);
            Assert.AreSame(k_Main, ThrowAssist.PickTarget(k_Both, from, new Vector3(0f, 1f, 1f), Vector3.back));
            Assert.AreSame(k_Far, ThrowAssist.PickTarget(k_Both, from, new Vector3(0.2f, 1f, -1f), Vector3.forward));
        }

        [Test]
        public void SidewaysThrowFallsBackToWhereThePlayerLooks()
        {
            var from = new Vector3(0f, 1.5f, 3f);
            Assert.AreSame(k_Far, ThrowAssist.PickTarget(k_Both, from, Vector3.right, Vector3.back));
            Assert.AreSame(k_Main, ThrowAssist.PickTarget(k_Both, from, Vector3.right, Vector3.forward));
        }

        [Test]
        public void StraightUpThrowStillGetsAHoop()
        {
            var from = new Vector3(0f, 1.5f, 8f);
            Assert.AreSame(k_Main, ThrowAssist.PickTarget(k_Both, from, Vector3.up, new Vector3(0f, -0.2f, 1f)));
        }

        [Test]
        public void SingleOrNoHoop()
        {
            Assert.AreSame(k_Main, ThrowAssist.PickTarget(new IThrowAssistTarget[] { k_Main }, Vector3.zero, Vector3.back, Vector3.back));
            Assert.IsNull(ThrowAssist.PickTarget(new IThrowAssistTarget[0], Vector3.zero, Vector3.forward, Vector3.forward));
        }
    }
}
