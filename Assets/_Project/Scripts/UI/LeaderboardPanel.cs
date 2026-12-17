using System.Text;
using BasketArcade.Ranking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BasketArcade.UI
{
    /// <summary>
    /// The ranked leaderboard to the right of the title screen: tabs for 60s CHALLENGE, 1 vs 1, 3 vs 3 and 5 vs 5,
    /// the top 10 of each (rank, name, score or W/L and final score with the bot difficulty, date). The game just
    /// added is highlighted and its board opens first.
    /// </summary>
    public sealed class LeaderboardPanel : MonoBehaviour
    {
        [SerializeField] TextMeshProUGUI m_Title;
        [SerializeField] TextMeshProUGUI m_Rows;
        [SerializeField] Button[] m_Tabs = new Button[4];
        [SerializeField] AudioSource m_Audio;
        [SerializeField] AudioClip m_Click;

        static readonly string[] k_TabKeys = { "lb.tabChallenge", "lb.tab1", "lb.tab3", "lb.tab5" };
        static readonly Color k_TabOn = new Color(1f, 0.55f, 0.1f), k_TabOff = new Color(0.16f, 0.2f, 0.3f);

        public Board Current { get; private set; } = Board.Challenge;
        public string RowsText => m_Rows != null ? m_Rows.text : "";

        void Start()
        {
            for (var i = 0; i < m_Tabs.Length; i++)
            {
                var board = (Board)i;
                if (m_Tabs[i] != null)
                    m_Tabs[i].onClick.AddListener(() =>
                    {
                        if (m_Audio != null && m_Click != null)
                            m_Audio.PlayOneShot(m_Click, 0.8f);
                        Show(board);
                    });
            }
            Show(Leaderboards.LastAddedBoard ?? Board.Challenge);
        }

        void OnEnable() => Loc.Changed += OnLanguage;
        void OnDisable() => Loc.Changed -= OnLanguage;
        void OnLanguage(Language _) => Show(Current);

        /// <summary>Shows one board. Public for tests and screenshots.</summary>
        public void Show(Board board)
        {
            Current = board;
            if (m_Title != null)
                m_Title.text = Loc.Get("lb.title");
            for (var i = 0; i < m_Tabs.Length; i++)
            {
                if (m_Tabs[i] == null)
                    continue;
                if (m_Tabs[i].targetGraphic != null)
                    m_Tabs[i].targetGraphic.color = i == (int)board ? k_TabOn : k_TabOff;
                var label = m_Tabs[i].GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                    label.text = Loc.Get(k_TabKeys[i]);
            }
            if (m_Rows != null)
                m_Rows.text = RowsFor(board);
            JapaneseFont.Apply(gameObject, m_Rows); // names may be typed in kana
        }

        /// <summary>The ranked lines for a board (the newest entry highlighted). Public for tests.</summary>
        public static string RowsFor(Board board)
        {
            var top = Leaderboards.Top(board);
            if (top.Count == 0)
                return $"<align=center><color=#9FB3C8>{Loc.Get("lb.empty")}</color></align>";
            var sb = new StringBuilder();
            for (var i = 0; i < top.Count; i++)
            {
                var e = top[i];
                var colour = i == 0 ? "#FFD54A" : i == 1 ? "#E0E6EE" : i == 2 ? "#E0A060" : "#FFFFFF";
                var line = $"<color={colour}>{Leaderboards.Line(board, i + 1, e)}</color>";
                if (Leaderboards.LastAddedBoard == board && e.id == Leaderboards.LastAddedId)
                    line = $"<mark=#FF8A3355>{line}</mark>";
                sb.Append(line).Append('\n');
            }
            return sb.ToString();
        }
    }
}
