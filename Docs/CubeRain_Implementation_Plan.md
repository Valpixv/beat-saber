# Cube Rain: Implementation Plan

**What it is:** a 60-second branded prize game based on China's "red envelope rain" (红包雨). Cubes fall around the player in passthrough; the player touches them with the sabers to catch them. Gold cubes are worth more and dark cubes cost points. A higher score wins a better prize tier.
**Placeholder art:** plain white cubes. They will be replaced by logo models later, through a field in the brand pack. No code changes needed.
**Status:** plan only.
**Estimate:** about 1.5–2 dev days.

## 0. Rules for this build
- **No new project.** Cube Rain is a second **game mode** inside Booth Saber. A separate Unity project would cost several GB of disk (its own Library folder) and duplicate every system.
- **No new packages and no imported assets.** The cube is the existing note mesh, the music is the existing procedural beat, and the sounds are the existing synthesized ones.
- **About 250 new lines** in one new file, plus small hooks in four existing files.
- **Meta SDKs used:** everything already installed. Nothing new is added.

| Need | What it uses | New code? |
|---|---|---|
| Passthrough room | Meta XR Core (already on) | none |
| Keep cubes away from furniture | MRUK + Guardian, through `MeasureSpace()` from walls | none: reuse the measured free space |
| Catch haptics | Meta Haptics SDK through `Juice.HapticClip` (fallback buzz) | none |
| 3D sound at each catch | Meta XR Audio through `AudioBank` | none |
| Catch effect | `JuiceManager.OnCut` (slice halves, sparks, pop text) | none |
| Grabbing | **Not** the Meta Interaction SDK: the sabers already exist and touching a cube with a blade is about 15 lines. The Interaction SDK would add hundreds of MB and a new rig for a worse booth experience (controllers, hand poses, teaching a grab). | ~15 lines |
| Music + timing | `RandomBeatGenerator.Generate(...)` (procedural music, no audio files) and `SongConductor` | none |
| Names, email, countdown, results, leaderboard, operator menu, timeouts | `BoothFlow` | a few `if (Rain)` lines |

## 1. Gameplay (v1)
- **Length:** 60 s, at 110 BPM procedural music.
- **Spawning:** one cube per generated note time, at about half the Saber density. Each cube spawns 3.5 m up, at a random spot in front of the player: x within ±1.0 m (clamped to the measured free space), z 0.4–1.2 m.
- **Falling:** the cube falls at 2.5 m/s and reaches chest height on its beat, so catches land on the music. Its position is a pure function of song time, like notes. It spins slowly.
- **Catching:** any part of either blade within **0.22 m** of the cube centre, in any direction, with any colour.
- **Cube types:** 85% white (+10), 5% gold (+50, bright and bigger), 10% dark (−30 and the combo resets).
- **Multiplier:** catching streaks reuse the existing x2/x4/x8 multiplier. A cube that falls below 0.3 m is just gone: no penalty, no combo break. This keeps first-timers happy.
- **Fairness:** consecutive cubes alternate between the left and right half. No two cubes within 0.25 s are more than 1.2 m apart. Dark cubes never land within 0.4 m of a white cube on the same beat.

## 2. Code changes

### 2.1 `Gameplay/CubeRain.cs` (new, about 200 lines)
One MonoBehaviour that owns the whole mode:
- **`Begin(Beatmap map, WallSpace space, int seed)`:** turns each note into a `RainCube` struct {time, x, z, kind} with a seeded RNG, so a run is reproducible. Applies the fairness rules.
- **Pool:** a pool of `Note` instances created from the active brand's note prefab, using the same factory as `NoteSpawner.Rebuild`. White, gold and dark are just tints, and the arrow and dot are hidden.
  - `brand.rainCubePrefab` (new field) replaces the mesh when it is set. That is where the logo models go later.
