using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>
    /// Ball flight, bounce and collision tests using the real basketball prefab and project physics settings.
    /// </summary>
    public class BasketballPhysicsTests
    {
        TestWorld m_World;

        [SetUp]
        public void SetUp() => m_World = new TestWorld();

        [TearDown]
        public void TearDown() => m_World.Cleanup();

        [UnityTest]
        public IEnumerator FreeFall_MatchesGravity()
        {
            var ball = m_World.SpawnBall(new Vector3(0f, 50f, 0f));
            ball.ApplyRelease(TestWorld.Launch(Vector3.zero));
            var start = ball.Body.position;

            const int steps = 45; // 0.5 s at 90 Hz
            yield return TestWorld.FixedSteps(steps);

            var t = steps * Time.fixedDeltaTime;
            var expectedDrop = 0.5f * 9.81f * t * t;
            var actualDrop = start.y - ball.Body.position.y;
            Assert.That(actualDrop, Is.EqualTo(expectedDrop).Within(0.05f), $"dropped {actualDrop:F3} m in {t:F3} s");
            Assert.That(Mathf.Abs(ball.Body.position.x) + Mathf.Abs(ball.Body.position.z), Is.LessThan(1e-3f));
        }

        [UnityTest]
        public IEnumerator Throw_FollowsBallisticPath_AndKeepsBackspin()
        {
            var ball = m_World.SpawnBall(new Vector3(0f, 20f, 0f));
            var velocity = new Vector3(0f, 5f, 5f);
            var spin = new Vector3(-20f, 0f, 0f); // 3.2 rev/s backspin, above Unity's default 7 rad/s clamp
            ball.ApplyRelease(TestWorld.Launch(velocity, spin));
            var start = ball.Body.position;

            yield return TestWorld.FixedSteps(1);
            Assert.That(ball.Body.angularVelocity.magnitude, Is.GreaterThan(19f), "spin was clamped; maxAngularVelocity not applied");

            const int steps = 54; // 0.6 s
            yield return TestWorld.FixedSteps(steps - 1);
            var t = steps * Time.fixedDeltaTime;
            var expected = start + velocity * t + 0.5f * Physics.gravity * t * t;
            var error = Vector3.Distance(ball.Body.position, expected);
            Assert.That(error, Is.LessThan(0.08f), $"position {ball.Body.position} expected {expected}");
        }

        [UnityTest]
        public IEnumerator Drop_BouncesWithBasketballRestitution_AndNeverSinksIntoFloor()
        {
            m_World.Floor();
            const float dropHeight = 1.5f; // bottom of the ball
            var ball = m_World.SpawnBall(new Vector3(0f, dropHeight + 0.12f, 0f));
            ball.ApplyRelease(TestWorld.Launch(Vector3.zero));

            var lowest = float.MaxValue;
            var bounced = false;
            var reboundPeak = 0f;
            for (var i = 0; i < 270; i++) // 3 s
            {
                yield return new WaitForFixedUpdate();
                var y = ball.Body.position.y;
                lowest = Mathf.Min(lowest, y);
                if (!bounced && ball.Body.linearVelocity.y > 0.5f)
                    bounced = true;
                if (bounced)
                {
                    reboundPeak = Mathf.Max(reboundPeak, y);
                    if (ball.Body.linearVelocity.y < -0.5f)
                        break;
                }
            }

            Assert.IsTrue(bounced, "ball did not bounce");
            Assert.That(lowest, Is.GreaterThan(0.12f - 0.015f), $"ball sank into the floor (centre reached {lowest:F3})");
            var ratio = (reboundPeak - 0.12f) / dropHeight;
            // Real basketball on hardwood: rebound height roughly 0.55-0.7 of drop height.
            Assert.That(ratio, Is.InRange(0.45f, 0.8f), $"rebound ratio {ratio:F2}");
        }

        static readonly float[] s_FastSpeeds = { 8f, 14f, 20f, 30f };

        [UnityTest]
        public IEnumerator FastBall_DoesNotTunnelThroughBackboard([ValueSource(nameof(s_FastSpeeds))] float speed)
        {
            const float boardFront = 2f;
            m_World.Box("Test Backboard", new Vector3(0f, 1f, boardFront + 0.02f), new Vector3(1.2f, 0.9f, 0.04f));
            var ball = m_World.SpawnBall(new Vector3(0f, 1f, 0f));
            ball.Body.useGravity = false;
            ball.ApplyRelease(TestWorld.Launch(new Vector3(0f, 0f, speed)));

            var furthest = float.MinValue;
            for (var i = 0; i < 90; i++)
            {
                yield return new WaitForFixedUpdate();
                furthest = Mathf.Max(furthest, ball.Body.position.z);
            }

            Assert.That(furthest, Is.LessThan(boardFront - 0.12f + 0.02f), $"ball centre reached z={furthest:F3} (board face at {boardFront})");
            Assert.Less(ball.Body.linearVelocity.z, 0f, "ball should rebound off the board");
        }

        static readonly object[] s_RimShots =
        {
            new object[] { 4f, 0f }, new object[] { 8f, 0f }, new object[] { 14f, 0f },
            new object[] { 8f, 0.06f }, new object[] { 14f, -0.06f }, new object[] { 14f, 0.1f },
        };

        [UnityTest]
        public IEnumerator FastBall_DoesNotClipThroughRim([ValueSource(nameof(s_RimShots))] object[] shot)
        {
            var speed = (float)shot[0];
            var heightOffset = (float)shot[1];
            var rimCentre = new Vector3(0f, 1.5f, 2f);
            const float ringRadius = 0.235f, tube = 0.01f, ballRadius = 0.12f;
            m_World.Rim(rimCentre, ringRadius, tube);

            // Aim the ball centre at the front of the rim tube.
            var ball = m_World.SpawnBall(new Vector3(0f, rimCentre.y + heightOffset, 0f));
            ball.Body.useGravity = false;
            ball.ApplyRelease(TestWorld.Launch(new Vector3(0f, 0f, speed)));

            var closest = float.MaxValue;
            for (var i = 0; i < 90; i++)
            {
                yield return new WaitForFixedUpdate();
                closest = Mathf.Min(closest, DistanceToRing(ball.Body.position, rimCentre, ringRadius));
            }

            Assert.That(closest, Is.GreaterThan(ballRadius + tube - 0.012f),
                $"ball came {closest:F3} m from the rim tube centre (contact distance {ballRadius + tube:F3})");
        }

        [UnityTest]
        public IEnumerator BallDroppedThroughRimCentre_PassesCleanly()
        {
            var rimCentre = new Vector3(0f, 1.5f, 0f);
            m_World.Rim(rimCentre);
            var ball = m_World.SpawnBall(rimCentre + Vector3.up * 0.6f);
            ball.ApplyRelease(TestWorld.Launch(Vector3.zero));
            var hits = 0;
            ball.Impacted += (_, _, _) => hits++;

            yield return TestWorld.FixedSteps(60);

            Assert.Less(ball.Body.position.y, rimCentre.y - 0.3f, "ball should fall through a 0.45 m rim");
            Assert.AreEqual(0, hits, "ball touched the rim on a perfect drop");
            Assert.That(Mathf.Abs(ball.Body.position.x) + Mathf.Abs(ball.Body.position.z), Is.LessThan(1e-3f));
        }

        static float DistanceToRing(Vector3 point, Vector3 centre, float ringRadius)
        {
            var local = point - centre;
            var radial = new Vector2(local.x, local.z).magnitude - ringRadius;
            return Mathf.Sqrt(radial * radial + local.y * local.y);
        }
    }
}
