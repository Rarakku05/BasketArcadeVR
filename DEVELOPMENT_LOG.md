# Development Log

## 2026-12-18 — Matches vs bots, ZONE, settings and the anime look

- **PLAY → mode select**: PRACTICE, 60s CHALLENGE, and **1 vs 1 / 3 vs 3 / 5 vs 5 against AI bots** (EASY / NORMAL / HARD). **SETTINGS** on the title screen: language English / 日本語 (instant, saved), music, auto dribble. HOW TO PLAY panel. Credit line "Made by Raku Studios in collaboration with WACOM".
- **Matches** (`Scripts/Match`): one 2:00 quarter, tip-off, possessions both ways (HOME attacks the main hoop), 24 s shot clock (14 s on an offensive rebound), inbounds after baskets and out of bounds, shooting fouls with free throws, buzzer beaters, 30 s overtime on a tie, FINAL board with W/L and MVP (pts / reb / ast). Capsule bots pass, drive, shoot (solver plus a skill-based miss), rebound, defend and dribble. The crowd cheers every basket, whichever team scores.
- **ZONE** (was God Mode): a skill on a 60 s cooldown (−10 s per basket) shown on a wrist meter with Ace's icon. Activating it sends a yellow shockwave across the arena with Ace's activation sound, crossfades to Ace's ZONE music and makes every shot perfect with a burning ball **until the game ends** (Practice: press again). Ace's swish plays for ZONE baskets. EASY is the only throw assist.
- **Body**: procedural hand models that curl with grip and trigger, jump on A (≈1.1 m, frame-rate independent), dunks that bend the rim and shake the board, auto dribble (G toggles).
- **Last 10 seconds**: a giant number on the jumbotron and the crowd chanting each number (chant sliced per number by `CrowdCountdownSlicer`).
- **Sound**: Ace's net recording cut to the normal swish (`SwishSlicer`, ±5% pitch), Ace's backboard hit (volume by impact, ±5% pitch, 0.12 s cooldown), generated GUI click.
- **Anime look**: Higgsfield banners, LED screens, court logo and ball skin (resized to the original texture sizes), VFX sheets in `Art/VFX/Anime`.
- Tests: match rules, ZONE skill and audio wiring, shockwave, jump/dunk/dribble maths, countdown, title-screen translation coverage, settings panel, credit.
- **Later the same day:** Ace's ball bounce (3 single bounces from the dribble recording, random pick, ±5% pitch), buzzer and start horn (trimmed, -1 dB), the big-crowd countdown per number. **ZONE ends when its music ends** (one play of BGM_Zone; the wrist meter drains). **Results panel** in front of you after a match or challenge, with FG / 3PT / dunks / box score. **Leaderboard** on the right of the title screen (60s, 1v1, 3v3, 5v5; top 10; local JSON behind `ILeaderboardStore`), **laser keyboard** for the name (ABC / かな, 12 chars, Anonymous / 名無しプレイヤー). Bots pick up Ace's model from `Art/Characters/Bot` when it is there.
- **Ace's player models and real-player bots:** BAV_Player A / B / C (Ace's GLBs converted to FBX with Blender 4.1 headless; `.blend` and GLBs kept in `Art/Characters/Bot/Source~`), Humanoid, `BotToon` shader (cel shading, inverted-hull outline only on the big parts, team colour through the tint mask, shared per team so they batch), four faces per model switched by what the bot does. `BotPoser` animates the 21 bones in code: speed-synced stride with foot IK and side steps, arm IK to the dribbled ball / shot set point / rim, crouch and lean, head look. Shots now have a gather (ball to the set point, release near the top of the jump), layups, dunks with a rim hang, chest-pass follow-through, celebrations. `BotBrain` (tested): five-spot spacing that leaves the handler's spot free, backdoor cuts, pick and roll (also for you), drive and kick, ball protection / crossovers, per-bot range and shot quality, help defence, close-outs, contests on the shot, box-outs, fast-break lanes, reaction time by difficulty.
- **No shadow over centre court:** the hanging scoreboard and the screens and panels built onto it threw a big dark patch across the middle of the court. Nothing above 3.5 m casts a shadow now (`BuzzerArenaSetup.ClearOverheadShadows` runs at the end of both scene builds); the ball, the bots, the hoops and the courtside furniture keep theirs. Tested in `ArenaRulesTests`.
## 2026-12-17 — Live arena (game feel)