- **`Update`:**
  - **Pose:** `y = ChestY + (time - songTime) * FallSpeed`, plus a slow spin. Each cube spawns when y < 3.5 and despawns when y < 0.3.
  - **Catch test:** for each saber, sample the blade at 3 points between `PrevBase/PrevTip` and `Base/Tip`, so fast swings never tunnel. Test the distance to each active cube.
  - **On catch:** build a `CutInfo` from `TipVelocity`, then call `Juice.OnCut(note, info)` (slice, sparks, sound and haptics for free). Call `Score.AddRain(points)`, show a pop ("+10", "+50 GOLD!", "−30"), and play a bomb sound for dark cubes.
- **`Clear()`** and **`AllDone`:** the same pattern as `WallSpawner`.

### 2.2 Small hooks in existing files
- **`Core/Settings.cs`:** `GameMode` = "saber" | "rain" (a PlayerPrefs string, like `Walls`).
- **`Booth/BoothFlow.cs`:**
  - **Operator menu:** a **Game** row (SABER / RAIN).
  - **`ChooseSong` path:** in Rain mode, skip song select and the tutorial and go straight to Countdown with a generated 60 s map. The countdown says "CATCH THE CUBES! Avoid dark ones".
  - **`StartRun`:** if Rain, give the note spawner and walls an empty map, and call `Game.Rain.Begin(map, LastSpace, seed)`. `StopRun` calls `Game.Rain.Clear()`.
  - **Results:** show caught / total, gold caught and the **prize tier**.
- **`Gameplay/ScoreManager.cs`:**
  - `AddRain(int pts)` adds `pts × Multiplier`, and for positive points increments Hits and fills the multiplier.
  - `RainPenalty()` takes the −30 and breaks the combo.
  - Rank uses the existing hit ratio (caught / total).
- **`Brand/BrandPack.cs`:**
  - `rainCubePrefab` (GameObject, null = white cube).
  - `rainPrizes`, a list of {minScore, text}, e.g. `800: Tote bag`, `400: Sticker`, `0: Thanks for playing!`. The current `prizeText` stays as the fallback.
  - The leaderboard id gets the suffix `_rain`, so each mode has its own board.
- **`Core/Game.cs` / `GameBootstrap.cs`:** create `Game.Rain`.

### 2.3 Not doing (on purpose)
No new menus, no hand tracking (could come later through the Core SDK's built-in `OVRHand`, with no new package), no online prize system, no physics engine (pure clock-driven motion, like notes), and no new art or audio files.

## 3. Testing (reuses the existing harness)
- **Unit tests (EditMode), about 4:**
  - The same seed gives the same cubes.
  - Every cube spawns within the free space.
  - The fairness gaps hold over 50 seeds.
  - The prize tier comes from the score.
- **Playtest:** `BoothSaber.exe -playtest -mode rain -bot perfect|human -out QA/rain`. The bot steers a blade tip to the next cube using the existing `SaberControl` bot path, with an aim point from `CubeRain.NextTarget`.
  - The report adds `rainCaught`, `rainTotal`, `rainGold`, `rainDark`, `prizeTier` and frame time.
  - Screenshots: mid-rain, a catch pop, results with the prize.
- **Back up the save folder first** (`AppData\LocalLow\Booth Saber`) and restore it after, as with walls.
- **On Quest 3:** check that cubes fall inside reach for short and tall players, that dark cubes read clearly in passthrough, and that frame time stays under 11 ms with up to about 12 cubes on screen.

## 4. Milestones
| # | Step | Done when |
|---|---|---|
| R1 | `CubeRain.cs` spawn + fall + catch, white cubes only | a desktop run shows falling cubes and mouse-saber catches |
| R2 | Gold/dark cubes, scoring, multiplier, fairness | unit tests pass |
| R3 | Operator **Game** row, flow skips, results + prize tier, `_rain` board | full booth loop works from Attract to Leaderboard |
| R4 | Playtest harness + bot, Quest APK build | 0 errors, screenshots reviewed |
| R5 | (Later) logo models through `rainCubePrefab` | swap one field per brand |

## 5. Disk impact
- New source files total about 10 KB. There are no new packages, textures or audio. The APK size stays about the same (around 74 MB).
- Playtest output goes to `QA/rain` (a few MB of screenshots; safe to delete).
