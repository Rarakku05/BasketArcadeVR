using System.Collections.Generic;
using BasketArcade.EditorTools;
using BasketArcade.Match;
using BasketArcade.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class ResultsPanelTests
    {
        Language m_Language;

        [SetUp] public void SetUp() => m_Language = Loc.Current;
        [TearDown] public void TearDown() => Loc.Set(m_Language);

        static MatchResult SampleMatch(out List<PlayerStats> players)
        {
            players = new List<PlayerStats>
            {
                new PlayerStats { name = "YOU", team = Team.Home, isPlayer = true, points = 14, rebounds = 3, assists = 2, fgMade = 6, fgAttempts = 9, threesMade = 2, threesAttempts = 3, dunks = 1 },
                new PlayerStats { name = "#2", team = Team.Home, points = 6 },
                new PlayerStats { name = "#3", team = Team.Away, points = 18 },
            };
            return new MatchResult { home = 20, away = 18, win = true, overtime = true, you = players[0], mvp = players[2], zoneUses = 1, players = players };
        }

        [Test]
        public void Match_ShowsScoreYourLineMvpAndEveryPlayer()
        {
            Loc.Set(Language.English);
            var r = SampleMatch(out _);
            StringAssert.Contains("WIN", ResultsPanel.MatchTitle(r));
            StringAssert.Contains("OVERTIME", ResultsPanel.MatchTitle(r));
            var body = ResultsPanel.MatchBody(r);
            StringAssert.Contains("HOME 20", body);
            StringAssert.Contains("18 AWAY", body);
            StringAssert.Contains("14 PTS", body);
            StringAssert.Contains("FG 6/9", body);
            StringAssert.Contains("3PT 2/3", body);
            StringAssert.Contains("1 DUNKS", body);
            StringAssert.Contains("ZONE x1", body);
            StringAssert.Contains("#3", body, "MVP");
            var box = ResultsPanel.BoxScore(r);
            foreach (var name in new[] { "YOU", "#2", "#3" })
                StringAssert.Contains(name, box);
        }

        [Test]
        public void Results_AreTranslated()
        {
            var r = SampleMatch(out _);
            var c = new ChallengeResult { score = 48, made = 17, attempts = 23, bestStreak = 9, grade = "A", newBest = true };
            Loc.Set(Language.English);
            var en = ResultsPanel.MatchBody(r) + ResultsPanel.ChallengeBody(c) + ResultsPanel.MatchTitle(r);
            Loc.Set(Language.Japanese);
            var ja = ResultsPanel.MatchBody(r) + ResultsPanel.ChallengeBody(c) + ResultsPanel.MatchTitle(r);
            Assert.AreNotEqual(en, ja);
            StringAssert.Contains("勝利", ja);
            StringAssert.Contains("延長戦", ja);
            StringAssert.Contains("3ポイント 2/3", ja);
        }

        [Test]
        public void Challenge_ShowsScoreMadeStreakGradeAndNewBest()
        {
            Loc.Set(Language.English);
            var body = ResultsPanel.ChallengeBody(new ChallengeResult { score = 48, made = 17, attempts = 23, bestStreak = 9, zoneUses = 2, grade = "A", newBest = true });
            StringAssert.Contains("48", body);
            StringAssert.Contains("MADE 17/23", body);
            StringAssert.Contains("BEST STREAK 9", body);
            StringAssert.Contains("ZONE x2", body);
            StringAssert.Contains(">A<", body);
            StringAssert.Contains(Loc.Get("msg.newBest"), body);
        }

        [Test]
        public void Ratio_NeverShowsMoreMadeThanAttempted() => Assert.AreEqual("3/3", ResultsPanel.Ratio(3, 1));

        [Test]
        public void Stats_CountShotsThreesAndBaskets()
        {
            var state = new MatchState(MatchSettings.Default);
            var you = state.AddPlayer("YOU", Team.Home, true);
            state.SetLive(true);
            state.ShotAttempt(you, true);
            state.ShotAttempt(you, false);
            state.Basket(Team.Home, 3, you);
            Assert.AreEqual(1, you.fgMade);
            Assert.AreEqual(2, you.fgAttempts);
            Assert.AreEqual(1, you.threesMade);
            Assert.AreEqual(1, you.threesAttempts);
        }

        [Test]
        public void QuickPlay_HasAResultsPanel_ThatPopsUpInFrontOfYou()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var panel = Object.FindFirstObjectByType<ResultsPanel>();
            Assert.IsNotNull(panel);
            Assert.IsNotNull(new UnityEditor.SerializedObject(panel).FindProperty("m_Game").objectReferenceValue);
            var eye = new GameObject("Eye").transform;
            try
            {
                eye.position = new Vector3(0f, 1.6f, 0f);
                eye.rotation = Quaternion.LookRotation(Vector3.right);
                panel.ShowMatch(SampleMatch(out _));
                panel.PlaceInFrontOfView(true, eye);
                Assert.IsTrue(panel.Visible);
                var canvas = panel.GetComponentInChildren<Canvas>(true).transform;
                Assert.AreEqual(ResultsPanel.Distance, Vector3.Distance(new Vector3(canvas.position.x, 1.6f, canvas.position.z), eye.position), 0.05f);
                Assert.Greater(Vector3.Dot(canvas.forward, Vector3.right), 0.99f, "faces away from you, so you read it");
                Assert.AreEqual(3, panel.ButtonLabels.Count);
                panel.Hide();
                Assert.IsFalse(panel.Visible);
            }
            finally
            {
                Object.DestroyImmediate(eye.gameObject);
            }
        }
    }
}
