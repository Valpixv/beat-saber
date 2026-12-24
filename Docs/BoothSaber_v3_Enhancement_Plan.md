# Booth Saber v3: Enhancement Plan

**Date:** 2026-12-23 · **Status:** approved and built. How to use it: `README.md`.

| Part | State |
|---|---|
| Fixes (§3), Brand Kit (§4), menu and visitor flow (§5), two modes (§6), visuals (§7), AutoMapper (§8.3) | built |
| Hit impact (§7.1) | built; added after the plan was approved |
| Suno (§8.2) | ready to connect; needs your sign-in with `/mcp` |
| Quest 3 headset, a real webcam at booth distance | not tried yet; go through `Docs/Event_Checklist.md` |

**Scope rule:** all work stays inside this BoothSaber folder.
- Paths in this document are relative to that folder. Scripts live in `Assets/_Project/Scripts/`.
- Use the junction `C:\Users\valpi\bs`, because the real path is longer than MAX_PATH.
- New bug ids continue the numbering in `QA/BugReport_and_EnhancementPlan.md`, which ends at B34.

## 0. Summary

- **Fix the 22 issues found in the audit.** The most serious:
  - the Quest build runs at 72 Hz instead of 90
  - the worst frames take 100–242 ms
  - a crash during a save can wipe the leaderboard
  - every company's assets ship inside every APK
  - all builds share one package id, so one company's APK replaces another's on the same headset
- **Brand Kit:** one folder per company, plus a Brand Wizard that turns a logo and a music track into a checked, branded Quest APK and PC build in about 15 minutes.
- **Operator menu:** the main page goes from 32 controls to at most 6, about an 80% cut. Everything else is automatic, set once per brand, or on two small sub-pages.
- **Two modes from one project:**
  - Quest 3: APK with controllers.
  - Motion: Windows PC, webcam and TV, with body tracking and no headset.
- **Visual upgrade:** crisp text, high-res logo blocks, sabers with a hot core and a trail, three brand-tinted environments, and bloom on PC.
- **Music:** the official Suno MCP (waiting for your OK) plus an AutoMapper that maps any track automatically.

## 1. Goals, non-goals and the naming rule

| # | Goal | Measured by |
|---|---|---|
| G1 | Ship a branded build per company fast | A new company goes from assets to APK in 15 min or less |
| G2 | No known bugs; smooth on Quest 3 | Every fix in §3 done; 90 Hz on device; no frame over 20 ms in desktop bot runs |
| G3 | Visibly better visuals in both modes | Before/after captures; text readable at 2 m in the headset |
| G4 | Operator menu with only the essentials | Main page has 6 controls or fewer |
| G5 | Two modes | Quest APK and PC Motion build come from the same project |
| G6 | Music for each brand, mapped automatically | Any track becomes Easy/Normal/Hard/Motion maps with no hand-mapping |

**Not in v3:** Cube Rain (parked), an online or QR leaderboard, Quest hand tracking, multiplayer, Addressables brand bundles, and a store release.

**Naming and look rule.**
- Beat Saber is only a reference for genre mechanics: blocks you cut in a direction, walls to dodge, bombs to avoid, and combo multipliers.
- Do not use its name, logo, art, music, maps, environments or signature look.
- Builds ship as "Booth Saber" or "<Company> Saber".
- The default brand palette should not copy Beat Saber's red-left/blue-right default.

## 2. Assumptions and open questions

- **A1. Motion mode** means webcam body tracking on a Windows PC, shown on a TV, with no headset. If you meant controller-free hand tracking on the Quest, §6.3 would use the Meta Interaction SDK's hand tracking instead.
- **A2. Suno** is not connected. Everything in this plan works without it, using client music or the existing original BoothDemo track. If you approve it, use only the official Suno MCP, and make songs on a Pro or Premier plan so they can be used commercially.
- **A3. Booth hardware:**
  - Quest mode: a Quest 3, cast to a TV for the crowd.
  - Motion mode: a Windows PC with a discrete GPU, a 1080p webcam and a TV.
- **A4. One project.** The build decides the mode: the APK is Quest mode and the Windows build is Motion mode. Desktop mouse play stays for development.
- **A5.** `BrandPack` stays the brand asset type, so existing brand assets keep working. It gets new fields.

**Open questions for you:**
1. Should I connect Suno (A2)?
2. Is A1 right?
3. Which companies come first?

## 3. Audit results and fix list

**Solid, keep as is:**
- notes and walls positioned purely from song time
- the single dspTime clock
- swept-quad cut detection
- the scoring model
- the walls system, including its fairness rules
- the 39 EditMode tests
- Meta code kept behind `XRPlatformHooks`

