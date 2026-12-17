BUZZER ARENA - game-ready arena and arcade basketball
=====================================================
Units: metres. Floor is at height 0, centre court is at 0,0,0.

WHAT IS INSIDE
  Arena/     Buzzer_Arena.fbx  (use this in Unity or Unreal)   Buzzer_Arena.glb
  Ball/      Basketball_Arcade and Basketball_OnFire (fbx + glb, same mesh, two skins)
  Textures/  all images. Keep this folder next to the FBX files.
  Source/    Blender 5.x files, for editing the models

UNITY: FIRST IMPORT
  1. Drag the whole BuzzerArena_GameReady folder into your project's Assets folder.
  2. Click Buzzer_Arena.fbx. In the Inspector, Model tab: tick "Generate Lightmap UVs". Press Apply.
  3. Materials tab: press "Extract Materials" and choose a new folder.
  4. Set these up once:
       M_Glass                 Surface Type = Transparent
       M_LED_*, M_Glow_*, M_Windows   tick Emission (use the same picture as the Emission Map)
       M_Court, M_Court_Logo   Smoothness about 0.8 for the shiny floor
  5. Ball_Normal.png: Texture Type = Normal map.
     Ball material: put Ball_MetallicSmoothness.png in the Metallic Map slot.
  6. Drag Buzzer_Arena into the scene, mark it Static (leave the two Net objects un-static),
     add lights, then bake the lighting. Baked light is what keeps a Quest headset fast.

GAMEPLAY NUMBERS
  Court 28.65 x 15.24 m. 3-point line 6.75 m. Free-throw line 4.57 m from the backboard.
  Rim: top at 3.048 m, inner diameter 0.457 m. Ball: diameter 0.239 m.
  Good starting physics for the ball: Sphere Collider, mass 0.62 kg, bounciness 0.8.

USEFUL OBJECT NAMES
  POINT_Score_East / POINT_Score_West   empty points at the centre of each rim. Put your score trigger here.
  POINT_BallSpawn, POINT_PlayerStart    empty points at centre court and the free-throw line.
  Hoop_East_Rim, Hoop_East_Backboard    separate meshes. Add a Mesh Collider to each (not convex).
  Hoop_East_Net / Hoop_West_Net         have a blend shape called "Swish". Animate 0 to 100 and back on a score.
  Scoreboard_Screens                    separate mesh, so you can swap in a live score.

CHANGE THE BRANDING
  "BUZZER" and the flaming-ball logo are original placeholders. Repaint Court_Half, Court_Logo,
  LED_Screens, LED_Ribbon, Banners, Arena_Atlas and Ball_Color. The raised letters on top of the
  scoreboard are one object, Scoreboard_Letters, so you can hide or replace them.
