using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.EditorTools;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace BasketArcade.Tests.EditMode
{
    /// <summary>Checks that project configuration and generated assets match the milestone 1-2 spec.</summary>
    public class ProjectConfigurationTests
    {
        [Test]
        public void EditorVersion_Is6000_3_15f1()
        {
            Assert.AreEqual("6000.3.15f1", Application.unityVersion);
        }

        [Test]
        public void Urp_IsTheActivePipeline()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(ProjectPaths.UrpAsset);
            Assert.IsNotNull(asset, "URP asset missing");
            Assert.AreSame(asset, GraphicsSettings.defaultRenderPipeline);
            Assert.AreEqual(4, asset.msaaSampleCount);
            for (var i = 0; i < QualitySettings.names.Length; i++)
                Assert.AreSame(asset, QualitySettings.GetRenderPipelineAssetAt(i), $"quality level {QualitySettings.names[i]}");
        }

        [Test]
        public void ColorSpace_IsLinear() => Assert.AreEqual(ColorSpace.Linear, PlayerSettings.colorSpace);

        [Test]
        public void InputSystem_IsTheActiveInputHandler()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            Assert.Pass();
#else
            Assert.Fail("Active Input Handling must be 'Input System Package (New)'.");
#endif
        }

        [Test]
        public void OpenXR_IsEnabledForWindowsWithQuestControllerProfiles()
        {
            Assert.IsTrue(XRPackageMetadataStore.IsLoaderAssigned(typeof(OpenXRLoader).FullName, BuildTargetGroup.Standalone));
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
            Assert.IsNotNull(settings);
            Assert.IsTrue(settings.GetFeature<OculusTouchControllerProfile>().enabled, "Oculus Touch profile");
            Assert.IsTrue(settings.GetFeature<MetaQuestTouchPlusControllerProfile>().enabled, "Quest Touch Plus profile");
            Assert.AreEqual(OpenXRSettings.RenderMode.SinglePassInstanced, settings.renderMode);
        }

        [Test]
        public void Physics_IsTunedForVR()
        {
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(1f / 90f).Within(1e-5f), "fixed timestep should match 90 Hz");
            // Default 2 m/s kills realistic small bounces; below ~0.5 m/s a resting ball micro-bounces forever (measured).
            Assert.That(Physics.bounceThreshold, Is.InRange(0.5f, 1.5f));
            Assert.That(Physics.defaultMaxAngularSpeed, Is.GreaterThanOrEqualTo(30f), "backspin must not be clamped");
        }
    }

    public class GeneratedAssetTests
    {
        [Test]
        public void PhysicsSettings_MatchSpec()
        {
            var settings = AssetDatabase.LoadAssetAtPath<BasketballPhysicsSettings>(ProjectPaths.BallPhysicsSettings);
            Assert.IsNotNull(settings);
            Assert.That(settings.diameter, Is.EqualTo(0.24f).Within(1e-4f));
            Assert.That(settings.mass, Is.EqualTo(0.62f).Within(1e-4f));
            Assert.That(settings.maxAngularVelocity, Is.GreaterThan(7f));
        }

        [Test]
        public void BasketballPrefab_IsConfiguredForThrowing()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.BallPrefab);
            Assert.IsNotNull(prefab, "Basketball prefab missing");

            var body = prefab.GetComponent<Rigidbody>();
            Assert.That(body.mass, Is.EqualTo(0.62f).Within(1e-4f));
            Assert.IsTrue(body.useGravity);
            Assert.IsFalse(body.isKinematic, "rack balls must be dynamic or XRI would restore kinematic on release");
            Assert.AreEqual(CollisionDetectionMode.ContinuousDynamic, body.collisionDetectionMode);
            Assert.AreEqual(RigidbodyInterpolation.Interpolate, body.interpolation);

            var sphere = prefab.GetComponent<SphereCollider>();
            Assert.That(sphere.radius, Is.EqualTo(0.12f).Within(1e-4f));
            Assert.IsFalse(sphere.isTrigger);
            Assert.AreEqual(Vector3.one, prefab.transform.localScale);

            var ball = prefab.GetComponent<Basketball.Basketball>();
            Assert.IsNotNull(ball.PhysicsSettings);

            var grab = prefab.GetComponent<BasketballGrabInteractable>();
            Assert.IsNotNull(grab);
            Assert.IsNotNull(grab.ThrowSettings);
            Assert.IsFalse(grab.throwOnDetach, "XRI's built-in throw must be off; our release maths applies velocity");
            Assert.IsTrue(grab.useDynamicAttach);

            Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>().Where(c => c.gameObject != prefab), "visual children must not have colliders");
        }

        [Test]
        public void RigPrefab_HasTrackedHeadAndTwoGrabbingHands()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab);
            Assert.IsNotNull(prefab, "XR rig prefab missing");

            var origin = prefab.GetComponent<XROrigin>();
            Assert.IsNotNull(origin);
            Assert.IsNotNull(origin.Camera);
            Assert.AreEqual(XROrigin.TrackingOriginMode.Floor, origin.RequestedTrackingOriginMode);
            AssertDriverBound(origin.Camera.GetComponent<TrackedPoseDriver>(), "head");

            var interactors = prefab.GetComponentsInChildren<XRDirectInteractor>(true);
            Assert.AreEqual(2, interactors.Length);
            CollectionAssert.AreEquivalent(new[] { InteractorHandedness.Left, InteractorHandedness.Right },
                interactors.Select(i => i.handedness));

            foreach (var interactor in interactors)
            {
                Assert.IsNotNull(interactor.selectInput.inputActionReferencePerformed, $"{interactor.name} select action");
                Assert.IsNotNull(interactor.GetComponent<SphereCollider>(), $"{interactor.name} needs a sphere collider");
                Assert.IsNotNull(interactor.GetComponentInParent<HapticImpulsePlayer>(true), $"{interactor.name} haptics");
                AssertDriverBound(interactor.GetComponentInParent<TrackedPoseDriver>(true), interactor.name);
            }

            Assert.IsNotNull(prefab.GetComponent<XR.PlayerHeightCalibrator>());
            Assert.IsNotNull(prefab.GetComponent<UnityEngine.XR.Interaction.Toolkit.Inputs.InputActionManager>());
        }

        static void AssertDriverBound(TrackedPoseDriver driver, string what)
        {
            Assert.IsNotNull(driver, $"{what}: TrackedPoseDriver missing");
            Assert.IsNotNull(driver.positionInput.reference, $"{what}: position action");
            Assert.IsNotNull(driver.rotationInput.reference, $"{what}: rotation action");
        }

        [Test]
        public void TestPhysicsScene_ContainsRigRackAndHoop()
        {
            var scene = EditorSceneManager.OpenScene(ProjectPaths.TestPhysicsScene, OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());

            Assert.AreEqual(1, Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length, "one XR Origin");
            Assert.AreEqual(1, Object.FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None).Length, "one interaction manager");

            var rack = Object.FindFirstObjectByType<BasketballRack>();
            Assert.IsNotNull(rack);
            Assert.AreEqual(5, rack.SlotCount, "spec: five balls initially available");
            Assert.IsNotNull(rack.Pool);
            Assert.GreaterOrEqual(rack.Pool.Size, rack.SlotCount);

            var rim = GameObject.Find("Rim");
            Assert.IsNotNull(rim);
            Assert.AreEqual(24, rim.GetComponentsInChildren<CapsuleCollider>().Length);
            Assert.IsNotNull(GameObject.Find("Backboard")?.GetComponent<BoxCollider>());
        }
    }
}