| Id | Sev. | Issue | Where | Fix |
|---|---|---|---|---|
| B35 | High | The Quest build runs at the default 72 Hz. The code sets `targetFrameRate = 90` but never requests a display refresh rate, and there are no CPU/GPU levels and no foveation. | `Booth/GameBootstrap.cs`, MetaXR assembly | Request 90 Hz through OVRManager/OVRPlugin (120 Hz if there is headroom), set CPU/GPU performance levels, and turn on Fixed Foveated Rendering. |
| B36 | High | Hitches: the worst frames take 100–242 ms, with 5–20 frames over 16 ms per run. The average frame is 11.2 ms. | `QA/walls/*/playtest_report.json` | Profile first. Likely causes: `BeatmapLoader.ReadAudio` decodes the whole song on the main thread (`streamAudio=false`); `RandomBeatGenerator` synthesizes about 61 s of 48 kHz audio on the main thread; `Resources.UnloadUnusedAssets`; synchronous file I/O. Load and cache songs during attract and song select, pre-bake or offload the synthesis, and keep unloads and synchronous I/O out of play. |
| B37 | High | The Quest build has never run on a headset. `MetaXRPlatform` creates OVRManager and OVRCameraRig at runtime, which is unusual. | `MetaXRPlatform.cs` | Put Meta Building Blocks (Camera Rig, Passthrough) into `Game.unity` in the editor and keep the hooks. Smoke-test the current APK on a Quest at the start of M0. |
| B38 | High | A crash during a leaderboard save can leave an empty board. The old file is deleted before the new one is moved in, and `.prev` is ignored when the main file is missing. | `Leaderboard/Leaderboard.cs` (`WriteFile`) | Write to `.tmp`, then call `File.Replace(tmp, main, prev)`. On load, fall back to `.prev`, then `.tmp`. |
| B39 | High | Every brand ships in every build (`Resources.LoadAll<BrandPack>("Brands")`), so one client's assets end up inside another client's APK. | `Brand/BrandManager.cs` | Move brands out of `Resources`. A per-build `BrandCatalog` lists only the brands that build contains (§4). |
| B40 | High | Every build is called "Booth Saber" and uses package id `com.boothsaber.game`, so installing company B's APK replaces company A's. | `ProjectSetup.cs` (Editor) | Take the product name, package id and icon from the brand being built (§4.5). |
| B41 | Med | A VR trigger press can fire twice on the Results and Leaderboard screens. | `BoothFlow.ContinuePressed()` (no `OverButton` check) | Ignore the trigger while the pointer is over a button. |
| B42 | Med | Trigger and grip share one 0.55 threshold with no hysteresis, so presses can chatter. | `XRInputs` | Count a press at 0.6 or more and a release at 0.4 or less, or use OVRInput button states. |
| B43 | Med | Leaks: (a) saber meshes and materials on every brand switch; (b) the generated-song clip on every difficulty toggle (`generatedCache`); (c) the calibration clip, because `StopCoroutine` skips `finally`. | `BrandManager.BuildSaber`, `BoothFlow` | Destroy replaced meshes, materials and clips. Keep one cache entry per difficulty. Do the calibration cleanup outside `finally`. |
| B44 | Med | Garbage every frame: the HUD and the board rebuild their strings, including a StringBuilder, on every frame. | `UI/HUD.cs`, board UI | Update text only when a value changes, using TMP `SetText` with numbers. |
| B45 | Med | For custom models with several parts, only the first MeshFilter is sliced and the other parts vanish. Skinned meshes produce no debris. | `BrandManager` (`SliceSource`), `BrandModelImporter` | Combine meshes and bake skinned meshes at import. |
| B46 | Med | Models over 6000 vertices are flung whole, with 2 materials on a 1-submesh mesh, so the cap glow covers the whole model. | `Juice/JuiceManager.cs` (`Slice`) | Fix the material array. Warn and simplify at import. |
| B47 | Med | Custom logo models are fully tinted (`_Color`/`_BaseColor`), so the brand's true colours are lost. | `BrandManager` | Add a tint mode per brand: Full, Rim glow only, or None. |
| B48 | Med | The note atlas is 256×128 with a logo region of about 90 px, so logos look blurry. | `Brand/Assets.cs` (`BuildNoteAtlas`) | Use a logo decal from a texture of at least 1024 px, with mipmaps and anisotropic filtering. |
| B49 | Med | Legacy TextMesh text is blurry in VR. | `UIKit` | Switch to TextMeshPro, which uGUI 2.6 already includes. |
| B50 | Med | Likely saber lag (confirm on device): XR saber poses are set only in `Update`, but the camera updates again just before rendering, so fast swings can look one frame behind. | `SaberControl` | Re-apply the poses in `Application.onBeforeRender` (visual only), or follow the Meta rig's controller anchors. |
| B51 | Low | There are two email switches: `Settings.CollectEmail` and `BrandPack.collectEmail`. | `Core/Settings.cs` | Let the brand decide and remove the operator toggle. |
| B52 | Low | Dead code: `ScoreManager.Practice` is never used. The BrandPack slots `hitVfx`, `missVfx`, `comboVfx`, `bgLoop`, `hapticHitClip` and `hapticBombClip` are declared, but no script reads them (grep of every `.cs` under Assets), so filling them in does nothing. | `ScoreManager.cs`, `Brand/BrandPack.cs` | Wire them up (VFX; haptic clips through the Meta Haptics SDK; `bgLoop` as attract music) or delete them. |
| B53 | Low | The generated `RandomTest` song is in the song library of every build. | `SongLibrary.cs` | Include it in development builds only. |
| B54 | Low | `DemoRun` always plays `Songs[0]`. | `BoothFlow` | Make the demo run development-only and have it pick a real song. |
| B55 | Low | Shadows are enabled but the shadow distance is 0, and HDR is off. The CG unlit shaders support instancing but not the SRP Batcher. | URP asset, `Resources/Shaders` | Turn shadows off on Quest and keep instancing. The PC build gets HDR and bloom (§7). |
| B56 | Low | The leaderboard's `brandId` field actually stores the board id (brand + event). | `Leaderboard.cs` | Rename it to `boardId`, still reading the old name from existing files. |

