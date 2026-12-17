using System.IO;
using System.Linq;
using BasketArcade.Game;
using BasketArcade.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static BasketArcade.EditorTools.AssetBuilder;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Builds the ZONE meter on the left wrist of the rig in the open scene: a small world-space canvas with a radial
    /// ring, a glow and the ZONE icon. The icon is Art/UI/Icon_Zone.png when it is in the project, otherwise a
    /// generated placeholder flame.
    /// </summary>
    public static class ZoneMeterBuilder
    {
        public const string Folder = "Assets/_Project/Art/UI";
        public const string IconPath = Folder + "/Icon_Zone.png";
        const string PlaceholderPath = Folder + "/Icon_Zone_Placeholder.png";
        const string RingPath = Folder + "/T_ZoneRing.png";
        const string GlowPath = Folder + "/T_ZoneGlow.png";

        public static Sprite Icon()
        {
            EnsureSprites();
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
            return icon != null ? icon : AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderPath);
        }

        static void EnsureSprites()
        {
            Directory.CreateDirectory(Folder);
            Write(RingPath, 256, (x, y) =>
            {
                var r = Mathf.Sqrt(x * x + y * y);
                var a = Mathf.Clamp01((0.06f - Mathf.Abs(r - 0.88f)) * 40f);
                return new Color(1f, 1f, 1f, a);
            });
            Write(GlowPath, 128, (x, y) =>
            {
                var r = Mathf.Sqrt(x * x + y * y);
                var a = Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r);
                return new Color(1f, 1f, 1f, a);
            });
            Write(PlaceholderPath, 256, (x, y) =>
            {
                // A stylised flame: a teardrop with an inner core.
                var py = (y + 1f) * 0.5f; // 0 bottom .. 1 top
                var width = Mathf.Sin(Mathf.Clamp01(py * 1.05f) * Mathf.PI) * (1f - py * 0.55f) * 0.62f;
                var sway = Mathf.Sin(py * 5f) * 0.06f * py;
                var d = Mathf.Abs(x - sway) - width;
                var outer = Mathf.Clamp01(-d * 18f) * Mathf.Clamp01((0.95f - py) * 20f);
                var inner = Mathf.Clamp01((-(Mathf.Abs(x - sway) - width * 0.45f)) * 18f) * Mathf.Clamp01((0.6f - py) * 10f);
                var color = Color.Lerp(new Color(1f, 0.35f, 0.05f), new Color(1f, 0.92f, 0.45f), inner);
                return new Color(color.r, color.g, color.b, outer);
            });
        }

        static void Write(string path, int size, System.Func<float, float, Color> pixel)
        {
            if (File.Exists(path))
                return;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (var j = 0; j < size; j++)
            for (var i = 0; i < size; i++)
                texture.SetPixel(i, j, pixel(i / (size - 1f) * 2f - 1f, j / (size - 1f) * 2f - 1f));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        /// <summary>Makes Icon_Zone.png (if present) a sprite of a sensible size.</summary>
        public static void ConfigureIcon()
        {
            if (!(AssetImporter.GetAtPath(IconPath) is TextureImporter importer))
                return;
            if (importer.textureType == TextureImporterType.Sprite && importer.maxTextureSize == 512)
                return;
            importer.textureType = TextureImporterType.Sprite;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 512;
            importer.SaveAndReimport();
        }

        /// <summary>Adds the meter to the rig's left controller (on the back of the wrist, facing up toward the eyes).</summary>
        public static ZoneMeter Build(GameObject rig, QuickPlayGame game)
        {
            ConfigureIcon();
            var left = rig.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Left Controller");
            if (left == null)
                return null;

            var go = new GameObject("Zone Meter", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(left, false);
            rect.localPosition = new Vector3(0.02f, 0.035f, -0.075f);
            rect.localRotation = Quaternion.Euler(60f, 0f, 0f); // tilted toward the face when the palm faces down
            rect.sizeDelta = new Vector2(200f, 240f);
            rect.localScale = Vector3.one * 0.0004f; // 8 cm wide
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;

            var glow = Child<Image>("Glow", rect, new Vector2(0f, 20f), new Vector2(240f, 240f));
            glow.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(GlowPath);
            glow.raycastTarget = false;
            var ring = Child<Image>("Ring", rect, new Vector2(0f, 20f), new Vector2(190f, 190f));
            ring.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(RingPath);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
            ring.raycastTarget = false;
            var icon = Child<Image>("Icon", rect, new Vector2(0f, 20f), new Vector2(130f, 130f));
            icon.sprite = Icon();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var label = Child<TextMeshProUGUI>("Label", rect, new Vector2(0f, -100f), new Vector2(200f, 40f));
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 8f;
            label.fontSizeMax = 30f;
            label.fontStyle = FontStyles.Bold;
            label.text = "ZONE";
            label.raycastTarget = false;

            var meter = go.AddComponent<ZoneMeter>();
            SetField(meter, "m_Game", game);
            SetField(meter, "m_Ring", ring);
            SetField(meter, "m_Icon", icon);
            SetField(meter, "m_Glow", glow);
            SetField(meter, "m_Label", label);
            return meter;
        }

        static T Child<T>(string name, RectTransform parent, Vector2 position, Vector2 size) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return go.AddComponent<T>();
        }
    }
}
