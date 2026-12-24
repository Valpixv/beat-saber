# Booth Saber

A block-slicing rhythm game for company booths. One project, one app per company, two ways to play:

| | Quest 3 | Motion (TV + webcam) |
|---|---|---|
| Player wears | the headset | nothing |
| Runs on | Meta Quest 3 / 3S | a Windows PC with a webcam and a TV |
| Sees | the real booth (passthrough) or a branded arena | the branded arena on the TV |

![Cutting a block: white flash, glass burst and PERFECT](Docs/Screenshots/hit.png)

| | |
|---|---|
| ![Two PERFECT hits while a wall comes closer](Docs/Screenshots/perfect.png) | ![Ducking under an overhead wall with a combo of 14](Docs/Screenshots/duck.png) |
| ![Blocks with the company logo coming down the tunnel](Docs/Screenshots/tunnel.png) | ![Start screen](Docs/Screenshots/start.png) |

*Screenshots from the PC version of 2026-12-24, played by the built-in bot.*

> Open the project through the short folder **`C:\Users\valpi\bs`** (Unity Hub ▸ Add, Unity 6000.6.12f1). The real folder's path is too long for Unity.

## Make a version for a company
Everything is on one page: **Booth Saber ▸ Brand Wizard**.

1. Type the company name ▸ **Create**.
2. Choose the logo (transparent PNG, 1024 px or more). Click **Suggest colours from the logo**.
3. Optional: own block, bomb or saber model (GLB/FBX), environment, wall look.
4. **Add a song…** picks an audio file and makes its block maps. Without a song the default track is used.
5. **Check**, fix anything red, then **Build**.

The result is `Builds/<Company>/BoothSaber_<Company>_<date>_Quest.apk` and/or a `_PC` folder. Every company gets its own app name, icon and package id, so several can be installed on one headset. A build only contains that company's files.

Without the editor:

```
Unity.exe -batchmode -quit -projectPath C:\Users\valpi\bs -executeMethod BoothSaber.EditorTools.BrandBuilder.BuildFromCommandLine -brand Acme -target both
```

(`-target quest|pc|both`, `-dev` for a test build, `-brand all` for a sales demo with every brand.)

### What each setting changes
| Setting | Effect |
|---|---|
| Logo on blocks | **Full** tints the logo in the saber colour. **Rim glow** keeps the logo's own colours. **None** leaves everything untouched. |
| Environment | **Neon void**: light gates over a grid. **Stage**: LED wall, truss, light beams. **Passthrough clean**: only thin lane lines. Or your own prefab. |
| Walls | **Glass**, **Neon frame**, or **Custom** (your material); optional logo watermark. |
| Hit impact | How hard hits feel: 0 is off, 1 is normal, 1.5 is extreme. Changes the flash, glass burst, camera kick and arena light together. |
| VFX, sounds, haptics | Under *More*. Empty slots use the built-in ones. |

### Songs
**Add a song…** takes `.ogg`, `.mp3` or `.wav`, finds the tempo and writes five maps (Motion, MotionNormal, Easy, Normal, Hard). Music played by people is followed beat by beat. MP3s are saved as WAV, so the timing is exact. If blocks feel off the beat, type the BPM and add the song again. Write where the song comes from in **Licence note**. Maps are normal v3 files, so they can be fine-tuned in a map editor.

### What happens on a hit
1. **Contact:** white flash, slash, sparks, a dry crack over a deep punch.
2. **No pause:** nothing stops or slows down, so the next block always arrives on its beat. On a TV or laptop a line pulses with the beat, and a frame closes around each block exactly when it should be cut.
3. **Release:** the cracked air bursts like glass, the word lands, the halves fly off and burn away, light runs down the arena.

**PERFECT**, **GREAT** and **GOOD** (with EARLY or LATE) show how close the cut was to the beat. Cuts closer to the beat hit harder, and so do long streaks. Both hands at once share one big two-colour pane (**DOUBLE PERFECT!**). The last block of a song sets off lightning and confetti. A headset never gets camera shake or full-screen flashes, and there are never more than three bright flashes in a second.

**Score per block (115):** 70 for timing, 30 for the swing, 15 for cutting through the middle.

## At the booth
**Visitor:** press start ▸ a name is ready, **PLAY** ▸ pick a song (skipped if there is only one) ▸ three practice blocks ▸ play ▸ result and leaderboard ▸ optional email (Quest only).