Cube Rain (`Docs/CubeRain_Implementation_Plan.md`) exists only as a plan. It is parked and not part of v3.

## 4. Per-company Brand Kit

### 4.1 Shipping a new company (target: 15 min or less)

1. Open **Booth Saber ▸ Brand Wizard ▸ New brand** and type the company name. The wizard creates a folder from the `_Default` template.
2. **Drop in the logo** (a transparent PNG of at least 1024 px). The wizard suggests a palette from it; accept or adjust it.
3. **Optional:** drop in note, bomb, saber or wall models, and choose the logo tint mode.
4. **Pick an environment preset** and check the live preview.
5. **Add music.** Drop in 1–3 tracks, or have Claude make them with Suno. The AutoMapper creates Easy, Normal, Hard and Motion maps.
6. **Validate**, then click **Build Quest APK**, **Build PC Motion**, or both. Builds go to `Builds/<Company>/`.

### 4.2 Folder layout

```
Assets/_Project/Brands/
  _Default/                    template and fallback brand (Booth Saber)
  <Company>/
    <Company>.asset            BrandPack (the brand profile)
    logo.png, icon.png
    models/                    optional: note, bomb, saber, wall (GLB/FBX)
    music/                     tracks, generated maps, LICENSE.txt
    sfx/                       optional sound overrides
    env/                       optional custom environment prefab
Assets/_Project/Resources/BrandCatalog.asset   brands included in this build
```

Brands live outside `Resources`, so a build contains only the brands its `BrandCatalog` references. `BrandManager` loads the catalog instead of calling `Resources.LoadAll` (B39).

### 4.3 BrandPack additions

The existing colour, model, VFX, audio, haptic and leaderboard fields stay. New fields:

| Field | Purpose |
|---|---|
| `displayName` | Name shown on the headset or PC, for example "Acme Saber" |
| `packageSuffix` | Package id `com.boothsaber.<suffix>`; must be unique per company |
| `appIcon` | Launcher icon |
| `logoTintMode` | Full, Rim glow only, or None (B47) |
| `environment` | A preset (Passthrough Clean, Neon Void, Stage) or a custom prefab. `environmentProps` stays for extra props. |
| `wallStyle` | Glass, Neon frame, or a custom material, with an optional logo watermark |
| `playlist` | 1–3 songs, each with title, credit, audio, maps per level, preview time and licence note |
| `defaultLevel`, `defaultView` | Starting level; Passthrough or Arena on Quest |
| `operatorPin` | Optional PIN for the operator menu |
| `font` | Optional TMP font, used only when the company supplies a licensed font |

`collectEmail`, `emailConsentText`, `prizeText` and `leaderboardTitle` become the only email and prize settings (B51). `bgLoop` becomes the attract music (B52).

### 4.4 Brand Wizard (Editor window)

- **Create** a brand from the `_Default` template.
- **Logo import presets:** mipmaps, anisotropic filtering, alpha, and a high-res decal (B48).
- **Palette suggestion:** clusters the logo's colours and picks left, right and accent colours that:
  - differ clearly in hue
  - contrast with the background at 3:1 or better
  - stay distinguishable under a colour-blindness simulation
- **Models:** `BrandModelImporter` fits each model to 0.45 m, combines meshes, bakes skinned meshes, and warns when a model is over budget (B45, B46).
- **Preview:** "Play this brand" enters Play mode on desktop with a bot demo run. A turntable thumbnail is optional.
- **Music:** lists the songs and runs the AutoMapper (§8.3).
- **Validate.** Quest builds also run Meta's Project Setup Tool checks.
  - These block a build:
    - no logo
    - a missing, invalid or duplicate package suffix
    - no playable song for every level
    - left and right colours too similar
    - email collection turned on with no consent text
  - These give a warning:
    - logo under 1024 px
    - a model over budget
    - a song longer than the run cap
    - a track with no licence note
    - no icon
