using System.IO;
using BasketArcade.Basketball;
using BasketArcade.Hoop;
using UnityEditor;
using UnityEngine;
using static BasketArcade.EditorTools.AssetBuilder;
using static BasketArcade.EditorTools.ProjectConfigurator;

namespace BasketArcade.EditorTools
{
    /// <summary>Import settings for the generated music, sounds and textures, and loaders for them.</summary>
    public static class GeneratedAssets
    {
        public const string MusicFolder = ProjectPaths.Root + "/Audio/Music";
        public const string SfxFolder = ProjectPaths.Root + "/Audio/SFX";

        /// <summary>Textures max 2048 with mipmaps (floor and wall repeat); BGM streamed Vorbis; SFX mono, decompressed on load.</summary>
        public static void ApplyImportSettings()
        {
            foreach (var name in new[] { "T_Backboard", "T_CourtFloor", "T_ArcadeWall", "T_MenuBackground", "T_BallLeather" })
            {
                var path = $"{ProjectPaths.Textures}/{name}.png";
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                    continue;
                var repeat = name == "T_CourtFloor" || name == "T_ArcadeWall";
                var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (importer.maxTextureSize == 2048 && importer.mipmapEnabled && importer.wrapMode == wrap &&
                    importer.textureType == TextureImporterType.Default && importer.anisoLevel == 4)
                    continue;
                importer.textureType = TextureImporterType.Default;
                importer.maxTextureSize = 2048;
                importer.mipmapEnabled = true;
                importer.sRGBTexture = true;
                importer.wrapMode = wrap;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }

            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { MusicFolder, SfxFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
                    continue;
                // Music and the long crowd loops stream in stereo; short effects are decompressed mono.
                var music = path.StartsWith(MusicFolder) || path.EndsWith("SFX_CrowdAmbience.mp3") || path.EndsWith("SFX_CrowdStompChant.mp3");
                var settings = importer.defaultSampleSettings;
                var loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                var quality = music ? 0.6f : 0.7f;
                if (settings.loadType == loadType && settings.compressionFormat == AudioCompressionFormat.Vorbis &&
                    Mathf.Approximately(settings.quality, quality) && importer.forceToMono == !music)
                    continue;
                settings.loadType = loadType;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = quality;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = !music;
                importer.SaveAndReimport();
            }
        }

