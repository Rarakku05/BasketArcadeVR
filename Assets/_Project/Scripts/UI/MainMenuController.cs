using System.Collections.Generic;
using BasketArcade.Game;
using BasketArcade.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BasketArcade.UI
{
    /// <summary>
    /// The VR main menu: PLAY, 60s CHALLENGE, ASSIST level, LANGUAGE, MUSIC on/off, BEST score and QUIT.
    /// Every label comes from the localization table; settings are saved on this machine.
    /// </summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        [SerializeField] Button m_Play;
        [SerializeField] Button m_Challenge;
        [SerializeField] Button m_Assist;
        [SerializeField] Button m_Language;
        [SerializeField] Button m_Music;
        [SerializeField] Button m_Quit;
        [SerializeField] TMP_Text m_Best;
        [SerializeField] TMP_Text m_Hint;
        [SerializeField] AudioSource m_Audio;
        [SerializeField] AudioClip m_Click;

        readonly Dictionary<TMP_Text, TMP_FontAsset> m_OriginalFonts = new Dictionary<TMP_Text, TMP_FontAsset>();

        void Start()
        {
            Wire(m_Play, () => { GameLaunch.StartChallenge = false; GameLaunch.Load(GameLaunch.GameScene); });
            Wire(m_Challenge, () => { GameLaunch.StartChallenge = true; GameLaunch.Load(GameLaunch.GameScene); });
            Wire(m_Assist, () => { ThrowAssistSetting.Cycle(); Refresh(); });
            Wire(m_Language, () => { Loc.Toggle(); Refresh(); });
            Wire(m_Music, () => { MusicPlayer.Enabled = !MusicPlayer.Enabled; Refresh(); });
            Wire(m_Quit, Quit);
            Refresh();
        }

        void Wire(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button == null)
                return;
            button.onClick.AddListener(() =>
            {
                if (m_Audio != null && m_Click != null)
                    m_Audio.PlayOneShot(m_Click);
                action();
            });
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Rewrites every label in the current language and settings.</summary>
        public void Refresh()
        {
            var japanese = Loc.IsJapanese ? JapaneseFont.Get() : null;
            SetLabel(m_Play, Loc.Get("menu.play"), japanese);
            SetLabel(m_Challenge, Loc.Get("menu.challenge"), japanese);
            var level = ThrowAssistSetting.Level;
            var assist = Loc.Format("board.assist", ThrowAssistSetting.Label(level));
            SetLabel(m_Assist, level == ThrowAssistLevel.GodMode ? $"<color=#FFD54A>{assist}</color>" : assist, japanese);
            SetLabel(m_Language, Loc.Get("msg.language"), japanese);
            SetLabel(m_Music, Loc.Get(MusicPlayer.Enabled ? "menu.musicOn" : "menu.musicOff"), japanese);
            SetLabel(m_Quit, Loc.Get("menu.quit"), japanese);

            var best = 0;
            try { best = PlayerPrefs.GetInt(GameLaunch.BestKey, 0); } catch { /* convenience */ }
            SetText(m_Best, Loc.Format("menu.best", best), japanese);
            SetText(m_Hint, Loc.Get("menu.hint"), japanese);
        }

        void SetLabel(Button button, string text, TMP_FontAsset japanese)
        {
            if (button != null)
                SetText(button.GetComponentInChildren<TMP_Text>(true), text, japanese);
        }

        void SetText(TMP_Text label, string text, TMP_FontAsset japanese)
        {
            if (label == null)
                return;
            if (!m_OriginalFonts.ContainsKey(label))
                m_OriginalFonts[label] = label.font;
            var font = japanese != null ? japanese : m_OriginalFonts[label];
            if (font != null && label.font != font)
                label.font = font;
            label.text = text;
        }
    }
}
