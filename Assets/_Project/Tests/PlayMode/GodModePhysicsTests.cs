using System.Collections;
using BasketArcade.Basketball;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>God Mode launches flown by the real physics engine with the real ball prefab.</summary>
    public class GodModePhysicsTests
    {
        TestWorld m_World;

        [SetUp]
        public void SetUp() => m_World = new TestWorld();

        [TearDown]
        public void TearDown() => m_World.Cleanup();

        static readonly Vector3 k_Centre = new Vector3(0f, 2.40f, 2.615f);

        [UnityTest]
        public IEnumerator GodModeShot_DropsThroughTheHoopCentre_InRealPhysics(
            [ValueSource(nameof(s_From))] Vector3 from)
        {
            var ball = m_World.SpawnBall(from);
            var damping = ball.PhysicsSettings != null ? ball.PhysicsSettings.linearDamping : 0f;
            Assert.IsTrue(ThrowAssist.TrySolveGodMode(from, _ => k_Centre, Physics.gravity, out var v, out _,
                Time.fixedDeltaTime, damping));
            ball.ApplyRelease(TestWorld.Launch(v));

            var previous = ball.Body.position;
            for (var i = 0; i < 400; i++)
            {
                yield return new WaitForFixedUpdate();
                var p = ball.Body.position;
                if (previous.y > k_Centre.y && p.y <= k_Centre.y && ball.Body.linearVelocity.y < 0f)
                {
                    var k = (previous.y - k_Centre.y) / Mathf.Max(1e-6f, previous.y - p.y);
                    var crossing = Vector3.Lerp(previous, p, k);
                    var miss = new Vector2(crossing.x - k_Centre.x, crossing.z - k_Centre.z).magnitude;
                    Assert.Less(miss, 0.04f, $"from {from}: crossed {miss * 100f:F1} cm from the centre");
                    yield break;
                }
                previous = p;
            }
            Assert.Fail($"from {from}: never came down through the rim height");
        }

        static readonly Vector3[] s_From =
        {
            new Vector3(0.1f, 1.4f, 0.2f),
            new Vector3(0f, 1.5f, -3.385f),
            new Vector3(-3.5f, 1.3f, -2.2f),
        };
    }
}
