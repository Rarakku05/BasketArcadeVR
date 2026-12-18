using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.Hoop;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BasketArcade.EditorTools.AssetBuilder;
using static BasketArcade.EditorTools.ProjectConfigurator;
using Object = UnityEngine.Object;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Where things are on the court the Quick Play scene is built on. The court always runs along world Z with the
    /// main hoop at +Z and the player starting in front of it, so locomotion, rack and board placement work the same
    /// for the generated court and for the Buzzer Arena.
    /// </summary>
    public sealed class CourtLayout
    {
        public bool IsBuzzerArena;
        public Vector3 Spawn;
        public float RimZ;
        public float RimHeight;
        /// <summary>Floor area the head may walk in (x = world X, y = world Z).</summary>
        public Rect WalkBounds;
        /// <summary>Blocked floor areas (hoop stands, behind the boards).</summary>
        public List<Rect> Obstacles = new List<Rect>();
        /// <summary>Balls outside this box (world) go back to the rack.</summary>
        public Bounds BallBounds;
        /// <summary>Height of the main score panel above each hoop.</summary>
        public float BoardPanelY = 4.5f;
        /// <summary>The hanging centre scoreboard's screen faces (Buzzer Arena only): centre, outward normal, width x height.</summary>
        public List<(Vector3 centre, Vector3 normal, Vector2 size)> ScreenFaces = new List<(Vector3, Vector3, Vector2)>();

        public static CourtLayout Generated()
        {
            var layout = new CourtLayout
            {
                Spawn = CourtBuilder.Spawn,
                RimZ = CourtBuilder.RimZ,
                RimHeight = CourtBuilder.RimHeight,
                WalkBounds = CourtBuilder.WalkBounds,
                BallBounds = new Bounds(new Vector3(0f, 4f, 0f), new Vector3(40f, 18f, 40f)),
            };
            var nearBoard = CourtBuilder.RimZ + 0.25f;
            layout.Obstacles.Add(Rect.MinMaxRect(-1.1f, nearBoard, 1.1f, CourtBuilder.ArenaHalfZ));
            layout.Obstacles.Add(Rect.MinMaxRect(-1.1f, -CourtBuilder.ArenaHalfZ, 1.1f, -nearBoard));
            return layout;
        }
    }

    /// <summary>
    /// Imports and sets up the player-made Buzzer Arena (Art/BuzzerArena) and builds it into a scene: URP materials,
    /// lightmap UVs, colliders, both hoops with score detectors and swishing nets, the ball skins, lights and
    /// lighting settings. Everything is idempotent, so it can be re-run after the arena files change.
    /// Gameplay positions come from the arena's named points (POINT_Score_*, POINT_PlayerStart), not hard-coded numbers.
    /// </summary>
    public static class BuzzerArenaSetup
    {
        public const string Root = ProjectPaths.Root + "/Art/BuzzerArena";
        public const string ArenaModel = Root + "/Arena/Buzzer_Arena.fbx";
        public const string BallModel = Root + "/Ball/Basketball_Arcade.fbx";
        public const string FireBallModel = Root + "/Ball/Basketball_OnFire.fbx";
        public const string TextureFolder = Root + "/Textures";
        public const string MaterialFolder = Root + "/Materials";
        public const string LightingSettingsPath = ProjectPaths.Root + "/Settings/Lighting/BuzzerArena.lighting";
        public const string FadeShaderPath = ProjectPaths.Root + "/Art/Shaders/ScreenFade.shader";
        public const string FadeMaterialPath = ProjectPaths.Materials + "/M_ScreenFade.mat";

        // Regulation numbers from the arena's README.
        public const float CourtHalfLength = 28.65f * 0.5f;
        public const float CourtHalfWidth = 15.24f * 0.5f;
        public const float ThreePointRadius = 6.75f;
        public const float CornerThreeOffset = CourtHalfWidth - 0.9f;
        public const float RimInnerRadius = 0.457f * 0.5f;
        public const float RimTubeRadius = 0.0108f;
        public const float RimRingRadius = RimInnerRadius + RimTubeRadius;

        public static bool Available => File.Exists(ArenaModel);

        // ---------- Import ----------

        /// <summary>Texture and model import settings, URP materials, and material remaps on the FBX files.</summary>
        public static void ConfigureImports()
        {
            Check(Available, $"Buzzer Arena model found at {ArenaModel}");
            ConfigureTextures();
            var materials = BuildMaterials();
            ConfigureModel(ArenaModel, true, materials);
            ConfigureModel(BallModel, false, materials);
            ConfigureModel(FireBallModel, false, materials);
            CheckArenaScale();
            AssetDatabase.SaveAssets();
        }

        static void ConfigureTextures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                    continue;
                var name = Path.GetFileNameWithoutExtension(path);
                var normal = name == "Ball_Normal";
                var linear = name == "Ball_MetallicSmoothness" || name == "Ball_Roughness";
                var big = name == "Court_Half";
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                var maxSize = big ? 4096 : 2048;
                var aniso = name.StartsWith("Court") ? 8 : 4;
                if (importer.textureType == type && importer.sRGBTexture == !(linear || normal) && importer.maxTextureSize == maxSize &&
                    importer.mipmapEnabled && importer.anisoLevel == aniso)
                    continue;
                importer.textureType = type;
                importer.sRGBTexture = !(linear || normal);
                importer.maxTextureSize = maxSize;
                importer.mipmapEnabled = true;
                importer.anisoLevel = aniso;
                importer.SaveAndReimport();
            }
        }

        static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/{name}.png");

        /// <summary>URP Lit materials named like the ones in the FBX files (README step 4 and 5).</summary>
        static Dictionary<string, Material> BuildMaterials()
        {
            EnsureFolder(MaterialFolder);
            var result = new Dictionary<string, Material>();
            void Add(Material m) => result[m.name] = m;

            Add(Lit("M_Atlas", Color.white, Tex("Arena_Atlas"), 0.48f));
            Add(Lit("M_Banners", Color.white, Tex("Banners"), 0.2f));
            Add(Lit("M_Court", Color.white, Tex("Court_Half"), 0.8f));
            Add(Lit("M_Court_Logo", Color.white, Tex("Court_Logo"), 0.8f));
            Add(Lit("M_Glow_White", new Color(1f, 0.97f, 0.92f), null, 0.5f, new Color(1f, 0.97f, 0.92f) * 2.2f));
            Add(Lit("M_Glow_Warm", new Color(1f, 0.74f, 0.32f), null, 0.5f, new Color(1f, 0.74f, 0.32f) * 1.8f));
            Add(Lit("M_Glow_Red", new Color(1f, 0.07f, 0.07f), null, 0.5f, new Color(1f, 0.07f, 0.07f) * 2f));
            Add(Lit("M_Windows", Color.white, Tex("Windows"), 0.75f, Color.white, Tex("Windows")));
            Add(Lit("M_LED_Ribbon", Color.white, Tex("LED_Ribbon"), 0.65f, Color.white * 1.4f, Tex("LED_Ribbon")));
            Add(Lit("M_LED_Screens", Color.white, Tex("LED_Screens"), 0.65f, Color.white * 1.4f, Tex("LED_Screens")));
            var glass = Lit("M_Glass", new Color(0.82f, 0.92f, 1f, 0.09f), null, 0.94f);
            MakeTransparent(glass);
            Add(glass);

            var arcade = Lit("M_Ball_Arcade", Color.white, Tex("Ball_Color"), 1f);
            BallMaps(arcade);
            Add(arcade);
            var fire = Lit("M_Ball_OnFire", Color.white, Tex("BallFire_Color"), 1f, Color.white * 1.5f, Tex("BallFire_Emission"));
            BallMaps(fire);
            Add(fire);
            AssetDatabase.SaveAssets();
            return result;
        }

        static void BallMaps(Material material)
        {
            material.SetTexture("_BumpMap", Tex("Ball_Normal"));
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", Tex("Ball_MetallicSmoothness"));
            material.SetFloat("_SmoothnessTextureChannel", 0f); // smoothness in the metallic map's alpha
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            EditorUtility.SetDirty(material);
        }

        static Material Lit(string name, Color color, Texture texture, float smoothness, Color? emission = null, Texture emissionMap = null)
        {
            var path = $"{MaterialFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Check(shader != null, "URP Lit shader found");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.SetTexture("_EmissionMap", emissionMap);
                // Baked emissive: the glowing parts light the arena when the lighting is baked.
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>URP Lit Surface Type = Transparent (alpha blend), no depth write, no shadows.</summary>
        static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            EditorUtility.SetDirty(material);
        }

        static void ConfigureModel(string path, bool arena, Dictionary<string, Material> materials)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            Check(importer != null, $"Model importer for {path}");
            var changed = false;
            void Set<T>(T current, T wanted, Action<T> apply)
            {
                if (EqualityComparer<T>.Default.Equals(current, wanted))
                    return;
                apply(wanted);
                changed = true;
            }

            Set(importer.generateSecondaryUV, arena, v => importer.generateSecondaryUV = v);
            Set(importer.importBlendShapes, true, v => importer.importBlendShapes = v);
            Set(importer.importAnimation, false, v => importer.importAnimation = v);
            Set(importer.importCameras, false, v => importer.importCameras = v);
            Set(importer.importLights, false, v => importer.importLights = v);
            Set(importer.isReadable, false, v => importer.isReadable = v);
            Set(importer.materialImportMode, ModelImporterMaterialImportMode.ImportStandard, v => importer.materialImportMode = v);

            // Point every FBX material at our URP material of the same name (README: Extract Materials).
            var map = importer.GetExternalObjectMap();
            foreach (var name in SourceMaterialNames(path))
            {
                if (!materials.TryGetValue(name, out var material))
                {
                    Debug.LogWarning($"[BasketArcade Arena] No URP material for '{name}' in {path}; it keeps the imported one.");
                    continue;
                }
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
                if (map.TryGetValue(id, out var existing) && existing == material)
                    continue;
                importer.AddRemap(id, material);
                changed = true;
            }

            if (changed)
                importer.SaveAndReimport();
        }

        /// <summary>Material names inside a model file, from the imported (embedded) materials.</summary>
        static IEnumerable<string> SourceMaterialNames(string path)
        {
            var names = new HashSet<string>();
            foreach (var renderer in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<Renderer>(true))
            foreach (var material in renderer.sharedMaterials)
            {
                if (material != null)
                    names.Add(material.name);
            }
            // Remapped renderers report our material's name, which is the same name.
            return names;
        }

        /// <summary>The README says metres; make sure the FBX unit conversion agrees (rim centre 12.725 m from centre court).</summary>
        static void CheckArenaScale()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaModel);
            var east = Find(model.transform, "POINT_Score_East");
            var west = Find(model.transform, "POINT_Score_West");
            Check(east != null && west != null, "Arena has POINT_Score_East and POINT_Score_West");
            var span = Vector3.Distance(east.position, west.position);
            if (Mathf.Abs(span - 25.45f) < 0.5f)
                return;
            var importer = (ModelImporter)AssetImporter.GetAtPath(ArenaModel);
            importer.globalScale *= 25.45f / span;
            importer.SaveAndReimport();
            Log($"Arena FBX scale corrected (hoop-to-hoop was {span:0.###} m, now 25.45 m).");
        }

        internal static Transform Find(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        // ---------- Scene ----------

        /// <summary>
        /// Puts the arena in the open scene, turned so the main hoop (the one nearest POINT_PlayerStart) is at +Z.
        /// Returns the arena root and the layout. With <paramref name="gameplay"/> it also gets floor and wall colliders.
        /// </summary>
        public static GameObject BuildArena(bool gameplay, out CourtLayout layout)
        {
            ConfigureImports();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ArenaModel);
            var arena = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(arena, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            arena.name = "Buzzer Arena";
            var t = arena.transform;

            var east = Find(t, "POINT_Score_East");
            var west = Find(t, "POINT_Score_West");
            var start = Find(t, "POINT_PlayerStart");
            Check(east != null && west != null && start != null, "Arena points found");
            var mainIsEast = Vector3.Distance(start.position, east.position) <= Vector3.Distance(start.position, west.position);
            var main = mainIsEast ? east : west;
            var other = mainIsEast ? west : east;

            // Centre court at the origin, main hoop along +Z.
            var centre = (main.position + other.position) * 0.5f;
            centre.y = 0f;
            t.position -= centre;
            var direction = Vector3.ProjectOnPlane(main.position - other.position, Vector3.up).normalized;
            t.rotation = Quaternion.FromToRotation(direction, Vector3.forward) * t.rotation;
            Physics.SyncTransforms();

            layout = new CourtLayout
            {
                IsBuzzerArena = true,
                RimZ = main.position.z,
                RimHeight = main.position.y,
            };
            var spawn = start.position;
            spawn.y = 0f;
            layout.Spawn = spawn;
            Log($"Arena placed: main hoop ({(mainIsEast ? "East" : "West")}) rim at {Fmt(main.position)}, other {Fmt(other.position)}, player start {Fmt(spawn)}.");
            Check(Mathf.Abs(layout.RimHeight - 3.048f) < 0.05f, $"Rim height is 3.048 m (found {layout.RimHeight:0.###})");

            // Court plus a few metres of run-off; stands and courtside tables are beyond.
            layout.WalkBounds = Rect.MinMaxRect(-(CourtHalfWidth + 1.4f), -(CourtHalfLength + 1.7f), CourtHalfWidth + 1.4f, CourtHalfLength + 1.7f);
            var behindBoard = layout.RimZ + 0.25f;
            layout.Obstacles.Add(Rect.MinMaxRect(-1.0f, behindBoard, 1.0f, layout.WalkBounds.yMax + 1f));
            layout.Obstacles.Add(Rect.MinMaxRect(-1.0f, layout.WalkBounds.yMin - 1f, 1.0f, -behindBoard));
            layout.BallBounds = WorldBounds(t, n => n.StartsWith("Bowl_Lower") || n.StartsWith("Court_Floor"));
            layout.BallBounds.Encapsulate(new Vector3(0f, 24f, 0f));
            layout.BallBounds.Encapsulate(new Vector3(0f, -1f, 0f));
            layout.BoardPanelY = 5.6f;

            var screens = Find(t, "Scoreboard_Screens");
            if (screens != null)
                layout.ScreenFaces = ScreenFaces(screens);

            var logo = Find(t, "Court_Logo");
            if (logo != null)
                logo.position += Vector3.up * 0.002f; // sits on the floor plane: lift it so it never flickers

            SetupRenderers(t);
            if (gameplay)
                BuildColliders(t);
            return arena;
        }

        /// <summary>
        /// The four big screen faces of the hanging scoreboard, read from its triangles (they lean, so a box would not fit):
        /// for each side (+Z, -Z, +X, -X) the area-weighted plane, its centre and its width x height.
        /// </summary>
        static List<(Vector3 centre, Vector3 normal, Vector2 size)> ScreenFaces(Transform screens)
        {
            var result = new List<(Vector3, Vector3, Vector2)>();
            var mesh = screens.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null)
                return result;
            var vertices = mesh.vertices.Select(v => screens.TransformPoint(v)).ToArray();
            var triangles = mesh.triangles;
            foreach (var side in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
            {
                var normalSum = Vector3.zero;
                var points = new List<Vector3>();
                for (var i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    var cross = Vector3.Cross(b - a, c - a);
                    // Unity winding is clockwise seen from the front, so the front normal is -cross; accept either.
                    var n = cross.normalized;
                    if (Vector3.Dot(n, side) < 0f)
                        n = -n;
                    if (Vector3.Dot(n, side) < 0.6f || Vector3.Dot(Vector3.ProjectOnPlane(a + b + c, Vector3.up), side) <= 0f)
                        continue;
                    normalSum += n * cross.magnitude;
                    points.Add(a); points.Add(b); points.Add(c);
                }
                if (points.Count == 0)
                    continue;
                var normal = normalSum.normalized;
                var right = Vector3.Cross(Vector3.up, normal).normalized;
                var up = Vector3.Cross(normal, right).normalized;
                var centre = points.Aggregate(Vector3.zero, (s, p) => s + p) / points.Count;
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, maxD = float.MinValue;
                foreach (var p in points)
                {
                    var d = p - centre;
                    minX = Mathf.Min(minX, Vector3.Dot(d, right)); maxX = Mathf.Max(maxX, Vector3.Dot(d, right));
                    minY = Mathf.Min(minY, Vector3.Dot(d, up)); maxY = Mathf.Max(maxY, Vector3.Dot(d, up));
                    maxD = Mathf.Max(maxD, Vector3.Dot(d, normal));
                }
                centre += right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f) + normal * maxD;
                result.Add((centre, normal, new Vector2(maxX - minX, maxY - minY)));
            }
            return result;
        }

        static string Fmt(Vector3 v) => $"({v.x:0.###}, {v.y:0.###}, {v.z:0.###})";

        static Bounds WorldBounds(Transform root, Func<string, bool> filter)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true).Where(r => filter(r.name)).ToArray();
            var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds();
            foreach (var r in renderers)
                bounds.Encapsulate(r.bounds);
            return bounds;
        }

        /// <summary>
        /// Static for baking (nets stay dynamic), lightmap scale, and shadows only from the hoops and the courtside furniture.
        /// Nothing overhead casts a shadow: the hanging scoreboard used to throw a big dark patch over centre court, and an
        /// arena court is lit from everywhere. The ball, the bots and the hands keep their own shadows.
        /// </summary>
        public static bool CastsShadow(string rendererName) =>
            (rendererName.StartsWith("Hoop_") || rendererName == "Courtside") && !rendererName.EndsWith("_Glass");

        /// <summary>Everything this high up hangs over the court (scoreboard, its screens, shot clock faces).</summary>
        public const float OverheadHeight = 3.5f;

        /// <summary>
        /// Last step of a scene build: nothing that hangs over the court casts a shadow, including the screens and panels
        /// the builders add to the scoreboard. The ball, the bots and the hands are not in the scene yet and keep theirs.
        /// </summary>
        public static void ClearOverheadShadows()
        {
            var count = 0;
            foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (renderer.bounds.min.y <= OverheadHeight || renderer.shadowCastingMode == ShadowCastingMode.Off)
                    continue;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                count++;
            }
            if (count > 0)
                Log($"{count} overhead renderers no longer shadow the court.");
        }

        /// <summary>Static flags, lightmap scale and shadow casting for every arena renderer.</summary>
        static void SetupRenderers(Transform arena)
        {
            foreach (var renderer in arena.GetComponentsInChildren<Renderer>(true))
            {
                var name = renderer.name;
                var go = renderer.gameObject;
                var net = name.EndsWith("_Net");
                GameObjectUtility.SetStaticEditorFlags(go, net ? 0 : StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
                    StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                renderer.shadowCastingMode = CastsShadow(name) ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (renderer is MeshRenderer meshRenderer)
                {
                    // Far-away parts get fewer lightmap texels (big arena, Quest-friendly lightmap size).
                    var far = name.StartsWith("Roof_") || name.StartsWith("Wall_") || name.StartsWith("Windows_") || name.Contains("Upper") ||
                              name.StartsWith("Concourse") || name.StartsWith("Banners") || name.StartsWith("Arena_Lights");
                    meshRenderer.scaleInLightmap = far ? 0.25f : name.StartsWith("Seats") ? 0.5f : 1f;
                    meshRenderer.receiveGI = ReceiveGI.Lightmaps;
                }
            }
            foreach (Transform point in arena)
            {
                if (point.name.StartsWith("POINT_"))
                    point.gameObject.isStatic = false;
            }
        }

        /// <summary>Floor, stands and courtside colliders so balls bounce back toward the court.</summary>
        static void BuildColliders(Transform arena)
        {
            var colliders = new GameObject("Arena Colliders").transform;
            colliders.SetParent(arena, false);
            colliders.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            // Thick floor under the whole bowl (top at y = 0); named "Floor" for bounce sounds.
            var floor = new GameObject("Floor");
            floor.transform.SetParent(colliders, false);
            floor.isStatic = true;
            var box = floor.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -0.25f, 0f);
            box.size = new Vector3(80f, 0.5f, 80f);
            box.sharedMaterial = PhysicsMat("PM_Floor");

            foreach (var renderer in arena.GetComponentsInChildren<MeshRenderer>(true))
            {
                var name = renderer.name;
                if (!(name.StartsWith("Bowl_Lower") || name == "Courtside" || name.StartsWith("Tunnel_") || name == "Scoreboard_Body"))
                    continue;
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || renderer.GetComponent<Collider>() != null)
                    continue;
                var meshCollider = renderer.gameObject.AddComponent<MeshCollider>();
                meshCollider.sharedMesh = mesh;
                meshCollider.sharedMaterial = PhysicsMat("PM_Floor");
            }
        }

        /// <summary>
        /// Turns the arena's hoop meshes (Hoop_East_* or Hoop_West_*) into a playable hoop: rim ring colliders, a fitted
        /// backboard box, the stand, a score detector at the POINT_Score_* point and the net's Swish blend shape.
        /// The main hoop gets a kinematic body and <see cref="HoopMover"/> so it can slide in the challenge.
        /// </summary>
        public static HoopScoreDetector BuildHoop(GameObject arena, bool mainHoop, BasketballPool pool, out GameObject root)
        {
            var t = arena.transform;
            var east = Find(t, "POINT_Score_East");
            var west = Find(t, "POINT_Score_West");
            var mainPoint = east.position.z > west.position.z ? east : west;
            var point = mainHoop ? mainPoint : (mainPoint == east ? west : east);
            var prefix = point == east ? "Hoop_East_" : "Hoop_West_";
            var rimPosition = point.position;

            root = new GameObject(mainHoop ? "Hoop (main)" : "Hoop (far end)");
            var away = Vector3.ProjectOnPlane(rimPosition, Vector3.up).normalized;
            // Local space as for the generated hoop: the court is toward local -Z, the board behind the rim at +Z.
            root.transform.SetPositionAndRotation(new Vector3(rimPosition.x, 0f, rimPosition.z), Quaternion.LookRotation(away, Vector3.up));
            var r = root.transform;

            var parts = t.GetComponentsInChildren<Transform>(true).Where(c => c.name.StartsWith(prefix)).ToList();
            Check(parts.Count >= 4, $"{prefix}* meshes found ({parts.Count})");
            foreach (var part in parts)
                part.SetParent(r, true);
            Physics.SyncTransforms();

            // Rim: ring of capsules sized to their rim (inner diameter 0.457 m).
            var rim = new GameObject("Rim");
            rim.transform.SetParent(r, false);
            rim.transform.position = rimPosition;
            rim.transform.rotation = r.rotation;
            const int segments = 24;
            var segmentLength = 2f * Mathf.PI * RimRingRadius / segments;
            for (var i = 0; i < segments; i++)
            {
                var angle = (i + 0.5f) / segments * Mathf.PI * 2f;
                var segment = new GameObject($"Rim Collider {i:00}");
                segment.transform.SetParent(rim.transform, false);
                segment.transform.localPosition = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * RimRingRadius;
                segment.transform.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)), Vector3.up);
                var capsule = segment.AddComponent<CapsuleCollider>();
                capsule.direction = 2;
                capsule.radius = RimTubeRadius;
                capsule.height = segmentLength + RimTubeRadius * 2f;
                capsule.sharedMaterial = PhysicsMat("PM_RimSteel");
            }

            // Backboard: box fitted to the board mesh, its front face on the glass.
            var board = parts.FirstOrDefault(p => p.name == prefix + "Backboard")?.GetComponent<Renderer>();
            var glass = parts.FirstOrDefault(p => p.name == prefix + "Glass")?.GetComponent<Renderer>();
            Check(board != null, $"{prefix}Backboard renderer");
            var boardLocal = LocalBounds(r, board.bounds);
            var front = boardLocal.min.z;
            if (glass != null)
                front = Mathf.Min(front, LocalBounds(r, glass.bounds).min.z);
            var back = boardLocal.max.z;
            var boardCollider = new GameObject("Backboard (collider)");
            boardCollider.transform.SetParent(r, false);
            var boardBox = boardCollider.AddComponent<BoxCollider>();
            boardBox.center = new Vector3(boardLocal.center.x, boardLocal.center.y, (front + back) * 0.5f);
            boardBox.size = new Vector3(boardLocal.size.x, boardLocal.size.y, Mathf.Max(0.04f, back - front));
            boardBox.sharedMaterial = PhysicsMat("PM_Backboard");

            // Bracket between the back of the rim and the board.
            var rimLocalY = r.InverseTransformPoint(rimPosition).y;
            var bracketDepth = front - RimRingRadius;
            if (bracketDepth > 0.02f)
            {
                var bracket = new GameObject("Rim Bracket");
                bracket.transform.SetParent(r, false);
                var bracketBox = bracket.AddComponent<BoxCollider>();
                bracketBox.center = new Vector3(0f, rimLocalY - 0.02f, (RimRingRadius + front) * 0.5f);
                bracketBox.size = new Vector3(0.16f, 0.03f, bracketDepth);
                bracketBox.sharedMaterial = PhysicsMat("PM_RimSteel");
            }

            // Shot clock above the board, and the stand (exact mesh: kinematic bodies may use non-convex meshes).
            var clock = parts.FirstOrDefault(p => p.name == prefix + "ShotClock")?.GetComponent<Renderer>();
            if (clock != null)
            {
                var clockLocal = LocalBounds(r, clock.bounds);
                var clockObject = new GameObject("Board Shot Clock (collider)");
                clockObject.transform.SetParent(r, false);
                var clockBox = clockObject.AddComponent<BoxCollider>();
                clockBox.center = clockLocal.center;
                clockBox.size = clockLocal.size;
                clockBox.sharedMaterial = PhysicsMat("PM_RimSteel");
            }
            var stand = parts.FirstOrDefault(p => p.name == prefix + "Stand");
            if (stand != null && stand.GetComponent<MeshFilter>() != null)
            {
                var standCollider = stand.gameObject.AddComponent<MeshCollider>();
                standCollider.sharedMesh = stand.GetComponent<MeshFilter>().sharedMesh;
                standCollider.sharedMaterial = PhysicsMat("PM_RimSteel");
            }

            foreach (var child in r.GetComponentsInChildren<Transform>(true))
            {
                var isNet = child.name.EndsWith("_Net");
                child.gameObject.isStatic = !mainHoop && !isNet;
                if (mainHoop || isNet)
                    GameObjectUtility.SetStaticEditorFlags(child.gameObject, 0);
            }
            if (mainHoop)
            {
                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                root.AddComponent<HoopMover>();
            }

            var detector = rim.AddComponent<HoopScoreDetector>();
            SetField(detector, "m_Pool", pool);
            SetField(detector, "m_Rim", rim.transform);
            SetFloat(detector, "m_RingRadius", RimRingRadius);
            SetFloat(detector, "m_ThreePointDistance", ThreePointRadius);
            SetFloat(detector, "m_CornerThreeOffset", CornerThreeOffset);

            var net = parts.FirstOrDefault(p => p.name == prefix + "Net");
            if (net != null && net.GetComponent<SkinnedMeshRenderer>() != null)
            {
                var swish = net.gameObject.AddComponent<NetSwish>();
                SetField(swish, "m_Detector", detector);
                var mesh = net.GetComponent<SkinnedMeshRenderer>().sharedMesh;
                if (mesh == null || mesh.GetBlendShapeIndex(NetSwish.ShapeName) < 0)
                    Debug.LogWarning($"[BasketArcade Arena] {net.name} has no '{NetSwish.ShapeName}' blend shape.");
            }
            else
            {
                Debug.LogWarning($"[BasketArcade Arena] {prefix}Net is not a skinned mesh; the net will not swish.");
            }
            return detector;
        }

        /// <summary>A world-space box as an axis-aligned box in <paramref name="space"/>'s local coordinates.</summary>
        static Bounds LocalBounds(Transform space, Bounds world)
        {
            var result = new Bounds(space.InverseTransformPoint(world.center), Vector3.zero);
            for (var i = 0; i < 8; i++)
            {
                var corner = world.center + Vector3.Scale(world.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                result.Encapsulate(space.InverseTransformPoint(corner));
            }
            return result;
        }

        // ---------- Ball ----------

        /// <summary>The ball prefab shows the Basketball_Arcade mesh (scaled to the physics diameter) and swaps to the ON FIRE skin.</summary>
        public static void ApplyBallSkin()
        {
            ConfigureImports();
            var physics = AssetDatabase.LoadAssetAtPath<BasketballPhysicsSettings>(ProjectPaths.BallPhysicsSettings);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(BallModel);
            var sourceFilter = model.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
            Check(sourceFilter != null && sourceFilter.sharedMesh != null, "Basketball_Arcade mesh found");
            var mesh = sourceFilter.sharedMesh;
            var normal = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_Ball_Arcade.mat");
            var fire = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_Ball_OnFire.mat");

            var root = PrefabUtility.LoadPrefabContents(ProjectPaths.BallPrefab);
            try
            {
                var visual = root.transform.Find("Visual");
                Check(visual != null, "Ball prefab has a Visual child");
                var size = mesh.bounds.size;
                var meshDiameter = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                visual.GetComponent<MeshFilter>().sharedMesh = mesh;
                visual.localPosition = -mesh.bounds.center * (physics.diameter / meshDiameter);
                visual.localRotation = Quaternion.identity;
                visual.localScale = Vector3.one * (physics.diameter / meshDiameter);
                var renderer = visual.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = normal;

                var skin = root.GetComponent<BallSkin>();
                if (skin == null)
                    skin = root.AddComponent<BallSkin>();
                SetField(skin, "m_Renderer", renderer);
                SetField(skin, "m_Normal", normal);
                SetField(skin, "m_OnFire", fire);
                PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.BallPrefab, out var success);
                Check(success, "Ball prefab saved with the Buzzer Arena skin");
                Log($"Ball visual: Basketball_Arcade mesh at {physics.diameter} m (mesh was {meshDiameter:0.####} m), ON FIRE skin wired.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ---------- Lighting ----------

        /// <summary>One directional light and a few spot lights over the court (Mixed, so they bake), plus baked-GI settings.</summary>
        public static void BuildLighting(bool overCourt)
        {
            var sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.intensity = 0.9f;
            sun.shadows = LightShadows.Soft;
            sun.lightmapBakeType = LightmapBakeType.Mixed;
            sun.transform.rotation = Quaternion.Euler(72f, -30f, 0f);

            if (overCourt)
            {
                var lights = new GameObject("Court Lights").transform;
                foreach (var (x, z) in new[] { (-4.5f, 8f), (4.5f, 8f), (-4.5f, -8f), (4.5f, -8f) })
                {
                    var spot = new GameObject($"Court Spot {x:+0;-0},{z:+0;-0}").AddComponent<Light>();
                    spot.transform.SetParent(lights, false);
                    spot.type = LightType.Spot;
                    spot.transform.position = new Vector3(x, 17f, z);
                    spot.transform.rotation = Quaternion.LookRotation(new Vector3(x * 0.3f, -17f, z * 0.3f));
                    spot.spotAngle = 75f;
                    spot.innerSpotAngle = 45f;
                    spot.range = 30f;
                    spot.intensity = 9f;
                    spot.color = new Color(1f, 0.97f, 0.92f);
                    spot.shadows = LightShadows.None;
                    spot.lightmapBakeType = LightmapBakeType.Mixed;
                }
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.44f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.27f, 0.25f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.12f, 0.11f);
            RenderSettings.skybox = null;
            Lightmapping.lightingSettings = LightingSettingsAsset();
        }

        static LightingSettings LightingSettingsAsset()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingSettingsPath);
            if (settings == null)
            {
                EnsureFolder(Path.GetDirectoryName(LightingSettingsPath).Replace('\\', '/'));
                settings = new LightingSettings { name = "BuzzerArena" };
                AssetDatabase.CreateAsset(settings, LightingSettingsPath);
            }
            settings.bakedGI = true;
            settings.realtimeGI = false;
            settings.mixedBakeMode = MixedLightingMode.IndirectOnly;
            settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            settings.lightmapResolution = 6f;
            settings.lightmapPadding = 2;
            settings.lightmapMaxSize = 2048;
            settings.directionalityMode = LightmapsMode.NonDirectional;
            settings.lightmapCompression = LightmapCompression.NormalQuality;
            settings.ao = true;
            settings.aoMaxDistance = 1f;
            settings.directSampleCount = 32;
            settings.indirectSampleCount = 256;
            settings.environmentSampleCount = 128;
            settings.maxBounces = 2;
            EditorUtility.SetDirty(settings);
            return settings;
        }

        /// <summary>
        /// Bakes the arena lighting into the Quick Play and main menu scenes (several minutes). Baked light keeps a
        /// Quest fast; the scenes also look right unbaked (realtime lights), so this can be done any time.
        /// </summary>
        [MenuItem("Basket Arcade/Quick Play/Bake Arena Lighting", priority = 20)]
        public static void BakeArenaLighting()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Bake Arena Lighting",
                    "Bakes the Buzzer Arena lighting into the Quick Play and Main Menu scenes. This can take several minutes.", "Bake", "Cancel"))
                return;
            foreach (var path in new[] { QuickPlaySceneBuilder.ScenePath, MainMenuSceneBuilder.ScenePath })
            {
                if (!File.Exists(path))
                    continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var started = DateTime.Now;
                if (!Lightmapping.Bake())
                {
                    Debug.LogError($"[BasketArcade Arena] Lighting bake failed or was cancelled for {path}.");
                    return;
                }
                EditorSceneManager.SaveScene(scene);
                Log($"Lighting baked for {path} in {(DateTime.Now - started).TotalMinutes:0.0} min.");
            }
        }

        /// <summary>Batch entry: -executeMethod BasketArcade.EditorTools.BuzzerArenaSetup.BakeBatch</summary>
        public static void BakeBatch()
        {
            try
            {
                BakeArenaLighting();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[BasketArcade Arena] Bake FAILED: {exception}");
                EditorApplication.Exit(1);
            }
        }

        // ---------- Screen fade ----------

        /// <summary>A small sphere around the camera with the fade shader and <see cref="UI.ScreenFade"/>.</summary>
        public static void AddScreenFade(GameObject rig)
        {
            var camera = rig.GetComponentInChildren<Camera>(true);
            Check(camera != null, "Rig camera found");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(FadeShaderPath);
            Check(shader != null, "Screen fade shader found");
            var material = AssetDatabase.LoadAssetAtPath<Material>(FadeMaterialPath);
            if (material == null)
            {
                material = new Material(shader) { name = "M_ScreenFade" };
                AssetDatabase.CreateAsset(material, FadeMaterialPath);
            }
            material.shader = shader;
            material.SetColor("_Color", Color.black);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);

            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Screen Fade";
            Object.DestroyImmediate(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(camera.transform, false);
            sphere.transform.localScale = Vector3.one * 0.6f;
            var renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var fade = sphere.AddComponent<UI.ScreenFade>();
            SetField(fade, "m_Renderer", renderer);
            if (camera.nearClipPlane > 0.2f)
                Debug.LogWarning("[BasketArcade] Camera near plane is beyond the fade sphere; the fade will not show.");
        }
    }
}
