using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.EditorTools;
using BasketArcade.Hoop;
using BasketArcade.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    /// <summary>
    /// The Buzzer Arena court and the title-screen main menu, checked in the built scenes:
    /// hoops at the arena's points, swishing nets, the rack in reach of the player start, fades, and build order.
    /// </summary>
    public class BuzzerArenaTests
    {
        [Test]
        public void NetSwish_GoesDownToFullAndBackToZero()
        {
            Assert.AreEqual(0f, NetSwish.WeightAt(0f, 0.5f, 0.3f));
            Assert.That(NetSwish.WeightAt(0.15f, 0.5f, 0.3f), Is.EqualTo(100f).Within(0.5f));
            Assert.AreEqual(0f, NetSwish.WeightAt(0.5f, 0.5f, 0.3f));
            for (var t = 0f; t <= 0.5f; t += 0.01f)
                Assert.That(NetSwish.WeightAt(t, 0.5f, 0.3f), Is.InRange(-20f, 100.01f));
        }

        [Test]
        public void RimRadius_MatchesTheArenaRim() =>
            Assert.That(BuzzerArenaSetup.RimInnerRadius * 2f, Is.EqualTo(0.457f).Within(1e-4f));

        static void RequireArena()
        {
            if (!BuzzerArenaSetup.Available)
                Assert.Ignore("Buzzer Arena files are not in the project.");
        }

        [Test]
        public void QuickPlay_UsesTheArenaHoops()
        {
            RequireArena();
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var detectors = Object.FindObjectsByType<HoopScoreDetector>(FindObjectsSortMode.None);
            Assert.AreEqual(2, detectors.Length);
            foreach (var detector in detectors)
            {
                Assert.That(detector.Rim.position.y, Is.EqualTo(3.048f).Within(0.02f), "rim top at 3.048 m");
                Assert.That(Mathf.Abs(detector.Rim.position.z), Is.EqualTo(12.725f).Within(0.05f), "rims along Z at the arena's points");
                Assert.That(Mathf.Abs(detector.Rim.position.x), Is.LessThan(0.05f));
                Assert.That(detector.ThreePointDistance, Is.EqualTo(6.75f).Within(1e-3f));
            }
            Assert.IsNotNull(GameObject.Find("Buzzer Arena"), "arena model in the scene");
            Assert.IsNull(GameObject.Find("Arena"), "generated court replaced");

            var nets = Object.FindObjectsByType<NetSwish>(FindObjectsSortMode.None);
            Assert.AreEqual(2, nets.Length, "both arena nets swish");
            foreach (var net in nets)
            {
                Assert.IsFalse(net.gameObject.isStatic, "nets stay non-static");
                var mesh = net.GetComponent<SkinnedMeshRenderer>().sharedMesh;
                Assert.GreaterOrEqual(mesh.GetBlendShapeIndex(NetSwish.ShapeName), 0);
            }

            var main = detectors.OrderByDescending(d => d.Rim.position.z).First();
            var mover = main.GetComponentInParent<HoopMover>();
            Assert.IsNotNull(mover, "main hoop can move");
            Assert.IsTrue(mover.GetComponentsInChildren<Renderer>().Any(r => r.name.StartsWith("Hoop_") && r.name.EndsWith("_Backboard")),
                "arena backboard mesh moves with the main hoop");
        }

        [Test]
        public void QuickPlay_PlayerStartsAtTheFreeThrowLineWithBallsInReach()
        {
            RequireArena();
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var rig = GameObject.Find("XR Rig (Basket Arcade)");
            Assert.IsNotNull(rig);
            Assert.That(rig.transform.position.z, Is.EqualTo(12.725f - 4.19f).Within(0.1f), "free-throw line");
            Assert.That(Vector3.Dot(rig.transform.forward, Vector3.forward), Is.GreaterThan(0.99f), "facing the main hoop");
            var rack = Object.FindFirstObjectByType<BasketballRack>();
            var flat = rack.transform.position - rig.transform.position;
            flat.y = 0f;
            Assert.That(flat.magnitude, Is.LessThan(0.9f), "rack right beside the player");
            Assert.IsNotNull(rig.GetComponentInChildren<ScreenFade>(true), "fade in on arrival");
        }

        [Test]
        public void BallPrefab_HasArenaSkinAndFireSkin()
        {
            RequireArena();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.BallPrefab);
            var skin = prefab.GetComponent<BallSkin>();
            Assert.IsNotNull(skin);
            Assert.IsNotNull(skin.Renderer);
            Assert.That(skin.Renderer.bounds.size.x, Is.EqualTo(0.24f).Within(0.01f), "visual matches the 0.24 m collider");
            var serialized = new SerializedObject(skin);
            Assert.IsNotNull(serialized.FindProperty("m_OnFire").objectReferenceValue);
        }

        [Test]
        public void MainMenu_IsTheFirstSceneAndHasItsOwnArea()
        {
            Assert.AreEqual(MainMenuSceneBuilder.ScenePath, EditorBuildSettings.scenes[0].path);
            Assert.AreEqual(QuickPlaySceneBuilder.ScenePath, EditorBuildSettings.scenes[1].path);
            EditorSceneManager.OpenScene(MainMenuSceneBuilder.ScenePath, OpenSceneMode.Single);
            var rig = GameObject.Find("XR Rig (Basket Arcade)");
            Assert.IsNotNull(rig.GetComponentInChildren<ScreenFade>(true));
            Assert.IsNotNull(Object.FindFirstObjectByType<MainMenuController>());
            Assert.IsNull(Object.FindFirstObjectByType<BasketballRack>(), "no gameplay in the menu");
            if (BuzzerArenaSetup.Available)
                Assert.That(rig.transform.position.y, Is.GreaterThan(8f), "title screen up in the Club Lounge, away from the court");
        }

        [TearDown]
        public void NewScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }
}
