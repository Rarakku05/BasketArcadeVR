using System;
using UnityEngine;

namespace BasketArcade.Player
{
    /// <summary>
    /// The player's throw sensitivity option, stored between sessions.
    /// Kept separate from the throw settings asset so changing it at runtime never edits a project asset.
    /// </summary>
    public static class ThrowSensitivity
    {
        const string k_PrefsKey = "BasketArcade.ThrowSensitivity";
        public const float Default = 1f;

        static float? s_Value;

        public static event Action<float> Changed;

        public static float Value
        {
            get
            {
                if (!s_Value.HasValue)
                    s_Value = PlayerPrefs.GetFloat(k_PrefsKey, Default);
                return s_Value.Value;
            }
        }

        /// <summary>Sets and saves the value. The caller is responsible for clamping to the allowed range.</summary>
        public static void Set(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentException("Sensitivity must be a finite number.", nameof(value));

            if (s_Value.HasValue && Mathf.Approximately(s_Value.Value, value))
                return;

            s_Value = value;
            PlayerPrefs.SetFloat(k_PrefsKey, value);
            PlayerPrefs.Save();
            Changed?.Invoke(value);
        }

        /// <summary>Forgets the cached value (used by tests).</summary>
        public static void ResetCache() => s_Value = null;
    }
}
