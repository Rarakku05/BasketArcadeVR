using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BasketArcade.Ranking
{
    /// <summary>One board per game mode that has an end (Practice has none).</summary>
    public enum Board { Challenge = 0, OneVsOne = 1, ThreeVsThree = 2, FiveVsFive = 3 }

    /// <summary>One line on a board. A match stores your team's points and the other team's; a challenge just the score.</summary>
    [Serializable]
    public sealed class LeaderboardEntry
    {
        public string id;
        public string name;
        /// <summary>No name was entered: shown as "Anonymous" / 名無しプレイヤー in the current language.</summary>
        public bool anonymous;
        public int score;
        public int opponent;
        public bool win;
        public bool overtime;
        /// <summary>Bot difficulty for matches (0 Easy, 1 Normal, 2 Hard).</summary>
        public int difficulty;
        public long ticks;

        public int Margin => score - opponent;
        public DateTime Date => new DateTime(ticks <= 0 ? DateTime.Now.Ticks : ticks);
    }

    /// <summary>
    /// Where the boards are kept. On this device for now (<see cref="JsonLeaderboardStore"/>); an online store
    /// (Unity Gaming Services Leaderboards) can implement this later without touching the game.
    /// </summary>
    public interface ILeaderboardStore
    {
        List<LeaderboardEntry> Load(Board board);
        void Save(Board board, List<LeaderboardEntry> entries);
    }

    /// <summary>The boards as JSON files in Application.persistentDataPath/Leaderboards (one per mode).</summary>
    public sealed class JsonLeaderboardStore : ILeaderboardStore
    {
        [Serializable]
        sealed class File
        {
            public List<LeaderboardEntry> entries = new List<LeaderboardEntry>();
        }

        readonly string m_Folder;

        public JsonLeaderboardStore(string folder = null) =>
            m_Folder = folder ?? Path.Combine(Application.persistentDataPath, "Leaderboards");

        public string PathFor(Board board) => Path.Combine(m_Folder, $"{board}.json");

        public List<LeaderboardEntry> Load(Board board)
        {
            try
            {
                var path = PathFor(board);
                if (!System.IO.File.Exists(path))
                    return new List<LeaderboardEntry>();
                var file = JsonUtility.FromJson<File>(System.IO.File.ReadAllText(path));
                return file?.entries ?? new List<LeaderboardEntry>();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BasketArcade] Could not read the {board} leaderboard: {e.Message}");
                return new List<LeaderboardEntry>();
            }
        }

        public void Save(Board board, List<LeaderboardEntry> entries)
        {
            try
            {
                Directory.CreateDirectory(m_Folder);
                var path = PathFor(board);
                var temp = path + ".tmp";
                System.IO.File.WriteAllText(temp, JsonUtility.ToJson(new File { entries = entries }, true));
                if (System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
                System.IO.File.Move(temp, path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[BasketArcade] Could not save the {board} leaderboard: {e.Message}");
            }
        }
    }

    /// <summary>Boards kept in memory only (tests and screenshots).</summary>
    public sealed class MemoryLeaderboardStore : ILeaderboardStore
    {
        readonly Dictionary<Board, List<LeaderboardEntry>> m_Boards = new Dictionary<Board, List<LeaderboardEntry>>();
        public List<LeaderboardEntry> Load(Board board) =>
            m_Boards.TryGetValue(board, out var list) ? new List<LeaderboardEntry>(list) : new List<LeaderboardEntry>();
        public void Save(Board board, List<LeaderboardEntry> entries) => m_Boards[board] = new List<LeaderboardEntry>(entries);
    }

    /// <summary>
    /// The ranked boards: sorting, the top 10 for the title screen, and adding a finished game. Challenge: highest
    /// score first. Matches: wins first, then the biggest winning margin, then the most points. Ties: the earlier one.
    /// </summary>
    public static class Leaderboards
    {
        public const int Shown = 10;
        public const int Kept = 50;
        public const int MaxNameLength = 12;
        const string LastNameKey = "BasketArcade.Leaderboard.LastName";

        static ILeaderboardStore s_Store;

        /// <summary>The store in use (on this device by default). Swap for tests or an online store.</summary>
        public static ILeaderboardStore Store
        {
            get => s_Store ?? (s_Store = new JsonLeaderboardStore());
            set => s_Store = value;
        }

        /// <summary>The id of the entry added last (highlighted on the board).</summary>
        public static string LastAddedId { get; private set; }
        public static Board? LastAddedBoard { get; private set; }

        public static bool IsMatch(Board board) => board != Board.Challenge;

        /// <summary>The board for a game mode, or null (Practice).</summary>
        public static Board? For(Game.GameMode mode)
        {
            switch (mode)
            {
                case Game.GameMode.Challenge: return Board.Challenge;
                case Game.GameMode.OneVsOne: return Board.OneVsOne;
                case Game.GameMode.ThreeVsThree: return Board.ThreeVsThree;
                case Game.GameMode.FiveVsFive: return Board.FiveVsFive;
                default: return null;
            }
        }

        /// <summary>Negative when <paramref name="a"/> ranks above <paramref name="b"/>.</summary>
        public static int Compare(Board board, LeaderboardEntry a, LeaderboardEntry b)
        {
            int c;
            if (IsMatch(board))
            {
                c = b.win.CompareTo(a.win);
                if (c != 0) return c;
                c = b.Margin.CompareTo(a.Margin);
                if (c != 0) return c;
            }
            c = b.score.CompareTo(a.score);
            if (c != 0) return c;
            return a.ticks.CompareTo(b.ticks);
        }

        public static void Sort(Board board, List<LeaderboardEntry> entries) => entries.Sort((a, b) => Compare(board, a, b));

        /// <summary>The best <paramref name="count"/> entries, ranked.</summary>
        public static List<LeaderboardEntry> Top(Board board, int count = Shown)
        {
            var entries = Store.Load(board);
            Sort(board, entries);
            if (entries.Count > count)
                entries.RemoveRange(count, entries.Count - count);
            return entries;
        }

        /// <summary>Trims a typed name; empty means anonymous.</summary>
        public static string CleanName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length > MaxNameLength)
                name = name.Substring(0, MaxNameLength);
            return name;
        }

        /// <summary>The name shown for an entry: its name, or "Anonymous" / 名無しプレイヤー.</summary>
        public static string DisplayName(LeaderboardEntry entry) =>
            entry == null || entry.anonymous || string.IsNullOrEmpty(entry.name) ? UI.Loc.Get("lb.anonymous") : entry.name;

        /// <summary>Adds a finished game. Returns its rank (1 = top), or 0 when it is outside the kept entries.</summary>
        public static int Submit(Board board, LeaderboardEntry entry)
        {
            entry.name = CleanName(entry.name);
            entry.anonymous = entry.name.Length == 0;
            if (entry.ticks <= 0)
                entry.ticks = DateTime.Now.Ticks;
            if (string.IsNullOrEmpty(entry.id))
                entry.id = Guid.NewGuid().ToString("N");
            var entries = Store.Load(board);
            entries.Add(entry);
            Sort(board, entries);
            if (entries.Count > Kept)
                entries.RemoveRange(Kept, entries.Count - Kept);
            Store.Save(board, entries);
            var rank = entries.FindIndex(e => e.id == entry.id) + 1;
            if (rank > 0)
            {
                LastAddedId = entry.id;
                LastAddedBoard = board;
            }
            if (!entry.anonymous)
                LastName = entry.name;
            return rank;
        }

        /// <summary>The last name typed, offered again next time.</summary>
        public static string LastName
        {
            get
            {
                try { return PlayerPrefs.GetString(LastNameKey, ""); }
                catch { return ""; }
            }
            set
            {
                try { PlayerPrefs.SetString(LastNameKey, value ?? ""); PlayerPrefs.Save(); }
                catch { /* convenience only */ }
            }
        }

        /// <summary>One board line: rank, name, score (matches: W/L, final score, difficulty), date.</summary>
        public static string Line(Board board, int rank, LeaderboardEntry e)
        {
            var name = DisplayName(e);
            var date = e.Date.ToString("MM/dd");
            if (!IsMatch(board))
                return $"{rank,2}. {name}<pos=62%>{e.score}<pos=82%><size=80%>{date}</size>";
            var result = UI.Loc.Get(e.win ? "lb.win" : "lb.loss");
            var difficulty = UI.Loc.Get(e.difficulty <= 0 ? "difficulty.easy" : e.difficulty == 1 ? "difficulty.normal" : "difficulty.hard");
            return $"{rank,2}. {name}<pos=50%><color={(e.win ? "#7CFF7A" : "#FF7A7A")}>{result}</color> {e.score}-{e.opponent}" +
                   $"<pos=74%><size=70%>{difficulty}</size><pos=88%><size=80%>{date}</size>";
        }
    }
}