- **Build** buttons (§4.5), plus optional "Install on Quest" and "Pull leads from Quest" buttons that use adb.

### 4.5 One-click per-company builds (`BrandBuilder`)

- **Each build:**
  1. Applies the brand's product name, package id, icon and version (`bundleVersionCode` comes from the date and time).
  2. Sets `BrandCatalog` to that brand.
  3. Builds.
  4. Restores the project settings, so the project is never left in a client's state.
- **Profiles:** two Unity 6 Build Profiles, Quest and PC Motion. The brand is applied by script, so there is no profile per company.
- **Output:** `Builds/<Company>/BoothSaber_<Company>_<yyyyMMdd>_Quest.apk` and `Builds/<Company>/BoothSaber_<Company>_<yyyyMMdd>_PC/`, plus:
  - `build_info.json`, with brand, version, date, mode, songs and Unity version
  - the build report's asset list, which proves that no other brand's files are inside
- **Batch builds from the command line:** `Unity.exe -batchmode -quit -projectPath <path> -executeMethod BrandBuilder.BuildFromCommandLine -brand Acme -target quest|pc|both`.
- **Signing:** one release keystore, kept outside the project and never committed or shipped. Because each brand has its own package id, several brands can be installed side by side on one headset.
- **Save data:** each brand gets its own save folder automatically, because Unity's persistent data path follows the product name on PC and the package id on Quest.

### 4.6 Multi-brand and sales builds

- **Sponsor event with several brands:** include them all in one build. BRAND ▸ then appears in the operator menu.
- **Sales showcase build:** contains every brand, for pitching to prospects. Never give it to a client.

### 4.7 Leads

- After every score, `leads.csv` and the board CSV are appended and flushed in `exports/`.
- **PC:** EXPORT NOW also opens the exports folder.
- **Quest:** run `adb pull` on `Android/data/com.boothsaber.<suffix>/files/exports/`. The Brand Wizard has a button for this.
- Use ERASE EMAILS at the end of an event (§5.2). Consent text is required whenever emails are collected.

## 5. Operator menu and visitor flow

### 5.1 Today

The menu is built in `BoothFlow.BuildOperator`. It opens when you hold both grips and both stick clicks for 3 s (the F1 key on desktop). It has:
- **6 rows of +/- buttons (14 buttons):** Brand, Difficulty, Audio offset (-- - + ++), Saber angle, Walls, Single-song mode.
- **18 buttons:** CALIBRATE AUDIO, RECENTER, PASSTHROUGH, TUTORIAL, EMAIL OPT-IN, SONG ISSUES, DODGE SPACE, ROOM SCAN, MEASURE SPACE, EXPORT CSV, HIDE A NAME, NEW EVENT BOARD, PURGE EMAILS, RESET BOARD, SET/CLEAR PIN, DEMO RUN (BOT), BACK TO ATTRACT, CLOSE.
- **2 info lines and 3 sub-pages:** PIN pad, Song issues, Hide menu.

### 5.2 New menu: three small pages

The opening gesture stays the same. In Motion mode the menu opens with the F1 key on the PC keyboard. The menu code moves out of `BoothFlow` into its own `OperatorMenu` class.

**Main page (4 to 6 controls):**

| Control | One press does | Replaces |
|---|---|---|
| LEVEL ▸ | Cycles Easy → Normal → Hard. Each level bundles note speed, hit tolerance, bombs, walls and run length. | Difficulty ±, Walls ±, assist |
| RECENTER | Recenters the player and re-measures the dodge space (MRUK floor). | RECENTER, DODGE SPACE, MEASURE SPACE, ROOM SCAN |
| END RUN | Shown during a run only. Stops the run and returns to attract. | BACK TO ATTRACT |
| BRAND ▸ | Shown in multi-brand builds only. Switches to the next brand. | Brand ± |
| MORE… | Opens page 2. | — |
| CLOSE | Closes the menu. | CLOSE |

Below the buttons is one status line, for example `90 Hz · battery 78% · sync +12 ms · board 143 · leads 57 · songs OK`. In Motion mode it reads like `camera OK · tracking 30 fps`.

**MORE page:**
- AUDIO SYNC: a guided tap-to-the-beat check. Replaces CALIBRATE AUDIO and the four offset buttons.
- VIEW ▸: switches between Passthrough and Arena. Replaces PASSTHROUGH.
- LEADS & BOARD ▸: opens page 3.
- HIDE A NAME
- BACK

**LEADS & BOARD page:**
- EXPORT NOW
- NEW BOARD (hold 2 s): archives the current board, never deletes it, and starts a new one. Replaces NEW EVENT BOARD and RESET BOARD.
- ERASE EMAILS (hold 2 s): replaces PURGE EMAILS.
- BACK