        public static AudioClip Music(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{MusicFolder}/{name}.mp3");
        public static AudioClip Sfx(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/{name}.mp3");
        public static Texture2D Texture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{ProjectPaths.Textures}/{name}.png");

        /// <summary>A URP Lit material saved in the materials folder (updated in place if it exists).</summary>
        public static Material Lit(string name, Color color, Texture texture, Vector2 tiling, float smoothness,
            Color? emission = null, float metallic = 0f)
        {
            var path = $"{ProjectPaths.Materials}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                material.DisableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(material);
            return material;
        }
    }

    /// <summary>
    /// A full-size FIBA court (28 x 15 m) in a small arena: hardwood floor, painted lines, two hoops,
    /// walls, stands and ceiling light panels. The court runs along Z; the main hoop is at +Z.
    /// </summary>
    public static class CourtBuilder
    {
        public const float HalfLength = 14f;
        public const float HalfWidth = 7.5f;
        public const float RimHeight = 3.05f;
        public const float BaselineToRim = 1.575f;
        public const float RimZ = HalfLength - BaselineToRim;        // 12.425
        public const float BoardFaceOffset = 0.375f;                 // rim centre to board face (board 1.2 m from baseline)
        public const float ThreePointRadius = 6.75f;
        public const float CornerThreeOffset = HalfWidth - 0.9f;     // 6.6
        public const float FreeThrowZ = HalfLength - 5.8f;           // 8.2
        public const float KeyHalfWidth = 2.45f;
        public const float ArenaHalfX = 10.6f;
        public const float ArenaHalfZ = 17.6f;
        public const float WallHeight = 8f;
        const float LineWidth = 0.05f;

        /// <summary>Where the player starts: just behind the main free-throw line, facing the main hoop.</summary>
        public static readonly Vector3 Spawn = new Vector3(0f, 0f, FreeThrowZ - 0.3f);

        /// <summary>Floor area the player's head may walk in (x = world X, y = world Z): inside the stands and walls.</summary>
        public static readonly Rect WalkBounds = Rect.MinMaxRect(-8.3f, -17.0f, 8.3f, 17.0f);

        static Material s_Line, s_Paint;

        public static void BuildMaterials()
        {
            EnsureFolder(ProjectPaths.Materials);
            var floor = GeneratedAssets.Texture("T_CourtFloor");
            var wall = GeneratedAssets.Texture("T_ArcadeWall");
            // About one floor tile per 2 m.
            GeneratedAssets.Lit("M_CourtFloor", Color.white, floor, new Vector2((ArenaHalfX * 2f + 0.4f) / 2f, (ArenaHalfZ * 2f + 0.4f) / 2f), 0.55f);
            GeneratedAssets.Lit("M_CourtFloorSmall", Color.white, floor, new Vector2(6f, 6f), 0.55f);
            GeneratedAssets.Lit("M_ArcadeWallLong", Color.white, wall, new Vector2((ArenaHalfZ * 2f) / 4f, WallHeight / 4f), 0.3f, new Color(0.08f, 0.08f, 0.12f));
            GeneratedAssets.Lit("M_ArcadeWallShort", Color.white, wall, new Vector2((ArenaHalfX * 2f) / 4f, WallHeight / 4f), 0.3f, new Color(0.08f, 0.08f, 0.12f));
            GeneratedAssets.Lit("M_BackboardArt", Color.white, GeneratedAssets.Texture("T_Backboard"), Vector2.one, 0.75f, new Color(0.25f, 0.25f, 0.25f));
            GeneratedAssets.Lit("M_BoardWhite", new Color(0.95f, 0.96f, 0.97f), null, Vector2.one, 0.8f);
            s_Line = GeneratedAssets.Lit("M_CourtLine", new Color(0.97f, 0.97f, 0.95f), null, Vector2.one, 0.5f);
            s_Paint = GeneratedAssets.Lit("M_CourtPaint", new Color(0.08f, 0.2f, 0.55f), null, Vector2.one, 0.55f);
            GeneratedAssets.Lit("M_Stands", new Color(0.55f, 0.08f, 0.12f), null, Vector2.one, 0.35f);
            GeneratedAssets.Lit("M_StandsDark", new Color(0.12f, 0.12f, 0.18f), null, Vector2.one, 0.35f);
            GeneratedAssets.Lit("M_PadBlue", new Color(0.1f, 0.3f, 0.8f), null, Vector2.one, 0.4f);
            GeneratedAssets.Lit("M_LightPanel", Color.white, null, Vector2.one, 0.2f, new Color(2.2f, 2.1f, 1.9f));
            GeneratedAssets.Lit("M_Ceiling", new Color(0.05f, 0.05f, 0.08f), null, Vector2.one, 0.1f);
        }

        /// <summary>Floor, walls, ceiling, stands, light panels and every court line.</summary>
        public static void BuildArena()
        {
            BuildMaterials();
            var arena = new GameObject("Arena").transform;
            var sizeX = ArenaHalfX * 2f + 0.4f;
            var sizeZ = ArenaHalfZ * 2f + 0.4f;
            // Thick floor (top at y = 0) so continuous collision has volume to work with. Named "Floor" for bounce sounds.
            SceneBuilder.Box("Floor", arena, new Vector3(0f, -0.25f, 0f), new Vector3(sizeX, 0.5f, sizeZ), "M_CourtFloor", "PM_Floor");
            var h = WallHeight * 0.5f;
            SceneBuilder.Box("Wall Left", arena, new Vector3(-ArenaHalfX - 0.1f, h, 0f), new Vector3(0.2f, WallHeight, sizeZ), "M_ArcadeWallLong", "PM_Floor");
            SceneBuilder.Box("Wall Right", arena, new Vector3(ArenaHalfX + 0.1f, h, 0f), new Vector3(0.2f, WallHeight, sizeZ), "M_ArcadeWallLong", "PM_Floor");
            SceneBuilder.Box("Wall Far", arena, new Vector3(0f, h, ArenaHalfZ + 0.1f), new Vector3(sizeX, WallHeight, 0.2f), "M_ArcadeWallShort", "PM_Floor");
            SceneBuilder.Box("Wall Near", arena, new Vector3(0f, h, -ArenaHalfZ - 0.1f), new Vector3(sizeX, WallHeight, 0.2f), "M_ArcadeWallShort", "PM_Floor");
            SceneBuilder.Box("Ceiling", arena, new Vector3(0f, WallHeight + 0.1f, 0f), new Vector3(sizeX, 0.2f, sizeZ), "M_Ceiling", "PM_Floor");

            // Light panels (emissive only: no extra realtime lights, cheap on Quest).
            for (var x = -1; x <= 1; x += 2)
            for (var z = -1; z <= 1; z++)
                SceneBuilder.Box($"Light Panel {x},{z}", arena, new Vector3(x * 4f, WallHeight - 0.05f, z * 10f), new Vector3(3f, 0.08f, 1.2f), "M_LightPanel", collider: false);

            // Stands along both sidelines: four steps from the run-off to the wall.
            for (var side = -1; side <= 1; side += 2)
            for (var step = 0; step < 4; step++)
            {
                var height = 0.45f * (step + 1);
                var x = side * (8.55f + 0.5f * step + 0.25f);
                SceneBuilder.Box($"Stand {(side < 0 ? "L" : "R")}{step}", arena, new Vector3(x, height * 0.5f, 0f),
                    new Vector3(0.5f, height, 26f), step % 2 == 0 ? "M_Stands" : "M_StandsDark", "PM_Floor");
            }

            BuildLines(arena);
        }

        static void BuildLines(Transform parent)
        {
            var lines = new GameObject("Court Lines").transform;
            lines.SetParent(parent, false);

            // Boundary, half-court line, centre circle.
            Segment(lines, new Vector3(-HalfWidth, 0f, -HalfLength), new Vector3(-HalfWidth, 0f, HalfLength));
            Segment(lines, new Vector3(HalfWidth, 0f, -HalfLength), new Vector3(HalfWidth, 0f, HalfLength));
            Segment(lines, new Vector3(-HalfWidth, 0f, HalfLength), new Vector3(HalfWidth, 0f, HalfLength));
            Segment(lines, new Vector3(-HalfWidth, 0f, -HalfLength), new Vector3(HalfWidth, 0f, -HalfLength));
            Segment(lines, new Vector3(-HalfWidth, 0f, 0f), new Vector3(HalfWidth, 0f, 0f));
            Arc(lines, Vector3.zero, 1.8f, 0f, 360f, 48);

            for (var side = -1; side <= 1; side += 2)
            {
                var s = (float)side;
                var baseline = s * HalfLength;
                var freeThrow = s * FreeThrowZ;
                var rim = new Vector3(0f, 0f, s * RimZ);
                var towardCourt = s > 0f ? 180f : 0f;

                // Key (painted) and its lines.
                var paint = Visual(PrimitiveType.Cube, "Paint", lines, s_Paint);
                paint.transform.position = new Vector3(0f, 0.0015f, (baseline + freeThrow) * 0.5f);
                paint.transform.localScale = new Vector3(KeyHalfWidth * 2f, 0.002f, Mathf.Abs(baseline - freeThrow));
                Segment(lines, new Vector3(-KeyHalfWidth, 0f, baseline), new Vector3(-KeyHalfWidth, 0f, freeThrow));
                Segment(lines, new Vector3(KeyHalfWidth, 0f, baseline), new Vector3(KeyHalfWidth, 0f, freeThrow));
                Segment(lines, new Vector3(-KeyHalfWidth, 0f, freeThrow), new Vector3(KeyHalfWidth, 0f, freeThrow));
                Arc(lines, new Vector3(0f, 0f, freeThrow), 1.8f, 0f, 360f, 40);

                // 3-point line: straight corner lines 0.9 m in from the sidelines, then the 6.75 m arc.
                var meet = Mathf.Sqrt(ThreePointRadius * ThreePointRadius - CornerThreeOffset * CornerThreeOffset);
                var cornerEnd = s * (RimZ - meet);
                Segment(lines, new Vector3(-CornerThreeOffset, 0f, baseline), new Vector3(-CornerThreeOffset, 0f, cornerEnd));
                Segment(lines, new Vector3(CornerThreeOffset, 0f, baseline), new Vector3(CornerThreeOffset, 0f, cornerEnd));
                var sweep = Mathf.Asin(CornerThreeOffset / ThreePointRadius) * Mathf.Rad2Deg;
                Arc(lines, rim, ThreePointRadius, towardCourt - sweep, towardCourt + sweep, 64);

                // Restricted area (no-charge) arc.
                Arc(lines, rim, 1.25f, towardCourt - 90f, towardCourt + 90f, 24);
            }
        }

        static GameObject Visual(PrimitiveType type, string name, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        static void Segment(Transform parent, Vector3 a, Vector3 b)
        {
            var go = Visual(PrimitiveType.Cube, "Line", parent, s_Line);
            var d = b - a;
            go.transform.position = (a + b) * 0.5f + Vector3.up * 0.003f;
            go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            go.transform.localScale = new Vector3(LineWidth, 0.002f, d.magnitude + LineWidth);
        }

        /// <summary>Arc on the floor; angle 0 points to +Z, 90 to +X.</summary>
        static void Arc(Transform parent, Vector3 centre, float radius, float fromDegrees, float toDegrees, int segments)
        {
            for (var i = 0; i < segments; i++)
            {
                var a0 = Mathf.Lerp(fromDegrees, toDegrees, i / (float)segments) * Mathf.Deg2Rad;
                var a1 = Mathf.Lerp(fromDegrees, toDegrees, (i + 1) / (float)segments) * Mathf.Deg2Rad;
                Segment(parent, centre + new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)) * radius,
                    centre + new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1)) * radius);
            }
        }

