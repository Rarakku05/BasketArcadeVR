using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Ace's player models (BAV_Player_A/B/C.fbx in Art/Characters/Bot): imported as Humanoid, given the BotToon
    /// materials (team tint through body_tintmask, anime faces, flat skin / hair / shoes) and saved as the prefabs
    /// Player_Bot_A/B/C that the match uses. The source .blend and zip stay in ArtSource/BAV_Player.
    /// </summary>
    public sealed class BotModelSetup : AssetPostprocessor
    {
        public const string Folder = QuickPlaySceneBuilder.BotModelFolder;
        public const string ShaderName = "BasketArcade/BotToon";
        public static readonly string[] Variants = { "A", "B", "C" };

        public static string ModelPath(string variant) => $"{Folder}/BAV_Player_{variant}.fbx";
        public static string PrefabPath(string variant) => $"{Folder}/Player_Bot_{variant}.prefab";
        static string MaterialFolder => Folder + "/Materials";
        static string TexturePath(string file) => $"{Folder}/Textures/{file}.png";

        /// <summary>The 21 bones of Ace's rig (Blender names).</summary>
        public static readonly string[] Bones =
        {
            "Hips", "Spine", "Chest", "Neck", "Head",
            "Shoulder.L", "UpperArm.L", "LowerArm.L", "Hand.L", "Shoulder.R", "UpperArm.R", "LowerArm.R", "Hand.R",
            "UpperLeg.L", "LowerLeg.L", "Foot.L", "Toes.L", "UpperLeg.R", "LowerLeg.R", "Foot.R", "Toes.R",
        };

        // Flat colours from the glTF files (linear), for the untextured parts.
        static readonly Dictionary<string, Color> s_Flat = new Dictionary<string, Color>
        {
            ["Skin_A"] = new Color(0.932f, 0.673f, 0.511f), ["Skin_B"] = new Color(0.701f, 0.364f, 0.177f), ["Skin_C"] = new Color(0.263f, 0.101f, 0.040f),
            ["Hair_A"] = new Color(0.013f, 0.017f, 0.040f), ["Hair_B"] = new Color(0.066f, 0.023f, 0.012f), ["Hair_C"] = new Color(0.820f, 0.782f, 0.694f),
            ["HairFade_B"] = new Color(0.359f, 0.173f, 0.085f), ["HairFade_C"] = new Color(0.448f, 0.289f, 0.198f),
            ["Wristband"] = new Color(0.020f, 0.025f, 0.053f), ["Shoe_White"] = new Color(0.908f, 0.916f, 0.941f),
            ["Shoe_Charcoal"] = new Color(0.020f, 0.025f, 0.053f), ["Shoe_Gold"] = new Color(1f, 0.482f, 0.020f), ["Shoe_Sole"] = new Color(1f, 1f, 1f),
        };

        static bool IsBotModel(string path) =>
            path.Replace('\\', '/').StartsWith(Folder + "/") && Path.GetFileName(path).StartsWith("BAV_Player_") && path.EndsWith(".fbx");

        void OnPreprocessModel()
        {
            if (!IsBotModel(assetPath))
                return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            // Humanoid, so Mixamo-style clips can drive them later; today the bones are posed in code (BotAnimator).
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }

        /// <summary>Makes the materials and the three prefabs (again, when anything is missing). Returns the prefabs.</summary>
        public static GameObject[] Ensure()
        {
            var prefabs = new List<GameObject>();
            if (!AssetDatabase.IsValidFolder(MaterialFolder) && AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder(Folder, "Materials");
            var shader = Shader.Find(ShaderName);
            foreach (var v in Variants)
            {
                var modelPath = ModelPath(v);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) == null || shader == null)
                    continue;
                var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
                var remapped = false;
                foreach (var name in MaterialNames(v))
                {
                    var material = MaterialFor(name, v, shader);
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
                    importer.GetExternalObjectMap().TryGetValue(id, out var current);
                    if (current != material)
                    {
                        importer.AddRemap(id, material);
                        remapped = true;
                    }
                }
                if (remapped)
                {
                    importer.SaveAndReimport();
                }

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = $"Player_Bot_{v}";
                foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    r.receiveShadows = false;
                    if (r is SkinnedMeshRenderer skinned)
                        skinned.updateWhenOffscreen = false;
                }
                var looks = instance.GetComponent<Match.BotLooks>();
                if (looks == null)
                    looks = instance.AddComponent<Match.BotLooks>();
                looks.Faces = Faces(v);
                var animator = instance.GetComponent<Animator>();
                if (animator != null)
                {
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.CullCompletely;
                }
                var prefab = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath(v));
                Object.DestroyImmediate(instance);
                prefabs.Add(prefab);
            }
            AssetDatabase.SaveAssets();
            return prefabs.ToArray();
        }

        public static IEnumerable<string> MaterialNames(string v)
        {
            yield return $"Body_{v}";
            yield return $"Face_{v}";
            yield return $"Skin_{v}";
            yield return $"Hair_{v}";
            if (v != "A")
                yield return $"HairFade_{v}";
            foreach (var shared in new[] { "Wristband", "Shoe_White", "Shoe_Charcoal", "Shoe_Gold", "Shoe_Sole" })
                yield return shared;
        }

        static Material MaterialFor(string name, string variant, Shader shader)
        {
            var path = $"{MaterialFolder}/Bot_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = $"Bot_{name}" };
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_UseMask", 0f);
            material.SetTexture("_BaseMap", null);
            if (name.StartsWith("Body_"))
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath($"body_{variant}_plain")));
                material.SetTexture("_TintMask", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath("body_tintmask")));
                material.SetFloat("_UseMask", 1f);
            }
            else if (name.StartsWith("Face_"))
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath($"face_{variant}_neutral")));
                material.SetFloat("_OutlineWidth", 0f);
            }
            else if (s_Flat.TryGetValue(name, out var linear))
            {
                material.SetColor("_BaseColor", linear.gamma);
            }
            if (name.StartsWith("Hair"))
                material.SetFloat("_OutlineWidth", 0.004f);
            // Outlines only where they read (body, skin, hair, white shoes): small parts skip the pass (Quest draw calls).
            var outline = !(name.StartsWith("Face_") || name == "Wristband" || name == "Shoe_Gold" || name == "Shoe_Sole" || name == "Shoe_Charcoal");
            material.SetShaderPassEnabled("SRPDefaultUnlit", outline);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>The face textures of a variant, in <see cref="Match.BotLooks.Expression"/> order.</summary>
        public static Texture2D[] Faces(string variant)
        {
            var faces = new List<Texture2D>();
            foreach (var expression in new[] { "neutral", "focus", "determined", "grin" })
                faces.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath($"face_{variant}_{expression}")));
            return faces.ToArray();
        }

        void OnPreprocessTexture()
        {
            var path = assetPath.Replace('\\', '/');
            if (!path.StartsWith(Folder + "/Textures/"))
                return;
            var importer = (TextureImporter)assetImporter;
            // The tint mask is data, not colour.
            importer.sRGBTexture = !path.EndsWith("body_tintmask.png");
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = path.Contains("/face_") ? 512 : 1024;
        }
    }
}
