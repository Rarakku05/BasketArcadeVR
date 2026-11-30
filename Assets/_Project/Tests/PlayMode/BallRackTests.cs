using System.Collections;
using System.Linq;
using System.Reflection;
using BasketArcade.Basketball;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>Ball rack, pooling, replenishment and recycling.</summary>
    public class BallRackTests
    {
        const int k_Slots = 5;
        TestWorld m_World;
        BasketballPool m_Pool;
        BasketballRack m_Rack;
        Transform[] m_SlotTransforms;

        [SetUp]
        public void SetUp() => m_World = new TestWorld();

        [TearDown]
        public void TearDown() => m_World.Cleanup();

        IEnumerator BuildRack(int poolSize, float refillDelay = 0.1f)
        {
            m_World.Floor();
            var root = m_World.Track(new GameObject("Test Rack"));
            root.SetActive(false); // configure before Awake/Start run

            m_SlotTransforms = new Transform[k_Slots];
            for (var i = 0; i < k_Slots; i++)
            {
                var slot = new GameObject($"Slot {i}").transform;
                slot.SetParent(root.transform, false);
                slot.position = new Vector3((i - 2) * 0.4f, 0.125f, 0f);
                m_SlotTransforms[i] = slot;
            }

            m_Pool = root.AddComponent<BasketballPool>();
            m_Pool.Configure(TestWorld.LoadAsset<GameObject>(TestWorld.BallPrefabPath).GetComponent<Ball>(), poolSize);
            m_Rack = root.AddComponent<BasketballRack>();
            m_Rack.Configure(m_Pool, m_SlotTransforms);
            m_Rack.RefillDelay = refillDelay;
            root.SetActive(true);

            yield return null; // Start fills the rack
            yield return TestWorld.FixedSteps(10);
        }

        Ball OccupantOf(int slot) =>
            m_Pool.All.FirstOrDefault(b => b.gameObject.activeInHierarchy && b.State == BasketballState.Ready &&
                                           Vector3.Distance(b.transform.position, m_SlotTransforms[slot].position) < 0.2f);

        int FilledSlots() => Enumerable.Range(0, k_Slots).Count(i => OccupantOf(i) != null);

        static void ThrowAway(Ball ball, Vector3 velocity) => ball.ApplyRelease(TestWorld.Launch(velocity));

        [UnityTest]
        public IEnumerator Rack_StartsWithFiveDistinctBalls()
        {
            yield return BuildRack(8);

            Assert.AreEqual(k_Slots, m_Pool.InUseCount);
            var occupants = Enumerable.Range(0, k_Slots).Select(OccupantOf).ToArray();
            Assert.IsTrue(occupants.All(b => b != null), "every slot should hold a ball");
            Assert.AreEqual(k_Slots, occupants.Distinct().Count(), "no ball may sit in two slots");
            Assert.AreEqual(8, Object.FindObjectsByType<Ball>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                "all balls are created up front by the pool");
        }

        [UnityTest]
        public IEnumerator TakenBall_IsReplenished()
        {
            yield return BuildRack(8);
            var taken = OccupantOf(0);
            ThrowAway(taken, new Vector3(0f, 2f, 3f));

            yield return new WaitForSeconds(0.4f);

            var replacement = OccupantOf(0);
            Assert.IsNotNull(replacement, "slot 0 was not refilled");
            Assert.AreNotSame(taken, replacement);
            Assert.AreEqual(k_Slots + 1, m_Pool.InUseCount, "thrown ball stays in play while it is in bounds");
        }

        [UnityTest]
        public IEnumerator ActiveBalls_NeverExceedPool_AndRackKeepsRefilling()
        {
            const int poolSize = 6;
            yield return BuildRack(poolSize);
            var created = Object.FindObjectsByType<Ball>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

            for (var round = 0; round < 4; round++)
            {
                for (var slot = 0; slot < 3; slot++)
                {
                    var ball = OccupantOf(slot);
                    if (ball != null)
                        ThrowAway(ball, new Vector3(0f, 1f, 4f));
                }

                for (var i = 0; i < 30; i++)
                {
                    yield return null;
                    Assert.LessOrEqual(m_Pool.InUseCount, poolSize);
                }
                yield return new WaitForSeconds(0.3f);
            }

            Assert.AreEqual(k_Slots, FilledSlots(), "oldest free balls should be recycled so the rack refills");
            Assert.AreEqual(created, Object.FindObjectsByType<Ball>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                "no balls may be instantiated during play");
        }

        [UnityTest]
        public IEnumerator BallBelowKillHeight_IsRecycled()
        {
            yield return BuildRack(8);
            var ball = OccupantOf(1);
            var recycled = false;
            m_Rack.BallRecycled += b => recycled |= b == ball;
            ThrowAway(ball, Vector3.zero);
            ball.Body.position = new Vector3(0f, -5f, 0f);
            ball.transform.position = ball.Body.position;
            yield return null;
            yield return null;

            // The pool may legitimately hand the same ball straight back to refill the slot, so check the event.
            Assert.IsTrue(recycled, "fallen ball should be returned to the pool");
        }

        [UnityTest]
        public IEnumerator RestingMissedBall_IsRecycledAfterRestTime()
        {
            yield return BuildRack(8);
            typeof(BasketballRack).GetField("m_RestReturnTime", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(m_Rack, 0.5f);

            var ball = OccupantOf(2);
            var recycledAt = -1f;
            m_Rack.BallRecycled += b => { if (b == ball && recycledAt < 0f) recycledAt = Time.time; };
            ThrowAway(ball, Vector3.zero);
            ball.Body.position = new Vector3(0f, 0.125f, 2f); // lying on the floor, away from the rack
            ball.transform.position = ball.Body.position;
            var placedAt = Time.time;

            yield return new WaitForSeconds(0.3f);
            Assert.Less(recycledAt, 0f, "recycled too early");
            yield return new WaitForSeconds(0.8f);
            Assert.GreaterOrEqual(recycledAt, 0f,
                $"resting ball should be recycled (state {ball.State}, v={ball.Body.linearVelocity}, p={ball.Body.position})");
            Assert.GreaterOrEqual(recycledAt - placedAt, 0.45f);
        }

        [UnityTest]
        public IEnumerator ResetRack_ReturnsEverythingAndRefills()
        {
            yield return BuildRack(8);
            ThrowAway(OccupantOf(0), new Vector3(0f, 2f, 3f));
            ThrowAway(OccupantOf(4), new Vector3(0f, 2f, 3f));
            yield return new WaitForSeconds(0.3f);
            Assert.Greater(m_Pool.InUseCount, k_Slots);

            m_Rack.ResetRack();
            yield return TestWorld.FixedSteps(5);

            Assert.AreEqual(k_Slots, m_Pool.InUseCount);
            Assert.AreEqual(k_Slots, FilledSlots());
            Assert.IsTrue(m_Pool.All.Where(b => b.gameObject.activeSelf).All(b => b.ShotId >= 0 && b.State == BasketballState.Ready));
        }
    }
}