| | Quest | Motion | PC with a mouse |
|---|---|---|---|
| Start | pull a trigger | raise both hands | click or Space |
| Buttons | point and pull the trigger | hold a hand over it for 1 s | click |
| Skip practice | hold a trigger | raise both hands | Space |

**Operator menu:** hold both grips and press both thumbsticks for 3 s, or press **F1** on a PC.

| Button | What it does |
|---|---|
| LEVEL | Easy / Normal / Hard, or Motion Easy / Normal. Sets speed, tolerance, bombs, walls and song length together. |
| RECENTER / MEASURE PLAYER AGAIN | Put the lanes in front of the player / measure the next player again |
| BRAND | Only in builds with several brands |
| MORE ▸ AUDIO SYNC | Fix music that is early or late (TVs often are) |
| MORE ▸ VIEW | Passthrough or arena |
| MORE ▸ LEADS & BOARD | Export, new board, erase emails |
| MORE ▸ HIDE A NAME | Take a name off the board |

Scores and leads are saved after every run in `%USERPROFILE%\AppData\LocalLow\Booth Saber\<app name>` (PC) or the app's `files` folder (Quest). Leads: `exports/leads_*.csv`, emails only from people who agreed.

**Motion sabers:** the forearm (elbow to wrist) aims the saber, and the path of the hand decides the cut: slash down for a down arrow, left for a left arrow. Fingers don't matter, so a fist, an open hand or a prop all work. Slash with the whole arm.

**Motion setup:** webcam at the TV, chest to head height, 2 to 3 m in front of the player, whole upper body in the picture, light on the player and not behind them. Put a mark on the floor. The corner picture has a green frame when the player is tracked. The camera picture is never recorded, saved or sent.

**Quest setup:** run *Space Setup* once at the booth (dodge walls then respect tables and walls). Use the headset speakers or wired audio; Bluetooth is late.

Before each event, go through `Docs/Event_Checklist.md`.

## For developers
```
SongConductor (audio clock) ─► NoteSpawner / WallSpawner ─► Note / Wall (position = f(song time))
SaberControl (Quest controllers | webcam | mouse | bot) ─► Saber ─► CutDetector ─► ScoreManager + JuiceManager
BrandCatalog ─► BrandManager (BrandPack) ─► blocks, sabers, walls, ArenaEnvironment, sounds
BoothFlow (visitor) + OperatorMenu (staff) + LeaderboardService
WebcamBodyTracker ─► RtmPoseModel (YOLOX finds the player, RTMPose measures the arms) ─► BodyMapper ─► IBodyTracker
ImpactFx (flash, glass, sparks, arena light) + JuiceManager (halves, words) + BeatGuide (hit line) + AudioBank
```
- Brands: `Assets/_Project/Brands/<Company>/`. The Meta parts are in `Scripts/MetaXR`, the webcam parts in `Scripts/Motion` (PC only).
- **Booth Saber ▸ Set Up Project** repairs scene, quality, render and Quest settings.
- Quick compile check (Unity closed or open): `python QA/v3/quick_compile.py`. Tests: `bash QA/v3/run_tests.sh <tag>`.
- Automated playtest: `<game>.exe -playtest -bot human -song all -operator -out <dir>` writes `playtest_report.json` and screenshots. It uses the real save folder, so back that up first.
- Fresh copy from GitHub: the song audio is not in the repository (rights). Put `song.wav` back in `Assets/_Project/Brands/_Default/music/asapprend/`, or add your own song, before building. Builds are not in the repository either.
- Double-click `Play with Webcam.bat` or `Play with Mouse.bat` to start the newest PC build in that mode.
- Start options: `-desktop`, `-motion`, `-brand <id>`, `-difficulty <level>`, `-environment <name>`, `-camera <number or name>`, `-poseimage <file>`, `-nopost`.
- Hit effects: sizes are in the `Hit` method of `Scripts/Juice/ImpactFx.cs`; hit windows and PERFECT/GREAT limits are in `Scripts/Core/Cfg.cs`. `-impact <0 to 1.5>` overrides the brand, `-headsetfx` shows the headset version on a PC, `-plainhits` shows what an average visitor's cuts look like.
- Trailer footage: `<game>.exe -record <folder> -from 10 -to 20 [-view motion] [-recordsize 1920x1080]` lets the bot play and saves every frame at exactly 60 per second (`-last` instead of the times: the end of the song).
- Third-party parts and licences: `Docs/ThirdParty.md`. The design: `Docs/BoothSaber_v3_Enhancement_Plan.md`.
