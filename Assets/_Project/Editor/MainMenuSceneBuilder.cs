using System.IO;
using System.Linq;
using BasketArcade.Game;
using BasketArcade.UI;
using BasketArcade.Utilities;
using BasketArcade.XR;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.UI;
using static BasketArcade.EditorTools.AssetBuilder;
using static BasketArcade.EditorTools.ProjectConfigurator;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Builds the VR main menu: a small neon room, the rig with a laser pointer on each controller (trigger clicks),
    /// and a world-space panel with PLAY, 60s CHALLENGE, ASSIST, LANGUAGE, MUSIC, BEST and QUIT.
    /// Menu: Basket Arcade > Quick Play > Build Main Menu Scene.
    /// </summary>
    public static class MainMenuSceneBuilder
    {
        public const string ScenePath = ProjectPaths.Root + "/Scenes/01_MainMenu/MainMenu.unity";
        internal const string RayMaterialPath = ProjectPaths.Materials + "/M_MenuRay.mat";

        static readonly Color ButtonColor = new Color(0.07f, 0.09f, 0.2f, 0.92f);
        static readonly Color PlayColor = new Color(0.95f, 0.42f, 0.08f, 0.95f);
        static readonly Color ChallengeColor = new Color(0.85f, 0.1f, 0.45f, 0.95f);
        static readonly Color HowToColor = new Color(0.05f, 0.55f, 0.75f, 0.95f);
        static readonly Color TeamColor = new Color(0.12f, 0.35f, 0.85f, 0.95f);

        [MenuItem("Basket Arcade/Quick Play/Build Main Menu Scene", priority = 1)]
        public static void BuildAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            Build();
        }

        /// <summary>Batch entry: -executeMethod BasketArcade.EditorTools.MainMenuSceneBuilder.BuildBatch</summary>
        public static void BuildBatch()
        {
            try
            {
                Build();
                EditorApplication.Exit(0);
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[BasketArcade MainMenu] FAILED: {exception}");
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            GeneratedAssets.ApplyImportSettings();
            JapaneseFontBuilder.Ensure();
            CourtBuilder.BuildMaterials();
            EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            var buzzer = BuzzerArenaSetup.Available;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // The title screen has its own place: the arena's Club Lounge, high above the court behind the glass,
            // looking down on the court you play on. Without the arena files, a small neon room.
            Vector3 standAt;
            Quaternion facing;
            if (buzzer)
            {
                BuzzerArenaSetup.BuildLighting(true);
                var arena = BuzzerArenaSetup.BuildArena(false, out _);
                LoungePose(arena.transform, out standAt, out facing);
            }
            else
            {
                SceneBuilder.BuildLighting();
                BuildRoom();
                standAt = Vector3.zero;
                facing = Quaternion.identity;
            }

            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab);
            Check(rigPrefab != null, "Rig prefab found");
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetPositionAndRotation(standAt, facing);
            BuzzerArenaSetup.AddScreenFade(rig);
            var locomotion = rig.GetComponent<StickLocomotion>();
            if (locomotion != null)
            {
                locomotion.enabled = false; // stand still in the menu
                PrefabUtility.RecordPrefabInstancePropertyModifications(locomotion);
            }
            var rayMaterial = QuickPlaySceneBuilder.ParticleMaterial(RayMaterialPath, true);
            AddRay(rig, "Left", rayMaterial);
            AddRay(rig, "Right", rayMaterial);

            var simulatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.DeviceSimulatorPrefab);
            var bootstrap = new GameObject("Device Simulator Bootstrap (Editor only)").AddComponent<DeviceSimulatorBootstrap>();
            SetField(bootstrap, "m_SimulatorPrefab", simulatorPrefab);

            var eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<XRUIInputModule>();

            var camera = rig.GetComponentInChildren<Camera>(true);
            var canvas = BuildCanvas(camera, standAt, facing, buzzer, out var buttons, out var best, out var hint);

            var audio = canvas.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;

            var music = new GameObject("Music").AddComponent<MusicPlayer>();
            SetField(music, "m_Clip", GeneratedAssets.Music("BGM_Menu"));

            var controller = canvas.gameObject.AddComponent<MainMenuController>();
            SetField(controller, "m_Play", buttons[0]);
            SetField(controller, "m_HowTo", buttons[1]);
            SetField(controller, "m_Settings", buttons[2]);
            SetField(controller, "m_Quit", buttons[3]);
            SetField(controller, "m_Best", best);
            SetField(controller, "m_Hint", hint);
            SetField(controller, "m_Audio", audio);
            SwishSlicer.Ensure();
            SetField(controller, "m_Click", SwishSlicer.ClickClip() != null ? SwishSlicer.ClickClip() : GeneratedAssets.Sfx("SFX_UIClick"));

            BuildModePanel(canvas.transform, controller);
            BuildSettingsPanel(canvas.transform, controller);
            var howTo = BuildHowToPanel(canvas.transform, out var back, out var howToTitle, out var howToControls, out var howToScoring);
            SetField(controller, "m_HowToPanel", howTo);
            SetField(controller, "m_HowToBack", back);
            SetField(controller, "m_HowToTitle", howToTitle);
            SetField(controller, "m_HowToControls", howToControls);
            SetField(controller, "m_HowToScoring", howToScoring);

            BuildLeaderboard(canvas, camera, audio, SwishSlicer.ClickClip() != null ? SwishSlicer.ClickClip() : GeneratedAssets.Sfx("SFX_UIClick"));

            BuzzerArenaSetup.ClearOverheadShadows();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Check(File.Exists(ScenePath), "Main menu scene saved");

            // Main menu first, Quick Play second, everything else after.
            var scenes = EditorBuildSettings.scenes
                .Where(s => s.path != ScenePath && s.path != QuickPlaySceneBuilder.ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            if (File.Exists(QuickPlaySceneBuilder.ScenePath))
                scenes.Insert(1, new EditorBuildSettingsScene(QuickPlaySceneBuilder.ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Log(buzzer
                ? $"Main menu (title screen in the Buzzer Arena Club Lounge, player at {standAt}) built and set as the first scene in Build Settings (Quick Play second)."
                : "Main menu scene built and set as the first scene in Build Settings (Quick Play second).");
        }

        /// <summary>
        /// Where to stand in the Club Lounge: on its floor (the bottom of the Glass_Club railing), a couple of metres
        /// back from the glass, facing the court.
        /// </summary>
        internal static void LoungePose(Transform arena, out Vector3 position, out Quaternion rotation)
        {
            var glass = BuzzerArenaSetup.Find(arena, "Glass_Club")?.GetComponent<Renderer>();
            Check(glass != null, "Arena has Glass_Club");
            var g = glass.bounds;
            var toCourt = -Vector3.ProjectOnPlane(g.center, Vector3.up);
            // Snap to the main axis the glass faces (it runs along one side of the court).
            toCourt = Mathf.Abs(toCourt.x) > Mathf.Abs(toCourt.z)
                ? new Vector3(Mathf.Sign(toCourt.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(toCourt.z));
            var glassLine = new Vector3(g.center.x, 0f, g.center.z);
            position = glassLine - toCourt * 2.4f;
            position.y = g.min.y;
            rotation = Quaternion.LookRotation(toCourt, Vector3.up);
        }

        static void BuildRoom()
        {
            var room = new GameObject("Menu Room").transform;
            GeneratedAssets.Lit("M_ArcadeWallMenu", Color.white, GeneratedAssets.Texture("T_ArcadeWall"),
                new Vector2(2f, 1f), 0.3f, new Color(0.08f, 0.08f, 0.12f));
            SceneBuilder.Box("Floor", room, new Vector3(0f, -0.25f, 0f), new Vector3(8f, 0.5f, 8f), "M_CourtFloorSmall", "PM_Floor");
            SceneBuilder.Box("Wall Front", room, new Vector3(0f, 2f, 4.1f), new Vector3(8.4f, 4f, 0.2f), "M_ArcadeWallMenu");
            SceneBuilder.Box("Wall Back", room, new Vector3(0f, 2f, -4.1f), new Vector3(8.4f, 4f, 0.2f), "M_ArcadeWallMenu");
            SceneBuilder.Box("Wall Left", room, new Vector3(-4.1f, 2f, 0f), new Vector3(0.2f, 4f, 8.4f), "M_ArcadeWallMenu");
            SceneBuilder.Box("Wall Right", room, new Vector3(4.1f, 2f, 0f), new Vector3(0.2f, 4f, 8.4f), "M_ArcadeWallMenu");
            SceneBuilder.Box("Ceiling", room, new Vector3(0f, 4.1f, 0f), new Vector3(8.4f, 0.2f, 8.4f), "M_Ceiling", null, false);
            for (var i = 0; i < 3; i++)
                SceneBuilder.Box($"Light Panel {i}", room, new Vector3((i - 1) * 2.4f, 3.98f, 0.5f), new Vector3(1.6f, 0.04f, 0.6f), "M_LightPanel", null, false);
            // Neon strips along the floor edges.
            SceneBuilder.Box("Neon Strip Front", room, new Vector3(0f, 0.04f, 3.95f), new Vector3(7.9f, 0.04f, 0.06f), "M_PadBlue", null, false);
            SceneBuilder.Box("Neon Strip Left", room, new Vector3(-3.95f, 0.04f, 0f), new Vector3(0.06f, 0.04f, 7.9f), "M_PadBlue", null, false);
            SceneBuilder.Box("Neon Strip Right", room, new Vector3(3.95f, 0.04f, 0f), new Vector3(0.06f, 0.04f, 7.9f), "M_PadBlue", null, false);
        }

        /// <summary>A laser pointer on one controller: the trigger presses menu buttons.</summary>
        internal static GameObject AddRay(GameObject rig, string side, Material material)
        {
            var controller = rig.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == $"{side} Controller");
            Check(controller != null, $"{side} Controller found on the rig");
            var go = new GameObject($"{side} Menu Ray");
            go.transform.SetParent(controller, false);

            var ray = go.AddComponent<XRRayInteractor>();
            ray.handedness = side == "Left" ? InteractorHandedness.Left : InteractorHandedness.Right;
            ray.enableUIInteraction = true;
            ray.maxRaycastDistance = 12f;
            var hand = side == "Left" ? "LeftHand" : "RightHand";
            var press = new XRInputButtonReader($"{side} UI Press", $"{side} UI Press Value", false, XRInputButtonReader.InputSourceMode.InputAction);
            press.inputActionPerformed = new InputAction($"{side} UI Press", InputActionType.Button, $"<XRController>{{{hand}}}/{{TriggerButton}}");
            press.inputActionValue = new InputAction($"{side} UI Press Value", InputActionType.Value, $"<XRController>{{{hand}}}/{{Trigger}}");
            press.inputActionValue.expectedControlType = "Axis";
            ray.uiPressInput = press;

            var line = go.GetComponent<LineRenderer>();
            if (line == null)
                line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            var visual = go.AddComponent<XRInteractorLineVisual>();
            visual.lineWidth = 0.008f;
            visual.validColorGradient = Gradient(new Color(1f, 0.75f, 0.2f));
            visual.invalidColorGradient = Gradient(new Color(0.4f, 0.8f, 1f, 0.6f));
            EditorUtility.SetDirty(ray);
            EditorUtility.SetDirty(visual);
            return go;
        }

        /// <summary>
        /// The ranked leaderboard on the right of the title screen, turned a little towards you: tabs for each game mode
        /// with an end, and the top 10. Its own canvas, so the laser pointers press its tabs too.
        /// </summary>
        internal static LeaderboardPanel BuildLeaderboard(Canvas menu, Camera camera, AudioSource audio, AudioClip click)
        {
            var go = new GameObject("Leaderboard Canvas", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(1100f, 1100f);
            var menuRect = (RectTransform)menu.transform;
            var scale = menuRect.localScale.x;
            var halfMenu = menuRect.sizeDelta.x * scale * 0.5f;
            var halfBoard = rect.sizeDelta.x * scale * 0.5f;
            // Right of the menu, angled in so it faces you.
            rect.rotation = menuRect.rotation * Quaternion.Euler(0f, 28f, 0f);
            rect.position = menuRect.position + menuRect.right * (halfMenu + 0.06f) + rect.right * halfBoard;
            rect.localScale = Vector3.one * scale;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();

            var border = new GameObject("Border", typeof(RectTransform)).AddComponent<Image>();
            border.rectTransform.SetParent(rect, false);
            border.rectTransform.sizeDelta = rect.sizeDelta + new Vector2(14f, 14f);
            border.color = new Color(1f, 0.55f, 0.1f, 0.95f);
            border.raycastTarget = false;
            var background = new GameObject("Background", typeof(RectTransform)).AddComponent<Image>();
            background.rectTransform.SetParent(rect, false);
            background.rectTransform.sizeDelta = rect.sizeDelta;
            background.color = new Color(0.04f, 0.06f, 0.11f, 0.96f);
            background.raycastTarget = false;

            var title = Label("Title", rect, new Vector2(0f, 490f), new Vector2(1000f, 90f), 72f);
            title.fontStyle = FontStyles.Bold | FontStyles.Italic;
            title.color = new Color(1f, 0.82f, 0.3f);
            title.text = "LEADERBOARD";

            var tabs = new Button[4];
            for (var i = 0; i < 4; i++)
            {
                tabs[i] = MakeButton($"Tab {i} Button", rect, new Vector2((i - 1.5f) * 255f, 385f), new Vector2(240f, 80f), Color.white, 40f);
                var colours = tabs[i].colors;
                colours.normalColor = Color.white;
                colours.highlightedColor = new Color(1f, 1f, 0.8f);
                colours.pressedColor = new Color(0.8f, 0.8f, 0.8f);
                colours.selectedColor = Color.white;
                tabs[i].colors = colours;
            }

            var rows = Label("Rows", rect, new Vector2(0f, -70f), new Vector2(1020f, 800f), 44f);
            rows.enableAutoSizing = false;
            rows.fontSize = 42f;
            rows.alignment = TextAlignmentOptions.TopLeft;
            rows.lineSpacing = 18f;

            var panel = go.AddComponent<LeaderboardPanel>();
            SetField(panel, "m_Title", title);
            SetField(panel, "m_Rows", rows);
            SetArray(panel, "m_Tabs", tabs);
            SetField(panel, "m_Audio", audio);
            SetField(panel, "m_Click", click);
            return panel;
        }
        static Gradient Gradient(Color color)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(color.a * 0.4f, 1f) });
            return gradient;
        }

        static Canvas BuildCanvas(Camera camera, Vector3 standAt, Quaternion facing, bool lounge,
            out Button[] buttons, out TextMeshProUGUI best, out TextMeshProUGUI hint)
        {
            var go = new GameObject("Main Menu Canvas", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(1600f, 900f);
            // In the lounge the panel floats just inside the glass, a little smaller, so the court shows around it.
            var distance = lounge ? 1.9f : 2.4f;
            rect.position = standAt + facing * new Vector3(0f, lounge ? 1.5f : 1.55f, distance);
            rect.rotation = facing; // a world-space canvas reads correctly when its forward points away from the viewer
            rect.localScale = Vector3.one * (lounge ? 0.00125f : 0.0016f);
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();

            var background = Stretch(new GameObject("Background", typeof(RectTransform)), go.transform).AddComponent<RawImage>();
            background.texture = GeneratedAssets.Texture("T_MenuBackground");
            background.raycastTarget = false;
            var shade = Stretch(new GameObject("Shade", typeof(RectTransform)), go.transform).AddComponent<Image>();
            shade.color = new Color(0f, 0f, 0.05f, 0.35f);
            shade.raycastTarget = false;

            // Title screen: the background art carries the big BASKET ARCADE VR logo at the top, one large PLAY
            // button front and centre under it, then a row of smaller buttons.
            // PLAY (opens the mode select) front and centre; HOW TO PLAY, settings and QUIT in the row below.
            buttons = new[]
            {
                MakeButton("Play Button", go.transform, new Vector2(0f, -95f), new Vector2(640f, 150f), PlayColor, 84f),
                MakeButton("How To Play Button", go.transform, new Vector2(-400f, -258f), new Vector2(360f, 92f), HowToColor, 34f),
                MakeButton("Settings Button", go.transform, new Vector2(0f, -258f), new Vector2(360f, 92f), ButtonColor, 34f),
                MakeButton("Quit Button", go.transform, new Vector2(400f, -258f), new Vector2(360f, 92f), ButtonColor, 34f),
            };
            // A bright outline on PLAY so it reads as the main action.
            var outline = buttons[0].gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.85f, 0.4f, 0.9f);
            outline.effectDistance = new Vector2(6f, -6f);

            best = Label("Best Score", go.transform, new Vector2(0f, -350f), new Vector2(1200f, 64f), 44f);
            best.fontStyle = FontStyles.Bold;
            best.color = new Color(1f, 0.85f, 0.3f);
            hint = Label("Hint", go.transform, new Vector2(0f, -398f), new Vector2(1500f, 44f), 26f);
            hint.color = new Color(0.85f, 0.9f, 1f);
            // Credit line (Ace's wording, the same in both languages), small at the bottom edge.
            var credit = Label("Credit", go.transform, new Vector2(0f, -434f), new Vector2(1200f, 30f), 24f);
            credit.text = Credit;
            credit.color = new Color(1f, 1f, 1f, 0.75f);
            credit.fontStyle = FontStyles.Italic;
            // English in the scene; the controller rewrites everything in the player's language at start.
            best.text = Loc.Format("menu.best", 0);
            hint.text = Loc.Get("menu.hint", Language.English);
            return canvas;
        }

        /// <summary>
        /// Mode select, opened by PLAY: PRACTICE and 60s CHALLENGE on top, 1vs1 / 3vs3 / 5vs5 against AI bots below with
        /// the bot difficulty, and BACK. Hidden until PLAY is pressed.
        /// </summary>
        static void BuildModePanel(Transform canvas, MainMenuController controller)
        {
            var panel = Stretch(new GameObject("Mode Select Panel", typeof(RectTransform)), canvas);
            var shade = panel.AddComponent<Image>();
            shade.color = new Color(0.02f, 0.03f, 0.09f, 0.93f);
            var frame = panel.AddComponent<Outline>();
            frame.effectColor = new Color(1f, 0.55f, 0.15f, 0.9f);
            frame.effectDistance = new Vector2(8f, -8f);

            var title = Label("Title", panel.transform, new Vector2(0f, 360f), new Vector2(1200f, 110f), 80f);
            title.fontStyle = FontStyles.Bold;
            title.color = new Color(1f, 0.6f, 0.15f);
            title.text = Loc.Get("mode.title", Language.English);

            var practice = MakeButton("Practice Button", panel.transform, new Vector2(-370f, 170f), new Vector2(680f, 190f), PlayColor, 64f);
            var challenge = MakeButton("Challenge Button", panel.transform, new Vector2(370f, 170f), new Vector2(680f, 190f), ChallengeColor, 64f);
            var one = MakeButton("1v1 Button", panel.transform, new Vector2(-480f, -60f), new Vector2(440f, 170f), TeamColor, 60f);
            var three = MakeButton("3v3 Button", panel.transform, new Vector2(0f, -60f), new Vector2(440f, 170f), TeamColor, 60f);
            var five = MakeButton("5v5 Button", panel.transform, new Vector2(480f, -60f), new Vector2(440f, 170f), TeamColor, 60f);
            var difficulty = MakeButton("Difficulty Button", panel.transform, new Vector2(0f, -215f), new Vector2(520f, 90f), ButtonColor, 38f);
            var back = MakeButton("Back Button", panel.transform, new Vector2(0f, -345f), new Vector2(380f, 100f), ButtonColor, 50f);
            var hint = Label("Hint", panel.transform, new Vector2(0f, -420f), new Vector2(1500f, 44f), 26f);
            hint.color = new Color(0.85f, 0.9f, 1f);
            foreach (var b in new[] { one, three, five, difficulty })
            {
                var colors = b.colors;
                colors.disabledColor = new Color(0.2f, 0.22f, 0.3f, 0.85f);
                b.colors = colors;
            }

            SetField(controller, "m_ModePanel", panel);
            SetField(controller, "m_ModeTitle", title);
            SetField(controller, "m_Practice", practice);
            SetField(controller, "m_Challenge", challenge);
            SetField(controller, "m_OneVsOne", one);
            SetField(controller, "m_ThreeVsThree", three);
            SetField(controller, "m_FiveVsFive", five);
            SetField(controller, "m_Difficulty", difficulty);
            SetField(controller, "m_ModeBack", back);
            SetField(controller, "m_ModeHint", hint);
            panel.SetActive(false);
        }

        /// <summary>
        /// SETTINGS, opened from the title screen: LANGUAGE (English / 日本語, applies at once and is saved), MUSIC on/off,
        /// AUTO DRIBBLE on/off and BACK. Hidden until the button is pressed.
        /// </summary>
        static void BuildSettingsPanel(Transform canvas, MainMenuController controller)
        {
            var panel = Stretch(new GameObject("Settings Panel", typeof(RectTransform)), canvas);
            var shade = panel.AddComponent<Image>();
            shade.color = new Color(0.02f, 0.03f, 0.09f, 0.94f);
            var frame = panel.AddComponent<Outline>();
            frame.effectColor = new Color(0.4f, 0.75f, 1f, 0.9f);
            frame.effectDistance = new Vector2(8f, -8f);

            var title = Label("Title", panel.transform, new Vector2(0f, 340f), new Vector2(1200f, 110f), 80f);
            title.fontStyle = FontStyles.Bold;
            title.color = new Color(0.5f, 0.85f, 1f);
            title.text = Loc.Get("settings.title", Language.English);

            var language = MakeButton("Language Button", panel.transform, new Vector2(0f, 170f), new Vector2(820f, 120f), HowToColor, 50f);
            var music = MakeButton("Music Button", panel.transform, new Vector2(0f, 20f), new Vector2(820f, 120f), ButtonColor, 50f);
            var dribble = MakeButton("Auto Dribble Button", panel.transform, new Vector2(0f, -130f), new Vector2(820f, 120f), ButtonColor, 50f);
            var back = MakeButton("Back Button", panel.transform, new Vector2(0f, -300f), new Vector2(380f, 100f), PlayColor, 50f);

            SetField(controller, "m_SettingsPanel", panel);
            SetField(controller, "m_SettingsTitle", title);
            SetField(controller, "m_Language", language);
            SetField(controller, "m_Music", music);
            SetField(controller, "m_AutoDribble", dribble);
            SetField(controller, "m_SettingsBack", back);
            panel.SetActive(false);
        }

        /// <summary>
        /// HOW TO PLAY: a panel over the whole title screen (it blocks the buttons under it) with the controls on the
        /// left, scoring and modes on the right, and BACK. Hidden until the button is pressed.
        /// </summary>
        static GameObject BuildHowToPanel(Transform canvas, out Button back, out TextMeshProUGUI title,
            out TextMeshProUGUI controls, out TextMeshProUGUI scoring)
        {
            var panel = Stretch(new GameObject("How To Play Panel", typeof(RectTransform)), canvas);
            var shade = panel.AddComponent<Image>();
            shade.color = new Color(0.02f, 0.03f, 0.09f, 0.96f); // also catches pointer clicks meant for the title buttons
            var frame = panel.AddComponent<Outline>();
            frame.effectColor = new Color(1f, 0.55f, 0.15f, 0.9f);
            frame.effectDistance = new Vector2(8f, -8f);

            title = Label("Title", panel.transform, new Vector2(0f, 375f), new Vector2(1200f, 110f), 84f);
            title.fontStyle = FontStyles.Bold;
            title.color = new Color(1f, 0.6f, 0.15f);
            title.text = Loc.Get("howto.title", Language.English);

            controls = Label("Controls", panel.transform, new Vector2(-395f, 10f), new Vector2(760f, 600f), 34f);
            controls.alignment = TextAlignmentOptions.TopLeft;
            controls.lineSpacing = 8f;
            // Shrinks a little when a language needs more lines, never past the panel.
            controls.enableAutoSizing = true;
            controls.fontSizeMin = 24f;
            controls.fontSizeMax = 34f;
            controls.text = Loc.Get("howto.controls", Language.English);
            scoring = Label("Scoring", panel.transform, new Vector2(395f, 10f), new Vector2(760f, 600f), 34f);
            scoring.alignment = TextAlignmentOptions.TopLeft;
            scoring.lineSpacing = 8f;
            scoring.text = Loc.Get("howto.scoring", Language.English);

            back = MakeButton("Back Button", panel.transform, new Vector2(0f, -360f), new Vector2(420f, 110f), PlayColor, 56f);
            back.GetComponentInChildren<TMP_Text>(true).text = Loc.Get("howto.back", Language.English);
            panel.SetActive(false);
            return panel;
        }

        static GameObject Stretch(GameObject go, Transform parent)
        {
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return go;
        }

        public const string Credit = "Made by Raku Studios in collaboration with WACOM";

        static TextMeshProUGUI Label(string name, Transform parent, Vector2 position, Vector2 size, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 14f;
            text.fontSizeMax = fontSize;
            text.color = Color.white;
            text.richText = true;
            text.raycastTarget = false;
            return text;
        }

        static Button MakeButton(string name, Transform parent, Vector2 position, Vector2 size, Color color, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = Color.white;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = Color.Lerp(color, Color.white, 0.35f);
            colors.pressedColor = Color.Lerp(color, Color.black, 0.3f);
            colors.selectedColor = color;
            colors.fadeDuration = 0.06f;
            button.colors = colors;

            var label = Label("Label", go.transform, Vector2.zero, size - new Vector2(24f, 12f), fontSize);
            label.fontStyle = FontStyles.Bold;
            label.text = name.Replace(" Button", "").ToUpperInvariant();
            return button;
        }
    }
}
