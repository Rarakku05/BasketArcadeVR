using BasketArcade.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BasketArcade.UI
{
    /// <summary>
    /// The ZONE charge meter on the left wrist: the icon with a ring that fills as ZONE charges (grey icon), glows and
    /// pulses gold when READY, and burns orange while ZONE is on.
    /// </summary>
    public sealed class ZoneMeter : MonoBehaviour
    {
        [SerializeField] QuickPlayGame m_Game;
        [SerializeField] Image m_Ring;
        [SerializeField] Image m_Icon;
        [SerializeField] Image m_Glow;
        [SerializeField] TMP_Text m_Label;

        static readonly Color Charging = new Color(0.45f, 0.75f, 1f);
        static readonly Color Ready = new Color(1f, 0.82f, 0.2f);
        static readonly Color Active = new Color(1f, 0.42f, 0.1f);

        string m_LastLabel;

        /// <summary>Ring fill for a skill state: the charge, 1 when ready, and the ZONE time left (draining) while on.</summary>
        public static float Fill(ZoneSkill skill) => skill == null ? 0f : skill.Charge;

        void Update()
        {
            if (m_Game == null)
                return;
            var skill = m_Game.Skill;
            var pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
            Color color;
            if (skill.IsActive)
                color = Color.Lerp(Active, Ready, pulse * 0.5f);
            else if (skill.IsReady)
                color = Color.Lerp(Ready, Color.white, pulse * 0.4f);
            else
                color = Charging;

            if (m_Ring != null)
            {
                m_Ring.fillAmount = Fill(skill);
                m_Ring.color = color;
            }
            if (m_Icon != null)
                m_Icon.color = skill.IsReady || skill.IsActive ? Color.white : new Color(0.45f, 0.45f, 0.5f, 0.85f);
            if (m_Glow != null)
            {
                var glow = skill.IsReady || skill.IsActive;
                m_Glow.enabled = glow;
                if (glow)
                {
                    m_Glow.color = new Color(color.r, color.g, color.b, 0.35f + 0.35f * pulse);
                    m_Glow.rectTransform.localScale = Vector3.one * (1f + 0.08f * pulse);
                }
            }
            if (m_Label != null)
            {
                var text = skill.IsActive ? (skill.ActiveDuration > 0f ? Loc.Format("board.zoneTime", Mathf.CeilToInt(skill.ActiveRemaining)) : Loc.Get("board.zoneActive")) : skill.IsReady ? Loc.Get("board.zoneReady")
                    : $"{Loc.Get("assist.god")} {Mathf.FloorToInt(skill.Charge * 100f)}%";
                if (text != m_LastLabel)
                {
                    m_LastLabel = text;
                    m_Label.text = text;
                    if (Loc.IsJapanese)
                    {
                        var font = JapaneseFont.Get();
                        if (font != null && m_Label.font != font)
                            m_Label.font = font;
                    }
                }
                m_Label.color = color;
            }
        }
    }
}
