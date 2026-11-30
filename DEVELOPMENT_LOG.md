# Development Log

## 2026-11-30 — Milestones 1 and 2

### Environment checks
- Unity 6000.3.15f1 is installed and working on the dev laptop (it was reported broken earlier the same day; `UnityPackageManager.exe` is now present and a new project created, resolved packages and compiled).
- Dev laptop: AMD integrated graphics, 14 GB RAM. **Not suitable for Quest Link / Air Link.** All headset testing must happen on a PC with a dedicated GPU.

### Completed and verified by automated tests
- New, independent Unity project `BasketArcadeVR` (product name "BASKET ARCADE VR") with the required folder structure.
- Packages installed and pinned (see `PROJECT_ARCHITECTURE.md`).
- Player settings: Linear colour space, D3D11, Windows x64, Input System only.
- URP asset (`Settings/Rendering/URP_PCVR.asset`) active on all quality levels, MSAA 4x, HDR, 20 m shadows.
- OpenXR enabled for Windows with Oculus Touch + Meta Quest Touch Plus profiles, Single Pass Instanced.
- Physics: 90 Hz fixed step, tuned bounce threshold / solver iterations.
- XR rig prefab with tracked head and controllers, both-hand grabbing, haptics, height calibration, seated mode, throw sensitivity.
- Basketball prefab (0.24 m, 0.62 kg, Continuous Dynamic, Interpolate, configurable physics material), throw system with release velocity estimation, scaling, clamping and backspin.
- Ball pool, rack with replenishment and recycling, rack reset.
- Physics test scene with backboard/rim test fixture, throw test launcher and debug readout.
- 27 EditMode + 27 PlayMode tests, all passing (`TESTING_REPORT.md`).

### Implemented but not verified on hardware
- Everything XR-related has only been exercised in automated tests with simulated controller poses. No headset run yet.
- Haptic pulses (grab and release) are wired but not felt on a real controller.
- Seated mode / height calibration logic is untested with real tracking.

### Files created
- `Packages/manifest.json` (edited), `ProjectSettings/*` (Linear, input handler, 90 Hz, physics values, URP, XR)
- `Assets/_Project/Scripts/`
  - `Basketball/`: `Basketball.cs`, `BasketballGrabInteractable.cs`, `BasketballPhysicsSettings.cs`, `BasketballThrowSettings.cs`, `ReleaseVelocityEstimator.cs`, `ThrowCalculator.cs`, `BasketballPool.cs`, `BasketballRack.cs`, `RackResetInput.cs`
  - `XR/`: `PlayerHeightCalibrator.cs`, `ThrowSensitivityInput.cs`, `DeviceSimulatorBootstrap.cs`
  - `Player/ThrowSensitivity.cs`, `UI/ThrowDebugDisplay.cs`, `Utilities/ThrowTestLauncher.cs`
  - `BasketArcade.Runtime.asmdef`
- `Assets/_Project/Editor/`: `ProjectSetup.cs`, `ProjectConfigurator.cs`, `AssetBuilder.cs`, `SceneBuilder.cs`, `SceneSnapshot.cs`, `ProjectPaths.cs`, `BasketArcade.Editor.asmdef`
- `Assets/_Project/Tests/EditMode/`: `ThrowMathTests.cs`, `ProjectSetupTests.cs`, asmdef
- `Assets/_Project/Tests/PlayMode/`: `PlayModeTestUtility.cs`, `BasketballPhysicsTests.cs`, `GrabAndThrowTests.cs`, `BallRackTests.cs`, `TestPhysicsSceneTests.cs`, asmdef
- `Assets/_Project/Settings/Input/BasketArcadeInput.inputactions`
- Generated: ScriptableObjects, textures, materials, physics materials, rim mesh, `Basketball.prefab`, `XR Rig (Basket Arcade).prefab`, `TestPhysics.unity`, URP asset, `Assets/XR/*`
- Imported: TextMesh Pro essential resources, XRI "XR Device Simulator" sample
- Docs: this file, `README.md`, `PROJECT_ARCHITECTURE.md`, `TESTING_REPORT.md`, `BUILD_INSTRUCTIONS.md`, `BACKEND_SETUP.md`, `KNOWN_ISSUES.md`, `Docs/Screenshots/*`, `Docs/TestResults/*`

### Bugs found and fixed
See `TESTING_REPORT.md` → "Bugs found by these tests and fixed" (medium-speed penetration, resting micro-bounce, interpolated position in the rack, simulator in batch mode).

### Backend configuration status
Not started (Milestone 7). Nothing in Unity Gaming Services has been created.

### Unresolved
See `KNOWN_ISSUES.md`.

### Next priorities
1. **Headset session on a PC with a dedicated GPU** (Quest 3 / 3S via Link): confirm tracking, grabbing with both hands, throwing feel, haptics; tune `BasketballThrowSettings` (sample window, velocity scale, backspin) from real throws; Profiler capture.
2. Milestone 3: hoop prefab (rim, backboard, net), basket detection that only counts downward passes once per `ShotId`, net reaction.
