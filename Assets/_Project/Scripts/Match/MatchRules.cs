using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Match
{
    public enum Team { Home = 0, Away = 1 }

    /// <summary>Match length and rules. One 2:00 quarter for now; more quarters are one number away.</summary>
    [Serializable]
    public struct MatchSettings
    {
        public float quarterLength;
        public int quarters;
        public float shotClock;
        public float offensiveReboundShotClock;
        public int bonusFouls;

        public static MatchSettings Default => new MatchSettings
        {
            quarterLength = 120f, quarters = 1, shotClock = 24f, offensiveReboundShotClock = 14f, bonusFouls = 5,
        };
    }

    /// <summary>Box score line for one player (or bot).</summary>
    public sealed class PlayerStats
    {
        public string name;
        public Team team;
        public bool isPlayer;
        public int points, rebounds, assists, fouls;
        /// <summary>Field goals (free throws not included), threes and dunks.</summary>
        public int fgMade, fgAttempts, threesMade, threesAttempts, dunks;
    }

    /// <summary>Why the ball changed hands, for the boards and the inbound.</summary>
    public enum PossessionChange { TipOff, MadeBasket, DefensiveRebound, OffensiveRebound, OutOfBounds, ShotClock, Steal, FreeThrowsDone }

    /// <summary>
    /// The rules of a match, with no Unity objects, so they are unit-tested: the game clock (runs only while the ball is
    /// live), the 24/14 s shot clock, possession, scores, team fouls and free throws, the box score and the result.
    /// </summary>
    public sealed class MatchState
    {
        public readonly MatchSettings settings;
        readonly int[] m_Scores = new int[2];
        readonly int[] m_TeamFouls = new int[2];
        readonly List<PlayerStats> m_Players = new List<PlayerStats>();

        public MatchState(MatchSettings settings)
        {
            this.settings = settings;
            Quarter = 1;
            GameClock = settings.quarterLength;
            ShotClock = settings.shotClock;
        }

        public int Quarter { get; private set; }
        public float GameClock { get; private set; }
        public float ShotClock { get; private set; }
        public bool ClockRunning { get; private set; }
        public Team? Possession { get; private set; }
        public bool IsFinal { get; private set; }
        public int FreeThrowsLeft { get; private set; }
        public PlayerStats FreeThrowShooter { get; private set; }
        public IReadOnlyList<PlayerStats> Players => m_Players;

        public int Score(Team team) => m_Scores[(int)team];
        public int TeamFouls(Team team) => m_TeamFouls[(int)team];
        public static Team Other(Team team) => team == Team.Home ? Team.Away : Team.Home;

        public event Action<Team, PossessionChange> PossessionChanged;
        public event Action ShotClockViolation;
        public event Action QuarterEnded;
        public event Action Final;

        public PlayerStats AddPlayer(string name, Team team, bool isPlayer)
        {
            var stats = new PlayerStats { name = name, team = team, isPlayer = isPlayer };
            m_Players.Add(stats);
            return stats;
        }

        /// <summary>Starts or stops the clocks (stopped on dead balls: baskets until inbound, out of bounds, free throws).</summary>
        public void SetLive(bool live) => ClockRunning = live && !IsFinal && FreeThrowsLeft == 0;

        /// <summary>Advances both clocks. Ends the quarter at 0:00; the shot clock hits 0 as a violation.</summary>
        public void Tick(float deltaTime)
        {
            if (!ClockRunning || IsFinal || deltaTime <= 0f)
                return;
            GameClock = Mathf.Max(0f, GameClock - deltaTime);
            // The shot clock is switched off when less game time is left than shot clock.
            if (Possession.HasValue && ShotClock < GameClock + 0.01f)
            {
                ShotClock = Mathf.Max(0f, ShotClock - deltaTime);
                if (ShotClock <= 0f)
                {
                    var offence = Possession.Value;
                    ClockRunning = false;
                    SetPossession(Other(offence), PossessionChange.ShotClock);
                    ShotClockViolation?.Invoke();
                }
            }
            if (GameClock <= 0f)
                EndQuarter();
        }

        /// <summary>Shot clock shown on the boards: blank once the game clock is shorter than it.</summary>
        public bool ShotClockOff => ShotClock >= GameClock + 0.01f;

        void EndQuarter()
        {
            ClockRunning = false;
            if (Quarter >= settings.quarters && Score(Team.Home) != Score(Team.Away))
            {
                // IsFinal is set before QuarterEnded so listeners can tell the last buzzer from a break.
                IsFinal = true;
                QuarterEnded?.Invoke();
                Final?.Invoke();
                return;
            }
            if (Quarter >= settings.quarters)
            {
                // Tied: a short overtime, like the real thing (a quarter of the quarter length, at least 30 s).
                GameClock = Mathf.Max(30f, settings.quarterLength * 0.25f);
            }
            else
            {
                GameClock = settings.quarterLength;
            }
            Quarter++;
            ShotClock = settings.shotClock;
            Possession = null;
            QuarterEnded?.Invoke();
        }

        public void SetPossession(Team team, PossessionChange why)
        {
            Possession = team;
            ShotClock = why == PossessionChange.OffensiveRebound
                ? Mathf.Max(ShotClock, settings.offensiveReboundShotClock)
                : settings.shotClock;
            PossessionChanged?.Invoke(team, why);
        }

        /// <summary>A field goal. The clock stops until the inbound; the other team gets the ball.</summary>
        public void Basket(Team team, int points, PlayerStats scorer, PlayerStats assister = null)
        {
            if (IsFinal && !BuzzerGrace)
                return;
            m_Scores[(int)team] += points;
            if (scorer != null)
            {
                scorer.points += points;
                scorer.fgMade++;
                scorer.fgAttempts = Mathf.Max(scorer.fgAttempts, scorer.fgMade);
                if (points >= 3)
                {
                    scorer.threesMade++;
                    scorer.threesAttempts = Mathf.Max(scorer.threesAttempts, scorer.threesMade);
                }
            }
            if (assister != null && assister != scorer && assister.team == team)
                assister.assists++;
            ClockRunning = false;
            BuzzerGrace = false;
            if (!IsFinal)
                SetPossession(Other(team), PossessionChange.MadeBasket);
        }

        /// <summary>True for a moment after the final buzzer so a shot already in the air still counts.</summary>
        public bool BuzzerGrace { get; set; }

        /// <summary>A rebound: the shot clock resets to 14 for the offence, the full 24 for the defence.</summary>
        public void Rebound(PlayerStats by)
        {
            if (by == null)
                return;
            by.rebounds++;
            var offensive = Possession == by.team;
            SetPossession(by.team, offensive ? PossessionChange.OffensiveRebound : PossessionChange.DefensiveRebound);
        }

        /// <summary>Out of bounds: last touched by <paramref name="lastTouch"/>, so the other team inbounds.</summary>
        public void OutOfBounds(Team lastTouch)
        {
            ClockRunning = false;
            SetPossession(Other(lastTouch), PossessionChange.OutOfBounds);
        }

        /// <summary>A steal or a loose ball picked up by the other team.</summary>
        public void Steal(PlayerStats by)
        {
            if (by != null && Possession != by.team)
                SetPossession(by.team, PossessionChange.Steal);
        }

        /// <summary>
        /// A shooting foul on <paramref name="shooter"/>: the clock stops, 2 or 3 free throws (1 if the shot went in).
        /// </summary>
        public void ShootingFoul(PlayerStats fouler, PlayerStats shooter, int shotValue, bool shotMade)
        {
            ClockRunning = false;
            if (fouler != null)
            {
                fouler.fouls++;
                m_TeamFouls[(int)fouler.team]++;
            }
            FreeThrowShooter = shooter;
            FreeThrowsLeft = shotMade ? 1 : Mathf.Clamp(shotValue, 2, 3);
        }

        /// <summary>One free throw taken. When the last one is done the ball goes to the defence (made) or is live.</summary>
        public void FreeThrow(bool made)
        {
            if (FreeThrowsLeft <= 0 || FreeThrowShooter == null)
                return;
            FreeThrowsLeft--;
            var team = FreeThrowShooter.team;
            if (made)
            {
                m_Scores[(int)team]++;
                FreeThrowShooter.points++;
            }
            if (FreeThrowsLeft > 0)
                return;
            FreeThrowShooter = null;
            if (made)
                SetPossession(Other(team), PossessionChange.FreeThrowsDone);
        }

        /// <summary>A field-goal attempt (a shot released at the rim), for FG and 3PT on the results.</summary>
        public void ShotAttempt(PlayerStats shooter, bool three)
        {
            if (shooter == null || (IsFinal && !BuzzerGrace))
                return;
            shooter.fgAttempts++;
            if (three)
                shooter.threesAttempts++;
        }

        /// <summary>The match went past the regulation quarters.</summary>
        public bool Overtime => Quarter > settings.quarters;

        /// <summary>The winner once final, or null.</summary>
        public Team? Winner => !IsFinal ? (Team?)null : Score(Team.Home) > Score(Team.Away) ? Team.Home : Team.Away;

        /// <summary>The best player: most points, then rebounds plus assists.</summary>
        public PlayerStats Mvp()
        {
            PlayerStats best = null;
            foreach (var p in m_Players)
            {
                if (best == null || p.points * 3 + p.rebounds + p.assists > best.points * 3 + best.rebounds + best.assists)
                    best = p;
            }
            return best;
        }

        /// <summary>mm:ss above a minute, then ss.t like a real scoreboard.</summary>
        public static string FormatClock(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            if (seconds >= 60f)
            {
                var whole = Mathf.CeilToInt(seconds - 1e-4f);
                return $"{whole / 60}:{whole % 60:00}";
            }
            var tenths = Mathf.FloorToInt(seconds * 10f + 1e-4f);
            return seconds >= 10f ? $"{Mathf.CeilToInt(seconds - 1e-4f)}" : $"{tenths / 10}.{tenths % 10}";
        }
    }
}
