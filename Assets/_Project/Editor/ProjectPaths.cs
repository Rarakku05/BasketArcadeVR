namespace BasketArcade.EditorTools
{
    /// <summary>Asset paths shared by the setup tools and tests.</summary>
    public static class ProjectPaths
    {
        public const string Root = "Assets/_Project";

        public const string InputActions = Root + "/Settings/Input/BasketArcadeInput.inputactions";
        public const string UrpAsset = Root + "/Settings/Rendering/URP_PCVR.asset";
        public const string UrpRenderer = Root + "/Settings/Rendering/URP_PCVR_Renderer.asset";

        public const string BallPhysicsSettings = Root + "/ScriptableObjects/Basketball/BasketballPhysicsSettings.asset";
        public const string BallThrowSettings = Root + "/ScriptableObjects/Basketball/BasketballThrowSettings.asset";

        public const string Materials = Root + "/Art/Materials";
        public const string Textures = Root + "/Art/Textures";
        public const string PhysicsMaterials = Root + "/Settings/Physics";
        public const string RimMesh = Root + "/Art/Models/Basketball/RimTorus.asset";

        public const string BallPrefab = Root + "/Prefabs/Basketball/Basketball.prefab";
        public const string RigPrefab = Root + "/Prefabs/Player/XR Rig (Basket Arcade).prefab";

        public const string TestPhysicsScene = Root + "/Scenes/04_TestPhysics/TestPhysics.unity";

        public const string DeviceSimulatorPrefab =
            "Assets/Samples/XR Interaction Toolkit/3.3.1/XR Device Simulator/XR Device Simulator.prefab";
    }
}
