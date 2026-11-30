# Project Architecture

## Editor and packages

Unity **6000.3.15f1** (Windows). All packages are Unity-official and pinned in `Packages/manifest.json`; the versions below are the ones used by this exact editor build and were resolved and compiled without errors.

| Package | Version | Why |
| --- | --- | --- |
| com.unity.render-pipelines.universal | 17.3.0 | URP (bundled with 6000.3) |
| com.unity.inputsystem | 1.18.0 | Input System (active input handler = Input System only) |
| com.unity.xr.interaction.toolkit | 3.3.1 | Grabbing, interactors, haptics |
| com.unity.xr.openxr | 1.16.1 | OpenXR runtime for Quest Link / Air Link |
| com.unity.xr.management | 4.5.3 | XR plug-in management |
| com.unity.ugui | 2.0.0 | uGUI + TextMeshPro |
| com.unity.test-framework | 1.6.0 | EditMode / PlayMode tests |
| com.unity.ide.visualstudio | 2.0.26 | IDE support |

Resolved dependencies: xr.core-utils 2.6.0, render-pipelines.core 17.3.0, shadergraph 17.3.0, xr.legacyinputhelpers 2.1.13, burst 1.8.29, collections 2.6.5, mathematics 1.3.3.

No multiplayer, Netcode or Gaming Services packages are installed yet (Gaming Services arrive in Milestone 7).

## Folder layout

```
Assets/
  _Project/
    Art/ Materials, Textures, Models/{Basketball,ArcadeMachines,Environment}
    Audio/ Music, SFX, Ambience
    Animations/ Basketball, Machine, UI
    Prefabs/ Player, Basketball, Hoop, ArcadeMachine, UI, Environment
    Scenes/ 00_Bootstrap, 01_MainMenu, 02_Arcade, 03_Leaderboard, 04_TestPhysics
    Scripts/ Core, XR, Basketball, Machine, Gameplay, Scoring, UI, Audio, Backend, Player, Utilities
    ScriptableObjects/ GameModes, Scoring, Basketball, Audio
    Settings/ Input, Rendering, Physics
    Editor/            (setup tools, editor-only assembly)
    Tests/ EditMode, PlayMode
  ThirdParty/          (empty; third-party content goes here)
  Samples/XR Interaction Toolkit/3.3.1/XR Device Simulator   (Unity sample, Editor testing only)
  TextMesh Pro/        (TMP essential resources)
  XR/                  (XR management + OpenXR settings assets)
```

Empty folders are kept with `.gitkeep` files.

## Assemblies

| Assembly | Contents | References |
| --- | --- | --- |
| `BasketArcade.Runtime` | `Assets/_Project/Scripts` | Input System, XRI, XR Core Utils, TextMeshPro |
| `BasketArcade.Editor` | `Assets/_Project/Editor` (Editor only) | Runtime + URP, XR Management, OpenXR editor APIs |
| `BasketArcade.Tests.EditMode` | pure logic + configuration tests | Runtime, Editor |
| `BasketArcade.Tests.PlayMode` | physics, XR grab/throw, rack, scene tests | Runtime, XRI |

## Runtime systems (Milestones 1-2)

### XR player (`Scripts/XR`, prefab `Prefabs/Player/XR Rig (Basket Arcade).prefab`)
- `XROrigin` in **Floor** tracking mode. Head and both controllers use the Input System `TrackedPoseDriver` bound to `Settings/Input/BasketArcadeInput.inputactions`, enabled by XRI's `InputActionManager`.
- Each controller has an `XRDirectInteractor` (grip = select) using XRI's sphere-overlap detection, a `HapticImpulsePlayer`, and a simple primitive controller model (blue = left, red = right). No locomotion; the player stands still.
- `PlayerHeightCalibrator`: stores the standing eye height and, in seated mode, raises the whole rig (head and hands together) so a seated player plays at standing height. It only changes on a button press, never during play.
- `ThrowSensitivityInput`: thumbstick flicks change the throw sensitivity, saved in PlayerPrefs (`Player/ThrowSensitivity`).
- `DeviceSimulatorBootstrap`: Editor only; spawns the XR Device Simulator when no headset starts.