**Removed from the menu:**

| Old control | Now |
|---|---|
| Saber angle ± | Brand setting (default 45°) |
| Single-song mode ± | Implied by the playlist: one song means no song screen |
| TUTORIAL | Always on for new visitors, and skippable |
| EMAIL OPT-IN | Brand setting |
| SONG ISSUES | Status line and log |
| SET/CLEAR PIN | Optional brand setting |
| DEMO RUN (BOT) | Development builds only |

**Result:** the main page goes from 32 controls to 4–6 (81–88% fewer). All three pages together have about 15.

### 5.3 Settings cleanup

- **Kept in PlayerPrefs:** audio offset, level, view, brand (multi-brand builds only), and the internal board/event id.
- **Removed:** saberPitch, assist, email, tutorial, singleSong, pin, walls, dodgeAuto, showRoom. A one-time migration deletes the old keys.

### 5.4 Visitor flow (attract to playing in 3 presses or fewer)

1. **Attract:** logo, top 3, call to action, attract music.
2. **Name:** an auto-generated name such as "Neon Falcon 27" and a big PLAY button. Editing the name is optional.
3. **Song:** up to 3 big tiles. Skipped when there is only one song.
4. **Tutorial:** 3 practice blocks for first-time players. Hold the trigger to skip.
5. **Countdown, then play.**
6. **Results and board on one screen:** score, rank, and the top 10 with your row highlighted.
7. **Prize:** email capture, only if the brand collects emails, with consent text and a skip button. This step moves from before the song to after the results.
8. **Back to attract** after 15 s idle.

**Motion mode differences:**
- Select a tile by holding a hand over it for 1 s.
- Start by raising both hands.
- Names are always auto-generated; the operator can edit them on the PC keyboard.
- Email capture comes later, through a phone QR code.

## 6. Two modes

### 6.1 Structure

A `BoothMode` value (Quest, Motion or Desktop) is chosen at startup:
- If XR is running, Quest.
- If this is a Motion build, Motion. The PC Build Profile sets a `BOOTH_MOTION` define.
- Otherwise, Desktop, for development.

Each mode supplies its own rig and camera, saber driver, UI pointer, level table, available views and feedback.

| | Quest 3 mode | Motion mode |
|---|---|---|
| Build | Android APK | Windows build |
| Display | Headset, cast to a TV for the crowd | TV |
| Tracking | Controllers | Webcam body pose |
| Saber driver | XR (existing) | Body (new) |
| UI input | Laser pointer and trigger | Hold a hand over a button for 1 s; raise both hands to start |
| Levels | Easy, Normal, Hard | Motion Easy, Motion Normal |
| View | Passthrough or Arena | Arena, with the camera behind the player |
| Feedback | Haptics, spatial audio | Screen flash, stereo audio |
| Walls | Dodge with your head | Dodge with your head (nose landmark); optional |

### 6.2 Quest 3 mode work

- Put Meta Building Blocks (Camera Rig, Passthrough) in the scene (B37).
- Request 90 Hz, set CPU/GPU levels, and turn on Fixed Foveated Rendering (B35).
- Use OVRInput button states (B42).
- Use Meta Haptics SDK clips (B52) and Meta XR Audio for hit sounds.
- Use the MRUK floor to measure the dodge space when the operator presses RECENTER.
- Apply saber poses before rendering (B50).
- Run the on-device checklist in §12.

### 6.3 Motion mode design (webcam and TV)

- **Packages:**
  - Unity Inference Engine (formerly Sentis), with Unity's official BlazePose sample (Apache-2.0).
  - Use the detector plus the full landmark model, and the heavy model on strong GPUs.
  - Put the licence notice in `Docs/ThirdParty.md`.
  - Motion scripts get their own assembly, included only in Windows builds, so the APK doesn't grow.
- **Each frame:**
  1. `WebCamTexture` captures 1280×720 at 30–60 fps, mirrored.
  2. The detector runs only when no player is being tracked.
  3. The landmark model runs on the GPU and returns 33 landmarks.
  4. Pick the main player: the largest, most central person.
  5. Smooth each landmark with a One Euro filter.
  6. Extrapolate about 50 ms ahead.
  7. Produce the saber poses.
- **Saber mapping:**
  - The grip sits at the wrist and points along the forearm (elbow to wrist, bent toward the index finger).
  - Positions are measured relative to the body (shoulders and hips) and scaled by the arm span measured at calibration, so a natural swing reaches every lane.
- **View:**
  - The game camera sits behind and slightly above the player's head, looking down the lanes.
  - The webcam image is mirrored so the player's right hand appears on the right.
  - An optional webcam picture-in-picture shows the player.
  - Frames are never saved or sent anywhere.
- **Cut detection is unchanged:** the Body driver feeds the same `Saber`/`CutDetector` swept quads, interpolated to the render rate.
- **Lenient levels:**
  - slower notes
  - a 1.4× hitbox
  - a wider timing window
  - direction tolerance of at least 90°; Motion Easy accepts any direction
  - no bombs on Motion Easy
  - relaxed swing-angle scoring
