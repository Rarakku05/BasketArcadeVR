# BASKET ARCADE VR

A single-player VR basketball arcade game in a Japanese game-center setting, for Meta Quest 3 / 3S over PC VR (Quest Link / Air Link). Built with Unity 6000.3.15f1, URP, OpenXR and the XR Interaction Toolkit.

**Current state: playable Quick Play in the Buzzer Arena** — title screen in the arena's club lounge, full FIBA-size court with scoring, 60-second challenge, throw assist (incl. God Mode), English / Japanese UI, BGM and SFX. No online backend yet. See `DEVELOPMENT_LOG.md` for what is done and verified.

## Quick start

1. Open the folder in Unity Hub with **Unity 6000.3.15f1** (do not upgrade the editor).
2. Open `Assets/_Project/Scenes/01_MainMenu/MainMenu.unity`.
3. With a headset: start Quest Link or Air Link, make Meta Quest Link the active OpenXR runtime, then press Play.
4. You start on the title screen, up in the club lounge looking down on the court. Point with either controller and pull the trigger:
   **PLAY** fades to the court with the ball rack right beside you; **60s CHALLENGE** does the same and starts the 3-2-1 countdown.
   (Pressing Play with `00_QuickPlay/QuickPlay.unity` open also works, for testing.)

### The Buzzer Arena

The court is the player-made **Buzzer Arena** (`Assets/_Project/Art/BuzzerArena`, see its `README.txt`; Blender and glTF sources in `Source~`, which Unity ignores).
`Basket Arcade > Quick Play > Build and Open Quick Play Scene` and `Build Main Menu Scene` rebuild both scenes from it: URP materials,
lightmap UVs, colliders, hoops at `POINT_Score_East/West`, player start at `POINT_PlayerStart`, nets that use their "Swish" blend shape,
and the ball with its normal and ON FIRE skins. If the arena folder is missing, the builders fall back to the generated court.
For a Quest-fast build, run `Basket Arcade > Quick Play > Bake Arena Lighting` once (takes a few minutes; the scenes also work unbaked).

## How to play

The same instructions are in the game: **HOW TO PLAY** on the title screen, and the board beside the player start.

### Title screen

**PLAY** opens the mode select: **PRACTICE** (free shooting, no timer), **60s CHALLENGE**, and **1 vs 1 / 3 vs 3 / 5 vs 5** against AI bots (bot difficulty EASY / NORMAL / HARD).
**SETTINGS**: language English / 日本語 (applies at once, saved), music on/off, auto dribble on/off. **HOW TO PLAY** shows the controls and rules.

### Controls (Quick Play)

| Action | Quest controller | Keyboard (editor) |
| --- | --- | --- |
| Grab a ball | Grip near the ball (either hand) | Device simulator |
| Shoot | Swing toward the hoop and let go of Grip | Device simulator; 1-6 / 0 test throws |
| Call the ball to your hand | Trigger with an empty hand (not in matches) | F (left) / R (right) |
| Jump (and dunk: hold the ball over the rim) | A | Space |
| Walk / turn 45° | Left thumbstick / right thumbstick left-right | WASD |
| **Pass** (in a match, holding the ball) | X: to the teammate you look at. Or just throw toward a teammate: within about 25° the pass is helped to their hands | P |
| Reset the ball rack | Hold A for 1 s | Backspace |
| **ZONE** (when the wrist meter is full) | Right thumbstick click | Tab |
| Auto dribble on/off | SETTINGS | G |
| Language English / 日本語 | Left thumbstick click (or SETTINGS) | L |
| Back to the title screen | Left Menu, short press | Esc |
| Set your standing height | Left Menu, hold 1 s | |

### Scoring, ZONE and modes

