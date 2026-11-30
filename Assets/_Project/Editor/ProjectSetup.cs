using System;
using UnityEditor;
using UnityEngine;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Entry points for configuring the project and generating milestone 1-2 content.
    /// Menu: Basket Arcade > Setup. Batch: -executeMethod BasketArcade.EditorTools.ProjectSetup.RunFullSetupBatch
    /// </summary>
    public static class ProjectSetup
    {
        [MenuItem("Basket Arcade/Setup/1. Configure Project (URP, OpenXR, Player)")]
        public static void ConfigureProject() => ProjectConfigurator.ConfigureAll();

        [MenuItem("Basket Arcade/Setup/2. Rebuild Assets and Prefabs")]
        public static void RebuildAssets() => AssetBuilder.BuildAll();

        [MenuItem("Basket Arcade/Setup/3. Rebuild Test Physics Scene")]
        public static void RebuildScene() => SceneBuilder.BuildTestPhysicsScene();

        [MenuItem("Basket Arcade/Setup/Run Full Setup")]
        public static void RunFullSetup()
        {
            ProjectConfigurator.ConfigureAll();
            AssetBuilder.BuildAll();
            SceneBuilder.BuildTestPhysicsScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[BasketArcade Setup] Full setup finished.");
        }

        /// <summary>Batch mode entry. Exits with code 0 on success and 1 on any failure.</summary>
        public static void RunFullSetupBatch()
        {
            try
            {
                RunFullSetup();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[BasketArcade Setup] FAILED: {exception}");
                EditorApplication.Exit(1);
            }
        }
    }
}
