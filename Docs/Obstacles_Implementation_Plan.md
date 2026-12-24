# Booth Saber: Walls (Obstacles) Implementation Plan

**Goal:** add Beat Saber-style walls (translucent barriers the player dodges by stepping sideways or ducking) without breaking the booth experience: first-timers, a small play area, crowds, and a TV audience.
**Status:** implemented (W0–W6) and tested on desktop, 2026-12-04. Still needs a test on a real Quest 3 (see section 9).
**Estimate:** about 4–5 dev days plus a half-day headset test.
**Rule:** use Meta's SDKs wherever they cover a piece. Custom code is only for the parts Meta doesn't provide, and each one gives the reason.

---

## 0. Meta SDKs used vs. custom code

| Piece | Source | Package |
|---|---|---|
| Head and controller poses, passthrough | **Meta XR Core SDK** (already in the project) | `com.meta.xr.sdk.core` |
| Booth safety: real room size, furniture, and the safe space to dodge into | **Mixed Reality Utility Kit (MRUK)**: room bounds, labelled anchors (TABLE, WALL_FACE, OTHER), `IsPositionInRoom`. Falls back to the Guardian boundary through Core SDK `OVRBoundary` if there's no room scan. | `com.meta.xr.mrutilitykit` |
| Testing head dodges on PC | **Meta XR Simulator** (an OpenXR runtime on PC: simulated head and controllers, plus synthetic rooms for MRUK testing) | `com.meta.xr.simulator` |
| Wall hit and saber-in-wall vibration | **Meta Haptics SDK** playing clips designed in **Meta Haptics Studio** (`HapticClipPlayer`) | `com.meta.xr.sdk.haptics` |
| Wall hum and hit sound placed at the wall | **Meta XR Audio SDK** (`MetaXRAudioSource` spatializer, room acoustics off for the booth) | `com.meta.xr.sdk.audio` |
| Wall look | **Custom**, reusing our existing brand-tinted shaders. Meta has no wall effect; the walls must follow each client's brand colours, as the notes do. | (none) |
| Reading map walls, spawning in time with the music, head-in-wall check, scoring, fairness rules | **Custom.** No Meta SDK has beat-game logic. The head-in-wall check is a simple box test driven by the music clock rather than Unity physics triggers. Physics triggers run on the physics tick and would fire up to 11 ms late or early relative to the music; the box test costs about 0.01 ms and stays in sync with the music clock. | (none) |

**Before W1, check** that all four new packages are on version 210.x, the same as Core. Check that the Haptics and Audio SDKs work with OpenXR and the Meta XR feature this project uses. The APK must add the `com.oculus.permission.USE_SCENE` permission for MRUK.

---

## 1. Design decisions (summary)

| Topic | Decision | Why |
|---|---|---|
| Wall types | **Side walls** (full height, one or two lanes) and **crouch walls** (overhead, across the lanes) | Matches the Beat Saber map format; covers every mapped wall |
| Who gets walls | New `walls` setting per difficulty: **Easy = Off** (or side walls only, set by the operator), **Standard = All** | Booth first-timers already struggle with notes (the QA found that). Ducking in a crowded booth is a safety risk. |
| Penalty | Entering a wall **breaks combo and drops the multiplier one step**, once per wall entry (not per frame). There's no fail state. | Same feel as Beat Saber, and nobody gets kicked off mid-song at a booth |
| Feedback | Edge glow on the wall, a spatialized hum (Meta XR Audio), a Haptics Studio clip on both controllers, and a **dimmed, desaturated peripheral fade** (not a red full-screen flash) | Comfortable in VR; the plan already avoids full-screen vignettes |
| Sizing | Crouch-wall height comes from the **player's measured head height**, not fixed metres | A 1.55 m and a 1.95 m player get the same "duck about 25 cm" challenge |
| Sabers vs walls | Sabers pass through, with sparks and haptic buzz while inside | Beat Saber behaviour; teaches "don't swing into walls" |
| Safety | The largest sideways dodge is **measured, not guessed**. At the countdown, MRUK (or the Guardian boundary) gives the free space on each side of the player. Side walls are only allowed toward a side with at least 0.8 m clear. Without room data the cap is 1 lane (0.6 m). The operator still has a **Walls** toggle. | Booth floor is small, spectators stand close, and the furniture differs at every event |

