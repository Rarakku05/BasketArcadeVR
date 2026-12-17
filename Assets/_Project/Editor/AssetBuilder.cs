using System;
using System.IO;
using System.Linq;
using BasketArcade.Basketball;
using BasketArcade.XR;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using static BasketArcade.EditorTools.ProjectConfigurator;
using Object = UnityEngine.Object;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Creates the milestone 1-2 assets: settings assets, textures, materials, physics materials,
    /// the basketball prefab and the XR rig prefab. Existing assets are updated in place, never duplicated.
    /// </summary>
    public static class AssetBuilder
    {
        public static void BuildAll()
        {
            var physics = CreateOrLoad(ProjectPaths.BallPhysicsSettings, () => ScriptableObject.CreateInstance<BasketballPhysicsSettings>());
            var throwSettings = CreateOrLoad(ProjectPaths.BallThrowSettings, () => ScriptableObject.CreateInstance<BasketballThrowSettings>());
            BuildTextures();
            BuildMaterials();
            BuildPhysicsMaterials(physics);
            BuildRimMesh();
            BuildBasketballPrefab(physics, throwSettings);
            BuildRigPrefab(throwSettings);
            AssetDatabase.SaveAssets();
        }

        // ---------- Generic helpers ----------

        internal static T CreateOrLoad<T>(string path, Func<T> create) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
                return existing;
            EnsureFolder(Path.GetDirectoryName(path));
            var asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        internal static void SetField(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            if (property == null)
                throw new InvalidOperationException($"{target.GetType().Name} has no serialized field '{field}'.");
            property.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field);
            if (property == null || !property.isArray)
                throw new InvalidOperationException($"{target.GetType().Name} has no serialized array '{field}'.");
            property.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field) ?? throw new InvalidOperationException($"No field '{field}' on {target.GetType().Name}");
            property.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(field) ?? throw new InvalidOperationException($"No field '{field}' on {target.GetType().Name}");
            property.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static InputActionReference ActionRef(string mapAndAction)
        {
            var reference = AssetDatabase.LoadAllAssetsAtPath(ProjectPaths.InputActions)
                .OfType<InputActionReference>()
                .FirstOrDefault(r => r.action != null && $"{r.action.actionMap.name}/{r.action.name}" == mapAndAction);
            if (reference == null)
                throw new InvalidOperationException($"Input action '{mapAndAction}' not found in {ProjectPaths.InputActions}.");
            return reference;
        }

        // ---------- Textures ----------

        static void BuildTextures()
        {
            EnsureFolder(ProjectPaths.Textures);
            WriteTexture("Basketball_Albedo", 1024, 512, BasketballPixel);
            WriteTexture("Floor_Grid", 512, 512, FloorPixel);
            WriteTexture("Backboard_Albedo", 512, 384, BackboardPixel);
        }

        static void WriteTexture(string name, int width, int height, Func<float, float, Color> pixel)
        {
            var path = $"{ProjectPaths.Textures}/{name}.png";
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                pixels[y * width + x] = pixel((x + 0.5f) / width, (y + 0.5f) / height);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
        }

        static float Line(float distance, float halfWidth) => Mathf.Clamp01(1f - Mathf.Abs(distance) / halfWidth);

        /// <summary>Equirectangular basketball: pebbled orange with black seams (two great circles plus two curved seams).</summary>
        static Color BasketballPixel(float u, float v)
        {
            var orange = new Color(0.86f, 0.36f, 0.09f);
            var pebble = Mathf.PerlinNoise(u * 180f, v * 90f) * 0.12f - 0.06f;
            var baseColor = orange * (1f + pebble);

            var longitude = u * 2f * Mathf.PI;
            var latitude = (v - 0.5f) * Mathf.PI;
            const float seam = 0.012f;

            var d = Mathf.Min(Mathf.Abs(Mathf.Repeat(u + 0.25f, 0.5f) - 0.25f), 1f); // meridians at u = 0 and 0.5
            var seams = Line(d, seam * 0.5f);
            seams = Mathf.Max(seams, Line(v - 0.5f, seam));                       // equator
            var curve = 0.5f + 0.28f * Mathf.Cos(longitude * 2f) * Mathf.Cos(latitude); // curved seams
            seams = Mathf.Max(seams, Line(Mathf.Abs(u - 0.25f) < 0.25f ? v - curve : 1f, seam));
            seams = Mathf.Max(seams, Line(Mathf.Abs(u - 0.75f) < 0.25f ? v - (1f - curve) : 1f, seam));

            return Color.Lerp(baseColor, new Color(0.05f, 0.04f, 0.03f), seams);
        }

        /// <summary>Dark floor with a line every 0.5 m (the floor is 20 m and the texture tiles 40 times).</summary>
        static Color FloorPixel(float u, float v)
        {
            var baseColor = new Color(0.18f, 0.19f, 0.22f) * (0.95f + Mathf.PerlinNoise(u * 30f, v * 30f) * 0.1f);
            var line = Mathf.Max(Line(Mathf.Min(u, 1f - u), 0.012f), Line(Mathf.Min(v, 1f - v), 0.012f));
            return Color.Lerp(baseColor, new Color(0.45f, 0.47f, 0.52f), line);
        }

        /// <summary>White board with an orange border and the classic shooter's square above the rim.</summary>
        static Color BackboardPixel(float u, float v)
        {
            var white = new Color(0.93f, 0.94f, 0.95f);
            var accent = new Color(0.95f, 0.35f, 0.05f);
            var border = Mathf.Min(Mathf.Min(u, 1f - u) * 1.333f, Mathf.Min(v, 1f - v)) < 0.035f;
            var inSquareX = Mathf.Abs(u - 0.5f) < 0.2f;
            var inSquareY = v > 0.12f && v < 0.48f;
            var squareEdge = inSquareX && inSquareY &&
                             (Mathf.Abs(u - 0.5f) > 0.18f || v < 0.14f || v > 0.46f);
            return border || squareEdge ? accent : white;
        }

        // ---------- Materials ----------

        static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{ProjectPaths.Materials}/{name}.mat");

        static void BuildMaterials()
        {
            EnsureFolder(ProjectPaths.Materials);
            var tex = new Func<string, Texture2D>(n => AssetDatabase.LoadAssetAtPath<Texture2D>($"{ProjectPaths.Textures}/{n}.png"));

            LitMaterial("M_Basketball", Color.white, tex("Basketball_Albedo"), 0f, 0.35f);
            LitMaterial("M_Floor", Color.white, tex("Floor_Grid"), 0f, 0.55f, new Vector2(40f, 40f));
            LitMaterial("M_Wall", new Color(0.12f, 0.12f, 0.16f), null, 0f, 0.2f);
            LitMaterial("M_Backboard", Color.white, tex("Backboard_Albedo"), 0f, 0.8f);
            LitMaterial("M_Rim", new Color(0.95f, 0.30f, 0.05f), null, 0.85f, 0.55f);
            LitMaterial("M_MetalDark", new Color(0.22f, 0.23f, 0.26f), null, 0.8f, 0.45f);
            LitMaterial("M_RackPlastic", new Color(0.10f, 0.45f, 0.85f), null, 0f, 0.6f);
            LitMaterial("M_Controller", new Color(0.08f, 0.08f, 0.09f), null, 0.1f, 0.5f);
            LitMaterial("M_HandLeft", new Color(0.15f, 0.55f, 1.0f), null, 0f, 0.6f, null, new Color(0.05f, 0.25f, 0.6f));
            LitMaterial("M_HandRight", new Color(1.0f, 0.30f, 0.25f), null, 0f, 0.6f, null, new Color(0.6f, 0.1f, 0.08f));
            LitMaterial("M_FloorMarking", new Color(1f, 0.85f, 0.1f), null, 0f, 0.4f);
        }

        static void LitMaterial(string name, Color color, Texture2D texture, float metallic, float smoothness,
            Vector2? tiling = null, Color? emission = null)
        {
            var path = $"{ProjectPaths.Materials}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader not found. Is URP installed and active?");

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(material);
        }

        // ---------- Physics materials ----------

        static void BuildPhysicsMaterials(BasketballPhysicsSettings ball)
        {
            EnsureFolder(ProjectPaths.PhysicsMaterials);
            // Editor-time copy of the ball surface so the prefab looks right in the Inspector.
            // At runtime the Basketball component applies the values from BasketballPhysicsSettings.
            PhysicsMat("PM_Basketball", ball.bounciness, ball.dynamicFriction, ball.staticFriction, ball.bounceCombine, ball.frictionCombine);
            // Surfaces: the ball's own bounciness wins (Maximum), these set friction and allow per-surface tuning later.
            PhysicsMat("PM_Floor", 0.0f, 0.6f, 0.7f, PhysicsMaterialCombine.Average, PhysicsMaterialCombine.Average);
            // Rim bounce can't be lowered here: the ball's Maximum bounce combine always wins. Quick Play's
            // HoopScoreDetector removes a third of the rebound speed after rim hits instead.
            PhysicsMat("PM_RimSteel", 0.0f, 0.35f, 0.4f, PhysicsMaterialCombine.Average, PhysicsMaterialCombine.Average);
            PhysicsMat("PM_Backboard", 0.0f, 0.3f, 0.35f, PhysicsMaterialCombine.Average, PhysicsMaterialCombine.Average);
        }

        static void PhysicsMat(string name, float bounce, float dynamicFriction, float staticFriction,
            PhysicsMaterialCombine bounceCombine, PhysicsMaterialCombine frictionCombine)
        {
            var path = $"{ProjectPaths.PhysicsMaterials}/{name}.asset";
            var material = CreateOrLoad(path, () => new PhysicsMaterial(name));
            material.bounciness = bounce;
            material.dynamicFriction = dynamicFriction;
            material.staticFriction = staticFriction;
            material.bounceCombine = bounceCombine;
            material.frictionCombine = frictionCombine;
            EditorUtility.SetDirty(material);
        }

        public static PhysicsMaterial PhysicsMat(string name) =>
            AssetDatabase.LoadAssetAtPath<PhysicsMaterial>($"{ProjectPaths.PhysicsMaterials}/{name}.asset");

        // ---------- Rim mesh ----------

        static void BuildRimMesh()
        {
            EnsureFolder(Path.GetDirectoryName(ProjectPaths.RimMesh));
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ProjectPaths.RimMesh);
            if (mesh == null)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, ProjectPaths.RimMesh);
            }

            // Unit torus: ring radius 1, tube radius given relative to the ring. Scaled per hoop.
            FillTorus(mesh, 1f, 0.01f / 0.235f, 64, 12);
            EditorUtility.SetDirty(mesh);
        }

        public static void FillTorus(Mesh mesh, float ringRadius, float tubeRadius, int ringSegments, int tubeSegments)
        {
            var vertices = new Vector3[(ringSegments + 1) * (tubeSegments + 1)];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[ringSegments * tubeSegments * 6];

            for (var i = 0; i <= ringSegments; i++)
            {
                var a = (float)i / ringSegments * Mathf.PI * 2f;
                var ringCentre = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ringRadius;
                for (var j = 0; j <= tubeSegments; j++)
                {
                    var b = (float)j / tubeSegments * Mathf.PI * 2f;
                    var normal = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b));
                    var index = i * (tubeSegments + 1) + j;
                    vertices[index] = ringCentre + normal * tubeRadius;
                    normals[index] = normal;
                    uvs[index] = new Vector2((float)i / ringSegments, (float)j / tubeSegments);
                }
            }

            var t = 0;
            for (var i = 0; i < ringSegments; i++)
            for (var j = 0; j < tubeSegments; j++)
            {
                var a = i * (tubeSegments + 1) + j;
                var b = a + tubeSegments + 1;
                triangles[t++] = a; triangles[t++] = a + 1; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = a + 1; triangles[t++] = b + 1;
            }

            mesh.Clear();
            mesh.name = "RimTorus";
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        // ---------- Basketball prefab ----------

        static void BuildBasketballPrefab(BasketballPhysicsSettings physics, BasketballThrowSettings throwSettings)
        {
            EnsureFolder(Path.GetDirectoryName(ProjectPaths.BallPrefab));

            var root = new GameObject("Basketball");
            try
            {
                var body = root.AddComponent<Rigidbody>();
                var sphere = root.AddComponent<SphereCollider>();
                var ball = root.AddComponent<Basketball.Basketball>();
                SetField(ball, "m_PhysicsSettings", physics);

                // Same values the component applies at runtime, written here so the prefab is correct in the Inspector.
                body.mass = physics.mass;
                body.linearDamping = physics.linearDamping;
                body.angularDamping = physics.angularDamping;
                body.useGravity = true;
                body.isKinematic = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                sphere.radius = physics.Radius;
                sphere.contactOffset = physics.contactOffset;
                sphere.sharedMaterial = PhysicsMat("PM_Basketball");

                var grab = root.AddComponent<BasketballGrabInteractable>();
                SetField(grab, "m_ThrowSettings", throwSettings);
                grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
                grab.throwOnDetach = false;
                grab.useDynamicAttach = true;
                grab.matchAttachPosition = true;
                grab.matchAttachRotation = true;
                grab.snapToColliderVolume = true;
                grab.attachEaseInTime = 0f;
                grab.smoothPosition = false;
                grab.smoothRotation = false;
                grab.retainTransformParent = true;

                var visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                visual.name = "Visual";
                Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(root.transform, false);
                visual.transform.localScale = Vector3.one * physics.diameter;
                visual.GetComponent<MeshRenderer>().sharedMaterial = Mat("M_Basketball");

                PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.BallPrefab, out var success);
                Check(success, "Basketball prefab saved");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // ---------- XR rig prefab ----------

        static void BuildRigPrefab(BasketballThrowSettings throwSettings)
        {
            EnsureFolder(Path.GetDirectoryName(ProjectPaths.RigPrefab));
            AssetDatabase.ImportAsset(ProjectPaths.InputActions, ImportAssetOptions.ForceUpdate);
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ProjectPaths.InputActions);
            if (actions == null)
                throw new InvalidOperationException("Input action asset failed to import.");

            var root = new GameObject("XR Rig (Basket Arcade)");
            try
            {
                var offset = new GameObject("Camera Offset");
                offset.transform.SetParent(root.transform, false);

                // Head
                var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
                cameraObject.transform.SetParent(offset.transform, false);
                cameraObject.transform.localPosition = new Vector3(0f, 1.6f, 0f); // editor preview height; tracking overrides it
                var camera = cameraObject.AddComponent<Camera>();
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 200f;
                camera.clearFlags = CameraClearFlags.Skybox;
                cameraObject.AddComponent<AudioListener>();
                AddPoseDriver(cameraObject, "Head");

                var origin = root.AddComponent<XROrigin>();
                origin.Origin = root;
                origin.CameraFloorOffsetObject = offset;
                origin.Camera = camera;
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                origin.CameraYOffset = 1.6f;

                var manager = root.AddComponent<InputActionManager>();
                manager.actionAssets = new System.Collections.Generic.List<InputActionAsset> { actions };

                BuildHand(offset.transform, "Left", Mat("M_HandLeft"));
                BuildHand(offset.transform, "Right", Mat("M_HandRight"));

                var calibrator = root.AddComponent<PlayerHeightCalibrator>();
                SetField(calibrator, "m_Origin", origin);
                SetField(calibrator, "m_CalibrateAction", ActionRef("Player/CalibrateHeight"));
                SetField(calibrator, "m_ToggleSeatedAction", ActionRef("Player/ToggleSeated"));

                var sensitivity = root.AddComponent<ThrowSensitivityInput>();
                SetField(sensitivity, "m_AxisAction", ActionRef("Player/ThrowSensitivity"));
                SetField(sensitivity, "m_ThrowSettings", throwSettings);

                AddLocomotion(root, origin);

                PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.RigPrefab, out var success);
                Check(success, "XR rig prefab saved");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static void AddPoseDriver(GameObject target, string map)
        {
            var driver = target.AddComponent<TrackedPoseDriver>();
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            driver.positionInput = new InputActionProperty(ActionRef($"{map}/Position"));
            driver.rotationInput = new InputActionProperty(ActionRef($"{map}/Rotation"));
            driver.trackingStateInput = new InputActionProperty(ActionRef($"{map}/TrackingState"));
        }

        static void BuildHand(Transform parent, string side, Material accent)
        {
            var map = side + "Hand";
            var controller = new GameObject($"{side} Controller");
            controller.transform.SetParent(parent, false);
            controller.transform.localPosition = new Vector3(side == "Left" ? -0.2f : 0.2f, 1.1f, 0.3f); // editor preview pose
            AddPoseDriver(controller, map);

            var haptics = controller.AddComponent<HapticImpulsePlayer>();
            haptics.hapticOutput.inputSourceMode = XRInputHapticImpulseProvider.InputSourceMode.InputActionReference;
            haptics.hapticOutput.inputActionReference = ActionRef($"{map}/Haptic");

            // Direct (grab) interactor. Sphere overlap detection is more reliable than trigger events for fast hands.
            var interactorObject = new GameObject($"{side} Direct Interactor");
            interactorObject.transform.SetParent(controller.transform, false);
            interactorObject.transform.localPosition = new Vector3(0f, -0.01f, 0.03f);
            var trigger = interactorObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = GrabRadius; // generous so grabbing and catching don't need precise aim
            var interactor = interactorObject.AddComponent<XRDirectInteractor>();
            interactor.improveAccuracyWithSphereCollider = true;
            interactor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.InputActionReference;
            interactor.selectInput.inputActionReferencePerformed = ActionRef($"{map}/Select");
            interactor.selectInput.inputActionReferenceValue = ActionRef($"{map}/SelectValue");
            interactor.handedness = side == "Left" ? InteractorHandedness.Left : InteractorHandedness.Right;

            // Simple controller model so the player can see both hands. Visual only: no colliders.
            var model = new GameObject("Model");
            model.transform.SetParent(controller.transform, false);
            Primitive(PrimitiveType.Capsule, "Grip", model.transform, new Vector3(0f, -0.03f, -0.01f),
                Quaternion.Euler(-20f, 0f, 0f), new Vector3(0.035f, 0.055f, 0.035f), Mat("M_Controller"));
            Primitive(PrimitiveType.Cylinder, "Ring", model.transform, new Vector3(0f, 0.02f, 0.025f),
                Quaternion.Euler(50f, 0f, 0f), new Vector3(0.085f, 0.004f, 0.085f), accent);
            Primitive(PrimitiveType.Sphere, "Grab Point", model.transform, interactorObject.transform.localPosition,
                Quaternion.identity, Vector3.one * 0.02f, accent);
        }

        public const float GrabRadius = 0.13f;

        /// <summary>
        /// Sets the grab sphere radius on the existing rig prefab without rebuilding it (keeps every other setting
        /// and object id, so scenes that use the rig stay intact). Returns true if anything changed.
        /// </summary>
        public static bool UpdateRigGrabRadius()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab) == null)
                return false;
            var root = PrefabUtility.LoadPrefabContents(ProjectPaths.RigPrefab);
            try
            {
                var changed = false;
                foreach (var interactor in root.GetComponentsInChildren<XRDirectInteractor>(true))
                {
                    var sphere = interactor.GetComponent<SphereCollider>();
                    if (sphere != null && !Mathf.Approximately(sphere.radius, GrabRadius))
                    {
                        sphere.radius = GrabRadius;
                        changed = true;
                    }
                }
                if (changed)
                    PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.RigPrefab);
                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void AddLocomotion(GameObject root, XROrigin origin)
        {
            var locomotion = root.GetComponent<StickLocomotion>();
            if (locomotion == null)
                locomotion = root.AddComponent<StickLocomotion>();
            SetField(locomotion, "m_Origin", origin);
        }

        /// <summary>
        /// Adds left-stick walking and right-stick snap turn to the existing rig prefab without rebuilding it
        /// (keeps every other setting and object id). Returns true if the prefab changed.
        /// </summary>
        public static bool EnsureRigLocomotion()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab) == null)
                return false;
            var root = PrefabUtility.LoadPrefabContents(ProjectPaths.RigPrefab);
            try
            {
                var existing = root.GetComponent<StickLocomotion>();
                var origin = root.GetComponent<XROrigin>();
                if (existing != null && new SerializedObject(existing).FindProperty("m_Origin").objectReferenceValue == origin)
                    return false;
                AddLocomotion(root, origin);
                PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.RigPrefab);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Quaternion rotation,
            Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
