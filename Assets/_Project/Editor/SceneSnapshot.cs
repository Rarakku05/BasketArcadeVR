using System;
using System.IO;
using BasketArcade.Basketball;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Renders preview images of the physics test scene from the player's eye position, with balls placed
    /// in the rack slots (in the Editor the pool is empty until Play mode). Used to check the scene visually
    /// on machines without a headset. Batch: -executeMethod BasketArcade.EditorTools.SceneSnapshot.CaptureBatch
    /// </summary>
    public static class SceneSnapshot
    {
        public const string OutputFolder = "Docs/Screenshots";

        [MenuItem("Basket Arcade/Capture Test Scene Snapshots")]
        public static void Capture()
        {
            var scene = EditorSceneManager.OpenScene(ProjectPaths.TestPhysicsScene, OpenSceneMode.Single);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.BallPrefab);
            var temporary = new System.Collections.Generic.List<Object>();
            try
            {
                var rack = Object.FindFirstObjectByType<BasketballRack>();
                foreach (Transform child in rack.transform)
                {
                    if (!child.name.StartsWith("Slot"))
                        continue;
                    temporary.Add(Object.Instantiate(prefab, child.position, Quaternion.Euler(20f, 40f * temporary.Count, 0f)));
                }

                Directory.CreateDirectory(OutputFolder);
                Render(new Vector3(2.6f, 2.2f, -1.5f), new Vector3(0f, 1.4f, 1.6f), 60f, "02_overview.png", temporary);
                Render(new Vector3(0.25f, 1.25f, 0.05f), new Vector3(0f, 0.95f, 0.5f), 70f, "03_rack_closeup.png", temporary);
                Render(new Vector3(0f, 1.6f, -0.35f), new Vector3(0f, 2.0f, 2.6f), 75f, "01_player_view.png", temporary);
                Debug.Log($"[BasketArcade] Snapshots written to {Path.GetFullPath(OutputFolder)}");
            }
            finally
            {
                foreach (var obj in temporary)
                    if (obj != null) Object.DestroyImmediate(obj);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single); // discard temporary objects
            }
        }

        static void Render(Vector3 from, Vector3 lookAt, float fov, string file, System.Collections.Generic.List<Object> temporary)
        {
            var go = new GameObject("Snapshot Camera");
            temporary.Add(go);
            go.transform.position = from;
            go.transform.LookAt(lookAt);
            var camera = go.AddComponent<Camera>();
            camera.fieldOfView = fov;
            camera.nearClipPlane = 0.01f;
            camera.allowMSAA = true;

            const int width = 1600, height = 900;
            var target = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { msaaSamples = 4, sRGB = true });
            camera.targetTexture = target;
            camera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);

            File.WriteAllBytes(Path.Combine(OutputFolder, file), image.EncodeToPNG());
            Object.DestroyImmediate(image);
        }

        public static void CaptureBatch()
        {
            try
            {
                Capture();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[BasketArcade] Snapshot failed: {exception}");
                EditorApplication.Exit(1);
            }
        }
    }
}
