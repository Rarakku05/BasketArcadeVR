# Testing Report

Last run: 2026-11-30, Unity 6000.3.15f1, on the development laptop (AMD integrated graphics, **no VR headset connected, no OpenXR runtime available**). Raw NUnit results: `Docs/TestResults/`.

## Summary

| Suite | Tests | Passed | Failed |
| --- | --- | --- | --- |
| EditMode (`BasketArcade.Tests.EditMode`) | 27 | 27 | 0 |
| PlayMode (`BasketArcade.Tests.PlayMode`) | 27 | 27 | 0 |

Run them: Window > General > Test Runner, or
`Unity.exe -batchmode -projectPath <path> -runTests -testPlatform PlayMode -assemblyNames BasketArcade.Tests.PlayMode -testResults results.xml`

## EditMode (27)

- **Release velocity estimator (7):** exact velocity from clean samples; smoother than a frame difference under ±2 mm tracking noise; only the recent window is used; angular velocity from rotation; too few samples rejected; out-of-order timestamps ignored; ring buffer wrap.
- **Throw calculator (10):** sensitivity scaling and clamping; unreasonable throws clamped with direction kept; slow release = drop with no spin; forward throw gets backspin of the configured rate; spin clamp; vertical throws have no backspin axis; invalid / NaN estimates give a safe drop; launch angle; determinism.
- **Project configuration (6):** editor is 6000.3.15f1; URP active on every quality level with MSAA 4x; Linear colour space; Input System is the only input handler; OpenXR loader on for Windows with Oculus Touch and Meta Quest Touch Plus profiles and Single Pass Instanced; fixed timestep 1/90, bounce threshold and angular speed limits.
- **Generated assets (4):** physics settings match spec (0.24 m / 0.62 kg); ball prefab (dynamic rigidbody, Continuous Dynamic, Interpolate, 0.12 m sphere collider, XRI throw disabled, no colliders on visuals); XR rig (floor origin, tracked head and both controllers bound to actions, left + right direct interactors with grip select, haptics, calibrator, action manager); test scene (one origin, one interaction manager, 5-slot rack with pool, 24-segment rim, backboard collider).

## PlayMode (27)

Physics, with the real ball prefab and project physics settings:
- Free fall matches gravity within 5 cm over 0.5 s.
- A 5 m/s + 5 m/s throw follows the ballistic path within 8 cm over 0.6 s, and 20 rad/s backspin is not clamped.
- Dropped from 1.5 m on the floor: bounces with a rebound ratio between 0.45 and 0.8, never sinks more than 1.5 cm into the floor.
- No tunnelling through a 4 cm backboard at 8, 14, 20, 30 m/s.
- No clipping through the 1 cm rim tube at 4 / 8 / 14 m/s, head-on and glancing (±6 cm, +10 cm).
- A ball dropped through the rim centre passes cleanly without touching.

XR grab and throw, through the real XRI pipeline (`XRInteractionManager` + `XRDirectInteractor` with sphere overlap). Only the controller position and the grip button are simulated:
- Left hand and right hand each: pick up a resting ball, carry it (stays locked to the hand within 2 cm), throw; release velocity within 5 % of the hand velocity × sensitivity, backspin present, ball flies forward, shot id increments, rigidbody dynamic with gravity.
- Hand-off from left to right: the right hand takes over, the hand-off is not counted as a shot, the throw uses the right hand's motion.
- Holding still and letting go is a gentle drop (below 0.15 m/s).
- A 41 m/s hand is clamped to the 14 m/s maximum.

Rack and pooling:
- Rack starts with 5 distinct balls; all 8 pool balls exist from the start.
- A taken ball's slot is refilled with a different ball.
- With a pool of 6, repeated throwing never exceeds 6 active balls, all slots refill, and no balls are instantiated.
- Balls below the kill height are recycled; balls resting on the floor are recycled after the rest time (not before).
- Reset returns everything and refills all 5 slots.

Test scene:
- The real `TestPhysics` scene loads, has the rig, and the 5 rack balls come to rest in the rack.
- All 6 launcher presets stay inside the room (no floor or wall tunnelling) and at least one hits the backboard or rim.

## Bugs found by these tests and fixed

1. Medium-speed balls (about 5-10 m/s) sank 4-7 cm into the floor, backboard and rim. PhysX skips sweep CCD when a body moves less than about its own size per step. Fixed with a 5 cm contact offset on the ball (configurable in the physics settings).
2. With bounce threshold 0.3 a resting ball kept micro-bouncing forever (measured up to 0.38 m/s), so balls never settled or slept. Fixed by using 1.0 m/s.
3. The rack read the interpolated transform instead of the physics position, which can lag a teleported ball by a frame. Fixed.
4. The XRI Device Simulator UI throws in batch mode (no keyboard). The bootstrap now skips it in batch mode.

## Not tested (needs a headset / suitable PC)

- **Nothing has been run on a Quest 3 or Quest 3S.** The laptop has no dedicated GPU and no OpenXR runtime (`XR_ERROR_RUNTIME_UNAVAILABLE` in the logs, expected).
- How throwing feels with real controller tracking, and whether the default sensitivity, velocity window and backspin feel natural.
- Haptics on real controllers.
- Height calibration and seated mode with real tracking.
- Frame rate: no Profiler measurements yet. No claim of 90 FPS is made.
- The XR Device Simulator was not driven by hand (only confirmed it is wired in).
- A Windows player build has not been made yet.

## Visual check

`Docs/Screenshots/` has renders of the test scene from the player's eye position, an overview and the rack (made by `SceneSnapshot`). They show the room, rack with 5 balls, the backboard/rim fixture and the debug text panel.
