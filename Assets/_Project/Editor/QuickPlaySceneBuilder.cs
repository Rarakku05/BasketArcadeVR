using System.IO;
using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.Game;
using BasketArcade.Hoop;
using BasketArcade.UI;
using BasketArcade.Utilities;
using BasketArcade.XR;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using static BasketArcade.EditorTools.AssetBuilder;
using static BasketArcade.EditorTools.ProjectConfigurator;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Builds the Quick Play scene: the milestone 2 room, rack and rig plus a net, scoring, a scoreboard,
    /// a 3-point line and the 60 second challenge. Menu: Basket Arcade > Quick Play.
    /// </summary>
    public static class QuickPlaySceneBuilder
    {
        public const string ScenePath = ProjectPaths.Root + "/Scenes/00_QuickPlay/QuickPlay.unity";
        const string NetMaterialPath = ProjectPaths.Materials + "/M_Net.mat";
        const string VfxAdditivePath = ProjectPaths.Materials + "/M_VfxAdditive.mat";
        const string VfxAlphaPath = ProjectPaths.Materials + "/M_VfxAlpha.mat";
        const string VfxTexturePath = ProjectPaths.Textures + "/Vfx_SoftDot.png";

        [MenuItem("Basket Arcade/Quick Play/Build and Open Quick Play Scene", priority = 0)]
        public static void BuildAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            Build();
        }

        /// <summary>Batch entry: -executeMethod BasketArcade.EditorTools.QuickPlaySceneBuilder.BuildBatch</summary>
        public static void BuildBatch()
        {
            try
            {
                Build();
                MainMenuSceneBuilder.Build();
                EditorApplication.Exit(0);
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[BasketArcade QuickPlay] FAILED: {exception}");
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab) == null ||
                AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.BallPrefab) == null)
                AssetBuilder.BuildAll();
            if (AssetBuilder.UpdateRigGrabRadius())
                Log($"Rig grab radius set to {AssetBuilder.GrabRadius} m.");
            if (AssetBuilder.EnsureRigLocomotion())
                Log("Rig: left-stick walking and right-stick snap turn added.");
            if (HandModelBuilder.EnsureRigHands())
                Log("Rig: controllers replaced with posed hands.");
            GeneratedAssets.ApplyImportSettings();
            JapaneseFontBuilder.Ensure();

            EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            // The player-made Buzzer Arena is the court when its files are in the project; otherwise the generated court.
            var buzzer = BuzzerArenaSetup.Available;
            if (buzzer)
                BuzzerArenaSetup.ApplyBallSkin();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            CourtLayout layout;
            GameObject arena = null;
            if (buzzer)
            {
                BuzzerArenaSetup.BuildLighting(true);
                arena = BuzzerArenaSetup.BuildArena(true, out layout);
            }
            else
            {
                SceneBuilder.BuildLighting();
                CourtBuilder.BuildArena();
                layout = CourtLayout.Generated();
            }

            // One rack right beside the player start, its front facing the player, so a ball is in reach at once;
            // the trigger recalls balls anywhere.
            var pool = SceneBuilder.BuildRack(out var rack);
            SetInt(pool, "m_Size", 10);
            var rackRoot = rack.transform;
            rackRoot.SetPositionAndRotation(new Vector3(0.6f, 0.85f, layout.Spawn.z + 0.1f), Quaternion.Euler(0f, 90f, 0f));
            var rackSo = new SerializedObject(rack);
            var ballBounds = layout.BallBounds;
            // The rack is turned 90 degrees, so its local X and Z sizes are the world Z and X sizes.
            rackSo.FindProperty("m_PlayBounds").boundsValue =
                new Bounds(rackRoot.InverseTransformPoint(ballBounds.center), new Vector3(ballBounds.size.z, ballBounds.size.y, ballBounds.size.x));
            rackSo.FindProperty("m_MaxFreeTime").floatValue = 25f;
            rackSo.ApplyModifiedPropertiesWithoutUndo();

            HoopScoreDetector main, other;
            GameObject mainRoot;
            Transform net = null;
            if (buzzer)
            {
                main = BuzzerArenaSetup.BuildHoop(arena, true, pool, out mainRoot);
                other = BuzzerArenaSetup.BuildHoop(arena, false, pool, out _);
            }
            else
            {
                main = CourtBuilder.BuildHoop("Hoop (main)", 1, pool, true, out mainRoot);
                other = CourtBuilder.BuildHoop("Hoop (far end)", -1, pool, false, out _);
                net = main.transform.Find("Net");
            }
            var mover = mainRoot.GetComponent<HoopMover>();
            Check(main != null && other != null, "Rim found");

            var manager = new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetPositionAndRotation(layout.Spawn, Quaternion.identity); // facing the main hoop (+Z)
            ConfigureLocomotion(rig, rackRoot.position, layout);
            BuzzerArenaSetup.AddScreenFade(rig);

            var simulatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.DeviceSimulatorPrefab);
            var bootstrap = new GameObject("Device Simulator Bootstrap (Editor only)").AddComponent<DeviceSimulatorBootstrap>();
            SetField(bootstrap, "m_SimulatorPrefab", simulatorPrefab);

            var recall = new GameObject("Ball Recall (trigger)").AddComponent<BallRecall>();
            SetField(recall, "m_Pool", pool);
            SetField(recall, "m_Manager", manager);
            var hands = rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRDirectInteractor>(true)
                .OrderBy(h => h.handedness == UnityEngine.XR.Interaction.Toolkit.Interactors.InteractorHandedness.Left ? 0 : 1)
                .Cast<Object>().ToArray();
            SetArray(recall, "m_Hands", hands);

            BuildBoards(layout, out var scoreText, out var messageText, out var helpText, out var extraScores);

            var audioObject = new GameObject("Hoop Audio");
            audioObject.transform.position = main.transform.position;
            var audio = audioObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0.6f;
            audio.minDistance = 4f;

            var music = new GameObject("Music").AddComponent<MusicPlayer>();
            SetField(music, "m_Clip", GeneratedAssets.Music("BGM_Game"));

            var vfx = new GameObject("Quick Play VFX").AddComponent<QuickPlayVfx>();
            SetField(vfx, "m_Detector", main);
            SetField(vfx, "m_Pool", pool);
            SetField(vfx, "m_AdditiveMaterial", ParticleMaterial(VfxAdditivePath, true));
            SetField(vfx, "m_AlphaMaterial", ParticleMaterial(VfxAlphaPath, false));
            foreach (var (field, file) in new[] { ("m_ImpactBurst", "VFX_ImpactBurst"), ("m_SpeedLines", "VFX_SpeedLines"), ("m_FireSheet", "VFX_FireSheet4x4"), ("m_Sparkle", "VFX_Sparkle"), ("m_Onomatopoeia", "VFX_Onomatopoeia") })
                SetField(vfx, field, AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Project/Art/VFX/Anime/{file}.png"));

            var game = new GameObject("Quick Play Game").AddComponent<QuickPlayGame>();
            SetField(game, "m_Vfx", vfx);
            SetField(game, "m_HoopMover", mover);
            SetField(game, "m_Detector", main);
            SetArray(game, "m_OtherDetectors", new Object[] { other });
            SetArray(game, "m_ExtraScoreTexts", extraScores.Cast<Object>().ToArray());
            SetField(game, "m_Pool", pool);
            SetField(game, "m_Rack", rack);
            SetField(game, "m_ScoreText", scoreText);
            SetField(game, "m_MessageText", messageText);
            SetField(game, "m_HelpText", helpText);
            SetField(game, "m_Net", net);
            SetField(game, "m_Audio", audio);
            SetField(game, "m_Music", music);
            SetField(game, "m_ZoneMusic", GeneratedAssets.Music("BGM_Zone"));
            SetField(game, "m_Recall", recall);
            SetArray(game, "m_Haptics", rig.GetComponentsInChildren<HapticImpulsePlayer>(true).Cast<Object>().ToArray());
            // Ace's net recording, cut to its cleanest swish (falls back to the generated swish).
            SwishSlicer.Ensure();
            SetField(game, "m_SwishClip", SwishSlicer.Clip() != null ? SwishSlicer.Clip() : GeneratedAssets.Sfx("SFX_Swish"));
            SetField(game, "m_ZoneSwishClip", GeneratedAssets.Sfx("Zone_Swish"));
            SetField(game, "m_RimClip", GeneratedAssets.Sfx("SFX_RimClank"));
            SetField(game, "m_BoardClip", GeneratedAssets.Sfx("SFX_Backboard_Slam")); // Ace's board hit
            SetField(game, "m_BounceClip", GeneratedAssets.Sfx("SFX_Bounce"));
            SetArray(game, "m_BounceClips", SwishSlicer.BounceClips()); // Ace's dribble recording, three single bounces
            SetField(game, "m_BeepClip", GeneratedAssets.Sfx("SFX_CountdownBeep"));
            SetField(game, "m_GoClip", SwishSlicer.StartHornClip() ?? GeneratedAssets.Sfx("SFX_Go")); // Ace's start horn on GO
            SetField(game, "m_BuzzerClip", SwishSlicer.BuzzerClip() ?? GeneratedAssets.Sfx("SFX_Buzzer")); // Ace's buzzer
            SetField(game, "m_CheerClip", GeneratedAssets.Sfx("SFX_Cheer"));
            SetField(game, "m_MoneyClip", GeneratedAssets.Sfx("SFX_MoneyBall"));
            SetField(game, "m_FireClip", GeneratedAssets.Sfx("SFX_OnFire"));
            SetField(game, "m_GrabClip", GeneratedAssets.Sfx("SFX_Grab"));

            if (buzzer)
                BuildPresentation(arena, game, pool, mainRoot, other, extraScores);

            ZoneMeterBuilder.Build(rig, game);

            var shockwave = new GameObject("ZONE Shockwave").AddComponent<ZoneShockwave>();
            SetField(shockwave, "m_Game", game);
            SetField(shockwave, "m_Head", rig.GetComponentInChildren<Camera>(true).transform);
            SetField(shockwave, "m_Material", ParticleMaterial(VfxAdditivePath, true));
            SetField(shockwave, "m_Texture", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/VFX/Anime/VFX_Shockwave.png"));
            SetFloat(shockwave, "m_FloorY", layout.Spawn.y + 0.03f);
            SetField(shockwave, "m_Whoomp", GeneratedAssets.Sfx("Zone_Activate"));

            // 1vs1 / 3vs3 / 5vs5 against bots (idle in Practice and the 60s Challenge).
            var match = new GameObject("Match Director").AddComponent<BasketArcade.Match.MatchDirector>();
            SetField(match, "m_Game", game);
            SetField(match, "m_Presentation", Object.FindFirstObjectByType<ArenaPresentation>());
            SetField(match, "m_Pool", pool);
            SetField(match, "m_Rack", rack);
            SetField(match, "m_RackReset", rackRoot.GetComponent<RackResetInput>());
            SetField(match, "m_Recall", recall);
            SetField(match, "m_HomeHoop", main);
            SetField(match, "m_AwayHoop", other);
            SetField(match, "m_Origin", rig.GetComponent<Unity.XR.CoreUtils.XROrigin>());
            SetField(match, "m_BotMaterial", SolidMaterial("Assets/_Project/Art/Materials/M_Bot.mat", Color.white, 0.3f));
            SetField(match, "m_Buzzer", SwishSlicer.BuzzerClip() ?? GeneratedAssets.Sfx("SFX_Buzzer"));
            SetField(match, "m_StartHorn", SwishSlicer.StartHornClip());
            // Ace's player models (A/B/C, mixed across the teams); one model or capsules for older setups.
            var botModels = BotModelSetup.Ensure();
            SetArray(match, "m_BotModels", botModels.Cast<Object>().ToArray());
            SetField(match, "m_BotModel", botModels.Length > 0 ? null : BotModel());
            // Results panel: pops up in front of you at the end of a match or a challenge.
            var results = new GameObject("Results Panel").AddComponent<BasketArcade.UI.ResultsPanel>();
            SetField(results, "m_Game", game);
            // Name entry for the leaderboard: a laser keyboard. The lasers are off except while typing.
            var rayMaterial = ParticleMaterial(MainMenuSceneBuilder.RayMaterialPath, true);
            var rays = new[] { MainMenuSceneBuilder.AddRay(rig, "Left", rayMaterial), MainMenuSceneBuilder.AddRay(rig, "Right", rayMaterial) };
            foreach (var ray in rays)
                ray.SetActive(false);
            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<UnityEngine.EventSystems.EventSystem>();
            eventSystem.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>();
            var keyboard = new GameObject("Name Entry Keyboard").AddComponent<BasketArcade.UI.NameEntryKeyboard>();
            SetArray(keyboard, "m_Rays", rays);
            SetField(keyboard, "m_Click", SwishSlicer.ClickClip() != null ? SwishSlicer.ClickClip() : GeneratedAssets.Sfx("SFX_UIClick"));
            SetField(results, "m_Keyboard", keyboard);
            SetField(match, "m_Whistle", GeneratedAssets.Sfx("SFX_Whistle"));
            var matchSo = new SerializedObject(match);
            matchSo.FindProperty("m_CourtHalf").vector2Value = buzzer
                ? new Vector2(BuzzerArenaSetup.CourtHalfWidth, BuzzerArenaSetup.CourtHalfLength)
                : new Vector2(7.5f, 14f);
            matchSo.ApplyModifiedPropertiesWithoutUndo();

            // Jump (A / Space), dunks on both hoops and auto dribble.
            var jump = rig.GetComponent<PlayerJump>();
            if (jump == null)
                jump = rig.AddComponent<PlayerJump>();
            SetField(jump, "m_Origin", rig.GetComponent<Unity.XR.CoreUtils.XROrigin>());
            SetField(jump, "m_JumpClip", GeneratedAssets.Sfx("SFX_Jump"));
            SetField(jump, "m_LandClip", GeneratedAssets.Sfx("SFX_Bounce"));
            SetArray(jump, "m_LandClips", SwishSlicer.BounceClips());
            var dunk = new GameObject("Dunks").AddComponent<DunkDetector>();
            SetField(dunk, "m_Pool", pool);
            SetArray(dunk, "m_Hoops", new Object[] { main, other });
            SetField(dunk, "m_SlamClip", GeneratedAssets.Sfx("SFX_Backboard"));
            SetField(game, "m_Dunk", dunk);
            SetField(match, "m_Dunk", dunk);
            var dribble = new GameObject("Auto Dribble").AddComponent<AutoDribble>();
            SetField(dribble, "m_Pool", pool);
            SetField(dribble, "m_Head", rig.GetComponentInChildren<Camera>(true).transform);
            SetField(dribble, "m_BounceClip", GeneratedAssets.Sfx("SFX_Bounce"));
            SetArray(dribble, "m_BounceClips", SwishSlicer.BounceClips());
            SetFloat(dribble, "m_Floor", layout.Spawn.y);

            // First launch only: a 3-tip strip low in front of the player (hidden after the first throw).
            var tips = new GameObject("First Launch Tips");
            var tipsAt = layout.Spawn + new Vector3(0f, 1.05f, 1.5f);
            var tipsBacking = SceneBuilder.Box("Tips Backing", tips.transform, tipsAt + new Vector3(0f, 0f, 0.01f), new Vector3(2.3f, 0.22f, 0.01f), "M_MetalDark", null, false);
            tipsBacking.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var tipsText = Text("Tips Text", tipsAt, Vector3.forward, new Vector2(2.2f, 0.18f), 1.2f, TextAlignmentOptions.Center);
            tipsText.transform.SetParent(tips.transform, true);
            tipsText.color = new Color(1f, 0.9f, 0.55f);
            tipsText.text = Loc.Get("tips.firstLaunch", Language.English);
            var tipsComponent = tips.AddComponent<FirstLaunchTips>();
            SetField(tipsComponent, "m_Text", tipsText);
            SetField(tipsComponent, "m_Pool", pool);

            // Keyboard test throws (1-6, 0) so the scene can be checked without a headset.
            var launcher = new GameObject("Throw Test Launcher (keys 1-6, 0 = all)");
            var point = new GameObject("Launch Point").transform;
            point.SetParent(launcher.transform, false);
            point.position = layout.Spawn + new Vector3(0f, 1.45f, 0.15f);
            var launcherComponent = launcher.AddComponent<ThrowTestLauncher>();
            SetField(launcherComponent, "m_Pool", pool);
            SetField(launcherComponent, "m_LaunchPoint", point);

            BuzzerArenaSetup.ClearOverheadShadows();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Check(File.Exists(ScenePath), "Quick Play scene saved");

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Log(buzzer
                ? "Quick Play scene built on the Buzzer Arena and added to Build Settings."
                : "Quick Play scene (generated full-size court; Buzzer Arena files not found) built and added to Build Settings.");
        }

        /// <summary>Walk anywhere on the court and run-off, but not through the rack or under/behind either backboard.</summary>
        static void ConfigureLocomotion(GameObject rig, Vector3 rackPosition, CourtLayout layout)
        {
            var locomotion = rig.GetComponent<StickLocomotion>();
            if (locomotion == null)
                return;
            var so = new SerializedObject(locomotion);
            so.FindProperty("m_Bounds").rectValue = layout.WalkBounds;
            var obstacles = so.FindProperty("m_Obstacles");
            obstacles.arraySize = 1 + layout.Obstacles.Count;
            obstacles.GetArrayElementAtIndex(0).rectValue = Rect.MinMaxRect(rackPosition.x - 0.5f, rackPosition.z - 1.05f, rackPosition.x + 0.55f, rackPosition.z + 1.05f);
            for (var i = 0; i < layout.Obstacles.Count; i++)
                obstacles.GetArrayElementAtIndex(i + 1).rectValue = layout.Obstacles[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(locomotion);
        }


        static Material SolidMaterial(string path, Color color, float smoothness)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>Soft round dot used by every particle, trail and line (generated, no art assets).</summary>
        static Texture2D SoftDotTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(VfxTexturePath);
            if (existing != null)
                return existing;
            EnsureFolder(ProjectPaths.Textures);
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = (x + 0.5f) / size * 2f - 1f;
                var dy = (y + 0.5f) / size * 2f - 1f;
                var r = Mathf.Sqrt(dx * dx + dy * dy);
                var a = Mathf.Clamp01(1f - r);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(VfxTexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(VfxTexturePath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(VfxTexturePath);
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(VfxTexturePath);
        }

        public const string BotModelFolder = "Assets/_Project/Art/Characters/Bot";

        /// <summary>One model for every bot (older setup): Player_Bot.prefab, else Player_Bot.fbx, else any prefab in the folder.</summary>
        public static GameObject BotModel()
        {
            foreach (var path in new[] { BotModelFolder + "/Player_Bot.prefab", BotModelFolder + "/Player_Bot.fbx" })
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model != null)
                    return model;
            }
            if (!AssetDatabase.IsValidFolder(BotModelFolder))
                return null;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { BotModelFolder }))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (model != null)
                    return model;
            }
            return null;
        }

        /// <summary>URP Particles/Unlit, transparent, additive (glow) or alpha-blended (confetti).</summary>
        internal static Material ParticleMaterial(string path, bool additive)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Check(shader != null, "URP Particles/Unlit shader found");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", SoftDotTexture());
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f); // transparent
            material.SetFloat("_Blend", additive ? 2f : 0f); // 2 = additive, 0 = alpha
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject Visual(PrimitiveType type, string name, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>A diamond-pattern net under the rim. Visual only; the ball drops through it.</summary>
        internal static Transform BuildNet(Transform rim)
        {
            var material = SolidMaterial(NetMaterialPath, new Color(0.96f, 0.96f, 0.96f), 0.15f);
            var net = new GameObject("Net").transform;
            net.SetParent(rim, false);

            const int strands = 12;
            const float topRadius = 0.225f, midRadius = 0.19f, bottomRadius = 0.15f;
            const float midY = -0.2f, bottomY = -0.42f;
            for (var i = 0; i < strands; i++)
            {
                var a = i / (float)strands * Mathf.PI * 2f;
                var half = Mathf.PI / strands;
                var top = Ring(a, topRadius, 0f);
                Strand(net, top, Ring(a + half, midRadius, midY), material);
                Strand(net, top, Ring(a - half, midRadius, midY), material);
                var mid = Ring(a + half, midRadius, midY);
                Strand(net, mid, Ring(a, bottomRadius, bottomY), material);
                Strand(net, mid, Ring(a + 2f * half, bottomRadius, bottomY), material);
            }

            var torus = AssetDatabase.LoadAssetAtPath<Mesh>(ProjectPaths.RimMesh);
            foreach (var (radius, y) in new[] { (midRadius, midY), (bottomRadius, bottomY) })
            {
                var ring = new GameObject("Net Ring");
                ring.transform.SetParent(net, false);
                ring.transform.localPosition = new Vector3(0f, y, 0f);
                ring.transform.localScale = Vector3.one * radius;
                ring.AddComponent<MeshFilter>().sharedMesh = torus;
                ring.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
            return net;
        }

        static Vector3 Ring(float angle, float radius, float y) => new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);

        static void Strand(Transform parent, Vector3 from, Vector3 to, Material material)
        {
            var go = Visual(PrimitiveType.Cylinder, "Strand", parent, material);
            var direction = to - from;
            go.transform.localPosition = (from + to) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, direction.normalized);
            go.transform.localScale = new Vector3(0.007f, direction.magnitude * 0.5f, 0.007f);
        }

        /// <summary>
        /// Buzzer Arena game feel: the hanging jumbotron faces become the live game screen (score, clock, flashes),
        /// both hoop shot clocks show the 24 s clock, the LED ribbons and arena lights react to play, the crowd is
        /// wired in (any crowd sound not in the project is skipped, with SFX_Cheer / SFX_Buzzer as fallbacks) and
        /// confetti falls from the jumbotron.
        /// </summary>
        static void BuildPresentation(GameObject arena, QuickPlayGame game, BasketballPool pool, GameObject mainRoot,
            HoopScoreDetector other, TextMeshPro[] extraScores)
        {
            var presentation = new GameObject("Arena Presentation").AddComponent<ArenaPresentation>();
            SetField(presentation, "m_Game", game);
            SetField(presentation, "m_Pool", pool);

            // The jumbotron faces leave the plain scoreboard text to the presentation.
            var jumbo = extraScores.Where(t => t != null && t.name.StartsWith("Centre Score ")).ToArray();
            SetArray(game, "m_ExtraScoreTexts", extraScores.Except(jumbo).Cast<Object>().ToArray());
            foreach (var text in jumbo)
            {
                text.fontSizeMax = 30f;
                text.text = "FREE PLAY\n<size=200%><b>0</b></size>";
            }
            SetArray(presentation, "m_JumboTexts", jumbo.Cast<Object>().ToArray());
            var backings = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => r.name.StartsWith("Centre Score Backing")).OrderBy(r => r.name).ToArray();
            SetArray(presentation, "m_JumboBackings", backings.Cast<Object>().ToArray());

            // Shot clocks: a black face and the number on the court side of each hoop's clock box. They hang from the
            // hoop root, so the main hoop's clock moves with it.
            var clocks = new System.Collections.Generic.List<TextMeshPro>();
            // (BuildHoop moved the hoop parts out of the arena, under each hoop's root.)
            foreach (var clock in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(r => r.name.EndsWith("_ShotClock")).OrderBy(r => r.name))
            {
                var b = clock.bounds;
                var away = b.center.z >= 0f ? 1f : -1f; // the face looks back toward centre court
                var faceZ = away > 0f ? b.min.z : b.max.z;
                var face = SceneBuilder.Box($"{clock.name} Face", null, new Vector3(b.center.x, b.center.y, faceZ - away * 0.006f),
                    new Vector3(b.size.x * 0.9f, b.size.y * 0.86f, 0.008f), "M_MetalDark", null, false);
                face.transform.SetParent(clock.transform.parent, true);
                var text = Text($"{clock.name} Display", new Vector3(b.center.x, b.center.y, faceZ - away * 0.012f), Vector3.forward * away,
                    new Vector2(b.size.x * 0.86f, b.size.y * 0.82f), 12f, TextAlignmentOptions.Center);
                text.transform.SetParent(clock.transform.parent, true);
                text.color = new Color(1f, 0.25f, 0.15f);
                text.fontStyle = FontStyles.Bold;
                text.text = "24";
                clocks.Add(text);
            }
            Check(clocks.Count == 2, "Two shot clocks found");
            SetArray(presentation, "m_ShotClockTexts", clocks.Cast<Object>().ToArray());

            var renderers = arena.GetComponentsInChildren<Renderer>(true);
            var ribbons = renderers.Where(r => r.name.StartsWith("LED_Ribbon")).ToArray();
            var glows = renderers.Where(r => r.name.StartsWith("Arena_Lights_Glow")).ToArray();
            foreach (var r in ribbons.Concat(glows))
            {
                // They change at runtime: keep them out of static batching (still lightmapped).
                var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~StaticEditorFlags.BatchingStatic;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
            }
            SetArray(presentation, "m_Ribbons", ribbons.Cast<Object>().ToArray());
            SetArray(presentation, "m_Glows", glows.Cast<Object>().ToArray());
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            SetArray(presentation, "m_CourtLights", lights.Where(l => l.type == LightType.Spot).OrderBy(l => l.name).Cast<Object>().ToArray());
            SetField(presentation, "m_Sun", lights.FirstOrDefault(l => l.type == LightType.Directional));

            var board = renderers.FirstOrDefault(r => r.name == "Scoreboard_Body");
            if (board != null)
            {
                var origin = new GameObject("Confetti Origin").transform;
                origin.position = new Vector3(board.bounds.center.x, board.bounds.min.y - 0.3f, board.bounds.center.z);
                SetField(presentation, "m_ConfettiOrigin", origin);
            }
            SetField(presentation, "m_ConfettiMaterial", ParticleMaterial(VfxAlphaPath, false));

            SetField(presentation, "m_Ambience", GeneratedAssets.Sfx("SFX_CrowdAmbience"));
            SetField(presentation, "m_Chant", GeneratedAssets.Sfx("SFX_CrowdStompChant"));
            SetField(presentation, "m_Roar", GeneratedAssets.Sfx("SFX_CrowdRoar") ?? GeneratedAssets.Sfx("SFX_Cheer"));
            SetField(presentation, "m_Groan", GeneratedAssets.Sfx("SFX_CrowdGroan"));
            SetField(presentation, "m_AirHorn", GeneratedAssets.Sfx("SFX_AirHorn"));
            SetField(presentation, "m_HornFallback", SwishSlicer.BuzzerClip() ?? GeneratedAssets.Sfx("SFX_Buzzer"));
            SetField(presentation, "m_Tick", GeneratedAssets.Sfx("SFX_CountdownBeep"));
            SetArray(presentation, "m_CountClips", CrowdCountdownSlicer.Clips());
        }

        static TextMeshPro Text(string name, Vector3 position, Vector3 forward, Vector2 size, float maxFont, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            // TMP reads correctly when its forward points away from the viewer.
            go.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            var text = go.AddComponent<TextMeshPro>();
            text.rectTransform.sizeDelta = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.2f;
            text.fontSizeMax = maxFont;
            text.alignment = alignment;
            text.color = Color.white;
            text.richText = true;
            return text;
        }

        /// <summary>
        /// Main scoreboard above the main hoop, a four-sided-style box hanging over centre court (two faces),
        /// a board above the far hoop, and the How To Play board beside the spawn point.
        /// </summary>
        static void BuildBoards(CourtLayout layout, out TextMeshPro scoreText, out TextMeshPro messageText, out TextMeshPro helpText, out TextMeshPro[] extraScores)
        {
            var z = layout.RimZ;
            var y = layout.BoardPanelY;
            // On the arena the panel sits above the shot clock, a little further back.
            var back = layout.IsBuzzerArena ? 0.75f : 0.45f;
            SceneBuilder.Box("Scoreboard Panel (main)", null, new Vector3(0f, y, z + back), new Vector3(2.4f, 0.8f, 0.06f), "M_MetalDark", null, !layout.IsBuzzerArena);
            scoreText = Text("Scoreboard Text", new Vector3(0f, y, z + back - 0.04f), Vector3.forward,
                new Vector2(2.3f, 0.72f), 3f, TextAlignmentOptions.Center);
            scoreText.text = "FREE PLAY\nSCORE 0";

            messageText = Text("Message Text", new Vector3(0f, y + 0.9f, z + back - 0.15f), Vector3.forward,
                new Vector2(4.5f, 0.8f), 6f, TextAlignmentOptions.Center);
            messageText.fontStyle = FontStyles.Bold;
            messageText.text = "GRAB A BALL!";

            var extras = new System.Collections.Generic.List<TextMeshPro>();
            if (layout.IsBuzzerArena && layout.ScreenFaces.Count > 0)
            {
                // Live score on each (leaning) screen face of the arena's hanging scoreboard, on a dark backing in the
                // same plane so it reads over the LED art.
                var index = 0;
                foreach (var (centre, normal, size) in layout.ScreenFaces)
                {
                    var width = size.x * 0.86f;
                    var height = size.y * 0.82f;
                    var screenBacking = SceneBuilder.Box($"Centre Score Backing {index}", null, centre + normal * 0.02f,
                        new Vector3(width, height, 0.02f), "M_MetalDark", null, false);
                    screenBacking.transform.rotation = Quaternion.LookRotation(normal, Vector3.up);
                    var text = Text($"Centre Score {index}", centre + normal * 0.045f, -normal,
                        new Vector2(width * 0.94f, height * 0.9f), 14f, TextAlignmentOptions.Center);
                    text.transform.rotation = Quaternion.LookRotation(-normal, Vector3.up);
                    extras.Add(text);
                    index++;
                }
            }
            else
            {
                SceneBuilder.Box("Centre Scoreboard", null, new Vector3(0f, 6.2f, 0f), new Vector3(3.2f, 1.6f, 2.4f), "M_MetalDark", null, false);
                SceneBuilder.Box("Centre Scoreboard Cable", null, new Vector3(0f, 7.5f, 0f), new Vector3(0.06f, 1.1f, 0.06f), "M_MetalDark", null, false);
                extras.Add(Text("Centre Score (faces main end)", new Vector3(0f, 6.2f, 1.22f), Vector3.back,
                    new Vector2(3f, 1.4f), 5f, TextAlignmentOptions.Center));
                extras.Add(Text("Centre Score (faces far end)", new Vector3(0f, 6.2f, -1.22f), Vector3.forward,
                    new Vector2(3f, 1.4f), 5f, TextAlignmentOptions.Center));
            }

            SceneBuilder.Box("Scoreboard Panel (far)", null, new Vector3(0f, y, -(z + back)), new Vector3(2.4f, 0.8f, 0.06f), "M_MetalDark", null, !layout.IsBuzzerArena);
            extras.Add(Text("Scoreboard Text (far)", new Vector3(0f, y, -(z + back - 0.04f)), Vector3.back,
                new Vector2(2.3f, 0.72f), 3f, TextAlignmentOptions.Center));
            foreach (var extra in extras)
                extra.text = scoreText.text;
            extraScores = extras.ToArray();

            var helpPosition = new Vector3(-2.2f, 1.7f, layout.Spawn.z + 1.7f);
            var away = helpPosition - layout.Spawn;
            away.y = 0f;
            var backing = SceneBuilder.Box("How To Play Board", null, helpPosition + away.normalized * 0.04f, new Vector3(1.8f, 1.55f, 0.04f), "M_MetalDark", null, false);
            backing.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
            helpText = Text("How To Play", helpPosition, away.normalized, new Vector2(1.6f, 1.4f), 1.2f, TextAlignmentOptions.TopLeft);
            // English in the scene; the game rewrites it in the player's language at start.
            helpText.text = BasketArcade.UI.Loc.Get("help", BasketArcade.UI.Language.English);
        }
    }
}