        /// <summary>
        /// One hoop: rim (torus + capsule colliders), net, textured backboard (1.8 x 1.05 m), frame, arm, pole and
        /// padded base, and a score detector. <paramref name="side"/> +1 = main hoop at +Z, -1 = the other end.
        /// </summary>
        public static HoopScoreDetector BuildHoop(string name, int side, BasketballPool pool, bool movable, out GameObject root)
        {
            root = new GameObject(name);
            root.transform.SetPositionAndRotation(new Vector3(0f, 0f, side * RimZ), side > 0 ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f));
            var t = root.transform;

            // Local space: the court is toward local -Z, the board behind the rim at +Z.
            const float boardThickness = 0.05f;
            var boardCentreY = 2.90f + 1.05f * 0.5f;
            SceneBuilder.Box("Backboard", t, new Vector3(0f, boardCentreY, BoardFaceOffset + boardThickness * 0.5f),
                new Vector3(1.8f, 1.05f, boardThickness), "M_BoardWhite", "PM_Backboard");
            var art = Visual(PrimitiveType.Quad, "Backboard Art", t, AssetDatabase.LoadAssetAtPath<Material>($"{ProjectPaths.Materials}/M_BackboardArt.mat"));
            art.transform.localPosition = new Vector3(0f, boardCentreY, BoardFaceOffset - 0.002f);
            art.transform.localScale = new Vector3(1.4f, 1.05f, 1f);
            SceneBuilder.Box("Board Frame", t, new Vector3(0f, boardCentreY, BoardFaceOffset + boardThickness + 0.03f),
                new Vector3(1.86f, 1.11f, 0.06f), "M_MetalDark", "PM_RimSteel");
            SceneBuilder.Box("Support Arm", t, new Vector3(0f, 3.6f, 1.45f), new Vector3(0.14f, 0.14f, 1.9f), "M_MetalDark", "PM_RimSteel");
            SceneBuilder.Box("Support Pole", t, new Vector3(0f, 1.85f, 2.4f), new Vector3(0.2f, 3.7f, 0.2f), "M_MetalDark", "PM_RimSteel");
            SceneBuilder.Box("Support Base", t, new Vector3(0f, 0.5f, 2.6f), new Vector3(1.0f, 1.0f, 1.4f), "M_PadBlue", "PM_Floor");
            SceneBuilder.Box("Rim Bracket", t, new Vector3(0f, RimHeight - 0.02f, (SceneBuilder.RimRingRadius + BoardFaceOffset) * 0.5f),
                new Vector3(0.16f, 0.03f, BoardFaceOffset - SceneBuilder.RimRingRadius), "M_Rim", "PM_RimSteel");

