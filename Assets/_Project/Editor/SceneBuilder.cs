using System.IO;
using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.UI;
using BasketArcade.Utilities;
using BasketArcade.XR;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using static BasketArcade.EditorTools.AssetBuilder;
using static BasketArcade.EditorTools.ProjectConfigurator;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Builds the milestone 2 physics test scene: XR rig, floor and walls, a ball rack with pooled balls,
    /// and a backboard + rim test fixture (the full hoop with net and scoring is milestone 3).
    /// The player stands at the origin facing +Z.
    /// </summary>
    public static class SceneBuilder
    {
        // Test fixture dimensions (metres). Arcade-style distance, regulation-like rim.
        public const float RimHeight = 2.40f;
        public const float BoardFrontZ = 3.00f;
        public const float RimTubeRadius = 0.010f;
        public const float RimRingRadius = 0.235f; // to tube centre: 0.45 m inner diameter
        public const float RimToBoardGap = 0.15f;
        public static float RimCentreZ => BoardFrontZ - RimToBoardGap - RimRingRadius;

        public static void BuildTestPhysicsScene()
        {
            EnsureFolder(Path.GetDirectoryName(ProjectPaths.TestPhysicsScene));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildLighting();
            BuildRoom();
            BuildHoopFixture();
            var pool = BuildRack(out var rack);

            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();

            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var simulatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.DeviceSimulatorPrefab);
            if (simulatorPrefab == null)
                Debug.LogWarning("[BasketArcade Setup] XR Device Simulator sample prefab not found; desktop testing will not be available.");
            var bootstrap = new GameObject("Device Simulator Bootstrap (Editor only)").AddComponent<DeviceSimulatorBootstrap>();
            SetField(bootstrap, "m_SimulatorPrefab", simulatorPrefab);

            BuildLauncher(pool);
            BuildDebugDisplay(pool);

            EditorSceneManager.SaveScene(scene, ProjectPaths.TestPhysicsScene);
            Check(File.Exists(ProjectPaths.TestPhysicsScene), "Test physics scene saved");

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ProjectPaths.TestPhysicsScene).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ProjectPaths.TestPhysicsScene, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Log("Test physics scene built and added to Build Settings.");
        }

        internal static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{ProjectPaths.Materials}/{name}.mat");

        internal static GameObject Box(string name, Transform parent, Vector3 localPosition, Vector3 size, string material,
            string physicsMaterial = null, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mat(material);
            var box = go.GetComponent<BoxCollider>();
            if (!collider)
                Object.DestroyImmediate(box);
            else if (physicsMaterial != null)
                box.sharedMaterial = PhysicsMat(physicsMaterial);
            return go;
        }

        internal static void BuildLighting()
        {
            var lightObject = new GameObject("Directional Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(55f, -30f, 0f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.65f);
            RenderSettings.ambientEquatorColor = new Color(0.35f, 0.33f, 0.32f);
            RenderSettings.ambientGroundColor = new Color(0.15f, 0.14f, 0.13f);
        }

        internal static void BuildRoom()
        {
            var room = new GameObject("Room").transform;
            // Thick floor (top at y = 0) so continuous collision has volume to work with.
            Box("Floor", room, new Vector3(0f, -0.25f, 0f), new Vector3(20f, 0.5f, 20f), "M_Floor", "PM_Floor");
            Box("Wall Back", room, new Vector3(0f, 2.5f, 6.1f), new Vector3(10.4f, 5f, 0.2f), "M_Wall", "PM_Floor");
            Box("Wall Behind Player", room, new Vector3(0f, 2.5f, -3.1f), new Vector3(10.4f, 5f, 0.2f), "M_Wall", "PM_Floor");
            Box("Wall Left", room, new Vector3(-5.1f, 2.5f, 1.5f), new Vector3(0.2f, 5f, 9.2f), "M_Wall", "PM_Floor");
            Box("Wall Right", room, new Vector3(5.1f, 2.5f, 1.5f), new Vector3(0.2f, 5f, 9.2f), "M_Wall", "PM_Floor");
            // Distance markers every metre toward the hoop, for judging throws (visual only).
            for (var z = 1; z <= 5; z++)
                Box($"Marker {z} m", room, new Vector3(0f, 0.001f, z), new Vector3(0.6f, 0.002f, 0.03f), "M_FloorMarking", collider: false);
        }

        internal static void BuildHoopFixture()
        {
            var hoop = new GameObject("Hoop Test Fixture").transform;

            // Backboard: 1.2 x 0.9 m, front face at BoardFrontZ, bottom edge 0.1 m below the rim.
            const float boardThickness = 0.04f;
            Box("Backboard", hoop, new Vector3(0f, RimHeight + 0.35f, BoardFrontZ + boardThickness * 0.5f),
                new Vector3(1.2f, 0.9f, boardThickness), "M_Backboard", "PM_Backboard");
            Box("Board Frame", hoop, new Vector3(0f, RimHeight + 0.35f, BoardFrontZ + boardThickness + 0.03f),
                new Vector3(1.26f, 0.96f, 0.06f), "M_MetalDark", "PM_RimSteel");
            Box("Support Arm", hoop, new Vector3(0f, RimHeight + 0.35f, BoardFrontZ + 0.3f), new Vector3(0.12f, 0.12f, 0.5f), "M_MetalDark", "PM_RimSteel");
            Box("Support Pole", hoop, new Vector3(0f, (RimHeight + 0.35f) * 0.5f, BoardFrontZ + 0.6f),
                new Vector3(0.15f, RimHeight + 0.35f, 0.15f), "M_MetalDark", "PM_RimSteel");

            // Rim bracket between the board and the back of the rim.
            var bracketDepth = RimToBoardGap;
            Box("Rim Bracket", hoop, new Vector3(0f, RimHeight - 0.02f, BoardFrontZ - bracketDepth * 0.5f),
                new Vector3(0.16f, 0.03f, bracketDepth), "M_Rim", "PM_RimSteel");

            // Rim: torus visual plus a ring of capsule colliders (exact round tube, thin but CCD-safe against static colliders).
            var rim = new GameObject("Rim");
            rim.transform.SetParent(hoop, false);
            rim.transform.localPosition = new Vector3(0f, RimHeight, RimCentreZ);
            rim.isStatic = true;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ProjectPaths.RimMesh);
            var visual = new GameObject("Rim Visual");
            visual.transform.SetParent(rim.transform, false);
            visual.transform.localScale = Vector3.one * RimRingRadius;
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = Mat("M_Rim");

            const int segments = 24;
            var segmentLength = 2f * Mathf.PI * RimRingRadius / segments;
            for (var i = 0; i < segments; i++)
            {
                var angle = (i + 0.5f) / segments * Mathf.PI * 2f;
                var position = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * RimRingRadius;
                var tangent = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                var segment = new GameObject($"Rim Collider {i:00}");
                segment.isStatic = true;
                segment.transform.SetParent(rim.transform, false);
                segment.transform.localPosition = position;
                segment.transform.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
                var capsule = segment.AddComponent<CapsuleCollider>();
                capsule.direction = 2; // along local Z = tangent
                capsule.radius = RimTubeRadius;
                capsule.height = segmentLength + RimTubeRadius * 2f;
                capsule.sharedMaterial = PhysicsMat("PM_RimSteel");
            }
        }

        internal static BasketballPool BuildRack(out BasketballRack rack)
        {
            var rackRoot = new GameObject("Ball Rack");
            rackRoot.transform.position = new Vector3(0f, 0.85f, 0.5f);
            var t = rackRoot.transform;

            const int slotCount = 5;
            const float spacing = 0.27f;
            var width = spacing * slotCount + 0.1f;

            Box("Tray Base", t, Vector3.zero, new Vector3(width, 0.04f, 0.34f), "M_RackPlastic", "PM_Floor");
            Box("Lip Front", t, new Vector3(0f, 0.05f, -0.17f), new Vector3(width, 0.06f, 0.02f), "M_RackPlastic", "PM_Floor");
            Box("Lip Back", t, new Vector3(0f, 0.07f, 0.17f), new Vector3(width, 0.10f, 0.02f), "M_RackPlastic", "PM_Floor");
            Box("End Left", t, new Vector3(-width * 0.5f, 0.06f, 0f), new Vector3(0.02f, 0.08f, 0.36f), "M_RackPlastic", "PM_Floor");
            Box("End Right", t, new Vector3(width * 0.5f, 0.06f, 0f), new Vector3(0.02f, 0.08f, 0.36f), "M_RackPlastic", "PM_Floor");
            Box("Pedestal", t, new Vector3(0f, -0.435f, 0.02f), new Vector3(0.5f, 0.83f, 0.3f), "M_MetalDark", "PM_Floor");

            var slots = new Transform[slotCount];
            for (var i = 0; i < slotCount; i++)
            {
                var x = (i - (slotCount - 1) * 0.5f) * spacing;
                if (i > 0)
                    Box($"Divider {i}", t, new Vector3(x - spacing * 0.5f, 0.045f, 0f), new Vector3(0.012f, 0.05f, 0.3f), "M_RackPlastic", "PM_Floor");

                var slot = new GameObject($"Slot {i + 1}").transform;
                slot.SetParent(t, false);
                slot.localPosition = new Vector3(x, 0.02f + 0.12f + 0.005f, 0f);
                slots[i] = slot;
            }

            var poolObject = new GameObject("Basketball Pool");
            poolObject.transform.SetParent(t, false);
            var pool = poolObject.AddComponent<BasketballPool>();
            SetField(pool, "m_Prefab", AssetDatabase.LoadAssetAtPath<Basketball.Basketball>(ProjectPaths.BallPrefab));
            SetInt(pool, "m_Size", 8);
            SetField(pool, "m_Container", poolObject.transform);

            rack = rackRoot.AddComponent<BasketballRack>();
            SetField(rack, "m_Pool", pool);
            SetArray(rack, "m_Slots", slots);
            var so = new SerializedObject(rack);
            so.FindProperty("m_PlayBounds").boundsValue = new Bounds(new Vector3(0f, 1.5f, 1f), new Vector3(10f, 6f, 9f));
            so.ApplyModifiedPropertiesWithoutUndo();

            var reset = rackRoot.AddComponent<RackResetInput>();
            SetField(reset, "m_Rack", rack);
            SetField(reset, "m_ResetAction", ActionRef("Player/ResetBalls"));
            return pool;
        }

        static void BuildLauncher(BasketballPool pool)
        {
            var launcher = new GameObject("Throw Test Launcher (keys 1-6, 0 = all)");
            var point = new GameObject("Launch Point").transform;
            point.SetParent(launcher.transform, false);
            point.position = new Vector3(0f, 1.45f, 0.15f);
            point.rotation = Quaternion.identity;
            var component = launcher.AddComponent<ThrowTestLauncher>();
            SetField(component, "m_Pool", pool);
            SetField(component, "m_LaunchPoint", point);
        }

        static void BuildDebugDisplay(BasketballPool pool)
        {
            var go = new GameObject("Throw Debug Display");
            var position = new Vector3(-1.3f, 1.75f, 1.8f);
            go.transform.position = position;
            // TMP reads correctly when its forward points away from the viewer.
            go.transform.rotation = Quaternion.LookRotation(position - new Vector3(0f, 1.6f, 0f), Vector3.up);
            var text = go.AddComponent<TextMeshPro>();
            text.fontSize = 1.2f;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.rectTransform.sizeDelta = new Vector2(1.4f, 0.9f);
            text.color = new Color(0.95f, 0.95f, 1f);
            text.text = "THROW TEST";
            var display = go.AddComponent<ThrowDebugDisplay>();
            SetField(display, "m_Text", text);
            SetField(display, "m_Pool", pool);
        }
    }
}
