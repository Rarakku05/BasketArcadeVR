using System;
using BasketArcade.UI;
using UnityEngine;

namespace BasketArcade.Player
{
    public enum ThrowAssistLevel
    {
        Off = 0,
        Normal = 1,
        Easy = 2,
        /// <summary>Every real throw is replaced with a perfect one that swishes. Scores don't count toward BEST.</summary>
        GodMode = 3
    }

    /// <summary>
    /// The player's throw assist option (EASY / NORMAL / OFF / GOD MODE), stored between sessions. Default EASY.
    /// </summary>
    public static class ThrowAssistSetting
    {
        const string k_PrefsKey = "BasketArcade.ThrowAssist";
        public const ThrowAssistLevel Default = ThrowAssistLevel.Easy;

        public const float EasyStrength = 0.8f;
        public const float NormalStrength = 0.4f;

        static ThrowAssistLevel? s_Level;

        public static event Action<ThrowAssistLevel> Changed;

        public static ThrowAssistLevel Level
        {
            get
            {
                if (!s_Level.HasValue)
                {
                    var stored = (int)Default;
                    try { stored = PlayerPrefs.GetInt(k_PrefsKey, (int)Default); } catch { /* prefs are a convenience */ }
                    s_Level = Enum.IsDefined(typeof(ThrowAssistLevel), stored) ? (ThrowAssistLevel)stored : Default;
                }
                return s_Level.Value;
            }
        }

        public static bool IsGodMode => Level == ThrowAssistLevel.GodMode;

        /// <summary>Blend strength toward the ideal throw for the current level (0 = off). God Mode uses its own solver.</summary>
        public static float Strength => StrengthFor(Level);

        public static float StrengthFor(ThrowAssistLevel level)
        {
            switch (level)
            {
                case ThrowAssistLevel.Easy: return EasyStrength;
                case ThrowAssistLevel.Normal: return NormalStrength;
                case ThrowAssistLevel.GodMode: return 1f;
                default: return 0f;
            }
        }

        /// <summary>Localization key of a level's name.</summary>
        public static string LabelKey(ThrowAssistLevel level)
        {
            switch (level)
            {
                case ThrowAssistLevel.Easy: return "assist.easy";
                case ThrowAssistLevel.Normal: return "assist.normal";
                case ThrowAssistLevel.GodMode: return "assist.god";
                default: return "assist.off";
            }
        }

        /// <summary>The level's name in the current language.</summary>
        public static string Label(ThrowAssistLevel level) => Loc.Get(LabelKey(level));

        public static void Set(ThrowAssistLevel level)
        {
            if (s_Level.HasValue && s_Level.Value == level)
                return;
            s_Level = level;
            try
            {
                PlayerPrefs.SetInt(k_PrefsKey, (int)level);
                PlayerPrefs.Save();
            }
            catch { /* prefs are a convenience */ }
            Changed?.Invoke(level);
        }

        /// <summary>EASY → NORMAL → OFF → GOD MODE → EASY.</summary>
        public static ThrowAssistLevel Next(ThrowAssistLevel level)
        {
            switch (level)
            {
                case ThrowAssistLevel.Easy: return ThrowAssistLevel.Normal;
                case ThrowAssistLevel.Normal: return ThrowAssistLevel.Off;
                case ThrowAssistLevel.Off: return ThrowAssistLevel.GodMode;
                default: return ThrowAssistLevel.Easy;
            }
        }

        public static ThrowAssistLevel Cycle()
        {
            var next = Next(Level);
            Set(next);
            return next;
        }

        /// <summary>Forgets the cached value (used by tests).</summary>
        public static void ResetCache() => s_Level = null;
    }
}