### Basketball (`Scripts/Basketball`, prefab `Prefabs/Basketball/Basketball.prefab`)
- `BasketballPhysicsSettings` (ScriptableObject): diameter 0.24 m, mass 0.62 kg, damping, bounciness, friction, max angular velocity, contact offset, solver iterations. `Basketball` applies it to the Rigidbody and SphereCollider at runtime, so no physics values are hardcoded in gameplay scripts.
- `BasketballThrowSettings` (ScriptableObject): sampling window, velocity scale, sensitivity range, max release speed, drop threshold, spin transfer, backspin, haptics.
- `Basketball`: state (`Ready`, `Held`, `Free`), `ShotId` incremented on every release (milestone 3 scoring will use it to count a shot only once), release info and events (`Grabbed`, `Released`, `Impacted`, `ResetToRack`).
- `BasketballGrabInteractable` (extends XRI `XRGrabInteractable`): XRI handles pickup and holding; XRI's own throw is disabled. While held, the ball centre pose is sampled from the holding hand every frame; on release the velocity is estimated and applied in XRI's `Detach` step, after the rigidbody is dynamic again. Supports both hands and hand-to-hand passing.
- `ReleaseVelocityEstimator`: ring buffer of poses; linear velocity = least-squares slope over the last ~90 ms (less noisy than a frame difference); angular velocity from accumulated rotation.
- `ThrowCalculator`: pure, deterministic release maths: scale by velocity scale × sensitivity, clamp to max speed, classify gentle drops, add backspin proportional to speed plus part of the wrist spin, clamp spin.
- `BasketballPool`: creates all balls up front; no instantiation during play.
- `BasketballRack`: keeps rack slots filled from the pool after a short delay, recycles balls that fall below a kill height, leave the play area, rest too long, or have been free too long, and recycles the oldest free ball when the pool is empty so the player never waits. `ResetRack()` returns everything and refills.

### Physics project settings
- Fixed timestep 1/90 s (matches the 90 Hz target).
- Bounce threshold 1.0 m/s (default 2 kills realistic small bounces; 0.3 made a resting ball micro-bounce forever, measured).
- Default contact offset 0.005; the ball itself uses 0.05 (see Known Issues for why).
- Default solver iterations 8 / velocity 2; ball uses 12 / 4.

### Test scene (`Scenes/04_TestPhysics/TestPhysics.unity`)
Player at the origin facing +Z. Rack of 5 balls (pool of 8) at 0.85 m height, 0.5 m in front. Backboard and rim **test fixture** 3 m away, rim at 2.40 m, 0.45 m inner diameter, 24 capsule colliders forming the rim tube (a proper hoop with net and scoring is Milestone 3). Floor markers every metre. `ThrowTestLauncher` fires preset throws; `ThrowDebugDisplay` shows the last release speed, angle, spin and sensitivity.

### Editor tools (`Assets/_Project/Editor`)
- `ProjectConfigurator`: player settings, URP asset, OpenXR loader and controller profiles.
- `AssetBuilder`: settings assets, generated textures, materials, physics materials, rim mesh, ball and rig prefabs.
- `SceneBuilder`: the physics test scene.
- `SceneSnapshot`: renders preview images to `Docs/Screenshots`.

## Design rules followed
- No central GameManager: each component does one job and communicates through events.
- Tunable values live in ScriptableObjects.
- Gameplay never instantiates or destroys balls.
- The throw maths is plain C# with no Unity object dependencies, so it is unit-tested directly.
- Quest standalone is not configured yet, but nothing is PC-specific: a second, lighter URP asset and the Android OpenXR settings can be added without code changes.