- **Player detection and calibration:**
  - When a person stands on the floor mark (confidence above 0.7 for 1 s), the game asks them to raise both hands.
  - Holding that for 2 s measures arm span and shoulder height.
  - If tracking is lost for more than 1 s, the game pauses and shows "Step back into view".
- **Booth setup:**
  - camera on top of the TV
  - player 2–2.5 m away
  - front lighting
  - plain background
  - a floor mark
- **Targets:**
  - tracking at 30 Hz or better
  - inference in 10 ms or less on a mid-range discrete GPU
  - motion-to-screen latency of about 100 ms or less
- **Fallback:** if BlazePose quality is weak, swap in the MediaPipe Unity Plugin behind the same driver interface.
- **Why custom code:** no Meta SDK covers webcam tracking without a headset.

## 7. Visual and audio upgrade

**Both modes:**
- TextMeshPro everywhere (B49).
- **Logo blocks:** a bevelled block, a logo decal from a texture of at least 1024 px, emissive edges in the brand colour, and our own style of direction chevron and dot (B47, B48).
- **Sabers:** a white-hot core with a brand-coloured glow, a short tapered additive trail, and sparks when sabers clash or touch a wall.
- **Slicing:** glowing brand-coloured cut faces, and debris that shrinks and fades instead of popping (B45, B46).
- **Feedback:**
  - pooled score pop-ups
  - a combo ring
  - a multiplier glow
  - greyed-out misses
  - an extra burst and haptic pulse on near-perfect cuts
- **Three environment presets.** All are tinted to the brand and pulse to the beat from `SongConductor`, using MaterialPropertyBlocks only.
  - **Passthrough Clean (Quest):** floor ring, lane strips and a floating logo, with the real room visible.
  - **Neon Void:** dark space, a brand-tinted grid, light bars on the beat, and distance fog.
  - **Stage:** a big logo backdrop, light trusses and sponsor banners.
- **Attract screen:** a rotating logo block, the top 3, a call to action, and attract music.

**Quest only:**
- No post-processing, so 90 Hz holds. Glow comes from additive halo meshes instead.
- MSAA 4× and foveation.
- Shadows off (B55).
- Check performance with the OVR Metrics Tool.

**PC/TV only:** HDR, plus a URP Volume with bloom, tonemapping and a light vignette. The PC uses its own URP asset, selected through quality levels.

**Audio:**
- Keep the synthesized default sounds and add brand overrides.
- Spatialized hits on Quest (Meta XR Audio).
- An attract loop.
- Songs compressed and preloaded (B36).

### 7.1 Hit impact (added)

Every cut plays in three beats, timed by one effects clock (`Core/FxTime.cs`) and driven by `Juice/ImpactFx.cs`.

> **Changed on 2026-12-24:** the freeze is gone, because it fought the rhythm. Everything in the table now happens in the instant of the cut, and the score and words depend on how close it was to the beat. The table is the first design, kept for reference.

| Beat | Picture | Sound and controllers |
|---|---|---|
| **Contact** (2 frames) | white flash, the block turns white, jagged star, slash, sparks | dry crack over a deep punch; hard bite |
| **Freeze** (0.08 to 0.14 s on a TV, half of that in a headset) | the world goes dark around the glowing cut, speed lines, cracks race through the air, halves shake, blade sticks | ice-like crackle, a breath sucked in; fine ticks growing |
| **Release** | the cracked air bursts like glass, shock ring, shards, the word lands, halves fly and burn away, light runs down the arena | glass burst over a lower boom, pieces tinkle; hard tear, then small ticks |

- **Stays on the beat:** only the picture stops. The music plays on, and the lanes catch up within a third of a second.
- **Grows with skill:** a clean cut freezes longer and flashes brighter; a long streak makes everything up to 16% bigger and adds lightning.
- **Special moments:** both hands at once share one two-colour pane; the last block of a song freezes 0.4 s in black and white, then lightning and confetti.
- **Screens too:** the countdown numbers and the final rank slam in with the same effects.
- **Comfort:** a headset never gets camera shake, full-screen flashes or darkening. There are at most three bright flashes in any second.
- **One slider per company:** *Hit impact* in the Brand Wizard, 0 to 1.5.

## 8. Music pipeline

### 8.1 Sources

1. Tracks made with Suno for the brand, after you approve. They need a Pro or Premier plan to be used commercially.
2. Tracks the client supplies, with the rights to use them.
3. The existing original BoothDemo track, as every brand's fallback.

The generated `RandomTest` song is for development builds only (B53).

### 8.2 Suno (official MCP, not connected yet)

