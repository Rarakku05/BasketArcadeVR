using TMPro;
using UnityEngine;

namespace BasketArcade.UI
{
    /// <summary>
    /// The font used for Japanese text. Prefers a project font asset at Resources/Fonts/JapaneseFont (for example a
    /// Noto Sans JP SDF asset, OFL); if the project has none, it creates a dynamic font at runtime from a Japanese font
    /// installed on this PC (Yu Gothic, Meiryo, BIZ UDGothic, MS Gothic). The OS font is only read on this machine,
    /// never copied into the project or a build.
    /// </summary>
    public static class JapaneseFont
    {
        public const string ResourcePath = "Fonts/JapaneseFont";

        static readonly (string family, string style)[] s_SystemFonts =
        {
            ("Yu Gothic", "Bold"),
            ("Yu Gothic UI", "Bold"),
            ("Meiryo", "Bold"),
            ("BIZ UDGothic", "Bold"),
            ("Yu Gothic", "Regular"),
            ("Meiryo", "Regular"),
            ("MS Gothic", "Regular"),
            ("Noto Sans JP", "Regular"),
        };

        static TMP_FontAsset s_Font;
        static bool s_Searched;

        /// <summary>The Japanese font, or null when none could be found (Japanese then shows as boxes).</summary>
        public static TMP_FontAsset Get()
        {
            if (s_Searched)
                return s_Font;
            s_Searched = true;

            s_Font = Resources.Load<TMP_FontAsset>(ResourcePath);
            if (s_Font != null)
                return s_Font;

            foreach (var (family, style) in s_SystemFonts)
            {
                try
                {
                    s_Font = TMP_FontAsset.CreateFontAsset(family, style, 72);
                }
                catch
                {
                    s_Font = null;
                }
                if (s_Font != null)
                {
                    s_Font.name = $"{family} {style} (system, runtime)";
                    // Same shader as the project's default font, so a player build never needs an extra shader.
                    var reference = TMP_Settings.defaultFontAsset;
                    if (reference != null && reference.material != null && s_Font.material != null)
                        s_Font.material.shader = reference.material.shader;
                    Debug.Log($"[BasketArcade] Japanese text uses the system font {family} {style}.");
                    return s_Font;
                }
            }

            Debug.LogWarning("[BasketArcade] No Japanese font found: add one at Resources/" + ResourcePath + ".");
            return null;
        }

        /// <summary>
        /// Sets the font of every text under <paramref name="root"/>: the Japanese font in Japanese, the default one in
        /// English. Texts in <paramref name="always"/> (player names, which may be typed in kana) always get the
        /// Japanese font when there is one.
        /// </summary>
        public static void Apply(GameObject root, params TMP_Text[] always)
        {
            if (root == null)
                return;
            var japanese = Get();
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                var useJapanese = japanese != null && (Loc.IsJapanese || System.Array.IndexOf(always, text) >= 0);
                var font = useJapanese ? japanese : TMP_Settings.defaultFontAsset;
                if (font != null && text.font != font)
                    text.font = font;
            }
        }
    }
}
