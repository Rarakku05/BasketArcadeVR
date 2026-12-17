using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BasketArcade.Basketball;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Renders preview images of the Quick Play court (from the player start) and the main menu (from the title-screen
    /// spot) to Logs/Snapshots, for checking the scenes without a headset.
    /// Batch: -executeMethod BasketArcade.EditorTools.ArenaSnapshot.CaptureBatch
    /// </summary>
    public static class ArenaSnapshot
    {
        public const string OutputFolder = "Logs/Snapshots";

        [MenuItem("Basket Arcade/Quick Play/Capture Arena Snapshots", priority = 30)]
        public static void Capture()
        {
            Directory.CreateDirectory(OutputFolder);
            CaptureQuickPlay();
            CaptureMenu();
            Debug.Log($"[BasketArcade] Arena snapshots written to {Path.GetFullPath(OutputFolder)}");
        }

        static void CaptureQuickPlay()
        {
            var scene = EditorSceneManager.OpenScene(QuickPlaySceneBuilder.ScenePath, OpenSceneMode.Single);
            var temporary = new List<Object>();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.BallPrefab);
                var rack = Object.FindFirstObjectByType<BasketballRack>();
                if (rack != null)
                {
                    foreach (Transform child in rack.transform)
                    {
                        if (child.name.StartsWith("Slot"))
                            temporary.Add(Object.Instantiate(prefab, child.position, Quaternion.Euler(20f, 40f * temporary.Count, 0f)));
                    }
                }
                var rig = GameObject.Find("XR Rig (Basket Arcade)");
                var start = rig != null ? rig.transform.position : Vector3.zero;
                var forward = rig != null ? rig.transform.forward : Vector3.forward;
                HideFade(temporary);
                var rim = Object.FindObjectsByType<Hoop.HoopScoreDetector>(FindObjectsSortMode.None)
                    .OrderByDescending(d => Vector3.Dot(d.transform.position, forward)).First().transform.position;

                Render(start + Vector3.up * 1.6f, rim + Vector3.up * 0.4f, 80f, "01_player_start_view.png", temporary);
                Render(start + Vector3.up * 1.6f - forward * 0.2f + Vector3.right * 0.1f, start + new Vector3(0.6f, 0.9f, 0.3f), 75f, "02_rack_in_reach.png", temporary);
                Render(new Vector3(9f, 7f, -6f), new Vector3(0f, 3f, 4f), 75f, "03_court_overview.png", temporary);
                Render(rim + new Vector3(1.4f, 0.6f, -2.2f), rim + Vector3.down * 0.2f, 55f, "04_main_hoop_closeup.png", temporary);
                Render(start + Vector3.up * 1.6f, new Vector3(0f, 10.5f, 0f), 80f, "05_hanging_scoreboard.png", temporary);

                // The arena screens are filled in at runtime: show a mid-challenge state for the pictures.
                var presentation = Object.FindFirstObjectByType<Game.ArenaPresentation>();
                if (presentation != null)
                {
                    var so = new SerializedObject(presentation);
                    var jumbo = so.FindProperty("m_JumboTexts");
                    for (var i = 0; i < jumbo.arraySize; i++)
                    {
                        var text = (TMPro.TMP_Text)jumbo.GetArrayElementAtIndex(i).objectReferenceValue;
                        text.text = i % 2 == 0
                            ? "<size=85%><color=#FFD54A>" + Game.GameClock.Format(42.3f) + "</color></size>\n<size=200%><b>37</b></size>\n" +
                              "<size=60%>BEST 52   <color=#FF7A3A>x2 STREAK 4</color>   MADE 14/19</size>"
                            : "<size=210%><b><color=#FFBF40>3 POINTER!</color></b></size>\n<size=90%>SCORE 37</size>";
                        text.ForceMeshUpdate();
                    }
                    var clocks = so.FindProperty("m_ShotClockTexts");
                    for (var i = 0; i < clocks.arraySize; i++)
                    {
                        var text = (TMPro.TMP_Text)clocks.GetArrayElementAtIndex(i).objectReferenceValue;
                        text.text = "14";
                        text.ForceMeshUpdate();
                    }
                    Render(start + Vector3.up * 1.6f, new Vector3(0f, 10.5f, 0f), 80f, "06_jumbotron_live.png", temporary);
                    Render(start + Vector3.up * 1.7f, new Vector3(0f, 9.5f, -3f), 60f, "07_jumbotron_flash_side.png", temporary);
                    Render(rim + new Vector3(0f, 0.5f, -3.2f), rim + Vector3.up * 1.6f, 50f, "08_shot_clock.png", temporary);
                }
            }
            finally
            {
                foreach (var obj in temporary)
                    if (obj != null) Object.DestroyImmediate(obj);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            }
        }

        static void CaptureMenu()
        {
            var scene = EditorSceneManager.OpenScene(MainMenuSceneBuilder.ScenePath, OpenSceneMode.Single);
            var temporary = new List<Object>();
            try
            {
                var rig = GameObject.Find("XR Rig (Basket Arcade)");
                HideFade(temporary);
                var eye = rig.transform.position + Vector3.up * 1.6f;
                var canvas = Object.FindFirstObjectByType<Canvas>();
                // Labels are filled in at runtime; write the English ones for the picture.
                foreach (var button in canvas.GetComponentsInChildren<Button>(true))
                {
                    var label = button.GetComponentInChildren<TMPro.TMP_Text>(true);
                    if (label != null)
                        label.text = button.name.Replace(" Button", "").Replace("Challenge", "60s Challenge").ToUpperInvariant();
                }
                Canvas.ForceUpdateCanvases();
                Render(eye, canvas.transform.position, 90f, "10_title_screen.png", temporary);
                Render(eye + rig.transform.forward * 1.2f + Vector3.up * 0.3f, eye + rig.transform.forward * 12f + Vector3.down * 9f, 80f, "11_title_screen_court_view.png", temporary);
                Render(eye - rig.transform.forward * 3.5f + Vector3.up * 0.8f, canvas.transform.position, 75f, "12_title_screen_behind.png", temporary);
            }
            finally
            {
                foreach (var obj in temporary)
                    if (obj != null) Object.DestroyImmediate(obj);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            }
        }

        /// <summary>The fade sphere starts black; hide it for the pictures.</summary>
        static void HideFade(List<Object> temporary)
        {
            var fade = Object.FindFirstObjectByType<UI.ScreenFade>();
            if (fade != null)
                fade.GetComponent<Renderer>().enabled = false;
        }

        static void Render(Vector3 from, Vector3 lookAt, float fov, string file, List<Object> temporary)
        {
            var go = new GameObject("Snapshot Camera");
            temporary.Add(go);
            go.transform.position = from;
            go.transform.LookAt(lookAt);
            var camera = go.AddComponent<Camera>();
            camera.fieldOfView = fov;
            camera.nearClipPlane = 0.02f;
            camera.farClipPlane = 200f;
            camera.allowMSAA = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.05f, 0.05f, 0.08f);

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
                Debug.LogError($"[BasketArcade] Arena snapshot failed: {exception}");
                EditorApplication.Exit(1);
            }
        }
    }
}