            var rim = new GameObject("Rim");
            rim.transform.SetParent(t, false);
            rim.transform.localPosition = new Vector3(0f, RimHeight, 0f);
            var visual = new GameObject("Rim Visual");
            visual.transform.SetParent(rim.transform, false);
            visual.transform.localScale = Vector3.one * SceneBuilder.RimRingRadius;
            visual.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(ProjectPaths.RimMesh);
            visual.AddComponent<MeshRenderer>().sharedMaterial = SceneBuilder.Mat("M_Rim");
            const int segments = 24;
            var segmentLength = 2f * Mathf.PI * SceneBuilder.RimRingRadius / segments;
            for (var i = 0; i < segments; i++)
            {
                var angle = (i + 0.5f) / segments * Mathf.PI * 2f;
                var segment = new GameObject($"Rim Collider {i:00}");
                segment.transform.SetParent(rim.transform, false);
                segment.transform.localPosition = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * SceneBuilder.RimRingRadius;
                segment.transform.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)), Vector3.up);
                var capsule = segment.AddComponent<CapsuleCollider>();
                capsule.direction = 2;
                capsule.radius = SceneBuilder.RimTubeRadius;
                capsule.height = segmentLength + SceneBuilder.RimTubeRadius * 2f;
                capsule.sharedMaterial = PhysicsMat("PM_RimSteel");
            }
            QuickPlaySceneBuilder.BuildNet(rim.transform);

            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.isStatic = !movable;
            if (movable)
            {
                // Slides side to side late in the challenge: one kinematic rigidbody so the ball collides properly.
                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                root.AddComponent<HoopMover>();
            }

            var detector = rim.AddComponent<HoopScoreDetector>();
            SetField(detector, "m_Pool", pool);
            SetField(detector, "m_Rim", rim.transform);
            SetFloat(detector, "m_RingRadius", SceneBuilder.RimRingRadius);
            SetFloat(detector, "m_ThreePointDistance", ThreePointRadius);
            SetFloat(detector, "m_CornerThreeOffset", CornerThreeOffset);
            return detector;
        }
    }
}