- The Suno MCP is a tool for Claude, not for the game. Unity never talks to Suno.
- **Flow:**
  1. Claude generates 2–4 candidate tracks from a brand prompt.
  2. You pick one or more.
  3. The files go into `Brands/<Company>/music/`. If the MCP can't download files, you download them from your Suno library and drop them in.
  4. `LICENSE.txt` records the plan, date, Suno song id and title.
- **Prompt template:** "Energetic instrumental electronic track, 124–128 BPM, steady four-on-the-floor beat, clear build-ups and drops every 16 bars, about 75 seconds, no vocals, mood: <brand adjectives>."
- **Connecting.** Sign-in uses OAuth; no API key is needed.
  - Claude Code: run `claude mcp add --transport http suno https://api.suno.com/mcp`, then sign in.
  - Desktop app or claude.ai: Customize → Connectors → Add custom connector, named "Suno" with that URL, then sign in.
- **Licensing:**
  - Commercial use needs songs made on Pro or Premier. Free-plan songs are for personal use only.
  - Reported 2026 changes to Suno's terms are unverified, so check suno.com's terms before shipping.
  - Don't use unofficial Suno wrappers; they may break Suno's terms.

### 8.3 AutoMapper (Editor tool)

- **Input:** MP3, WAV or OGG.
- **Analysis:** onset strength (spectral flux), then tempo (autocorrelation, 90–180 BPM), then beat phase, then sections found from energy changes.
- **Placement:**
  - Reuses `RandomBeatGenerator`'s flow rules: alternating hands, swing parity, and no impossible patterns.
  - Starting densities, to be tuned by playtest: Motion 0.8 notes/s, Easy 1.2, Normal 2.0, Hard 3.0.
  - Bombs and walls appear only on Normal and Hard, in calmer sections. `WallFairness` still applies.
- **Output:** a v3 beatmap JSON for each level plus `info.dat`, which the existing loader and `SongIndexBuilder` read. Optional polish in ChroMapper.
- **Check:** the bot plays every generated map and must hit at least 98% of notes.
- **Why custom code:** neither the Meta SDK nor Unity has a beatmap generator.

## 9. Meta SDK coverage (Meta first; custom only when better)

| Part | Meta piece | Custom code? | Why |
|---|---|---|---|
| XR rig and setup | Building Blocks: Camera Rig | No | Replaces creating OVRManager/OVRCameraRig at runtime (B37) |
| Passthrough | Building Block: Passthrough | No | Already behind the hooks; moves into the scene |
| Refresh rate, CPU/GPU levels, foveation | OVRManager / OVRPlugin | No | B35 |
| Recenter, floor, dodge space | OVRManager recenter, MRUK | No | Replaces the room-scan and space buttons |
| Controller buttons | OVRInput | No | Built-in press states fix B42 |
| Haptics | Meta Haptics SDK (.haptic clips) | No | Wires up `hapticHitClip` and `hapticBombClip` (B52) |
| Spatial audio | Meta XR Audio SDK | No | Spatialized hit sounds |
| Spectator view (Quest mode) | Built-in Quest casting | No | The TV shows the player's view with no code |
| Build checks | Meta Project Setup Tool | No | Runs during Brand Wizard validation |
| Performance checks | OVR Metrics Tool | No | Frame timing on the device |
| UI pointer | Interaction SDK ray (considered) | Yes, keep the existing one | One small pointer covers laser, mouse and hover-to-select in all three modes. The Interaction SDK only covers Quest and would need a uGUI rewrite. |
| Slicing, timing, scoring, walls | — | Yes (existing) | No Meta equivalent |
| Leaderboard and leads | Platform SDK leaderboards (considered) | Yes (existing) | The booth needs offline, per-event boards and email capture, with no Meta accounts |
| Webcam body tracking | — | Yes | Motion mode has no headset |
| Brand Wizard, builds, AutoMapper | — | Yes | Project-specific tools |

## 10. What gets cut

- The operator menu's main page drops from 32 controls to 6 or fewer (§5.2).
- The PIN pad and song-issues sub-pages: replaced by a brand setting and the status line.
- Email capture before the song: moves to after the results.
- The separate leaderboard screen: merged into the results screen.
- Saber angle, single-song, tutorial and email toggles: become brand settings or automatic.
- Demo run and the `RandomTest` song: development builds only.
- Unused brand slots and `ScoreManager.Practice`: wired up or deleted.
- Cube Rain: parked.

## 11. Milestones

