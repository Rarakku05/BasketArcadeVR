using System;
using BasketArcade.UI;

namespace BasketArcade.Player
{
    public enum ThrowAssistLevel
    {
        /// <summary>The game's throw assist: always on.</summary>
        Easy = 2,
        /// <summary>ZONE skill armed: the next throw is replaced with a perfect one that swishes.</summary>
        GodMode = 3
    }

    /// <summary>
    /// Throw assist. EASY is part of the game and always on (no setting). ZONE is a skill
    /// (<see cref="BasketArcade.Game.ZoneSkill"/>): while it is armed every throw is a perfect one.
    /// </summary>
    public static class ThrowAssistSetting
    {
        public const float EasyStrength = 0.8f;

        static bool s_GodModeArmed;

        /// <summary>Raised when ZONE is armed or used up.</summary>
        public static event Action<ThrowAssistLevel> Changed;

        /// <summary>True while the ZONE skill is active: throws are perfect until a basket uses it up.</summary>
        public static bool GodModeArmed
        {
            get => s_GodModeArmed;
            set
            {
                if (s_GodModeArmed == value)
                    return;
                s_GodModeArmed = value;
                Changed?.Invoke(Level);
            }
        }

        public static ThrowAssistLevel Level => s_GodModeArmed ? ThrowAssistLevel.GodMode : ThrowAssistLevel.Easy;

        public static bool IsGodMode => s_GodModeArmed;

        /// <summary>Blend strength toward the ideal throw (ZONE uses its own solver).</summary>
        public static float Strength => StrengthFor(Level);

        public static float StrengthFor(ThrowAssistLevel level) => level == ThrowAssistLevel.GodMode ? 1f : EasyStrength;

        /// <summary>Localization key of a level's name.</summary>
        public static string LabelKey(ThrowAssistLevel level) => level == ThrowAssistLevel.GodMode ? "assist.god" : "assist.easy";

        /// <summary>The level's name in the current language.</summary>
        public static string Label(ThrowAssistLevel level) => Loc.Get(LabelKey(level));

        /// <summary>Disarms ZONE (used by tests and on scene start).</summary>
        public static void ResetCache() => GodModeArmed = false;
    }
}
