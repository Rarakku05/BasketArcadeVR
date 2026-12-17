using System.Collections.Generic;
using BasketArcade.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BasketArcade.UI
{
    /// <summary>
    /// The title screen: PLAY opens the mode select (PRACTICE, 60s CHALLENGE, 1vs1 / 3vs3 / 5vs5 against AI bots with
    /// a bot difficulty), plus HOW TO PLAY, SETTINGS (language English / 日本語, music, auto dribble), BEST score and QUIT.
    /// Every label comes from the localization table; settings are saved on this machine.
    /// </summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        [SerializeField] Button m_Play;
        [SerializeField] Button m_Settings;
        [SerializeField] Button m_Quit;
        [SerializeField] TMP_Text m_Best;
        [SerializeField] TMP_Text m_Hint;
        [SerializeField] AudioSource m_Audio;
        [SerializeField] AudioClip m_Click;

        [Header("HOW TO PLAY")]
        [SerializeField] Button m_HowTo;
        [Tooltip("Covers the title screen while open; BACK closes it.")]
        [SerializeField] GameObject m_HowToPanel;
        [SerializeField] Button m_HowToBack;
        [SerializeField] TMP_Text m_HowToTitle;
        [SerializeField] TMP_Text m_HowToControls;
        [SerializeField] TMP_Text m_HowToScoring;

        [Header("Mode select (opened by PLAY)")]
        [SerializeField] GameObject m_ModePanel;
        [SerializeField] TMP_Text m_ModeTitle;
        [SerializeField] Button m_Practice;
        [SerializeField] Button m_Challenge;
        [SerializeField] Button m_OneVsOne;
        [SerializeField] Button m_ThreeVsThree;
        [SerializeField] Button m_FiveVsFive;
        [SerializeField] Button m_Difficulty;
        [SerializeField] Button m_ModeBack;
        [SerializeField] TMP_Text m_ModeHint;

        [Header("Settings")]
        [SerializeField] GameObject m_SettingsPanel;
        [SerializeField] TMP_Text m_SettingsTitle;
        [SerializeField] Button m_Language;
        [SerializeField] Button m_Music;
        [SerializeField] Button m_AutoDribble;
        [SerializeField] Button m_SettingsBack;

        readonly Dictionary<TMP_Text, TMP_FontAsset> m_OriginalFonts = new Dictionary<TMP_Text, TMP_FontAsset>();

        public bool HowToOpen => m_HowToPanel != null && m_HowToPanel.activeSelf;
        public bool ModeSelectOpen => m_ModePanel != null && m_ModePanel.activeSelf;
        public bool SettingsOpen => m_SettingsPanel != null && m_SettingsPanel.activeSelf;

        /// <summary>Opens or closes SETTINGS. Public for tests and UI.</summary>
        public void ShowSettings(bool open)
        {
            if (m_SettingsPanel != null)
                m_SettingsPanel.SetActive(open);
        }

        /// <summary>Opens or closes the HOW TO PLAY panel. Public for tests and UI.</summary>
        public void ShowHowTo(bool open)
        {
            if (m_HowToPanel != null)
                m_HowToPanel.SetActive(open);
        }

        /// <summary>Opens or closes the mode select. Public for tests and UI.</summary>
        public void ShowModeSelect(bool open)
        {
            if (m_ModePanel != null)
                m_ModePanel.SetActive(open);
        }

        void Start()
        {
            ShowHowTo(false);
            ShowModeSelect(false);
            ShowSettings(false);
            // Back from the results panel's MODE SELECT: open the mode select straight away.
            if (GameLaunch.ConsumeOpenModeSelect())
                ShowModeSelect(true);
            Wire(m_Settings, () => ShowSettings(true));
            Wire(m_SettingsBack, () => ShowSettings(false));
            Wire(m_AutoDribble, () => { AutoDribbleSetting.Enabled = !AutoDribbleSetting.Enabled; Refresh(); });
            Wire(m_Play, () => ShowModeSelect(true));
            Wire(m_HowTo, () => ShowHowTo(true));
            Wire(m_HowToBack, () => ShowHowTo(false));
            Wire(m_ModeBack, () => ShowModeSelect(false));
            Wire(m_Practice, () => GameLaunch.Launch(GameMode.Practice));
            Wire(m_Challenge, () => GameLaunch.Launch(GameMode.Challenge));
            Wire(m_OneVsOne, () => LaunchTeam(GameMode.OneVsOne));
            Wire(m_ThreeVsThree, () => LaunchTeam(GameMode.ThreeVsThree));
            Wire(m_FiveVsFive, () => LaunchTeam(GameMode.FiveVsFive));
            Wire(m_Difficulty, () => { GameLaunch.Difficulty = NextDifficulty(GameLaunch.Difficulty); Refresh(); });
            Wire(m_Language, () => { Loc.Toggle(); Refresh(); });
            Wire(m_Music, () => { MusicPlayer.Enabled = !MusicPlayer.Enabled; Refresh(); });
            Wire(m_Quit, Quit);
            Refresh();
        }

        void LaunchTeam(GameMode mode)
        {
            if (GameLaunch.TeamModesAvailable)
                GameLaunch.Launch(mode);
        }

        public static BotDifficulty NextDifficulty(BotDifficulty difficulty) =>
            difficulty == BotDifficulty.Easy ? BotDifficulty.Normal : difficulty == BotDifficulty.Normal ? BotDifficulty.Hard : BotDifficulty.Easy;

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
            SetLabel(m_Settings, Loc.Get("menu.settings"), japanese);
            SetLabel(m_Quit, Loc.Get("menu.quit"), japanese);
            SetText(m_SettingsTitle, Loc.Get("settings.title"), japanese);
            SetLabel(m_Language, Loc.Get("settings.language"), japanese);
            SetLabel(m_Music, Loc.Get(MusicPlayer.Enabled ? "menu.musicOn" : "menu.musicOff"), japanese);
            SetLabel(m_AutoDribble, Loc.Get(AutoDribbleSetting.Enabled ? "settings.dribbleOn" : "settings.dribbleOff"), japanese);
            SetLabel(m_SettingsBack, Loc.Get("howto.back"), japanese);

            var best = 0;
            try { best = PlayerPrefs.GetInt(GameLaunch.BestKey, 0); } catch { /* convenience */ }
            SetText(m_Best, Loc.Format("menu.best", best), japanese);
            SetText(m_Hint, Loc.Get("menu.hint"), japanese);

            SetLabel(m_HowTo, Loc.Get("menu.howTo"), japanese);
            SetLabel(m_HowToBack, Loc.Get("howto.back"), japanese);
            SetText(m_HowToTitle, Loc.Get("howto.title"), japanese);
            SetText(m_HowToControls, Loc.Get("howto.controls"), japanese);
            SetText(m_HowToScoring, Loc.Get("howto.scoring"), japanese);

            SetText(m_ModeTitle, Loc.Get("mode.title"), japanese);
            SetLabel(m_Practice, $"{Loc.Get("mode.practice")}\n<size=45%>{Loc.Get("mode.practiceSub")}</size>", japanese);
            SetLabel(m_Challenge, $"{Loc.Get("menu.challenge")}\n<size=45%>{Loc.Get("mode.challengeSub")}</size>", japanese);
            var team = GameLaunch.TeamModesAvailable;
            var soon = team ? Loc.Get("mode.vsBots") : Loc.Get("mode.soon");
            SetLabel(m_OneVsOne, $"1 vs 1\n<size=45%>{soon}</size>", japanese);
            SetLabel(m_ThreeVsThree, $"3 vs 3\n<size=45%>{soon}</size>", japanese);
            SetLabel(m_FiveVsFive, $"5 vs 5\n<size=45%>{soon}</size>", japanese);
            foreach (var button in new[] { m_OneVsOne, m_ThreeVsThree, m_FiveVsFive })
            {
                if (button != null)
                    button.interactable = team;
            }
            if (m_Difficulty != null)
            {
                SetLabel(m_Difficulty, Loc.Format("mode.difficulty", Loc.Get("difficulty." + GameLaunch.Difficulty.ToString().ToLowerInvariant())), japanese);
                m_Difficulty.interactable = team;
            }
            SetLabel(m_ModeBack, Loc.Get("howto.back"), japanese);
            SetText(m_ModeHint, Loc.Get("menu.hint"), japanese);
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
