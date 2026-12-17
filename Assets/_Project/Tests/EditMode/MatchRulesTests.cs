using BasketArcade.Match;
using NUnit.Framework;

namespace BasketArcade.Tests.EditMode
{
    public class MatchRulesTests
    {
        static MatchState NewMatch(out PlayerStats you, out PlayerStats bot)
        {
            var state = new MatchState(MatchSettings.Default);
            you = state.AddPlayer("YOU", Team.Home, true);
            bot = state.AddPlayer("#3", Team.Away, false);
            return state;
        }

        [Test]
        public void Default_IsOneTwoMinuteQuarter_With24SecondShotClock()
        {
            var s = MatchSettings.Default;
            Assert.AreEqual(120f, s.quarterLength);
            Assert.AreEqual(1, s.quarters);
            Assert.AreEqual(24f, s.shotClock);
            Assert.AreEqual(14f, s.offensiveReboundShotClock);
            var state = new MatchState(s);
            Assert.AreEqual(1, state.Quarter);
            Assert.AreEqual(120f, state.GameClock);
            Assert.AreEqual("2:00", MatchState.FormatClock(state.GameClock));
        }

        [Test]
        public void Clock_RunsOnlyWhenLive()
        {
            var state = NewMatch(out _, out _);
            state.Tick(5f);
            Assert.AreEqual(120f, state.GameClock, "not live before the tip-off");
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            state.Tick(5f);
            Assert.AreEqual(115f, state.GameClock, 1e-4f);
            Assert.AreEqual(19f, state.ShotClock, 1e-4f);
        }

        [Test]
        public void ShotClockViolation_GivesTheBallAway()
        {
            var state = NewMatch(out _, out _);
            var violations = 0;
            state.ShotClockViolation += () => violations++;
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            for (var i = 0; i < 25; i++)
                state.Tick(1f);
            Assert.AreEqual(1, violations);
            Assert.AreEqual(Team.Away, state.Possession);
            Assert.IsFalse(state.ClockRunning);
            Assert.AreEqual(24f, state.ShotClock);
        }

        [Test]
        public void OffensiveRebound_ResetsTo14_DefensiveTo24()
        {
            var state = NewMatch(out var you, out var bot);
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            state.Tick(20f);
            state.Rebound(you);
            Assert.AreEqual(14f, state.ShotClock, 1e-4f, "offensive rebound: 14");
            Assert.AreEqual(1, you.rebounds);
            state.Tick(3f);
            state.Rebound(bot);
            Assert.AreEqual(Team.Away, state.Possession);
            Assert.AreEqual(24f, state.ShotClock, 1e-4f, "defensive rebound: full 24");
        }

        [Test]
        public void Basket_ScoresStopsTheClockAndChangesPossession()
        {
            var state = NewMatch(out var you, out _);
            var mate = state.AddPlayer("#2", Team.Home, false);
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            state.Basket(Team.Home, 3, you, mate);
            Assert.AreEqual(3, state.Score(Team.Home));
            Assert.AreEqual(3, you.points);
            Assert.AreEqual(1, mate.assists);
            Assert.IsFalse(state.ClockRunning, "stopped until the inbound");
            Assert.AreEqual(Team.Away, state.Possession);
        }

        [Test]
        public void ShootingFoul_GivesFreeThrows()
        {
            var state = NewMatch(out var you, out var bot);
            state.ShootingFoul(bot, you, 3, false);
            Assert.AreEqual(3, state.FreeThrowsLeft, "missed three: 3 shots");
            Assert.AreEqual(1, state.TeamFouls(Team.Away));
            Assert.AreEqual(1, bot.fouls);
            state.SetLive(true);
            Assert.IsFalse(state.ClockRunning, "the clock waits during free throws");
            state.FreeThrow(true);
            state.FreeThrow(false);
            state.FreeThrow(true);
            Assert.AreEqual(2, state.Score(Team.Home));
            Assert.AreEqual(0, state.FreeThrowsLeft);
            Assert.AreEqual(Team.Away, state.Possession, "made last free throw: the other team's ball");

            state.ShootingFoul(bot, you, 2, true);
            Assert.AreEqual(1, state.FreeThrowsLeft, "and-one");
        }

        [Test]
        public void Buzzer_EndsTheGame_WithAWinnerAndMvp()
        {
            var state = NewMatch(out var you, out var bot);
            var finals = 0;
            var quarterEndsWhileFinal = 0;
            state.Final += () => finals++;
            state.QuarterEnded += () => { if (state.IsFinal) quarterEndsWhileFinal++; };
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            state.Basket(Team.Home, 2, you);
            state.Rebound(bot);
            state.SetLive(true);
            for (var i = 0; i < 130; i++)
            {
                state.SetLive(true); // play resumes after any shot-clock violation (the inbound)
                state.Tick(1f);
            }
            Assert.IsTrue(state.IsFinal);
            Assert.AreEqual(1, finals);
            Assert.AreEqual(1, quarterEndsWhileFinal, "IsFinal is already set at the last buzzer");
            Assert.AreEqual(Team.Home, state.Winner);
            Assert.AreSame(you, state.Mvp());
            state.Basket(Team.Away, 3, bot);
            Assert.AreEqual(0, state.Score(Team.Away), "nothing counts after the buzzer");
            state.BuzzerGrace = true;
            state.Basket(Team.Away, 3, bot);
            Assert.AreEqual(3, state.Score(Team.Away), "a shot in the air at the buzzer counts");
        }

        [Test]
        public void Tie_GoesToOvertime()
        {
            var state = NewMatch(out _, out _);
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            for (var i = 0; i < 121 && state.Quarter == 1; i++)
            {
                state.SetLive(true);
                state.Tick(1f);
            }
            Assert.IsFalse(state.IsFinal);
            Assert.AreEqual(2, state.Quarter);
            Assert.AreEqual(30f, state.GameClock, 1e-4f);
            Assert.IsNull(state.Possession, "overtime starts with a tip-off");
        }

        [Test]
        public void ShotClock_SwitchesOff_WhenTheGameClockIsShorter()
        {
            var state = NewMatch(out _, out _);
            state.SetPossession(Team.Home, PossessionChange.TipOff);
            state.SetLive(true);
            state.Tick(100f); // shot clock violation along the way is fine
            state.SetPossession(Team.Home, PossessionChange.Steal);
            state.SetLive(true);
            Assert.IsTrue(state.ShotClockOff, "24 s shot clock with 20 s left: off");
        }

        [Test]
        public void Crowd_CheersEveryBasket_WhicheverTeamScores()
        {
            Assert.Greater(MatchDirector.CrowdRoar(2, false, false), 0.5f, "a two gets a cheer");
            Assert.AreEqual(1f, MatchDirector.CrowdRoar(3, false, false));
            Assert.AreEqual(1f, MatchDirector.CrowdRoar(2, false, true), "dunk");
            Assert.AreEqual(1f, MatchDirector.CrowdRoar(2, true, false), "buzzer beater");
            var source = System.IO.File.ReadAllText("Assets/_Project/Scripts/Match/MatchDirector.cs");
            Assert.IsFalse(source.Contains("PlayGroan"), "no groan when AWAY scores");
        }

        [Test]
        public void FormatClock_LooksLikeAScoreboard()
        {
            Assert.AreEqual("2:00", MatchState.FormatClock(120f));
            Assert.AreEqual("1:05", MatchState.FormatClock(64.2f));
            Assert.AreEqual("9.5", MatchState.FormatClock(9.55f));
            Assert.AreEqual("0.0", MatchState.FormatClock(0f));
        }
    }
}