- **2 points** inside the 3-point line, **3 points** behind it (and from the corners). Either hoop counts in PRACTICE and the CHALLENGE. A **DUNK** shakes the rim and the board.
- **Combo:** 3 baskets in a row = **ON FIRE x2**, 6 in a row = **x3**. A miss ends the combo. **MONEY BALL:** every 5th rack ball is gold and worth double.
- **ZONE:** the meter on your left wrist charges over 60 s, each basket takes 10 s off. Click the right stick when it's full: a yellow shockwave sweeps the arena, the ZONE music starts, the ball is on fire and **every shot is perfect until the ZONE music ends** (about 69 s, or sooner if the game ends; in PRACTICE, click again to stop early). The wrist meter drains to show the time left. Then it recharges.
- **60s CHALLENGE:** 60 seconds; 3 in a row = **+5 s**; the hoop moves for the last 20 s; a shot still in the air at the buzzer counts. Grades **S 60+, A 40+, B 20+**. The crowd counts down the last 10 seconds.
- **1 vs 1 / 3 vs 3 / 5 vs 5:** one **2:00 quarter** against AI bots. Tip-off at centre, you play for HOME and attack the main hoop. **24 s shot clock** (14 s after an offensive rebound), inbounds after baskets and out of bounds, shooting fouls give free throws, a tie goes to a 30 s overtime. The jumbotron shows HOME vs AWAY, the game clock, shot clock and team fouls, then **FINAL** with the result and the MVP. B / Enter: rematch. The crowd cheers every basket. **Passing:** throw toward a teammate or press X to pass to the one you look at; open teammates raise a hand and shout HERE! while you hold the ball. A teammate who scores after your pass gives you the assist. **The bots play like real players** (Ace's three player models, A / B / C, mixed across both teams in HOME orange and AWAY blue): they spread out to the corners, wings and top, cut backdoor when they're overplayed, set screens for the ball handler (you too) and roll to the rim, drive and kick to the open man, protect the ball with the off hand and cross over, pull up for jump shots in their range, lay it up close and **dunk and hang on the rim**. On defence they get low and slide, help on drives, close out, put a hand up on shots and box out for rebounds; after a steal or a rebound they run the fast break. Faces change too: focused on defence, determined with the ball, grinning after a basket. Easy bots react slower.
- **Results and leaderboard:** when a match or a challenge ends, a **RESULTS** panel pops up in front of you (score, your FG / 3PT / REB / AST / dunks / ZONE, MVP and the box score; or score, made, best streak and grade). A laser keyboard opens under it: type a name (English letters, or **KANA** for hiragana / katakana with ゛ ゜ and small kana), up to 12 characters, and press **OK**. **SKIP** or an empty name is saved as **Anonymous** (名無しプレイヤー in Japanese). Then **B** plays again, **Y** goes to the mode select, **Menu** to the title. The title screen shows the **LEADERBOARD** on the right with a tab per mode (60s, 1 vs 1, 3 vs 3, 5 vs 5), top 10 each; matches rank wins first, then the winning margin. Scores are kept on this device (`Leaderboards/*.json` in the app's persistent data folder); the store sits behind `ILeaderboardStore`, so Unity Gaming Services Leaderboards can be added later.

### あそびかた（日本語）

タイトル画面の **プレイ** でモードを選びます: **練習**（時間制限なし）、**60秒チャレンジ**、AIボットとの **1 vs 1 / 3 vs 3 / 5 vs 5**（ボットの強さ かんたん / ふつう / むずかしい）。**設定** で言語（English / 日本語）、音楽、オートドリブルを切り替えられます。

| 操作 | Quest コントローラー |
| --- | --- |
| ボールをつかむ / シュート | ボールの近くでグリップ / ゴールに向かって振ってグリップを離す |
| ボールを手元に呼ぶ | 手が空いている時にトリガー（試合中は使えません） |
| ジャンプ（ボールをリングの上で持つとダンク） | A |
| 移動 / 向きを変える | 左スティック / 右スティック左右（45°） |
| 60秒チャレンジ開始 | B か X |
| ボールラックをリセット | A を1秒長押し |
| **ゾーン**（手首のメーターが満タンの時） | 右スティック押し込み |
| 言語 English / 日本語 | 左スティック押し込み（または設定） |
| タイトルに戻る / 身長合わせ | 左メニューボタン 短押し / 1秒長押し |

- 3ポイントラインの内側から **2点**、外側（コーナーも）から **3点**。3連続で **ファイヤー x2**、6連続で **x3**。5個に1個の **マネーボール** は得点2倍。
- **ゾーン:** 60秒でたまり、ゴールごとに10秒短くなります。発動すると黄色い衝撃波が会場に広がり、ゾーン専用の音楽が流れ、**ゾーンBGMが終わるまで（約69秒、先に試合が終わればそこまで）全部のシュートが入ります**（練習ではもう一度押すと早めに終了）。残り時間は手首のメーターが減っていくことで分かります。
- **60秒チャレンジ:** 3連続で **+5秒**、残り20秒でゴールが動きます。残り10秒は観客がカウントダウン。ランク **S 60+ / A 40+ / B 20+**。
- **1 vs 1 / 3 vs 3 / 5 vs 5:** **2分1クォーター** の試合。ティップオフから始まり、**24秒ショットクロック**（オフェンスリバウンドで14秒）、得点後とアウトオブバウンズはスローイン、シューティングファウルはフリースロー、同点なら30秒の延長戦。最後に **試合終了** の画面で勝敗とMVPを表示します。
- **ボットは本物の選手みたいに動きます**（Aceの選手モデル A / B / C、ホームはオレンジ、アウェイは青）: コーナー・ウイング・トップに広がり、ディフェンスが近すぎるとバックドアカット、ボール持ち（あなたにも）にスクリーンをかけてロール、ドライブしてキックアウト、ボールを守ってクロスオーバー。レンジ内ならジャンプシュート、近ければレイアップ、**ダンクしてリングにぶら下がる** ことも。守備では腰を落としてスライド、ヘルプ、クローズアウト、シュートに手を上げ、ボックスアウト。スティールやリバウンドの後は速攻。表情も変わります（守備は集中、ボールを持つと真剣、得点後は笑顔）。
- **リザルトとランキング:** 試合やチャレンジが終わると、目の前に **リザルト** が出ます。その下のキーボードで名前を入力（英字、または **かな** でひらがな・カタカナ、12文字まで）して **決定**。**スキップ** か空欄なら **名無しプレイヤー** として記録されます。タイトル画面の右側の **ランキング** でモードごと（60秒 / 1対1 / 3対3 / 5対5）のトップ10が見られます。記録はこの端末に保存されます（あとでオンライン対応予定）。
## Credits

- Buzzer Arena (arena, hoops, balls and their textures) built by Ace (Rarakku05).
- Made by Raku Studios in collaboration with WACOM.
- Music, sound effects, the anime arena textures, VFX sheets and the ZONE icon were generated with Higgsfield. Ace supplied the ZONE activation sound, the ZONE music, the ZONE swish, the net swish, the backboard hit, the ball bounce, the buzzer and the start horn (freesound.org community recordings for the last three). The crowd countdown was generated with ElevenLabs Music via Higgsfield.
- **Bot player models** by Ace (Rarakku05): `Assets/_Project/Art/Characters/Bot/BAV_Player_A/B/C.fbx` (converted from Ace's GLBs in Blender; the `.blend`, GLBs and preview are in `Bot/Source~`). Rebuilding the Quick Play scene imports them as Humanoid and makes `Player_Bot_A/B/C.prefab` with the `BasketArcade/BotToon` shader (two-tone shading, outline, team colour through `body_tintmask.png`: red = jersey and shorts, green = trim) and the four faces. The bots are animated in code (`BotPoser`: stride with foot IK, arm IK to the ball / set point / rim, lean, crouch, head look). To use animation clips instead (Mixamo etc.), give the prefab's Animator a controller: the code then steps aside and sets `Speed` (float), `HasBall`, `Contesting`, `Defending`, `Jump`, `Shooting`, `Hanging` (bools) and the triggers `Shoot`, `Layup`, `Dunk`, `Pass`, `Celebrate`, `JumpTrigger` when the controller has them.
- **Crowd sounds to supply** (Ace is designing them): put `SFX_CrowdAmbience.mp3`, `SFX_CrowdRoar.mp3`, `SFX_CrowdGroan.mp3`, `SFX_AirHorn.mp3` and `SFX_CrowdStompChant.mp3` in `Assets/_Project/Audio/SFX` and rebuild the Quick Play scene; until then generated stand-ins play.
- Japanese text uses **Noto Sans JP**, licensed under the SIL Open Font License 1.1 (`Assets/_Project/Art/Fonts/NotoSansJP-OFL.txt`).

### Controls (physics test scene, `04_TestPhysics/TestPhysics.unity`)

| Action | Quest controller | Keyboard |
| --- | --- | --- |
| Grab / throw a ball | Grip (either hand), release to throw | Device simulator: grip key shown in its on-screen help (not yet tried by hand) |
| Throw sensitivity up / down | Right thumbstick flick up / down | |
| Reset the ball rack | A (right) | Backspace |
| Store standing eye height | Menu (left) | F1 |
| Toggle seated mode | Y (left) | F2 |
| Fire test throws (no headset needed) | | 1-6 one preset, 0 all presets |

## Rebuilding generated content

Project settings, materials, prefabs and the test scene are generated by editor scripts so they can be recreated exactly:

- Menu **Basket Arcade > Setup > Run Full Setup**, or
- Batch: `Unity.exe -batchmode -projectPath <path> -executeMethod BasketArcade.EditorTools.ProjectSetup.RunFullSetupBatch`

## Documentation

- `PROJECT_ARCHITECTURE.md` — folders, assemblies, systems and how they connect
- `DEVELOPMENT_LOG.md` — what was built, verified, and what is next
- `TESTING_REPORT.md` — automated test results and what was not tested
- `BUILD_INSTRUCTIONS.md` — running and building for PC VR
- `BACKEND_SETUP.md` — Unity Gaming Services plan (Milestone 7, not started)
- `KNOWN_ISSUES.md` — open problems and limitations
