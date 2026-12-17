using System.IO;
using System.Linq;
using BasketArcade.EditorTools;
using BasketArcade.Ranking;
using BasketArcade.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasketArcade.Tests.EditMode
{
    public class LeaderboardTests
    {
        Language m_Language;
        string m_LastName;

        [SetUp]
        public void SetUp()
        {
            m_Language = Loc.Current;
            m_LastName = Leaderboards.LastName;
            Leaderboards.Store = new MemoryLeaderboardStore();
        }

        [TearDown]
        public void TearDown()
        {
            Loc.Set(m_Language);
            Leaderboards.LastName = m_LastName;
            Leaderboards.Store = null; // back to the file on this device
        }

        static LeaderboardEntry Entry(string name, int score, int opponent = 0, bool win = false, long ticks = 1) =>
            new LeaderboardEntry { name = name, score = score, opponent = opponent, win = win, ticks = ticks };

        [Test]
        public void Challenge_RanksTheHighestScoreFirst_TiesGoToTheEarlierOne()
        {
            Leaderboards.Submit(Board.Challenge, Entry("A", 30, ticks: 5));
            Leaderboards.Submit(Board.Challenge, Entry("B", 52, ticks: 6));
            Leaderboards.Submit(Board.Challenge, Entry("C", 30, ticks: 2));
            var top = Leaderboards.Top(Board.Challenge);
            CollectionAssert.AreEqual(new[] { "B", "C", "A" }, top.Select(e => e.name).ToArray());
        }

        [Test]
        public void Matches_RankWinsFirst_ThenTheMargin_ThenThePoints()
        {
            Leaderboards.Submit(Board.ThreeVsThree, Entry("Loss", 40, 38, false));
            Leaderboards.Submit(Board.ThreeVsThree, Entry("Close", 20, 18, true));
            Leaderboards.Submit(Board.ThreeVsThree, Entry("Blowout", 16, 4, true));
            Leaderboards.Submit(Board.ThreeVsThree, Entry("BigWin", 24, 12, true));
            var top = Leaderboards.Top(Board.ThreeVsThree);
            CollectionAssert.AreEqual(new[] { "BigWin", "Blowout", "Close", "Loss" }, top.Select(e => e.name).ToArray());
        }

        [Test]
        public void NoName_IsAnonymous_ShownIn_TheCurrentLanguage()
        {
            Leaderboards.Submit(Board.Challenge, Entry("   ", 10));
            var e = Leaderboards.Top(Board.Challenge)[0];
            Assert.IsTrue(e.anonymous);
            Loc.Set(Language.Japanese);
            Assert.AreEqual("名無しプレイヤー", Leaderboards.DisplayName(e));
            Loc.Set(Language.English);
            Assert.AreEqual("Anonymous", Leaderboards.DisplayName(e));
        }

        [Test]
        public void Names_AreTrimmedTo12_AndRemembered()
        {
            Leaderboards.Submit(Board.Challenge, Entry("  ABCDEFGHIJKLMNOP  ", 10));
            Assert.AreEqual("ABCDEFGHIJKL", Leaderboards.Top(Board.Challenge)[0].name);
            Assert.AreEqual("ABCDEFGHIJKL", Leaderboards.LastName);
            Leaderboards.Submit(Board.Challenge, Entry("", 5));
            Assert.AreEqual("ABCDEFGHIJKL", Leaderboards.LastName, "skipping keeps the last name");
        }

        [Test]
        public void Submit_ReturnsTheRank_AndMarksTheNewEntry()
        {
            Assert.AreEqual(1, Leaderboards.Submit(Board.OneVsOne, Entry("A", 10, 2, true)));
            var rank = Leaderboards.Submit(Board.OneVsOne, Entry("B", 8, 6, true));
            Assert.AreEqual(2, rank);
            Assert.AreEqual(Board.OneVsOne, Leaderboards.LastAddedBoard);
            StringAssert.Contains("<mark", LeaderboardPanel.RowsFor(Board.OneVsOne), "the new entry is highlighted");
        }

        [Test]
        public void Boards_KeepTheBest50_AndShowTheTop10()
        {
            for (var i = 0; i < 60; i++)
                Leaderboards.Submit(Board.Challenge, Entry($"P{i}", i, ticks: i + 1));
            Assert.AreEqual(50, Leaderboards.Store.Load(Board.Challenge).Count);
            var top = Leaderboards.Top(Board.Challenge);
            Assert.AreEqual(10, top.Count);
            Assert.AreEqual(59, top[0].score);
            Assert.AreEqual(0, Leaderboards.Submit(Board.Challenge, Entry("Low", -1)), "too low to be kept");
        }

        [Test]
        public void JsonStore_SavesOnThisDevice_AndReadsItBack()
        {
            var folder = Path.Combine(Path.GetTempPath(), "BasketArcadeLeaderboardTest_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Leaderboards.Store = new JsonLeaderboardStore(folder);
                Leaderboards.Submit(Board.FiveVsFive, Entry("あいうえお", 30, 20, true));
                Leaderboards.Store = new JsonLeaderboardStore(folder);
                var e = Leaderboards.Top(Board.FiveVsFive).Single();
                Assert.AreEqual("あいうえお", e.name);
                Assert.AreEqual(30, e.score);
                Assert.AreEqual(20, e.opponent);
                Assert.IsTrue(e.win);
            }
            finally
            {
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
        }

        [Test]
        public void EveryModeWithAnEnd_HasABoard_PracticeHasNone()
        {
            Assert.IsNull(Leaderboards.For(Game.GameMode.Practice));
            Assert.AreEqual(Board.Challenge, Leaderboards.For(Game.GameMode.Challenge));
            Assert.AreEqual(Board.OneVsOne, Leaderboards.For(Game.GameMode.OneVsOne));
            Assert.AreEqual(Board.ThreeVsThree, Leaderboards.For(Game.GameMode.ThreeVsThree));
            Assert.AreEqual(Board.FiveVsFive, Leaderboards.For(Game.GameMode.FiveVsFive));
        }

        [Test]
        public void Keyboard_TypesUpTo12_AndHandlesKana()
        {
            var go = new GameObject("Keyboard");
            try
            {
                var keyboard = go.AddComponent<NameEntryKeyboard>();
                keyboard.Build();
                keyboard.SetText("");
                keyboard.Type("ABCDEFGHIJKLMNO");
                Assert.AreEqual(12, keyboard.Text.Length);
                keyboard.SetText("");
                keyboard.SetKana(true);
                keyboard.Type("か");
                keyboard.Dakuten();
                keyboard.Type("は");
                keyboard.Handakuten();
                keyboard.Type("つ");
                keyboard.Small();
                Assert.AreEqual("がぱっ", keyboard.Text);
                keyboard.ToggleKatakana();
                keyboard.Type("と");
                Assert.AreEqual("がぱっト", keyboard.Text);
                keyboard.Backspace();
                Assert.AreEqual("がぱっ", keyboard.Text);
                Assert.AreEqual('ゔ', NameEntryKeyboard.ShiftMark('う', 1));
                Assert.AreEqual('か', NameEntryKeyboard.ShiftMark('が', 1), "pressing again takes it off");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ResultsPanel_SavesTheName_AndShowsTheRank()
        {
            var go = new GameObject("Results");
            try
            {
                Loc.Set(Language.English);
                var panel = go.AddComponent<ResultsPanel>();
                panel.Build();
                Leaderboards.Submit(Board.Challenge, Entry("Top", 99));
                panel.SetPending(Board.Challenge, new LeaderboardEntry { score = 50 });
                Assert.AreEqual(2, panel.SaveName(""));
                var saved = Leaderboards.Top(Board.Challenge)[1];
                Assert.IsTrue(saved.anonymous);
                panel.SetPending(Board.Challenge, new LeaderboardEntry { score = 120 });
                Assert.AreEqual(1, panel.SaveName("Ace"));
                StringAssert.Contains("NEW RECORD!", go.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true).First(t => t.name == "Subtitle").text);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TitleScreen_HasTheLeaderboard_OnTheRight_WithATabPerMode()
        {
            EditorSceneManager.OpenScene(MainMenuSceneBuilder.ScenePath, OpenSceneMode.Single);
            var board = Object.FindFirstObjectByType<LeaderboardPanel>();
            Assert.IsNotNull(board);
            var menu = Object.FindFirstObjectByType<MainMenuController>().transform;
            var offset = board.transform.position - menu.position;
            Assert.Greater(Vector3.Dot(offset, menu.right), 1f, "to the right of the menu");
            var tabs = new UnityEditor.SerializedObject(board).FindProperty("m_Tabs");
            Assert.AreEqual(4, tabs.arraySize);
            Assert.IsNotNull(board.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>(), "the lasers press its tabs");
        }

        [Test]
        public void QuickPlay_HasTheNameKeyboard_WithLasersOffUntilTyping()
        {
            EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var keyboard = Object.FindFirstObjectByType<NameEntryKeyboard>();
            Assert.IsNotNull(keyboard);
            var rays = new UnityEditor.SerializedObject(keyboard).FindProperty("m_Rays");
            Assert.AreEqual(2, rays.arraySize);
            for (var i = 0; i < 2; i++)
                Assert.IsFalse(((GameObject)rays.GetArrayElementAtIndex(i).objectReferenceValue).activeSelf);
            Assert.IsNotNull(Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>());
            var results = Object.FindFirstObjectByType<ResultsPanel>();
            Assert.AreEqual(keyboard, new UnityEditor.SerializedObject(results).FindProperty("m_Keyboard").objectReferenceValue);
        }
    }
}
