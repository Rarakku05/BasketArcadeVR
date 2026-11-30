# Build and Run Instructions

## Requirements
- Unity Hub with **Unity 6000.3.15f1** (Windows Build Support is included in the Windows editor).
- For headset play: a Windows PC that meets Meta's Quest Link requirements (a dedicated NVIDIA or AMD GPU). The current dev laptop with integrated graphics does **not** meet them.
- Meta Quest Link app (PC) installed and signed in; Quest 3 or 3S with a Link cable or Air Link.

## Running in the Editor with a Quest (PC VR)
1. Install and open the **Meta Quest Link** app on the PC. In Settings > General, set Meta Quest Link as the **active OpenXR runtime**.
2. Connect the headset (cable or Air Link) and enter Link mode in the headset.
3. Open the project in Unity 6000.3.15f1 and open `Assets/_Project/Scenes/04_TestPhysics/TestPhysics.unity`.
4. Press Play. The view should appear in the headset. Grab balls from the blue rack with the grip button and throw them at the hoop.
5. If nothing appears in the headset, check Edit > Project Settings > XR Plug-in Management: the PC (Windows) tab must have **OpenXR** ticked, and under OpenXR the **Oculus Touch Controller Profile** and **Meta Quest Touch Plus Controller Profile** must be listed.

## Running in the Editor without a headset
Press Play in the test scene. If no headset starts within one second, the XRI XR Device Simulator is spawned (Editor only) so the hands can be moved with mouse and keyboard; its on-screen panel lists the keys. Keys 1-6 / 0 fire preset throws from the launcher; Backspace resets the rack.

## Windows player build
1. File > Build Profiles > Windows, make sure `TestPhysics` is in the scene list (it is added by the setup tool).
2. Build. Run the exe with Quest Link active.
(Not yet tried; see `KNOWN_ISSUES.md`.)

## Automated tests
```
Unity.exe -batchmode -nographics -projectPath <path> -runTests -testPlatform EditMode -assemblyNames BasketArcade.Tests.EditMode -testResults editmode.xml
Unity.exe -batchmode -projectPath <path> -runTests -testPlatform PlayMode -assemblyNames BasketArcade.Tests.PlayMode -testResults playmode.xml
```

## Regenerating project content
Basket Arcade > Setup > Run Full Setup (or `-executeMethod BasketArcade.EditorTools.ProjectSetup.RunFullSetupBatch`). This recreates settings, materials, prefabs and the test scene from code. It overwrites the generated prefabs and test scene, so make hand edits elsewhere or update the builders.

## Standalone Quest (later)
Not configured yet. Plan: add an Android tab in XR Plug-in Management with OpenXR + Meta Quest feature group, a lighter URP asset (no HDR, shorter shadows), and texture compression ASTC. No gameplay code is PC-specific.
