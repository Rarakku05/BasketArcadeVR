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
            if (m_Clip == null)
                return;
            var target = !Enabled ? 0f : Time.unscaledTime < m_DuckUntil ? m_DuckVolume : m_Volume;
            m_Source.volume = Mathf.MoveTowards(m_Source.volume, target, m_FadeSpeed * Time.unscaledDeltaTime);
            if (Enabled && !m_Source.isPlaying)
                m_Source.Play();
            else if (!Enabled && m_Source.isPlaying && m_Source.volume <= 0f)
                m_Source.Pause();
        }
    }

    /// <summary>Scene names and what the menu asked the game to do.</summary>
    public static class GameLaunch
    {
        public const string MenuScene = "MainMenu";
        public const string GameScene = "QuickPlay";
        public const string BestKey = "BasketArcade.QuickPlay.Best";

        /// <summary>Set by the menu's 60s CHALLENGE button: the game starts a round as soon as it loads.</summary>
        public static bool StartChallenge;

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