| | Milestone | Main work | Done when | Needs from you | Effort* |
|---|---|---|---|---|---|
| M0 | Stability and performance | B35–B38, B41–B44, B50, B53, B54, B56; Quest smoke test of the current APK | Tests pass (the 39 existing plus new ones); 5 bot runs with no frame over 20 ms on desktop; the leaderboard recovers from a simulated crash; the HUD creates no per-frame garbage | A 15-minute Quest smoke test | 2–3 days |
| M1 | Brand Kit and per-company builds | `BrandCatalog`, the folder layout and new BrandPack fields, with existing brands migrated; the Brand Wizard; `BrandBuilder` and its command line; B39, B40, B45–B48, B51 | A new test brand goes from logo to APK in 15 min or less; its build report lists no other brand; two brand APKs install side by side; validation catches a missing logo, weak contrast and missing songs | A real or test company logo | 3–4 days |
| M2 | Menu cut and visitor flow | `OperatorMenu` (3 pages, status line, hold-to-confirm); settings migration; the new visitor flow; automatic CSV export | The main page has 6 controls or fewer; every removed control is automatic or a brand setting; attract to playing takes 3 presses or fewer | Quick feedback on the flow | 2 days |
| M3 | Visual upgrade | TMP; logo blocks; saber core and trail; slicing polish; 3 environments; PC bloom; Quest glow; shadows off; B49, B52, B55 | Before/after captures in all modes; 90 Hz holds on Quest; text readable at 2 m | A headset check | 3 days |
| M4 | Motion mode | Inference Engine and BlazePose; pose tracker; One Euro filter; Body saber driver; player detection and calibration; Motion levels; TV camera; hover-to-select UI | Tracking at 30 Hz or better; latency about 100 ms or less; 5 new players hit at least 80% of notes on Motion Easy after the tutorial; a 2-hour soak with no crash | Booth PC, webcam and TV | 4–5 days |
| M5 | Music | Connect Suno (after approval); 2–3 tracks for the default brand; the AutoMapper; song tiles showing title and length | Generated maps pass validation and the bot check; a tester rates Easy and Normal fun and fair; each track's licence is recorded | Suno approval, a Pro or Premier plan, and sign-in | 1–2 days |
| M6 | Device QA and booth dry run | Quest and Motion checklists (§12); ops guide in the README | Every checklist item passes; a 2-hour booth simulation with 20+ runs needs no unplanned operator action | Headset and webcam sessions | 1–2 days |

\*Rough focused days. Claude writes the code; the headset, webcam and Suno steps need you. M5 can run any time after you approve Suno.

## 12. Verification

- **Before any playtest:** back up `%USERPROFILE%\AppData\LocalLow\Booth Saber`, because playtests write to the real save folder. Restore it afterwards.
- **Automated tests:** the EditMode tests (39 today), plus new ones for:
  - leaderboard recovery
  - input hysteresis
  - brand switching without leaks
  - `BrandBuilder` restoring settings
  - palette contrast
  - the One Euro filter
  - AutoMapper reachability
- **Bot playtests:** check `playtest_report.json` for the worst frame, the number of frames over 16 ms, and the timing mean.
- **Desktop smoke test:** every visitor screen and every operator page.
- **Quest checklist:**
  - 90 Hz in OVR Metrics
  - passthrough
  - recenter
  - haptics
  - the menu gesture
  - no trigger double-fire
  - the board survives a force-quit during a save
  - one hour of play for battery and heat
  - two brand APKs installed side by side
- **Motion checklist:**
  - tracking rate
  - latency
  - people walking through the frame
  - booth lighting
  - a 2-hour soak
- **Brand isolation:** each build report lists only that brand's assets.

## 13. Risks

| Risk | Impact | Mitigation |
|---|---|---|
| The Quest build has never run on a headset | Device-only bugs found late | Smoke test at the start of M0; Building Blocks |
| Webcam tracking under booth lighting | Motion mode feels bad | Lenient Motion levels, a setup guide, the heavy model on strong GPUs, the MediaPipe fallback |
| Suno licensing or terms change | Tracks can't be used commercially | Pro or Premier plan, a licence file per track, client or original music as fallback |
| Too close to Beat Saber | Legal risk | The naming and look rule (§1), our own art and palettes, no Beat Saber assets |
| The wrong brand shipped to a client | Confidentiality breach | Catalog-based builds, a build report check, the company name in every file name |
| Lost keystore | Installed APKs can't be updated | Keep a keystore backup outside the project |
| Scope creep | Delays | Follow the milestone order; Cube Rain stays parked |

## 14. Sources

- Suno MCP beta release notes: https://suno.com/release-notes/suno-mcp-beta
- Suno MCP page: https://suno.com/mcp
- Suno help, MCP: https://help.suno.com/en/articles/14486145
- Suno help, commercial use: https://help.suno.com/en/articles/2416769
- Suno terms update: https://about.suno.com/blog/suno-updates-tos
- Suno commercial rights explainer: https://dynamoi.com/learn/ai-music-distribution/suno-commercial-rights-explained
- Suno partner program news: https://www.digitalmusicnews.com/2026/07/03/suno-is-opening-an-api-partner-program/
- Community Suno MCPs (not recommended): https://github.com/beningo/suno-mcp, https://pypi.org/project/mcp-suno/
- Unity BlazePose for Inference Engine: https://huggingface.co/unity/inference-engine-blaze-pose
