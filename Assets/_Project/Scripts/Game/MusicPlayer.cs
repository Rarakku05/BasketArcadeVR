using System;
using UnityEngine;

namespace BasketArcade.Game
{
    /// <summary>
    /// Looping background music (2D) that can be switched off in the menu (saved) and ducks briefly under
    /// important sounds (countdown, buzzer).
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        const string k_PrefsKey = "BasketArcade.Music";

        [SerializeField] AudioClip m_Clip;
        [SerializeField, Range(0f, 1f)] float m_Volume = 0.35f;
        [SerializeField, Range(0f, 1f)] float m_DuckVolume = 0.2f;
        [Tooltip("Volume change per second when fading.")]
        [SerializeField, Range(0.1f, 5f)] float m_FadeSpeed = 1f;

        AudioSource m_Source;
        AudioSource m_Override;
        float m_OverrideWeight, m_OverrideTarget, m_OverrideFade = 2f;
        float m_DuckUntil = float.NegativeInfinity;

        static bool? s_Enabled;

        public static event Action<bool> EnabledChanged;

        /// <summary>Music on or off, saved on this machine. Default on.</summary>
        public static bool Enabled
        {
            get
            {
                if (!s_Enabled.HasValue)
                {
                    try { s_Enabled = PlayerPrefs.GetInt(k_PrefsKey, 1) == 1; } catch { s_Enabled = true; }
                }
                return s_Enabled.Value;
            }
            set
            {
                if (Enabled == value)
                    return;
                s_Enabled = value;
                try { PlayerPrefs.SetInt(k_PrefsKey, value ? 1 : 0); PlayerPrefs.Save(); } catch { /* convenience */ }
                EnabledChanged?.Invoke(value);
            }
        }

        public AudioSource Source => m_Source;
        /// <summary>The clip playing instead of the normal music (ZONE), or null.</summary>
        public AudioClip OverrideClip => m_OverrideTarget > 0f && m_Override != null ? m_Override.clip : null;

        /// <summary>Crossfades to another track (the ZONE music, played once from the start) over <paramref name="fade"/> seconds.</summary>
        public void SetOverride(AudioClip clip, float fade = 0.5f)
        {
            if (clip == null)
                return;
            if (m_Override == null)
            {
                m_Override = gameObject.AddComponent<AudioSource>();
                m_Override.loop = false; // ZONE lasts exactly one play of its track
                m_Override.playOnAwake = false;
                m_Override.spatialBlend = 0f;
                m_Override.priority = 0;
                m_Override.volume = 0f;
            }
            {
                m_Override.Stop();
                m_Override.clip = clip;
                m_Override.time = 0f;
                m_Override.Play();
            }
            m_OverrideTarget = 1f;
            m_OverrideFade = 1f / Mathf.Max(0.05f, fade);
        }

        /// <summary>Crossfades back to the normal music.</summary>
        public void ClearOverride(float fade = 0.8f)
        {
            m_OverrideTarget = 0f;
            m_OverrideFade = 1f / Mathf.Max(0.05f, fade);
        }

        void Awake()
        {
            m_Source = gameObject.AddComponent<AudioSource>();
            m_Source.clip = m_Clip;
            m_Source.loop = true;
            m_Source.playOnAwake = false;
            m_Source.spatialBlend = 0f;
            m_Source.priority = 0;
            m_Source.volume = Enabled ? m_Volume : 0f;
        }

        void Start()
        {
            if (Enabled && m_Clip != null)
                m_Source.Play();
        }

        /// <summary>Lowers the music for a while (countdown, buzzer).</summary>
        public void Duck(float seconds) => m_DuckUntil = Mathf.Max(m_DuckUntil, Time.unscaledTime + seconds);

        void Update()
        {
            m_OverrideWeight = Mathf.MoveTowards(m_OverrideWeight, m_OverrideTarget, m_OverrideFade * Time.unscaledDeltaTime);
            var level = !Enabled ? 0f : Time.unscaledTime < m_DuckUntil ? m_DuckVolume : m_Volume;
            if (m_Override != null)
            {
                // The ZONE track is a bit louder than the game music: it is the moment.
                m_Override.volume = level * 1.4f * m_OverrideWeight;
                if (m_OverrideWeight <= 0f && m_Override.isPlaying)
                    m_Override.Stop();
            }
            if (m_Clip == null)
                return;
            var target = level * (1f - m_OverrideWeight);
            m_Source.volume = m_OverrideWeight > 0f ? target : Mathf.MoveTowards(m_Source.volume, target, m_FadeSpeed * Time.unscaledDeltaTime);
            if (Enabled && !m_Source.isPlaying)
                m_Source.Play();
            else if (!Enabled && m_Source.isPlaying && m_Source.volume <= 0f)
                m_Source.Pause();
        }
    }

    public enum GameMode { Practice, Challenge, OneVsOne, ThreeVsThree, FiveVsFive }

    public enum BotDifficulty { Easy, Normal, Hard }

    /// <summary>Scene names and what the menu asked the game to do.</summary>
    public static class GameLaunch
    {
        public const string MenuScene = "MainMenu";
        public const string GameScene = "QuickPlay";
        public const string BestKey = "BasketArcade.QuickPlay.Best";

        /// <summary>Set by the menu's 60s CHALLENGE button: the game starts a round as soon as it loads.</summary>
        public static bool StartChallenge;

        /// <summary>The mode picked on the title screen's mode select.</summary>
        public static GameMode Mode = GameMode.Practice;
        /// <summary>Bot skill for the team modes.</summary>
        public static BotDifficulty Difficulty = BotDifficulty.Normal;

        /// <summary>Starts the picked mode: Practice and 60s Challenge load the court with the ball rack.</summary>
        public static void Launch(GameMode mode)
        {
            Mode = mode;
            StartChallenge = mode == GameMode.Challenge;
            Load(GameScene);
        }

        /// <summary>Team modes vs AI bots are playable (one 2:00 quarter; see BasketArcade.Match).</summary>
        public static bool TeamModesAvailable = true;

        /// <summary>Players per team for a mode (0 for the solo modes).</summary>
        public static int TeamSize(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.OneVsOne: return 1;
                case GameMode.ThreeVsThree: return 3;
                case GameMode.FiveVsFive: return 5;
                default: return 0;
            }
        }

        /// <summary>Set by the results panel's MODE SELECT: the title screen opens on the mode select.</summary>
        public static bool OpenModeSelect;

        public static bool ConsumeOpenModeSelect()
        {
            var open = OpenModeSelect;
            OpenModeSelect = false;
            return open;
        }

        /// <summary>Back to the title screen, on the mode select when <paramref name="modeSelect"/> is set.</summary>
        public static void BackToMenu(bool modeSelect)
        {
            OpenModeSelect = modeSelect;
            Load(MenuScene);
        }

        public static bool ConsumeStartChallenge()
        {
            var start = StartChallenge;
            StartChallenge = false;
            return start;
        }

        /// <summary>Loads a scene, with a short fade to black when the current scene has a <see cref="UI.ScreenFade"/>.</summary>
        public static void Load(string scene)
        {
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning($"[BasketArcade] Scene '{scene}' is not in Build Settings.");
                return;
            }
            var fade = UI.ScreenFade.Instance;
            if (fade != null && fade.isActiveAndEnabled)
                fade.FadeAndLoad(scene);
            else
                UnityEngine.SceneManagement.SceneManager.LoadScene(scene);
        }
    }
}
