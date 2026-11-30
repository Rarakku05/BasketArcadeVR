# Known Issues and Limitations

## Open
1. **No headset testing yet.** The dev laptop (AMD integrated GPU) cannot run Quest Link / Air Link and has no OpenXR runtime. All XR behaviour is verified only by automated tests with simulated controller poses. Throw feel, haptics and tracking quality are unknown until a run on a PC with a dedicated GPU.
2. **Throw tuning defaults are educated guesses** (90 ms velocity window, velocity scale 1.0, 1.8 rad/s backspin per m/s, 14 m/s cap). They need tuning from real throws.
3. **No performance measurements.** No Profiler capture has been made; 90 FPS is not claimed.
4. **Ball contact offset is 5 cm.** Needed because PhysX skips sweep CCD for medium-speed balls (5-10 m/s) and they sank several cm into surfaces. A large contact offset can, in rare cases, make a ball react slightly before visually touching a surface (for example a very close rim graze). Watch for this in Milestone 3 rim tests; alternatives are a smaller fixed step for the ball or ContinuousSpeculative.
5. **Hoop is a test fixture only.** Backboard and rim colliders exist for physics testing; there is no net, no scoring trigger and no proper hoop prefab yet (Milestone 3).
6. **Controller visuals are simple primitives.** Meta controller models are not used (that would need the Meta / OpenXR controller model extension or authored models).
7. **Windows player build not yet made.** Only Editor play has been exercised.
8. **XR Device Simulator not driven by hand.** It is wired to start in the Editor without a headset, but nobody has tried grabbing with it yet. Its keyboard shortcuts may overlap the test keys (1-6, 0); if so, change them in `ThrowTestLauncher`.
9. **First render in a fresh batch session can be wrong.** In `SceneSnapshot` the very first `Camera.Render` produced a corrupted image (shader warm-up). The tool now renders the player view last. Editor/headset play is not affected.

## Expected log noise
- `XR_ERROR_RUNTIME_UNAVAILABLE` from OpenXR when no Link runtime is installed or no headset is connected. Harmless in the Editor; the device simulator is used instead.
