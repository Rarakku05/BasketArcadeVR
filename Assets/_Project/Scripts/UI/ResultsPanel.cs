using System.Collections.Generic;
using System.Text;
using BasketArcade.Game;
using BasketArcade.Match;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BasketArcade.UI
{
    /// <summary>What a finished 60s Challenge shows on the results panel.</summary>
    public struct ChallengeResult
    {
        public int score, made, attempts, bestStreak, zoneUses, best;
        public string grade;
        public bool newBest;
    }

    /// <summary>What a finished match shows on the results panel.</summary>
    public struct MatchResult
    {
        public int home, away, zoneUses;
        public bool win, overtime;
        public PlayerStats you, mvp;
        public List<PlayerStats> players;
    }

    /// <summary>
    /// The results screen: a panel that pops in about 1.5 m in front of you (eye height, world space, readable in VR)
    /// when a match or the 60s Challenge ends, and lazily follows your gaze. Matches: WIN / LOSE, the final score, your
    /// line (PTS, FG, 3PT, REB, AST, dunks, ZONE), the MVP and the box score. Challenge: score, made / attempts, best
    /// streak, grade and NEW BEST. Buttons: REMATCH (B / X / Enter), MODE SELECT (Y / M), TITLE (Menu / Esc).
    /// Builds its own visuals, so it needs no prefab.
    /// </summary>
    public sealed class ResultsPanel : MonoBehaviour
    {
        public const float Distance = 1.5f;
        const float Width = 1300f, Height = 960f, Scale = 0.0011f;

        [SerializeField] QuickPlayGame m_Game;
        [Tooltip("Asks for a name for the leaderboard after each finished game.")]
        [SerializeField] NameEntryKeyboard m_Keyboard;

        Canvas m_Canvas;
        RectTransform m_Root;
        TextMeshProUGUI m_Title, m_Subtitle, m_Body, m_Box;
        readonly List<TextMeshProUGUI> m_ButtonLabels = new List<TextMeshProUGUI>();
        Image m_TitleBar;
        float m_ShownAt = -10f;
        bool m_IsMatch;
        bool m_AskedThisRound;
        Ranking.Board m_PendingBoard;
        Ranking.LeaderboardEntry m_Pending;
        /// <summary>Rank of the entry saved from this panel (0 = not saved yet or outside the board).</summary>
        public int LastRank { get; private set; }
        InputAction m_ModeSelect;

        public bool Visible => m_Canvas != null && m_Canvas.gameObject.activeSelf;
        public string TitleText => m_Title != null ? m_Title.text : "";
        public string BodyText => m_Body != null ? m_Body.text : "";
        public string BoxText => m_Box != null ? m_Box.text : "";
        public IReadOnlyList<TextMeshProUGUI> ButtonLabels => m_ButtonLabels;

        public static ResultsPanel Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            Build();
            Hide();
            m_ModeSelect = new InputAction("Results Mode Select", InputActionType.Button);
            m_ModeSelect.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");
            m_ModeSelect.AddBinding("<Keyboard>/m");
            m_ModeSelect.performed += _ => { if (Visible && Time.unscaledTime - m_ShownAt > 1.5f && !NameEntryKeyboard.IsOpen) GameLaunch.BackToMenu(true); };
            m_ModeSelect.Enable();
        }

        void OnEnable()
        {
            if (m_Game != null)
                m_Game.ChallengeResults += OnChallengeResults;
        }

        void OnDisable()
        {
            if (m_Game != null)
                m_Game.ChallengeResults -= OnChallengeResults;
        }

        void OnDestroy()
        {
            m_ModeSelect?.Dispose();
            if (Instance == this)
                Instance = null;
        }

        void OnChallengeResults()
        {
            if (m_Game == null || m_Game.MatchMode)
                return;
            ShowChallenge(new ChallengeResult
            {
                score = m_Game.Score, made = m_Game.Made, attempts = m_Game.Attempts, bestStreak = m_Game.BestStreak,
                zoneUses = m_Game.ZoneUses, best = m_Game.Best, grade = m_Game.LastGrade, newBest = m_Game.LastNewBest,
            });
        }

        // ---------- Text (static, so it is unit-tested) ----------

        public static string Ratio(int made, int attempts) => $"{made}/{Mathf.Max(made, attempts)}";

        public static string ChallengeTitle(ChallengeResult r) => Loc.Get("results.title");

        public static string ChallengeBody(ChallengeResult r)
        {
            var sb = new StringBuilder();
            sb.Append($"<size=60%>{Loc.Get("results.score")}</size>\n<size=230%><b>{r.score}</b></size>\n");
            if (r.newBest)
                sb.Append($"<color=#FFD54A><b>{Loc.Get("msg.newBest")}</b></color>\n");
            else
                sb.Append($"<size=70%>{Loc.Format("results.best", r.best)}</size>\n");
            sb.Append($"\n{Loc.Format("results.made", Ratio(r.made, r.attempts))}    {Loc.Format("results.streak", r.bestStreak)}");
            sb.Append($"\n{Loc.Format("results.zone", r.zoneUses)}    {Loc.Get("results.grade")} <size=140%><b><color={GradeHex(r.grade)}>{r.grade ?? "-"}</color></b></size>");
            return sb.ToString();
        }

        public static string MatchTitle(MatchResult r) =>
            Loc.Get(r.win ? "match.win" : "match.lose") + (r.overtime ? $"  <size=55%>({Loc.Get("results.ot")})</size>" : "");

        public static string MatchBody(MatchResult r)
        {
            var sb = new StringBuilder();
            sb.Append($"<size=125%><b><color=#FF8A33>{Loc.Get("match.home")} {r.home}</color> - <color=#5AA8FF>{r.away} {Loc.Get("match.away")}</color></b></size>\n\n");
            var y = r.you;
            if (y != null)
            {
                sb.Append($"<color=#FFD54A><b>{Loc.Get("match.you")}</b></color>  <size=125%><b>{Loc.Format("results.pts", y.points)}</b></size>\n");
                sb.Append($"{Loc.Format("results.fg", Ratio(y.fgMade, y.fgAttempts))}   {Loc.Format("results.three", Ratio(y.threesMade, y.threesAttempts))}\n");
                sb.Append($"{Loc.Format("results.reb", y.rebounds)}   {Loc.Format("results.ast", y.assists)}\n");
                sb.Append($"{Loc.Format("results.dunks", y.dunks)}   {Loc.Format("results.zone", r.zoneUses)}\n");
            }
            if (r.mvp != null)
                sb.Append($"\n<color=#FFD54A>{Loc.Get("match.mvp")}</color>: <b>{Name(r.mvp)}</b>  ({Loc.Format("results.pts", r.mvp.points)})");
            return sb.ToString();
        }

        /// <summary>One line per player: name, PTS, REB, AST (HOME first).</summary>
        public static string BoxScore(MatchResult r)
        {
            var sb = new StringBuilder();
            sb.Append($"<b>{Loc.Get("results.box")}</b>\n<size=90%><color=#9FB3C8><pos=42%>{Loc.Get("results.colPts")}<pos=62%>{Loc.Get("results.colReb")}<pos=84%>{Loc.Get("results.colAst")}</color>\n");
            if (r.players != null)
            {
                foreach (var team in new[] { Team.Home, Team.Away })
                {
                    sb.Append($"<color={(team == Team.Home ? "#FF8A33" : "#5AA8FF")}>{Loc.Get(team == Team.Home ? "match.home" : "match.away")}</color>\n");
                    foreach (var p in r.players)
                        if (p.team == team)
                            sb.Append($"{Name(p)}<pos=44%>{p.points}<pos=64%>{p.rebounds}<pos=86%>{p.assists}\n");
                }
            }
            sb.Append("</size>");
            return sb.ToString();
        }

        static string Name(PlayerStats p) => p.isPlayer ? Loc.Get("match.you") : p.name;

        static string GradeHex(string grade)
        {
            switch (grade)
            {
                case "S": return "#FFD54A";
                case "A": return "#FF8A33";
                case "B": return "#7FD8FF";
                default: return "#C8C8C8";
            }
        }

        // ---------- Showing ----------

        public void ShowChallenge(ChallengeResult r)
        {
            Build();
            m_IsMatch = false;
            SetTexts(ChallengeTitle(r), Loc.Get("results.challenge"), ChallengeBody(r), "",
                Loc.Get("results.again"));
            AskName(Ranking.Board.Challenge, new Ranking.LeaderboardEntry { score = r.score });
        }

        public void ShowMatch(MatchResult r)
        {
            Build();
            m_IsMatch = true;
            m_TitleBar.color = r.win ? new Color(1f, 0.62f, 0.12f, 0.95f) : new Color(0.25f, 0.38f, 0.62f, 0.95f);
            SetTexts(MatchTitle(r), Loc.Get("results.title"), MatchBody(r), BoxScore(r), Loc.Get("results.rematch"));
            var board = Ranking.Leaderboards.For(GameLaunch.Mode);
            if (board.HasValue && board.Value != Ranking.Board.Challenge)
                AskName(board.Value, new Ranking.LeaderboardEntry
                {
                    score = r.home, opponent = r.away, win = r.win, overtime = r.overtime, difficulty = (int)GameLaunch.Difficulty,
                });
        }

        /// <summary>
        /// After a finished game: the name keyboard opens (once per game). A buzzer beater that changes the score while
        /// you are still typing just updates what will be saved.
        /// </summary>
        void AskName(Ranking.Board board, Ranking.LeaderboardEntry entry)
        {
            if (!Application.isPlaying || m_Keyboard == null)
                return;
            if (NameEntryKeyboard.IsOpen && m_Pending != null)
            {
                m_PendingBoard = board;
                m_Pending = entry;
                return;
            }
            if (m_AskedThisRound)
                return;
            m_AskedThisRound = true;
            m_PendingBoard = board;
            m_Pending = entry;
            m_Keyboard.Open(name => SaveName(name));
        }

        /// <summary>Saves the pending game with <paramref name="name"/> (empty = Anonymous) and shows its rank. Public for tests.</summary>
        public int SaveName(string name)
        {
            if (m_Pending == null)
                return 0;
            m_Pending.name = name;
            LastRank = Ranking.Leaderboards.Submit(m_PendingBoard, m_Pending);
            m_Pending = null;
            if (m_Subtitle != null)
            {
                m_Subtitle.text = LastRank == 1 ? $"<size=140%><b>{Loc.Get("lb.newRecord")}</b></size>"
                    : LastRank > 0 && LastRank <= Ranking.Leaderboards.Shown ? $"<size=130%><b>{Loc.Format("lb.rank", LastRank)}</b></size>"
                    : Loc.Format("lb.outside", Ranking.Leaderboards.Shown);
                m_ShownAt = Time.unscaledTime - 0.05f; // a little pop again
            }
            return LastRank;
        }

        /// <summary>Test hook: what will be saved when the name is entered.</summary>
        public void SetPending(Ranking.Board board, Ranking.LeaderboardEntry entry)
        {
            m_PendingBoard = board;
            m_Pending = entry;
        }

        public void Hide()
        {
            m_AskedThisRound = false;
            if (m_Canvas != null)
                m_Canvas.gameObject.SetActive(false);
        }

        void SetTexts(string title, string subtitle, string body, string box, string again)
        {
            if (!m_IsMatch)
                m_TitleBar.color = new Color(1f, 0.62f, 0.12f, 0.95f);
            m_Title.text = title;
            m_Subtitle.text = subtitle;
            m_Body.text = body;
            m_Box.text = box;
            m_Box.gameObject.SetActive(!string.IsNullOrEmpty(box));
            m_Body.rectTransform.sizeDelta = new Vector2(string.IsNullOrEmpty(box) ? 1180f : 640f, 560f);
            m_Body.rectTransform.anchoredPosition = new Vector2(string.IsNullOrEmpty(box) ? 0f : -290f, -40f);
            m_Body.alignment = string.IsNullOrEmpty(box) ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft;
            m_ButtonLabels[0].text = again;
            m_ButtonLabels[1].text = Loc.Get("results.modeSelect");
            m_ButtonLabels[2].text = Loc.Get("results.toTitle");
            ApplyFont();
            m_Canvas.gameObject.SetActive(true);
            m_ShownAt = Time.unscaledTime;
            PlaceInFrontOfView(true);
            m_Root.localScale = Vector3.one * 0.6f;
            if (!Application.isPlaying)
                m_Root.localScale = Vector3.one;
        }

        void ApplyFont()
        {
            var font = Loc.IsJapanese ? JapaneseFont.Get() : null;
            foreach (var text in m_Canvas.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (font != null)
                    text.font = font;
                else if (TMP_Settings.defaultFontAsset != null)
                    text.font = TMP_Settings.defaultFontAsset;
                text.ForceMeshUpdate();
            }
        }

        /// <summary>Puts the panel ~1.5 m in front of the view at eye height, facing you. Public for screenshots.</summary>
        public void PlaceInFrontOfView(bool snap, Transform view = null)
        {
            if (view == null)
                view = Camera.main != null ? Camera.main.transform : null;
            if (view == null || m_Canvas == null)
                return;
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.ProjectOnPlane(view.up, Vector3.up);
            forward.Normalize();
            var target = view.position + forward * Distance + Vector3.down * 0.08f;
            var t = m_Canvas.transform;
            if (snap)
                t.position = target;
            else
                t.position = Vector3.Lerp(t.position, target, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime));
            var away = t.position - view.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-4f)
                t.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }

        void Update()
        {
            if (!Visible)
                return;
            // A new challenge (or free play) started: put it away.
            if (!m_IsMatch && m_Game != null && !m_Game.RoundOver)
            {
                Hide();
                return;
            }
            // Anime pop-in: overshoot, then settle.
            var k = Mathf.Clamp01((Time.unscaledTime - m_ShownAt) / 0.35f);
            var s = k < 1f ? 0.6f + 0.4f * (1f + 2.2f * Mathf.Sin(k * Mathf.PI) * (1f - k) + (k - 1f)) : 1f;
            m_Root.localScale = Vector3.one * Mathf.Max(0.6f, s);
            // Lazily follow the gaze when you look well away from it.
            var view = Camera.main != null ? Camera.main.transform : null;
            if (view != null)
            {
                var to = Vector3.ProjectOnPlane(m_Canvas.transform.position - view.position, Vector3.up);
                var look = Vector3.ProjectOnPlane(view.forward, Vector3.up);
                if (Vector3.Angle(to, look) > 25f || Mathf.Abs(to.magnitude - Distance) > 0.6f)
                    PlaceInFrontOfView(false);
            }
        }

        // ---------- Visuals ----------

        public void Build()
        {
            if (m_Canvas != null)
                return;
            var go = new GameObject("Results Canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            m_Canvas = go.AddComponent<Canvas>();
            m_Canvas.renderMode = RenderMode.WorldSpace;
            m_Canvas.sortingOrder = 50;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(Width, Height);
            rect.localScale = Vector3.one * Scale;

            m_Root = (RectTransform)new GameObject("Root", typeof(RectTransform)).transform;
            m_Root.SetParent(rect, false);
            m_Root.sizeDelta = new Vector2(Width, Height);

            Panel("Border", m_Root, Vector2.zero, new Vector2(Width + 16f, Height + 16f), new Color(1f, 0.55f, 0.1f, 0.95f));
            Panel("Background", m_Root, Vector2.zero, new Vector2(Width, Height), new Color(0.05f, 0.07f, 0.12f, 1f));
            // A slanted speed stripe behind the title, for the anime look.
            var stripe = Panel("Stripe", m_Root, new Vector2(0f, Height / 2f - 95f), new Vector2(Width * 1.04f, 150f), new Color(1f, 0.62f, 0.12f, 0.95f));
            stripe.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -2.5f);
            m_TitleBar = stripe;

            m_Title = Text("Title", m_Root, new Vector2(0f, Height / 2f - 92f), new Vector2(Width - 80f, 140f), 104f, TextAlignmentOptions.Center);
            m_Title.fontStyle = FontStyles.Bold | FontStyles.Italic;
            m_Title.color = Color.white;
            m_Subtitle = Text("Subtitle", m_Root, new Vector2(0f, Height / 2f - 200f), new Vector2(Width - 80f, 50f), 36f, TextAlignmentOptions.Center);
            m_Subtitle.color = new Color(1f, 0.85f, 0.45f);
            m_Body = Text("Body", m_Root, new Vector2(0f, -40f), new Vector2(1180f, 560f), 44f, TextAlignmentOptions.Top);
            m_Box = Text("Box Score", m_Root, new Vector2(330f, -40f), new Vector2(540f, 560f), 40f, TextAlignmentOptions.TopLeft);
            m_Box.enableWordWrapping = false;

            var colours = new[] { new Color(1f, 0.55f, 0.1f), new Color(0.2f, 0.55f, 0.95f), new Color(0.3f, 0.33f, 0.4f) };
            for (var i = 0; i < 3; i++)
            {
                var x = (i - 1) * 420f;
                var button = Panel($"Button {i}", m_Root, new Vector2(x, -Height / 2f + 75f), new Vector2(390f, 96f), colours[i]);
                button.gameObject.AddComponent<Button>();
                var label = Text("Label", button.rectTransform, Vector2.zero, new Vector2(370f, 90f), 32f, TextAlignmentOptions.Center);
                label.fontStyle = FontStyles.Bold;
                m_ButtonLabels.Add(label);
            }
        }

        static Image Panel(string name, Transform parent, Vector2 position, Vector2 size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        static TextMeshProUGUI Text(string name, Transform parent, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.alignment = align;
            text.color = Color.white;
            text.richText = true;
            text.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null)
                text.font = TMP_Settings.defaultFontAsset;
            return text;
        }
    }
}
