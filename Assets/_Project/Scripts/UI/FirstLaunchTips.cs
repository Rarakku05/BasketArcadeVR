using BasketArcade.Basketball;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.UI
{
    /// <summary>
    /// A short tip strip in front of the player the first time Quick Play starts on this machine
    /// ("Grip to grab · Swing and let go to shoot · Trigger calls the ball back"). It goes away after the first
    /// throw, after a while, or on Backspace, and is not shown again.
    /// </summary>
    public sealed class FirstLaunchTips : MonoBehaviour
    {
        public const string SeenKey = "BasketArcade.TipsSeen";

        [SerializeField] TMP_Text m_Text;
        [SerializeField] BasketballPool m_Pool;
        [SerializeField, Range(5f, 120f)] float m_ShowFor = 45f;

        InputAction m_Dismiss;
        float m_HideAt = float.PositiveInfinity;
        float m_StartedAt;
        bool m_Hiding;

        public static bool Seen
        {
            get { try { return PlayerPrefs.GetInt(SeenKey, 0) == 1; } catch { return false; } }
            set { try { PlayerPrefs.SetInt(SeenKey, value ? 1 : 0); PlayerPrefs.Save(); } catch { /* convenience */ } }
        }

        void Awake()
        {
            m_Dismiss = new InputAction("Dismiss Tips", InputActionType.Button);
            m_Dismiss.AddBinding("<Keyboard>/backspace");
            m_Dismiss.performed += _ => Dismiss();
        }

        void Start()
        {
            if (Seen || m_Text == null)
            {
                gameObject.SetActive(false);
                return;
            }
            m_StartedAt = Time.time;
            m_Text.text = Loc.Get("tips.firstLaunch");
            if (Loc.IsJapanese)
            {
                var font = JapaneseFont.Get();
                if (font != null)
                    m_Text.font = font;
            }
            m_Dismiss.Enable();
            if (m_Pool != null)
            {
                m_Pool.Initialize();
                foreach (var ball in m_Pool.All)
                    ball.Released += OnReleased;
            }
        }

        void OnDestroy()
        {
            m_Dismiss?.Dispose();
            if (m_Pool == null)
                return;
            foreach (var ball in m_Pool.All)
            {
                if (ball != null)
                    ball.Released -= OnReleased;
            }
        }

        void OnReleased(Ball ball, ReleaseResult _) => Dismiss(1.5f);

        /// <summary>Hides the tips (after <paramref name="delay"/> seconds) and remembers they were seen.</summary>
        public void Dismiss(float delay = 0f)
        {
            Seen = true;
            m_HideAt = Mathf.Min(m_HideAt, Time.time + delay);
        }

        void Update()
        {
            if (!m_Hiding && Time.time - m_StartedAt > m_ShowFor)
                Dismiss();
            if (Time.time < m_HideAt || m_Text == null)
                return;
            m_Hiding = true;
            var alpha = Mathf.MoveTowards(m_Text.alpha, 0f, Time.deltaTime * 2f);
            m_Text.alpha = alpha;
            if (alpha <= 0f)
            {
                m_Dismiss.Disable();
                gameObject.SetActive(false);
            }
        }
    }
}