- **Jumbotron** (TMP panels fitted to the hanging scoreboard's screen faces): game clock mm:ss.t (red under 10 s), big score, best, combo, made/attempts, and flashes for 3 POINTER!, ON FIRE!, MONEY BALL!, SWISH!, BUZZER BEATER!, NEW BEST! (EN / JA).
- **24-second shot clocks** on both hoops (the main one moves with the hoop): count down while a ball is held, reset on release and on a basket, horn + flash at 0, combo lost, and −2 s in the 60s challenge.
- **Buzzer beater**: a shot released before the buzzer that goes in within 3 s counts; the grade and best are re-settled.
- **LED ribbons** scroll and pulse gold on a basket, red on a miss streak, fire colours while ON FIRE. **Arena lights** pulse gently (3 Hz) on big plays and dim with the court spots up during the countdown.
- **Crowd**: ambience loop rising with the streak and the last 10 s, stomp chant at x2+ / last 10 s, roar on big plays, groan on clear misses, air horn at the buzzer. The crowd sounds load by name when they are in `Audio/SFX`; until then the cheer and buzzer are used and the loops stay silent.
- **Confetti** from the jumbotron on 3-pointers, buzzer beaters and a new best. Stronger haptics on baskets, GO and the buzzer.
- Tests: shot clock, clock formatting, buzzer-beater rule, new text in both languages, arena wiring (`ArenaRulesTests`).

## 2026-12-17 — Buzzer Arena and title screen

- **Buzzer Arena** (Ace's model, `Art/BuzzerArena/`) is now the court in Quick Play: URP materials, hoops at `POINT_Score_*` with capsule rim colliders, backboard/stand colliders, net "Swish" blend shape (`NetSwish`), sliding main hoop, live jumbotron score, player start at `POINT_PlayerStart` with the ball rack in reach.
- **Ball skins**: Basketball_Arcade (0.24 m) with the OnFire skin while ON FIRE (`BallSkin`).
- **Lighting**: mixed sun + court spots; bake with *Basket Arcade > Quick Play > Bake Arena Lighting* (not baked in batch yet).
- **Title screen** in the arena's Club Lounge, looking over the court: big PLAY, then 60s Challenge / Assist / Language / Music / Quit. PLAY fades out (`ScreenFade`), loads the court and fades in at the player start; Challenge starts the countdown on arrival. MainMenu is the first build scene.
- Tests: arena placement, rim size, nets, main hoop movement, spawn/rack reach, ball skin, build order.

## 2026-12-03 to 2026-12-17 — Quick Play

- **Quick Play mode** (`Scenes/00_QuickPlay/QuickPlay.unity`): free shooting plus a 60-second challenge (B / X) with countdown, scoring, money ball and "on fire" streaks.
- **Full FIBA-size court** with hoops, lines, stands and lighting, generated by `Editor/CourtBuilder.cs`.
- **Main menu** (`Scenes/01_MainMenu/MainMenu.unity`) with ray pointer, Play and Language buttons; short left Menu press returns to it.
- **Throw assist** levels on R-stick click, up to **God Mode** (every shot goes in); empty-hand trigger recalls the ball.
- **Locomotion**: left stick walk, right stick turn.
- **VFX** for swish, score and streaks.
- **English / Japanese UI** (L-stick click or menu button), Japanese rendered with **Noto Sans JP** (SIL OFL).
- **Audio and textures**: menu/game BGM, SFX and court/wall/ball textures generated with Higgsfield.
- New EditMode/PlayMode tests: court rules, throw assist, God Mode, locomotion, language.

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
