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
                Render(start + Vector3.up * 1.6f, start + new Vector3(0f, 1.1f, 1.5f), 80f, "09_first_launch_tips.png", temporary);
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
                CaptureBotsAndResults(start, rim, temporary);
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
                var menuController = Object.FindFirstObjectByType<UI.MainMenuController>();
                var canvas = menuController.GetComponent<Canvas>();
                // Labels are filled in at runtime; write the English ones for the picture.
                if (menuController != null)
                    menuController.Refresh();
                Canvas.ForceUpdateCanvases();
                Render(eye, canvas.transform.position, 90f, "10_title_screen.png", temporary);
                Render(eye + rig.transform.forward * 1.2f + Vector3.up * 0.3f, eye + rig.transform.forward * 12f + Vector3.down * 9f, 80f, "11_title_screen_court_view.png", temporary);
                Render(eye - rig.transform.forward * 3.5f + Vector3.up * 0.8f, canvas.transform.position, 75f, "12_title_screen_behind.png", temporary);

                var howTo = canvas.transform.Find("How To Play Panel");
                if (howTo != null)
                {
                    howTo.gameObject.SetActive(true);
                    Canvas.ForceUpdateCanvases();
                    Render(eye, canvas.transform.position, 90f, "13_how_to_play.png", temporary);
                    howTo.gameObject.SetActive(false);
                }
                var modes = canvas.transform.Find("Mode Select Panel");
                if (modes != null)
                {
                    var controller = canvas.GetComponent<UI.MainMenuController>();
                    modes.gameObject.SetActive(true);
                    if (controller != null)
                        controller.Refresh();
                    Canvas.ForceUpdateCanvases();
                    Render(eye, canvas.transform.position, 90f, "14_mode_select.png", temporary);
                    modes.gameObject.SetActive(false);
                }
                var settings = canvas.transform.Find("Settings Panel");
                if (settings != null)
                {
                    settings.gameObject.SetActive(true);
                    menuController?.Refresh();
                    Canvas.ForceUpdateCanvases();
                    Render(eye, canvas.transform.position, 90f, "15_settings.png", temporary);
                    settings.gameObject.SetActive(false);
                }

                // The leaderboard on the right, with sample scores (kept in memory only, never saved).
                var board = Object.FindFirstObjectByType<UI.LeaderboardPanel>();
                var store = Ranking.Leaderboards.Store;
                if (board != null)
                {
                    Ranking.Leaderboards.Store = SampleBoards();
                    var between = Vector3.Lerp(canvas.transform.position, board.transform.position, 0.62f);
                    board.Show(Ranking.Board.ThreeVsThree);
                    Canvas.ForceUpdateCanvases();
                    Render(eye, between, 100f, "24_title_leaderboard.png", temporary);
                    board.Show(Ranking.Board.Challenge);
                    Canvas.ForceUpdateCanvases();
                    Render(eye, board.transform.position, 70f, "25_leaderboard_challenge.png", temporary);
                }

                // The same screens in Japanese (the language is put back afterwards).
                var language = UI.Loc.Current;
                try
                {
                    UI.Loc.Set(UI.Language.Japanese);
                    menuController?.Refresh();
                    Canvas.ForceUpdateCanvases();
                    Render(eye, canvas.transform.position, 90f, "16_title_screen_ja.png", temporary);
                    foreach (var (panelName, file) in new[] { ("Mode Select Panel", "17_mode_select_ja.png"), ("Settings Panel", "18_settings_ja.png"), ("How To Play Panel", "19_how_to_play_ja.png") })
                    {
                        var panel = canvas.transform.Find(panelName);
                        if (panel == null)
                            continue;
                        panel.gameObject.SetActive(true);
                        menuController?.Refresh();
                        Canvas.ForceUpdateCanvases();
                        Render(eye, canvas.transform.position, 90f, file, temporary);
                        panel.gameObject.SetActive(false);
                    }
                    if (board != null)
                    {
                        board.Show(Ranking.Board.ThreeVsThree);
                        Canvas.ForceUpdateCanvases();
                        Render(eye, Vector3.Lerp(canvas.transform.position, board.transform.position, 0.62f), 100f, "26_title_leaderboard_ja.png", temporary);
                    }
                }
                finally
                {
                    UI.Loc.Set(language);
                    menuController?.Refresh();
                    Ranking.Leaderboards.Store = store;
                }
            }
            finally
            {
                foreach (var obj in temporary)
                    if (obj != null) Object.DestroyImmediate(obj);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            }
        }

        /// <summary>The fade sphere starts black; hide it for the pictures.</summary>
        /// <summary>Sample boards for the pictures (in memory only).</summary>
        static Ranking.ILeaderboardStore SampleBoards()
        {
            var store = new Ranking.MemoryLeaderboardStore();
            var previous = Ranking.Leaderboards.Store;
            Ranking.Leaderboards.Store = store;
            var now = DateTime.Now.Ticks;
            var names = new[] { "Ace", "たけし", "Raku", "", "ユウキ", "Kenta", "さくら", "WACOM", "", "Mio" };
            for (var i = 0; i < names.Length; i++)
            {
                Ranking.Leaderboards.Submit(Ranking.Board.Challenge, new Ranking.LeaderboardEntry { name = names[i], score = 64 - i * 5, ticks = now - i * TimeSpan.TicksPerDay });
                Ranking.Leaderboards.Submit(Ranking.Board.ThreeVsThree, new Ranking.LeaderboardEntry
                {
                    name = names[i], score = 30 - i, opponent = 14 + i * 2, win = i < 7, difficulty = i % 3, ticks = now - i * TimeSpan.TicksPerDay,
                });
            }
            Ranking.Leaderboards.Store = previous;
            return store;
        }

        /// <summary>A 3v3 line-up of the bots, a close-up of one, and the results panel (match and challenge, EN and JA).</summary>
        static void CaptureBotsAndResults(Vector3 start, Vector3 rim, List<Object> temporary)
        {
            var botMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_Bot.mat");
            var root = new GameObject("Snapshot Bots");
            temporary.Add(root);
            var home = new Color(0.95f, 0.45f, 0.1f);
            var away = new Color(0.2f, 0.5f, 0.95f);
            var spots = new[]
            {
                (Match.Team.Home, new Vector3(-2.2f, 0f, 5.5f)), (Match.Team.Home, new Vector3(2.4f, 0f, 6.2f)), (Match.Team.Home, new Vector3(0.2f, 0f, 8.8f)),
                (Match.Team.Away, new Vector3(-1.6f, 0f, 7.2f)), (Match.Team.Away, new Vector3(1.6f, 0f, 7.8f)), (Match.Team.Away, new Vector3(0.1f, 0f, 10.4f)),
            };
            for (var i = 0; i < spots.Length; i++)
            {
                var (team, at) = spots[i];
                var stats = new Match.PlayerStats { name = $"#{i + 2}", team = team };
                var bot = Match.MatchBot.Create(root.transform, team, i * 3 + 2, stats, team == Match.Team.Home ? home : away, botMaterial);
                bot.transform.position = at;
                bot.transform.rotation = Quaternion.LookRotation(team == Match.Team.Home ? Vector3.forward : Vector3.back);
            }
            Render(new Vector3(6.5f, 3.2f, 1.5f), new Vector3(0f, 1f, 7.5f), 60f, "20_bots_3v3.png", temporary);
            Render(new Vector3(-0.6f, 1.6f, 3.1f), new Vector3(-2.2f, 1.1f, 5.5f), 45f, "21_bot_closeup.png", temporary);
            Object.DestroyImmediate(root);
            temporary.Remove(root);

            var panel = Object.FindFirstObjectByType<UI.ResultsPanel>();
            if (panel == null)
                return;
            var eye = new GameObject("Snapshot Eye").transform;
            temporary.Add(eye.gameObject);
            eye.position = start + Vector3.up * 1.6f;
            eye.rotation = Quaternion.LookRotation(Vector3.forward);
            var players = new List<Match.PlayerStats>
            {
                new Match.PlayerStats { name = "YOU", team = Match.Team.Home, isPlayer = true, points = 14, rebounds = 3, assists = 2, fgMade = 6, fgAttempts = 9, threesMade = 2, threesAttempts = 3, dunks = 1 },
                new Match.PlayerStats { name = "#2", team = Match.Team.Home, points = 6, rebounds = 4, assists = 3 },
                new Match.PlayerStats { name = "#5", team = Match.Team.Home, points = 4, rebounds = 2, assists = 1 },
                new Match.PlayerStats { name = "#3", team = Match.Team.Away, points = 10, rebounds = 5, assists = 1 },
                new Match.PlayerStats { name = "#7", team = Match.Team.Away, points = 6, rebounds = 2, assists = 2 },
                new Match.PlayerStats { name = "#11", team = Match.Team.Away, points = 2, rebounds = 3, assists = 0 },
            };
            var match = new UI.MatchResult { home = 24, away = 18, win = true, you = players[0], mvp = players[0], zoneUses = 1, players = players };
            var challenge = new UI.ChallengeResult { score = 48, made = 17, attempts = 23, bestStreak = 9, zoneUses = 1, best = 48, grade = "A", newBest = true };
            var wasLanguage = UI.Loc.Current;
            try
            {
                foreach (var japanese in new[] { false, true })
                {
                    UI.Loc.Set(japanese ? UI.Language.Japanese : UI.Language.English);
                    var suffix = japanese ? "_ja" : "";
                    panel.ShowMatch(match);
                    panel.PlaceInFrontOfView(true, eye);
                    Render(eye.position, eye.position + Vector3.forward * 1.5f + Vector3.down * 0.08f, 70f, $"22_results_match{suffix}.png", temporary);
                    panel.ShowChallenge(challenge);
                    panel.PlaceInFrontOfView(true, eye);
                    Render(eye.position, eye.position + Vector3.forward * 1.5f + Vector3.down * 0.08f, 70f, $"23_results_challenge{suffix}.png", temporary);
                }
                // The name entry keyboard under the results (English letters, then かな).
                var keyboard = Object.FindFirstObjectByType<UI.NameEntryKeyboard>();
                if (keyboard != null)
                {
                    foreach (var japanese in new[] { false, true })
                    {
                        UI.Loc.Set(japanese ? UI.Language.Japanese : UI.Language.English);
                        panel.ShowMatch(match);
                        panel.PlaceInFrontOfView(true, eye);
                        keyboard.Open(_ => { }, eye);
                        keyboard.SetKana(japanese);
                        keyboard.SetText(japanese ? "たけし" : "ACE");
                        Canvas.ForceUpdateCanvases();
                        Render(eye.position, eye.position + Vector3.forward * 1.2f + Vector3.down * 0.35f, 80f, japanese ? "28_name_entry_kana.png" : "27_name_entry.png", temporary);
                        keyboard.Skip();
                    }
                }
            }
            finally
            {
                UI.Loc.Set(wasLanguage);
                panel.Hide();
            }
        }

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

            const int width = 1920, height = 1080;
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

        /// <summary>Rebuilds the main menu and captures only its screens (batch mode).</summary>
        public static void CaptureMenuBatch()
        {
            try
            {
                MainMenuSceneBuilder.Build();
                Directory.CreateDirectory(OutputFolder);
                CaptureMenu();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[BasketArcade] Menu snapshot failed: {exception}");
                EditorApplication.Exit(1);
            }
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
