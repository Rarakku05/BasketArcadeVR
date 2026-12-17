using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using static BasketArcade.EditorTools.ProjectConfigurator;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Makes the Japanese TMP font: a dynamic SDF font asset built from Noto Sans JP Bold (SIL OFL 1.1, licence next
    /// to the font), saved at Resources/Fonts/JapaneseFont where <see cref="BasketArcade.UI.JapaneseFont"/> loads it.
    /// Dynamic: glyphs are added to the atlas when first shown, so the asset stays small.
    /// </summary>
    public static class JapaneseFontBuilder
    {
        public const string SourceFontPath = ProjectPaths.Root + "/Art/Fonts/NotoSansJP-Bold.otf";
        public const string FontAssetPath = ProjectPaths.Root + "/Resources/Fonts/JapaneseFont.asset";

        [MenuItem("Basket Arcade/Quick Play/Rebuild Japanese Font", priority = 2)]
        public static void Rebuild()
        {
            AssetDatabase.DeleteAsset(FontAssetPath);
            Ensure();
        }

        /// <summary>Creates the font asset if it is missing. Returns false when the source font is not in the project.</summary>
        public static bool Ensure()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) != null)
                return true;
            var source = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (source == null)
            {
                Debug.LogWarning($"[BasketArcade Setup] {SourceFontPath} missing: Japanese text will use a system font.");
                return false;
            }

            var font = TMP_FontAsset.CreateFontAsset(source, 72, 7, GlyphRenderMode.SDFAA, 2048, 2048,
                AtlasPopulationMode.Dynamic, true);
            Check(font != null, "Noto Sans JP font asset created");
            font.name = "JapaneseFont";
            var reference = TMP_Settings.defaultFontAsset;
            if (reference != null && reference.material != null)
                font.material.shader = reference.material.shader;

            EnsureFolder(Path.GetDirectoryName(FontAssetPath).Replace('\\', '/'));
            AssetDatabase.CreateAsset(font, FontAssetPath);
            font.material.name = "JapaneseFont Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var atlas in font.atlasTextures)
            {
                atlas.name = "JapaneseFont Atlas";
                AssetDatabase.AddObjectToAsset(atlas, font);
            }
            // Common UI text, so the first Japanese screen needs no atlas work.
            font.TryAddCharacters(Prewarm, out _);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            Log("Japanese font (Noto Sans JP Bold, dynamic) created at " + FontAssetPath);
            return true;
        }

        static string Prewarm
        {
            get
            {
                var chars = new System.Text.StringBuilder("0123456789:+-x/%()!?.,");
                foreach (var key in BasketArcade.UI.Loc.Keys)
                    chars.Append(BasketArcade.UI.Loc.Get(key, BasketArcade.UI.Language.Japanese));
                return chars.ToString();
            }
        }
    }
}
