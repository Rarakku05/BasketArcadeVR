using System.Collections;
using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.Utilities;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>Loads the real physics test scene and checks it runs: rack fills, balls rest, launcher shots behave.</summary>
    public class TestPhysicsSceneTests
    {
        const string k_Scene = "TestPhysics";

        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            yield return SceneManager.LoadSceneAsync(k_Scene, LoadSceneMode.Single);
            yield return new WaitForSeconds(1.5f); // let balls settle in the rack
        }

        [Test]
        public void Scene_HasRigAndFullRackOfRestingBalls()
        {
            Assert.IsNotNull(Object.FindFirstObjectByType<XROrigin>());
            var rack = Object.FindFirstObjectByType<BasketballRack>();
            Assert.IsNotNull(rack);
            Assert.AreEqual(5, rack.Pool.InUseCount);

            foreach (var ball in rack.Pool.All.Where(b => b.gameObject.activeSelf))
            {
                Assert.AreEqual(BasketballState.Ready, ball.State);
                Assert.IsTrue(ball.IsResting, $"{ball.name} is still moving: {ball.Body.linearVelocity}");
                Assert.Greater(ball.transform.position.y, 0.8f, $"{ball.name} fell out of the rack");
            }
        }

        [UnityTest]
        public IEnumerator LauncherPresets_StayInsideTheRoom_AndHitTheFixture()
        {
            var launcher = Object.FindFirstObjectByType<ThrowTestLauncher>();
            Assert.IsNotNull(launcher);
            var rack = Object.FindFirstObjectByType<BasketballRack>();

            var hitNames = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; i < launcher.Presets.Length; i++)
            {
                rack.ResetRack();
                yield return null;
                var ball = launcher.Fire(i);
                Assert.IsNotNull(ball, $"preset {i} did not fire");
                ball.Impacted += (_, collision, _) => hitNames.Add(collision.collider.name);

                var maxDistance = 0f;
                for (var step = 0; step < 180; step++) // 2 s
                {
                    yield return new WaitForFixedUpdate();
                    if (!ball.gameObject.activeSelf)
                        break;
                    var p = ball.transform.position;
                    maxDistance = Mathf.Max(maxDistance, Mathf.Abs(p.x), p.z);
                    Assert.Greater(p.y, -0.05f, $"preset {i}: ball fell through the floor at {p}");
                    Assert.Less(p.z, 6.0f, $"preset {i}: ball passed through the back wall at {p}");
                }
            }

            Assert.IsTrue(hitNames.Contains("Backboard") || hitNames.Any(n => n.StartsWith("Rim Collider")),
                $"no preset touched the hoop fixture. Hit: {string.Join(", ", hitNames)}");
        }
    }
}
