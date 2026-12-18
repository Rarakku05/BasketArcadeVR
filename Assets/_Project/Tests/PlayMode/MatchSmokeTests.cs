using System.Collections;
using System.Collections.Generic;
using BasketArcade.Game;
using BasketArcade.Match;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>
    /// Plays the real Quick Play scene as a 5 vs 5 (sped up) with nobody in the headset: the bots must
    /// play the game by themselves (move, shoot, rebound, change possession) without a single error from the match code.
    /// </summary>
    public sealed class MatchSmokeTests
    {
        readonly List<string> m_Errors = new List<string>();
        GameMode m_PreviousMode;
        float m_PreviousScale;

        void OnLog(string message, string stack, LogType type)
        {
            if ((type == LogType.Exception || type == LogType.Error) && (stack.Contains("BasketArcade.Match") || message.Contains("BasketArcade.Match")))
                m_Errors.Add(message + "\n" + stack);
        }

        [UnitySetUp]
        public IEnumerator LoadMatch()
        {
            m_PreviousMode = GameLaunch.Mode;
            m_PreviousScale = Time.timeScale;
            GameLaunch.Mode = GameMode.FiveVsFive;
            Application.logMessageReceived += OnLog;
            LogAssert.ignoreFailingMessages = true; // the XR rig may complain without a headset; match errors are caught in OnLog
            yield return SceneManager.LoadSceneAsync(GameLaunch.GameScene, LoadSceneMode.Single);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Application.logMessageReceived -= OnLog;
            Time.timeScale = m_PreviousScale;
            GameLaunch.Mode = m_PreviousMode;
            yield return null;
        }

        [UnityTest]
        public IEnumerator FiveVsFive_BotsPlayTheGame_WithoutErrors()
        {
            var director = Object.FindFirstObjectByType<MatchDirector>();
            Assert.IsNotNull(director, "match director in the scene");
            Assert.IsTrue(director.IsMatch, "a 5 vs 5 started");
            Assert.AreEqual(9, director.Bots.Count);
            var start = new Dictionary<MatchBot, Vector3>();
            foreach (var bot in director.Bots)
                start[bot] = bot.Position;

            Time.timeScale = 3f;
            var possessions = new HashSet<Team?>();
            var maxTravel = 0f;
            var defending = 0;
            // Nobody is in the headset, so a pass to you sits in your "hands" until the shot clock runs out: play until
            // the bots have shot and the ball has changed hands, for at most 100 s of game time.
            var t = 0f;
            while (t < 100f && !(Attempts(director) > 0 && possessions.Contains(Team.Home) && possessions.Contains(Team.Away) && maxTravel > 5f && defending > 0))
            {
                yield return null;
                t += Time.deltaTime;
                possessions.Add(director.State.Possession);
                foreach (var bot in director.Bots)
                {
                    maxTravel = Mathf.Max(maxTravel, (bot.Position - start[bot]).magnitude);
                    if (bot.Defending) defending++;
                }
            }
            Time.timeScale = 1f;

            CollectionAssert.IsEmpty(m_Errors, string.Join("\n\n", m_Errors));
            Assert.Greater(maxTravel, 5f, "the bots run the floor");
            Assert.Greater(defending, 0, "somebody got into a defensive stance");
            Assert.Greater(Attempts(director), 0, "the bots take shots");
            Assert.IsTrue(possessions.Contains(Team.Home) && possessions.Contains(Team.Away), "the ball changes hands");
            foreach (var bot in director.Bots)
                Assert.IsNotNull(bot.Poser, $"{bot.name} wears Ace's model and is animated");
        }

        static int Attempts(MatchDirector director)
        {
            var attempts = 0;
            foreach (var p in director.State.Players)
                attempts += p.fgAttempts;
            return attempts;
        }
    }
}