---

## 2. Data model and loading

### 2.1 `ObstacleData` (new, in `Core/Beatmap.cs`)
```csharp
[Serializable]
public struct ObstacleData
{
    public float beat, durationBeats;   // from the map
    public float time, endTime;         // seconds, filled by Beatmap.Finish()
    public int x, y, w, h;              // lane x 0-3, row y 0-2, width in lanes, height in rows (v3 units)
    public bool IsCrouch => y >= 2 && w >= 3; // overhead wall spanning most lanes
}
```
- `Beatmap.obstacles` is a `List<ObstacleData>`. `Finish()` sorts it by time and fills in `time` and `endTime` using `BeatToTime` (so BPM changes are handled).
- `Beatmap.Duration` also considers the last `endTime`.
- `ForPlay(DifficultyProfile)`:
  - It drops walls when `profile.walls == WallMode.Off`.
  - It keeps only side walls (and clamps their `x` to the operator's max dodge) for `SideOnly`.
  - It cuts walls past the song cap (a wall that crosses the cap is shortened).

### 2.2 Loader (`Core/BeatmapLoader.cs`)
| Format | JSON | Mapping |
|---|---|---|
| v3 | `"obstacles": [{b, d, x, y, w, h}]` | Direct |
| v2 | `"_obstacles": [{_time, _duration, _lineIndex, _type, _width}]` | `_type 0` → full height (`y=0, h=5`); `_type 1` → crouch (`y=2, h=3`) |
| v4 | `"obstacles": [{b, i}]` plus `"obstaclesData": [{d, x, y, w, h}]` | Look up by index |

Validation goes into the existing `SongLibrary` checks: reject `d <= 0`, `w <= 0`, and `x + w > 4`. Bad walls are dropped individually and logged to **Song issues**; one bad wall shouldn't drop the whole song.

### 2.3 Geometry (v3 units → metres, in `Cfg`)
- Lanes: `xLeft = (x - 2) * LaneSpacing`, `width = w * LaneSpacing` (same lane grid as `LanePos`).
- Vertical: the bottom is `RowToY(y)` and the top is `RowToY(y + h)`, where the unit height is 0.4 m from the floor.
  - Crouch walls set their **bottom = HeadHeight − 0.25 m** (`Cfg.CrouchY`, computed at the countdown alongside `ChestY`).
  - Side walls run from the floor to 2.5 m.
- Depth: `length = (endTime - time) * NoteSpeed`. The front face uses the same `z(t)` as notes, so walls and notes stay in sync with the dspTime clock.

---

## 3. Runtime

### 3.1 `Wall.cs` (new, `Scripts/Gameplay/`)
- A pooled object with a cube mesh scaled to the wall, plus a separate edge-frame mesh (12 thin quads or a line strip).
- `UpdatePose(songTime)`: the front is at `HitZ + (time - songTime) * NoteSpeed` and the back is at `front + length`.
- Materials:
  - The body uses `BoothSaber/Transparent` (alpha 0.18, tinted with a new `BrandPack.wallColor`, defaulting to `accentColor`).
  - The frame uses `BoothSaber/Additive`.
  - Render queue goes below UI panels (there's precedent: the rails use 2950).
- Quest performance:
  - One body per wall, back-face culling on, and no per-frame allocation.
  - Cap the transparent screen coverage: when the player's head is inside a wall, the body alpha fades to 0.05 (the fade is the feedback instead).

### 3.2 Spawning (`NoteSpawner.cs`)
- Add a second cursor `nextWall` over `map.obstacles` with the same look-ahead (`Cfg.TravelTime`), plus a `Wall` pool.
- Prewarm the pool to the map's peak number of walls at once (reuse the `PeakConcurrent` approach).
- `AllDone` also waits for walls to pass `DespawnZ`.
- `Clear()` and brand switching rebuild the wall pool too (the brand row is already locked mid-run).

### 3.3 Head collision (`WallCollision.cs`, new)
- Each frame while Playing, take the head position from `Game.Rig.Cam` and treat it as a sphere with radius 0.12 m.
- Test the sphere against every active wall's box (they're axis-aligned, so this is a cheap per-axis clamp).
- Behaviour:
  - Moving from outside to inside raises the `WallEntered(wall)` event once.
  - Staying inside accumulates `WallSeconds`.
  - Leaving raises `WallExited`.
- Grace period: ignore the first **80 ms** of contact. Tracking jitter and brushing an edge shouldn't break a combo.
- On PC, use the **Meta XR Simulator** instead of writing lean keys. Run the game in XR mode with the Simulator as the OpenXR runtime and move the simulated head with the mouse and keyboard. This tests the exact Quest code path.
- In the plain desktop/TV build (no XR runtime), walls are **visual only**: they're drawn, but they don't penalize the player.

### 3.3b Safe dodge space (`PlaySpace.cs`, a small adapter over MRUK)
- At every countdown, next to the existing recenter:
  1. Call `MRUK.Instance.GetCurrentRoom()`.
  2. Cast rays left and right at hip height (0.9 m) against the room's anchors and walls (`room.Raycast`).
  3. Measure `freeLeft` and `freeRight`, minus a 0.3 m margin.
- With no room scan, use the Core SDK's Guardian boundary geometry (`OVRBoundary`). In the Simulator, use one of its synthetic rooms.
- Side walls in lane 0 (the player dodges right) need `freeRight ≥ 0.8 m`. Walls in lane 3 need `freeLeft ≥ 0.8 m`. Otherwise `ForPlay` drops them for this run, and the operator info line shows "walls limited: table on left".
- One-time booth setup is to run the headset's **Space Setup** at the booth. The README gets this as an operator step.

### 3.4 Sabers in walls (`CutDetector` / `Saber`)
- While a saber tip segment is inside a wall box, show spark particles at the contact point. Loop a Haptics Studio clip (`saber_in_wall.haptic`) on that hand through `HapticClipPlayer` (`isLooping`, amplitude scaled 0.3), and stop it on exit.
- There's no penalty, but the multiplier doesn't fill while inside (matches Beat Saber).

### 3.5 Scoring (`ScoreManager.cs`)
- `OnWallEntered()`: break the combo (reuse the `ComboBroken` event, so the HUD flash and combo-break sound fire for free), drop the multiplier one step (×8 → ×4 → ×2 → ×1), and increment `WallHits`.
- New stats: `WallHits`, `WallsTotal`, `WallSeconds`, and `WallsDodged = WallsTotal − walls entered`.
- Rank is unchanged (it stays based on sliced blocks or score %). Walls only affect score through the combo and multiplier.

### 3.6 Feedback (`JuiceManager.cs`, `HUD.cs`, `AudioBank.cs`)
- Wall entry plays a short "thunk" plus a looping hum while inside. Both are emitted from the wall's nearest point through a `MetaXRAudioSource` (Meta XR Audio spatializer), so the player hears which side the wall is on. It also plays the `wall_hit.haptic` clip (Haptics Studio) on both controllers.
- `BrandPack` already has `hapticHitClip` / `hapticBombClip` slots. Add `hapticWallClip` / `hapticSaberWallClip` and type them as Meta `HapticClip`, in the MetaXR assembly. Default clips ship in `Resources/Haptics/`. Off-Quest, fall back to the current `HapticSpec`.
- The peripheral dim is a head-locked ring mesh (inner clear, outer 40% dark), faded in over 0.15 s. It's comfortable and readable on the TV cast.
- The HUD shows a small "WALL" pop near the combo.
- Results add the line **Walls dodged x / y** (shown only if the map had walls).

### 3.7 Random generator (`RandomBeatGenerator.cs`)
- Add walls only when `profile.walls != Off`:
  - Side walls of 1–2 beats in lane 0 or 3, at most one every 8 beats.
  - Crouch walls only in Standard, at most one every 16 beats, never in the first 8 or last 4 beats.
- **Fairness rules** are shared with loaded maps through `WallFairness.Validate`:
  1. No note's cell may sit inside a wall's lanes and rows during the wall's lifetime ± 0.25 beat. The note is dropped, not the wall.
  2. There must be at least one free 1-lane gap at head height during any side wall.
  3. Leave 2 beats between a crouch wall's end and the next note in the top row.
  4. In `SideOnly` mode, drop walls that would cover lanes 1–2 (the player never has to leave centre by more than one lane).

---

## 4. Operator menu and settings

| Setting | Values | Default |
|---|---|---|
| **Walls** | Off / Side only / All | Easy: Off · Standard: All |
| **Dodge space** | Auto (MRUK/Guardian) / Cap 1 lane | Auto |
| **Show room scan** | On / Off (draws MRUK furniture outlines so the operator can check them) | Off |

These are stored in `Settings` (PlayerPrefs) and shown on the operator info line. They're read into `DifficultyProfile` at runtime: `walls` becomes a field and the toggle overrides it.

---

## 5. Testing

**EditMode unit tests** (added to `CoreTests.cs`):
1. Parsing v3, v2 and v4 walls matches the expected `ObstacleData` (including v2 `_type` 0/1).
2. With BPM changes, `time` and `endTime` are converted correctly.
3. `ForPlay`: Off drops all walls, SideOnly drops crouch and centre walls, and the cap shortens a crossing wall.
4. Collision: a head point inside, outside or on the edge (with grace) gives the right event sequence.
5. Fairness: notes inside a wall are dropped, and a free lane always exists.
6. Generator: seeded output has 0 fairness violations across 50 seeds.

**Playtest harness:**
- New `-walls off|side|all` flag.
- The human bot gets a "head" driver that dodges walls with a 250 ms reaction time and a 10% chance of being late.
- The report adds `wallHits`, `wallSeconds` and `wallsDodged`.
- Pass bar: the perfect bot gets 0 wall hits, and the human bot keeps an S rank on Easy+Side.
- Add a new demo map `BoothDemoWalls` (v3) with both wall types for the screenshots.

**Meta XR Simulator (before the headset session):**
- Dodge side and crouch walls with the simulated head.
- Load a synthetic room with a table on one side and confirm that side's walls are dropped.
- Confirm haptics and spatial audio fire through the Simulator's event log.

**Quest 3 check (half a day):**
- Wall visibility in passthrough.
- Frame time with 3 walls on screen (target under 11.1 ms at 90 Hz).
- Crouch height feels right for short and tall testers.
- Comfort of the dim effect.
- Real booth floor space with Max dodge at 0.6 m.

---

## 6. Milestones

| # | Work | Days |
|---|---|---|
| W0 | Add the MRUK, Simulator, Haptics and Audio packages (version-matched to 210); add the USE_SCENE permission; confirm the APK and Windows builds still compile | 0.25 |
| W1 | Data model, v2/v3/v4 parsing, validation, `ForPlay`, unit tests 1–3 | 0.75 |
| W2 | `Wall` visuals, pooling, spawning, brand `wallColor` | 1 |
| W3 | Head collision, scoring, combo/multiplier hooks, dim effect; Meta Haptics clips and Meta XR Audio sources; test 4 | 1 |
| W3b | `PlaySpace` (MRUK raycasts plus Guardian fallback), side-wall gating, operator "walls limited" line | 0.5 |
| W4 | Saber-in-wall sparks and haptics, generator walls, fairness validator, tests 5–6 | 0.75 |
| W5 | Operator settings, results line, harness head bot and metrics, demo map, README (including the Space Setup step) | 0.75 |
| W6 | Meta XR Simulator pass, then the Quest 3 session and tuning (alpha, grace, crouch offset, haptic clips) | 0.5 |

---

## 7. Risks

| Risk | Mitigation |
|---|---|
| Players stepping or ducking into spectators or the booth furniture | Easy has walls off by default. MRUK measures the free space and side walls are only sent toward clear space. The Guardian boundary is the fallback, with a 1-lane cap if there's no room data. |
| New Meta packages not matching SDK 210 or OpenXR | W0 checks this first. If Haptics or Audio won't work with OpenXR, fall back to the existing `HapticSpec` and Unity audio for that piece only. |
| Room scan permission prompt at the booth | The operator grants it once during setup. Without permission, the game uses the Guardian fallback; it never blocks play. |
| Room scan out of date (booth moved) | The operator **Show room scan** toggle shows a stale scan; re-run Space Setup |
| Transparent overdraw on Quest when a wall fills the view | Low body alpha, fade to near-zero when the head is inside, and edges carry the shape |
| Head-tracking jitter causing unfair combo breaks | 80 ms grace and a 0.12 m head radius (smaller than the real head) |
| Custom maps with impossible walls | `WallFairness.Validate` and per-wall rejection logged to Song issues |
| PC testing can't dodge | Meta XR Simulator for dodge tests; the plain desktop/TV build shows walls as visuals only |
| Accessibility (seated players, wheelchair users) | The operator sets Walls to Off per player from the menu, or sets Side only |

---

## 8. Files touched

**New files:**
- `Scripts/Gameplay/Wall.cs`
- `Scripts/Gameplay/WallCollision.cs`
- `Scripts/Core/WallFairness.cs`
- `Scripts/MetaXR/Core/PlaySpace.cs` (MRUK and Guardian)
- `Scripts/MetaXR/Core/MetaHaptics.cs` (HapticClipPlayer wrapper)
- `Resources/Haptics/wall_hit.haptic` and `saber_in_wall.haptic`
- `Packages/manifest.json`, with the four Meta packages added
- `StreamingAssets/Songs/BoothDemoWalls/`

**Changed files:**
- Core: `Beatmap.cs`, `BeatmapLoader.cs`, `SongLibrary.cs`, `Cfg.cs`, `DifficultyProfile.cs`, `Settings.cs`, `RandomBeatGenerator.cs`
- Gameplay: `NoteSpawner.cs`, `CutDetector.cs`, `ScoreManager.cs`
- Feedback and UI: `JuiceManager.cs`, `AudioBank.cs`, `HUD.cs`
- Booth: `BoothFlow.cs` (operator rows and results), `BrandPack.cs` (`wallColor`, `wallHitSound`)
- Testing and docs: `PlaytestHarness.cs`, `CoreTests.cs`, `README.md`


---

## 9. Implementation notes and results (2026-12-04)

### Changes from the plan
- **Meta XR Simulator package removed.** `com.meta.xr.simulator` 81 doesn't compile against Core SDK 210. Core 210 already includes the Simulator, so use it from the Meta XR toolbar.
- **Spawning lives in `WallSpawner.cs`** (its own pool), not inside `NoteSpawner`. Notes are untouched.
- **Guardian fallback** uses OpenXR stage bounds (`XRInputSubsystem.TryGetBoundaryPoints`) first, because `OVRBoundary` is deprecated under OpenXR. `OVRBoundary` stays as a second try.
- **MRUK world lock is off**, because it would override recenter. Each measurement checks whether the room is in world or tracking-space coordinates.
- **`MaxDodge` = 1.2 m.** The game never sends the head past the outer lane edge, even when there is more room. Without this, the fairness check accepted "walk around the wall" escapes.
- **Wall body alpha is 0.07**, not 0.2. In linear colour space 0.2 looked like solid grey. The bright edge frame carries the shape.
- **Head-contact sparks removed.** They filled the view. The dim, haptics and hum are enough.
- **HUD top-5 board moved up** so it no longer overlaps the score.

### Verification
- **Unit tests:** 39/39 EditMode pass (13 new wall tests: parsing v2/v3/v4, malformed walls, modes, dodge space, fairness over 50 generator seeds, notes inside walls, song cap, crouch height).
- **Automated playtests** (`QA/walls/`), 0 errors, 0 warnings, about 11 ms frame time, no pool overflows:

| Run | Setup | Result |
|---|---|---|
| A | Standard, walls all | walls spawn, dodged |
| B | Easy (default) | walls off: 0 spawned, 7 removed |
| C2 | `-space 0.45,2` (table on the left) | 5 + 1 walls removed that needed a left dodge |
| D | Easy + SIDE, perfect bot | rank SS, 0 wall hits |
| E | human bot, `-latewalls` | RandomTest 2 hits (7/9 dodged), BoothDemo 3 hits; combo breaks, dim and "WALL!" shown |

### Still to check on a Quest 3
1. MRUK room frame after recenter (operator **MEASURE SPACE**: the numbers should match a tape measure).
2. Meta Haptics clips feel right on Touch Plus controllers. Fallback is a simple buzz.
3. Meta XR Audio hum position, and the dim effect's comfort for first-timers.
4. Duck height (`CrouchFromHead`) for tall and short players.
