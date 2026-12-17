using System.Collections;
using BasketArcade.Basketball;
using BasketArcade.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>
    /// End-to-end grab and throw through the real XR Interaction Toolkit pipeline: an XRDirectInteractor
    /// detects the ball by overlap, selects it when its (manually driven) grip input is pressed,
    /// carries it while the hand moves, and throws it on release. Only the controller pose and grip
    /// button are simulated; everything else is the production code path.
    /// </summary>
    public class GrabAndThrowTests
    {
        TestWorld m_World;
        XRInteractionManager m_Manager;
        BasketballThrowSettings m_Settings;
        int m_PreviousFrameRate;

        [SetUp]
        public void SetUp()
        {
            m_World = new TestWorld();
            m_PreviousFrameRate = Application.targetFrameRate;
            Application.targetFrameRate = 90;
            foreach (var stale in Object.FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
                Object.DestroyImmediate(stale.gameObject); // one manager only, or the ball and hands could register with different ones
            m_Manager = m_World.Track(new GameObject("Test Interaction Manager")).AddComponent<XRInteractionManager>();
            m_Settings = TestWorld.LoadAsset<BasketballThrowSettings>(TestWorld.ThrowSettingsPath);
            m_World.Floor();
        }

        [TearDown]
        public void TearDown()
        {
            Application.targetFrameRate = m_PreviousFrameRate;
            m_World.Cleanup();
        }

        XRDirectInteractor CreateHand(string name, InteractorHandedness handedness, Vector3 position)
        {
            var hand = m_World.Track(new GameObject(name));
            hand.SetActive(false); // XRDirectInteractor picks its detection mode in Awake, so configure first
            hand.transform.position = position;
            var sphere = hand.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.09f;
            var interactor = hand.AddComponent<XRDirectInteractor>();
            interactor.interactionManager = m_Manager;
            interactor.handedness = handedness;
            interactor.improveAccuracyWithSphereCollider = true;
            interactor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
            hand.SetActive(true);
            Assert.IsTrue(interactor.usingSphereColliderAccuracyImprovement, "interactor should use sphere overlap detection like the rig prefab");
            return interactor;
        }

        static void SetGrip(XRDirectInteractor hand, bool pressed)
        {
            // Takes effect next frame, with the pressed/released edge, like a real grip button.
            hand.selectInput.QueueManualState(pressed, pressed ? 1f : 0f);
        }

        Vector3 ExpectedRelease(Vector3 handVelocity)
        {
            var scaled = handVelocity * (m_Settings.velocityScale * m_Settings.ClampSensitivity(ThrowSensitivity.Value));
            return Vector3.ClampMagnitude(scaled, m_Settings.maxReleaseSpeed);
        }

        static string Describe(XRDirectInteractor hand, BasketballGrabInteractable grab) =>
            $"hovered={hand.interactablesHovered.Count} selectActive={hand.isSelectActive} performed={hand.selectInput.ReadIsPerformed()} " +
            $"targets={hand.hasHover} handPos={hand.transform.position} ballPos={grab.transform.position} registered={grab.interactionManager != null} sleeping={grab.GetComponent<Rigidbody>().IsSleeping()} " +
            $"overlap=[{string.Join(",", System.Linq.Enumerable.Select(Physics.OverlapSphere(hand.transform.position, 0.09f), c => c.name))}] " +
            $"colliderEnabled={grab.GetComponent<Collider>().enabled} mgrMatch={grab.interactionManager == hand.interactionManager} layers={grab.interactionLayers.value}/{hand.interactionLayers.value} hoverActive={hand.isHoverActive}";

        static IEnumerator WaitUntilSelected(BasketballGrabInteractable grab, IXRSelectInteractor by, int maxFrames = 60)
        {
            for (var i = 0; i < maxFrames && !(grab.isSelected && grab.interactorsSelecting.Contains(by)); i++)
                yield return null;
        }

        /// <summary>
        /// Throwing motion that lets go of the grip while the hand is still moving, as a real player does.
        /// (Releasing after the hand stopped would include stationary samples and measure a slower throw.)
        /// </summary>
        static IEnumerator ThrowWith(XRDirectInteractor hand, Vector3 velocity, float duration)
        {
            var start = Time.time;
            var released = false;
            while (Time.time < start + duration + 0.06f)
            {
                yield return null;
                hand.transform.position += velocity * Time.deltaTime;
                if (!released && Time.time >= start + duration)
                {
                    SetGrip(hand, false);
                    released = true;
                }
            }
        }

        static IEnumerator MoveHand(Transform hand, Vector3 velocity, float duration)
        {
            var end = Time.time + duration;
            while (Time.time < end)
            {
                yield return null;
                hand.position += velocity * Time.deltaTime;
            }
        }

        static readonly InteractorHandedness[] s_Hands = { InteractorHandedness.Left, InteractorHandedness.Right };

        [UnityTest]
        public IEnumerator EitherHand_CanPickUpCarryAndThrow([ValueSource(nameof(s_Hands))] InteractorHandedness handedness)
        {
            var ball = m_World.SpawnBall(new Vector3(0f, 0.125f, 0f));
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            yield return TestWorld.FixedSteps(5); // settle on the floor

            var hand = CreateHand($"{handedness} Hand", handedness, ball.transform.position);
            yield return TestWorld.FixedSteps(3);
            SetGrip(hand, true);
            yield return WaitUntilSelected(grab, hand);

            Assert.IsTrue(grab.isSelected, "ball was not picked up. " + Describe(hand, grab));
            Assert.AreEqual(BasketballState.Held, ball.State);
            Assert.AreSame(hand, grab.TrackedInteractor);

            // Lift, then a throwing motion up and forward.
            yield return MoveHand(hand.transform, Vector3.up * 1.5f, 0.6f);
            var offsetWhileHeld = ball.transform.position - hand.transform.position;
            var handVelocity = new Vector3(0.3f, 3.5f, 4.5f);
            yield return MoveHand(hand.transform, handVelocity, 0.25f);
            // The test moves the hand after XRI's update in the same frame, so the ball follows one frame later.
            yield return null;
            var carryError = Vector3.Distance(ball.transform.position - hand.transform.position, offsetWhileHeld);
            Assert.That(carryError, Is.LessThan(0.02f), "ball should stay locked to the hand while held");

            yield return ThrowWith(hand, handVelocity, 0.15f); // keeps moving through release
            for (var i = 0; i < 3; i++)
                yield return null;

            Assert.IsFalse(grab.isSelected, "ball was not released");
            Assert.AreEqual(BasketballState.Free, ball.State);
            Assert.AreEqual(1, ball.ShotId);
            Assert.IsFalse(ball.Body.isKinematic);
            Assert.IsTrue(ball.Body.useGravity);

            var expected = ExpectedRelease(handVelocity);
            var applied = ball.LastRelease.linearVelocity;
            Assert.That(Vector3.Distance(applied, expected), Is.LessThan(expected.magnitude * 0.05f),
                $"release velocity {applied} expected {expected}");
            Assert.Less(Vector3.Dot(Vector3.Cross(ball.LastRelease.angularVelocity, Vector3.up), Vector3.forward), 0f,
                "forward throw should carry backspin");

            // The ball actually flies: after 0.2 s it has moved forward roughly as launched.
            var releasePosition = ball.LastReleasePosition;
            yield return new WaitForSeconds(0.2f);
            var travelled = ball.transform.position.z - releasePosition.z;
            Assert.That(travelled, Is.GreaterThan(expected.z * 0.15f), $"ball travelled {travelled:F2} m forward");
        }

        [UnityTest]
        public IEnumerator HandOff_BetweenHands_ThrowsWithTheReceivingHand()
        {
            var ball = m_World.SpawnBall(new Vector3(0f, 0.125f, 0f));
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            yield return TestWorld.FixedSteps(5);

            var left = CreateHand("Left Hand", InteractorHandedness.Left, ball.transform.position);
            yield return TestWorld.FixedSteps(3);
            SetGrip(left, true);
            yield return WaitUntilSelected(grab, left);
            Assert.IsTrue(grab.isSelected);

            yield return MoveHand(left.transform, Vector3.up * 2f, 0.5f);

            var right = CreateHand("Right Hand", InteractorHandedness.Right, ball.transform.position);
            yield return TestWorld.FixedSteps(3);
            SetGrip(right, true);
            yield return WaitUntilSelected(grab, right);
            SetGrip(left, false);
            yield return null;

            Assert.AreSame(right, grab.TrackedInteractor, "the right hand should now hold the ball");
            Assert.AreEqual(0, ball.ShotId, "a hand-off must not count as a shot");

            var handVelocity = new Vector3(-0.5f, 3f, 4f);
            yield return ThrowWith(right, handVelocity, 0.25f);
            for (var i = 0; i < 3; i++)
                yield return null;

            var expected = ExpectedRelease(handVelocity);
            Assert.AreEqual(1, ball.ShotId);
            Assert.That(Vector3.Distance(ball.LastRelease.linearVelocity, expected), Is.LessThan(expected.magnitude * 0.05f),
                $"release {ball.LastRelease.linearVelocity} expected {expected}");
        }

        [UnityTest]
        public IEnumerator StillHand_ReleaseIsAGentleDrop()
        {
            var ball = m_World.SpawnBall(new Vector3(0f, 0.125f, 0f));
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            yield return TestWorld.FixedSteps(5);
            var hand = CreateHand("Hand", InteractorHandedness.Right, ball.transform.position);
            yield return TestWorld.FixedSteps(3);
            SetGrip(hand, true);
            yield return WaitUntilSelected(grab, hand);
            yield return MoveHand(hand.transform, Vector3.up, 0.5f);
            yield return new WaitForSeconds(0.35f); // hold still, longer than the 0.2 s peak window

            SetGrip(hand, false);
            for (var i = 0; i < 3; i++)
                yield return null;

            Assert.IsTrue(ball.LastRelease.isDrop, $"release speed {ball.LastRelease.ReleaseSpeed:F2} m/s");
            Assert.Less(ball.LastRelease.ReleaseSpeed, m_Settings.dropSpeedThreshold);
        }

        [UnityTest]
        public IEnumerator ImplausiblyFastHand_IsClampedToMaxReleaseSpeed()
        {
            var ball = m_World.SpawnBall(new Vector3(0f, 0.125f, 0f));
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            yield return TestWorld.FixedSteps(5);
            var hand = CreateHand("Hand", InteractorHandedness.Right, ball.transform.position);
            yield return TestWorld.FixedSteps(3);
            SetGrip(hand, true);
            yield return WaitUntilSelected(grab, hand);
            yield return MoveHand(hand.transform, Vector3.up * 2f, 0.4f);

            yield return ThrowWith(hand, new Vector3(0f, 10f, 40f), 0.12f);
            for (var i = 0; i < 3; i++)
                yield return null;

            Assert.IsTrue(ball.LastRelease.wasClamped);
            Assert.That(ball.LastRelease.ReleaseSpeed, Is.EqualTo(m_Settings.maxReleaseSpeed).Within(1e-3f));
        }
    }
}
