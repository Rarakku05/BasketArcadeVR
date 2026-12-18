using System.Linq;
using BasketArcade.EditorTools;
using BasketArcade.Game;
using BasketArcade.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public sealed class ArenaRulesTests
    {
        [Test]
        public void ShotClock_CountsDownOnlyWhileRunning_AndResets()
        {
            var clock = new ShotClock();
            Assert.AreEqual(24f, clock.Remaining);
            Assert.IsFalse(clock.Tick(5f, false));
            Assert.AreEqual(24f, clock.Remaining, "the clock only runs while a ball is held");
            Assert.IsFalse(clock.Tick(10f, true));
            Assert.AreEqual(14f, clock.Remaining, 1e-4f);
            clock.Reset();
            Assert.AreEqual(24f, clock.Remaining);
        }

        [Test]
        public void ShotClock_ReportsTheViolationOnce()
        {
            var clock = new ShotClock();
            Assert.IsFalse(clock.Tick(23.9f, true));
            Assert.IsTrue(clock.Tick(0.2f, true), "violation on the step it reaches 0");
            Assert.IsTrue(clock.Expired);
            Assert.IsFalse(clock.Tick(1f, true), "no second violation until reset");
            Assert.AreEqual("0", clock.Display);
            clock.Reset();
            Assert.IsFalse(clock.Expired);
        }

        [TestCase(24f, "24")]
        [TestCase(23.2f, "24")]
        [TestCase(5.01f, "6")]
        [TestCase(4.95f, "5.0")]
        [TestCase(4.91f, "5.0")]
        [TestCase(4.9f, "4.9")]
        [TestCase(0.04f, "0.1")]
        [TestCase(0f, "0")]
        public void ShotClock_Format(float seconds, string expected) => Assert.AreEqual(expected, ShotClock.Format(seconds));

        [TestCase(60f, "01:00.0")]
        [TestCase(59.99f, "00:59.9")]
        [TestCase(9.47f, "00:09.4")]
        [TestCase(75.5f, "01:15.5")]
        [TestCase(0f, "00:00.0")]
        [TestCase(-1f, "00:00.0")]
        public void GameClock_Format(float seconds, string expected) => Assert.AreEqual(expected, GameClock.Format(seconds));

        [TestCase(0f, "00:00")]
        [TestCase(61.9f, "01:01")]
        [TestCase(600f, "10:00")]
        public void GameClock_FormatElapsed(float seconds, string expected) => Assert.AreEqual(expected, GameClock.FormatElapsed(seconds));

        [Test]
        public void BuzzerBeater_CountsOnlyShotsReleasedBeforeTheBuzzer()
        {
            Assert.IsTrue(BuzzerBeater.Counts(59.8f, 60f, 61.2f), "in the air at the buzzer, in 1.2 s later");
            Assert.IsTrue(BuzzerBeater.Counts(59.8f, 60f, 63f), "right at the end of the grace time");
            Assert.IsFalse(BuzzerBeater.Counts(59.8f, 60f, 63.5f), "too late");
            Assert.IsFalse(BuzzerBeater.Counts(60.1f, 60f, 61f), "released after the buzzer");
            Assert.IsFalse(BuzzerBeater.Counts(58f, 60f, 59f), "an ordinary basket before the buzzer");
        }

        [Test]
        public void NewGameText_HasEnglishAndJapanese()
        {
            foreach (var key in new[] { "msg.buzzerBeater", "msg.shotClock", "msg.shotClockPenalty", "jumbo.threePointer", "jumbo.onFire", "jumbo.money" })
            {
                Assert.AreNotEqual(key, Loc.Get(key, Language.English), key);
                Assert.AreNotEqual(Loc.Get(key, Language.English), Loc.Get(key, Language.Japanese), key);
            }
        }

        [Test]
        public void QuickPlay_ArenaHasJumbotronShotClocksAndCrowd()
        {
            if (!BuzzerArenaSetup.Available)
                Assert.Ignore("Buzzer Arena files are not in the project.");
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var presentation = Object.FindFirstObjectByType<ArenaPresentation>();
            Assert.IsNotNull(presentation, "Arena Presentation missing");
            var so = new SerializedObject(presentation);
            Assert.IsNotNull(so.FindProperty("m_Game").objectReferenceValue);
            Assert.GreaterOrEqual(so.FindProperty("m_JumboTexts").arraySize, 2, "jumbotron faces");
            Assert.AreEqual(2, so.FindProperty("m_ShotClockTexts").arraySize, "one shot clock per hoop");
            Assert.Greater(so.FindProperty("m_Ribbons").arraySize, 0, "LED ribbons");
            Assert.Greater(so.FindProperty("m_CourtLights").arraySize, 0, "court lights");
            Assert.IsNotNull(so.FindProperty("m_Roar").objectReferenceValue, "a crowd roar (or the cheer fallback)");
            Assert.IsNotNull(so.FindProperty("m_HornFallback").objectReferenceValue);

            // The main hoop's shot clock moves with the hoop.
            var mover = Object.FindFirstObjectByType<BasketArcade.Hoop.HoopMover>();
            var clocks = Enumerable.Range(0, 2).Select(i => (TextMeshPro)so.FindProperty("m_ShotClockTexts").GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
            Assert.IsTrue(clocks.Any(c => c.transform.IsChildOf(mover.transform)), "main shot clock not on the moving hoop");
            foreach (var clock in clocks)
            {
                // Faces centre court (its forward points away from the court, toward the end line).
                Assert.Greater(Mathf.Sign(clock.transform.position.z) * clock.transform.forward.z, 0.9f, clock.name);
            }

            // The game no longer writes plain board text over the jumbotron.
            var game = new SerializedObject(Object.FindFirstObjectByType<QuickPlayGame>());
            var extras = game.FindProperty("m_ExtraScoreTexts");
            for (var i = 0; i < extras.arraySize; i++)
                Assert.IsFalse(extras.GetArrayElementAtIndex(i).objectReferenceValue.name.StartsWith("Centre Score "));
        }

        [Test]
        public void QuickPlay_NothingOverheadShadowsTheCourt_ButTheBallStillCastsOne()
        {
            if (!BuzzerArenaSetup.Available)
                Assert.Ignore("Buzzer Arena files are not in the project.");
            Assert.IsFalse(BuzzerArenaSetup.CastsShadow("Scoreboard_Body"), "the hanging scoreboard");
            Assert.IsFalse(BuzzerArenaSetup.CastsShadow("Roof_Truss"));
            Assert.IsTrue(BuzzerArenaSetup.CastsShadow("Hoop_East_Base"));

            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var overhead = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.enabled && r.bounds.min.y > 4f && Mathf.Abs(r.bounds.center.x) < 12f && Mathf.Abs(r.bounds.center.z) < 16f)
                .Where(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
                .Select(r => r.name).ToArray();
            CollectionAssert.IsEmpty(overhead, "these throw shadows onto the court: " + string.Join(", ", overhead));

            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            Assert.IsNotNull(sun);
            Assert.AreNotEqual(LightShadows.None, sun.shadows, "the ball's shadow comes from the sun light");

            var ball = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.BallPrefab);
            var ballRenderers = ball.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled && !(r is ParticleSystemRenderer) && !(r is TrailRenderer)).ToArray();
            Assert.IsTrue(ballRenderers.Any(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off), "the ball casts a shadow");
        }    }

    public class FinalCountdownTests
    {
        [Test]
        public void Numbers_FollowTheClock()
        {
            Assert.AreEqual(-1, FinalCountdown.NumberFor(10.5f));
            Assert.AreEqual(10, FinalCountdown.NumberFor(10f));
            Assert.AreEqual(10, FinalCountdown.NumberFor(9.01f));
            Assert.AreEqual(9, FinalCountdown.NumberFor(9f));
            Assert.AreEqual(1, FinalCountdown.NumberFor(0.2f));
            Assert.AreEqual(0, FinalCountdown.NumberFor(0f));
        }

        [Test]
        public void EachNumber_IsReachedOnce_InOrder()
        {
            var countdown = new FinalCountdown();
            var reached = new System.Collections.Generic.List<int>();
            for (var left = 12f; left >= -0.05f; left -= 0.05f)
            {
                var n = countdown.Update(Mathf.Max(0f, left), true);
                if (n >= 0)
                    reached.Add(n);
            }
            CollectionAssert.AreEqual(new[] { 10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 }, reached);
        }

        [Test]
        public void StoppedClock_HoldsTheNumber_AndBonusTimeResets()
        {
            var countdown = new FinalCountdown();
            Assert.AreEqual(10, countdown.Update(9.5f, true));
            Assert.AreEqual(-1, countdown.Update(8.5f, false), "no tick while the clock is stopped");
            Assert.AreEqual(9, countdown.Update(8.5f, true), "ticks when it runs again");
            Assert.AreEqual(-1, countdown.Update(13.5f, true), "+5 s bonus leaves the final 10");
            Assert.AreEqual(-1, countdown.Current);
            Assert.AreEqual(10, countdown.Update(9.9f, true), "and counts again from TEN");
        }
    }
}