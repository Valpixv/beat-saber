# Booth Saber – QA / Playtest Report (build_v1)

Tester: QA playtest agent · Date: 2026-12-04 · Build: `QA/build_v1/BoothSaber.exe` (desktop sim) + source review of `Assets/_Project/Scripts/**`.
All evidence lives under `C:\Users\valpi\bs\QA\runs\` (one folder per run: `playtest_report.json`, PNGs, `player.log`). Test maps: `C:\Users\valpi\bs\QA\testsongs\` (regenerate with `_generate_testsongs.py <outdir>`). Run wrapper: `QA/runs/_run.sh`.

## 1. Summary

### Runs

| Run | Flags | Result (score · % · rank · hits/notes · miss/bad/bomb) | Exit |
|---|---|---|---|
| r01_perfect_all | perfect, all songs, ALICE + email | RandomTest 75,965 · 96.9% SS · 94/94 · 0/0/0; BoothDemo 74,417 · 97.2% SS · 92/92 | 0 |
| r02_human_all | human, all songs, BOB, skip email | RandomTest 29,576 · **37.7% C** · 80/94 · 13/1/0; BoothDemo 33,691 · **44.0% C** · 85/92 · 4/3/1 | 0 |
| r03_fintech_human_operator | fintech-demo, human, BoothDemo, "Zoë 日本", email, -operator | 33,160 · 43.3% C · 80/92 · 10/2/0; CSV exported; brand cycled | 0 |
| r04_noaudioclock_longname | perfect, BoothDemo, -noaudioclock, 20-char name | 74,627 · 97.4% SS (clock=realtime, timing same as DSP); name truncated to 12 | 0 |
| r05_profanity | human, RandomTest, "sh1t" | Filter blocked ("Please pick another name") ✔ | 0 |
| r06_emptyname_bademail | human, BoothDemo, name "", bad email | Email validator rejected ✔ (empty CLI arg was dropped by Windows – see §4) | 0 |
| r07_testsongs_all | perfect, all 15 listed songs incl. 16 edge-case folders | see §1.3 | 2 (FMOD error, T15) |
| r08_leak6x | perfect, RandomTest + BoothDemo + 6 copies of BoothDemo | all SS; **+~4.1 MB working set per song played, never released** | 0 |
| c1_lb_garbage | leaderboard = `garbage{{{` | recovered, `.corrupt_*` backup, LogError | 2 |
| c2_lb_wrongtype | leaderboard = `{"entries":"oops"}` | silently treated as empty, **no backup**, overwritten | 0 |
| c3_lb_truncated | leaderboard truncated mid-file | recovered with backup, **all previous scores vanish from the live board** | 2 |
| c4_lb_oddentries_operator | null name, `=HYPERLINK(...)` name, non-consented email, hidden consented entry, -operator | CSV correct (formula escaped, non-consented email omitted) | 0 |

### Key numbers
- Frame time (desktop, 90 fps cap): avg 11.2 ms, p99 11.2–11.4 ms on normal maps; single 75–160 ms spikes per run; extreme-dense map: p99 17.5 ms, worst 383 ms, 12 pool overflows.
- Perfect bot: 96.9–97.6% (SS). Human bot (6% whiffs, 4% wrong dir, 30 ms jitter): hits **85–92% of blocks but scores 37–44% → rank C** in every run.
- Perfect-bot timing error: mean −13 to −14 ms (first contact with the 0.5 m hit box happens before the note centre reaches the hit point) — consistent between DSP and realtime clocks.
- Memory (r08): 249 → 253.9 → 258.2 → 262.4 → 267.0 → 271.1 → 275.3 MB after each 47 s song (≈ the 4.1 MB WAV each time). Managed heap 1.9 → 3.2 MB.

### 1.3 Edge-case song results (r07)
| Folder | Library | Load/Play |
|---|---|---|
| T01_MissingAudio | listed | fails at load: visitor sees "Couldn't load song / Audio: HTTP/1.1 404 Not Found (C:/Users/…/song.wav)" for 3 s |
| T02_BadInfoJson | skipped ✔ | – |
| T03_BadDiffJson | listed | fails at load ("JSON parse error…") |
| T04_V2Format (v2 `_notes`, bombs, type 2) | ✔ | 8/8 SS ✔ |
| T05_BpmChanges (120→60→240) | ✔ | 19/19 SS, timing normal ✔ |
| T06_Beat0 (beats −1, 0, 0.25) | ✔ | 6/6, 87% S ✔ (no crash) |
| T07_AllDirsAngles (dirs 0-8, a=±45/30/90) | ✔ | 25/26; arrows and cut vectors consistent (dirErr ≤ 4.7°) ✔ — one miss on a left-hand right-cut (bot geometry) drops the map to 74% A |
| T08_ManyBombs (40 bombs) | ✔ | 3/3 notes, 7 bomb hits (expected for that map) |
| T09_ExtremeDense (16/beat) | ✔ | 77/256, 139 bad cuts; **12 pool overflows** (Instantiate during play), 383 ms worst frame |
| T10_OutOfRange (x=7, y=−3, d=12, c=5) | ✔ | clamped, 5/5 ✔ |
| T11_LongTitle (unicode, 90 chars) | ✔ | menu label truncated ✔; HUD title not truncated |
| T12_InfoV4 | ✔ | ✔ |
| T13_NoNotes | listed | plays 8 s of nothing, submits **0 / C** to the leaderboard |
| T14_NoInfo | skipped ✔ | – |
| T15_WrongAudioType (.ogg that is WAV) | listed | fails at load, FMOD LogError |
| T16_OneSaberOnly | skipped ✔ | – |

What works well: the swept-quad cut detection (0 false misses for the perfect bot across ~600 notes), DSP/realtime clock parity, BPM-change timing, v2/v3/v4 parsing, clamping of out-of-range data, CSV formula-injection guard and consent-gated email export, atomic-ish leaderboard save with corrupt-file backup, profanity normalisation of leetspeak.

## 2. BUGS

Severity reflects booth impact (a crash/stuck booth or data loss > cosmetic). "Code-inferred" = found by reading code; the desktop harness cannot exercise it.

| ID | Sev | Title | Repro / flags | Expected vs actual | Evidence | Suspected cause |
|---|---|---|---|---|---|---|
| B1 | **High** | Players can open the operator menu mid-song by squeezing both grips | VR: during Playing, hold both grip triggers > 55% for 3 s (natural "white-knuckle" grip on Quest Touch). Code-inferred | Expected: operator access impossible for visitors during play. Actual: hold-ring appears in front of the player, then the operator menu opens, the song pauses, lasers come on; player can trigger RESET BOARD / brand / email toggles | `BoothFlow.cs:172, 561-568` (runs in every state, incl. Playing), `XRInputs.cs:32` (grip > 0.55) | Gesture not state-gated and too easy; no PIN/confirm |
| B2 | **High** | No idle timeout on Name / Email / Song select / Paused / Calibration → booth gets stuck; previous visitor's partial email stays on screen | Start a session, walk away at name/email/song select (or remove headset mid-song). Code-inferred | Expected: return to Attract after ~30–45 s of inactivity and wipe name/email. Actual: screen stays forever; partially typed email is visible to the next person; attract loop (the crowd magnet) never resumes | `BoothFlow.cs:175-198` (only Results 7 s and Leaderboard 20 s have timeouts) | Missing inactivity timer |
| B3 | **High (VR)** | In XR, the attract demo bot drives the sabers in the visitor's hands | Put the headset on while Attract is showing | Expected: sabers follow the controllers (or demo sabers are clearly detached). Actual: the visitor's sabers swing on their own around their chest until they pull a trigger; very disorienting first impression | `BoothFlow.cs:328` (`StartRun(attractMap, bot:true)`), `SaberControl.cs:26-27` (Bot mode in Attract regardless of XR) | Attract demo shares the player's saber objects |
| B4 | **High** | Native audio memory leak: every song play loads a new AudioClip that is never destroyed | `-song all` with 6 copies of BoothDemo (r08) | Expected: flat memory. Actual: +~4.1 MB per play (= WAV size), monotonic. A real 3-min stereo song ≈ 30+ MB decoded → a Quest 3 will hit OOM after tens of players in a day | `QA/runs/mem_leak.csv`; `BeatmapLoader.cs:257-262` (new clip each Load), no `Destroy(clip)`/`UnloadUnusedAssets` anywhere; `BoothFlow.CountdownCo` reloads each time | Destroy the previous `CurrentMap.clip` (non-generated) when a run ends, or cache per song |
| B5 | Medium | "Accuracy" on the results screen is score/max, not accuracy; booth players hitting ~87% of blocks see "Accuracy 37.7%" and a big grey **C** | `-bot human -song RandomTest` | Expected: a stat players understand; a rank that rewards hitting most blocks. Actual: 80/94 hits → "Accuracy 37.7%", rank C (all 5 human-bot runs = C) | `r02_human_all/01_08_results.png`, report `runs[].percent`; `BoothFlow.cs:480`, `ScoreManager.cs:34,113-127`, `Cfg.cs:69-75` | Multiplier halving + combo reset on every miss makes % extremely punishing; label reused for score ratio |
| B6 | Medium | Text from screens behind shows through foreground panels | Open operator (F1) on the leaderboard / song select / results | Expected: operator panel occludes. Actual: "MARKET MAKERS" overprints "OPERATOR", leaderboard row, prize line and DONE button draw on top of the operator panel | `r03_fintech_human_operator/90_operator.png`; `UIKit.cs:34-36` (font material renderQueue 3100 for all text vs panels 2990/2995) | All TextMesh share one material in a queue above every panel |
| B7 | Medium | Pointer clicks pass through the operator panel to buttons of the screen behind it | Operator open over Leaderboard/Song select; click between operator buttons (e.g. just below BACK TO ATTRACT hits leaderboard DONE). Code-inferred + screenshot geometry | Expected: operator panel blocks rays. Actual: panel background has no collider, ray hits the screen's buttons 0.3–0.6 m behind | `UIKit.cs:47-63` (Panel adds no collider), `UIPointer.cs:383-388`; DONE visible under the grid in `90_operator.png` | Add a blocking collider to panels / hide the underlying screen while operator is open |
| B8 | Medium | Brand switch during a run removes all notes; song keeps playing empty and the score posts to the new brand | F1 during Playing → Brand + → CLOSE. Code-inferred | Expected: brand row disabled during a run (or applied after it). Actual: `Spawner.Rebuild` → `Clear()` sets `Running=false`; notes gone; result submitted to new brand board | `BoothFlow.cs:629`, `BrandManager.cs:69`, `NoteSpawner.cs:285-338` | Rebuild is not safe mid-run (comment even says "Never during a run") |
| B9 | Medium | Operator menu opened during Countdown → the run starts behind the open menu, unpaused | Press F1 (or grip gesture) during "3-2-1" | Expected: countdown halts. Actual: coroutine continues, `StartRun` fires, notes fly and are missed while the operator panel is up | `BoothFlow.cs:441-454, 587-592` (only pauses if State==Playing at open) | |
| B10 | Medium | HUD title/progress bar overlaps the attract panel | Any run – look at Attract | Expected: clean title card. Actual: "Random Beat · Seed 7" + progress bar render between tagline and "CLICK OR PRESS SPACE TO PLAY" | `r01_perfect_all/01_attract.png`, `r03…/01_attract.png`; `HUD.cs:509` (top at ChestY+1.55, z 6) vs `BoothFlow.cs:311` (panel at ChestY+1.35, z 4.5) | Hide HUD title in Attract or move panel |
| B11 | Medium | Slice debris flies toward the player/camera and fills the TV view | Any run | Expected: halves fall away/aside. Actual: debris launched at −4.2 m/s in z → big blocks cover 1/3 of the cast image and fly through the player's face | `r01…/01_06_play50.png`, `r02…/02_07_play75.png`, `r01…/01_attract.png`; `JuiceManager.cs:329` | `new Vector3(0, 0.6f, -NoteSpeed*0.35f)` |
| B12 | Medium | Broken songs are listed and selectable; failure only at load with a technical message + local path | Put `testsongs/T01_MissingAudio`, `T03_BadDiffJson`, `T15_WrongAudioType`, `T13_NoNotes` in persistent Songs | Expected: scan validates map + audio files exist (and >0 notes); bad folders listed only in operator. Actual: listed; visitor sees "HTTP/1.1 404 Not Found (C:/Users/…)" for 3 s; zero-note map plays 8 s of silence and submits 0/C | `r07_testsongs_all/03_04_songselect.png`, report notes t=141–404; `SongLibrary.cs:56-69`, `BoothFlow.cs:432-438` | Scan parses only Info.dat |
| B13 | Medium | One leaderboard per brand ranks all songs together | Play RandomTest and BoothDemo with the same brand | Expected: per-song (or normalised) ranking. Actual: max scores differ by song (78,430 vs 76,590; real songs vary 10×); longer/denser songs always win; the board doesn't show the song | `r01…/02_09_leaderboard.png`; `Leaderboard.cs:91-97`, `BoothFlow.cs:509` | |
| B14 | Medium | Wrong-shape or truncated leaderboard silently wipes the live board | c2: `{"entries":"oops"}` → no error, no backup, overwritten on next submit. c3: truncated file → backup made but all earlier scores disappear from screens; only a LogError | Expected: backup in all cases + visible operator warning ("board recovered from backup / N entries lost"). Actual: silent | `c2_lb_wrongtype/leaderboard_demo.json`, `c3_lb_truncated/lbdir.txt`; `Leaderboard.cs:55-73` | JsonUtility returns empty object instead of throwing for type mismatch |
| B15 | Medium | Calibration coroutine is not tracked/stopped | Operator → CALIBRATE, then F1 → BACK TO ATTRACT (or DEMO RUN). Code-inferred | Expected: calibration aborts. Actual: coroutine keeps running, writes to destroyed TextMesh (MissingReferenceException per frame), later `src.Stop()` kills the attract music and fires `Go(Attract)` again; operator-menu clicks count as calibration taps | `BoothFlow.cs:164, 703-771` | `StartCoroutine(CalibrationCo())` not stored like `countdownCo` |
| B16 | Medium | Headset-removal pause freezes Attract forever / leaves an abandoned run paused | Remove headset (OnApplicationPause) during Attract or Playing and walk away. Code-inferred | Expected: Attract resumes; abandoned paused run times out to Attract. Actual: Attract demo stays frozen (TV shows a still frame); paused run waits for a trigger indefinitely | `SongConductor.cs:165-174`, `BoothFlow.cs:201-219` (resume only handled in Playing) | |
| B17 | Medium (VR) | No recenter: menus follow head yaw, notes always come down world +Z at x=0 | Player stands off-centre/rotated relative to the guardian origin. Code-inferred | Expected: lanes recentred to the player at countdown (yaw + XZ) or an operator RECENTER. Actual: notes can come from the side; UI and lanes disagree | `UIKit.cs:100-108`, `Cfg.cs:39-42`, `RigBuilder.cs:127-131` | |
| B18 | Medium | Email consent UX not "freely given / specific" | Email screen (both brands) | Expected: explicit opt-in checkbox, SKIP as prominent as ENTER, no prize wording when the brand has no prize. Actual: typing an email = consent; SKIP is a small grey button under a big green ENTER; Demo Co (no `prizeText`) still says "WIN A PRIZE?" / "prize draw"; CSV stores no consent timestamp/text | `r01…/01_03_email.png`; `BoothFlow.cs:345-363`, `DefaultBrand.asset` prizeText empty, `Leaderboard.cs:134` | |
| B19 | Low | Profanity filter false positives on real names | Type NAZIR, FAGAN, DICKSON, HANCOCK, SKYSCRAPER, GRAPE… (substring after removing non-letters) | Expected: real names accepted. Actual: "Please pick another name" | `Leaderboard.cs:227-239` (`nazi`, `fag`, `dick`, `cock`, `kys`, `rape` substring) | Use word/edge matching + allow-list |
| B20 | Low | RandomTest label duplicates BPM; HUD shows "Seed 1234" | Song select | "Random Beat — Procedural · 120 BPM   120 BPM" | `r01…/01_04_songselect.png`; `SongLibrary.cs:29` + `BoothFlow.cs:402`, `RandomBeatGenerator.cs:20` | |
| B21 | Low | Keyboard bottom row off-centre on name screen; SPACE key does nothing on email screen | Name entry / email entry | Row "Z…." is shifted left with a gap where '@' was; SPACE silently ignored for email | `r01…/01_02_name.png`; `VirtualKeyboard.cs:274-282`, `BoothFlow.cs:241` | Width computed for 10 keys when '@' is skipped |
| B22 | Low | Own-row highlight unreadable (pale yellow text on gold bar) | Leaderboard | Low contrast | `r01…/02_09_leaderboard.png`; `BoothFlow.cs:537-539` | |
| B23 | Low | Spectator/TV text far too small | Attract, HUD | "TODAY'S BEST" line ≈7 px, desktop help ≈6 px, HUD title ≈6 px, COMBO label ≈5 px at 1280×720 | `r01…/01_attract.png`, `01_06_play50.png` | Text heights 0.035–0.06 m at 2–6 m |
| B24 | Low | Live rank shows "0.0% C" at the start of every run | Watch the right HUD in the first second | Score is only added after the 0.3 s post-swing window while MaxPossibleSoFar increments at the cut | `r03…/01_attract.png`; `ScoreManager.cs:35, 108` | Use pending-inclusive score or hide rank for first notes |
| B25 | Low | Generated map can put a bomb in a swing path | RandomTest seed 1234: perfect bot hit bomb at beat 29 (r07, r08) | Expected: perfect play never forced into bombs | `r07…` event `{"type":"bomb","beat":29}`; `RandomBeatGenerator.cs:107-114` (only avoids `lastCellX`, next note allowed 0.5 beat later) | |
| B26 | Low | Note pool overflows on dense maps → Instantiate mid-song | T09_ExtremeDense | 12 overflows, 383 ms frame | `r07…` runs[T09].poolOverflows; `NoteSpawner.cs:285-316` (prewarm 24/12) | Prewarm from map's max concurrent notes |
| B27 | Low | `-brand` CLI flag is persisted as the booth default | Launch once with `-brand fintech-demo` | Next normal launch is FinTech | `BrandManager.cs:38-53` (`Apply` writes `Settings.BrandId`) | |
| B28 | Low | Escape (desktop) submits the aborted partial run to the leaderboard | Esc during play | Partial score saved | `BoothFlow.cs:184` → `BuildResults:468` | |
| B29 | Low | Board isn't per event although documented so; "TODAY'S BEST" is all-time | Multi-day event | `Settings.EventId` unused | `Leaderboard.cs:38,46`, `Settings.cs:222`, `BoothFlow.cs:324` | |
| B30 | Low | Song-load errors invisible to operator | Library errors | Song-select error line only renders if `OperatorOpen` while song select is built (never); operator shows only "Skipped: N" | `BoothFlow.cs:413-414, 675` | |
| B31 | Low | Brand swap doesn't swap saber prefab; custom saber prefab gets no colour tint; logo silently missing if texture not Read/Write | Brand with `saberPrefab`/logo | | `BrandManager.cs:70, 188-191`, `Assets.cs:118` | |
| B32 | Low | Leaderboard name column not clipped; entries loaded from file aren't re-validated | c4: `=HYPERLINK("http://evil")` overlaps rank column; null name renders blank | | `c4_lb_oddentries_operator/01_09_leaderboard.png`; `BoothFlow.cs:541` | |
| B33 | Low | Attract run starts on the realtime fallback clock at boot | Every run logs "dspTime stalled; using realtime fallback clock" | Attract demo may drift from music | report `warnings` in r01/r02/r07; `SongConductor.cs:122-131` | DSP not yet running in first 0.5 s |
| B34 | Low (VR) | Hover state flickers when both lasers point at the same button | | | `UIPointer.cs:349-350, 390-396` | Each hand un-hovers a button the other still hovers |

### VR-only risks (code review, need on-device verification)
- **Saber pitch default 45° (`Settings.cs:205`, applied `SaberControl.cs:56-66`)**: whether this lines the blade up with the hand depends on which pose `CommonUsages.deviceRotation` returns (grip vs aim) under the Meta OpenXR provider. If wrong, every swing feels "off" and the UI laser (which uses the blade axis, `UIPointer.cs:348`) points up into the sky. Verify on Quest 3 and consider per-provider defaults.
- **Chest height** (`BoothFlow.cs:109-113`) is taken once at countdown from head Y × 0.72; a player looking down at the menu or crouching then gets a low lane. Top row = ChestY+0.6 ≈ 1.8 m for an average adult — at/above eye level.
- **Controllers in the wrong hands** (common at booths): red saber ends up in the right hand; no detection or prompt.
- **Passthrough default ON** (`Settings.cs:198`) hides the floor grid/lane glow (`RigBuilder.cs:158`) – first-timers lose the lane cue.
- **MISS / WRONG pops at z = 0.7 m** (`JuiceManager.cs:225`) are closer than comfortable VR focus distance (~1 m+).
- `XRInputs.Haptic` usage is fine (hit, perfect, bomb, UI click); bomb haptic 0.35 s at amplitude 1 is strong but OK.

## 3. ENHANCEMENTS (prioritised)

| ID | Pri | Description | Rationale | Implementation hint |
|---|---|---|---|---|
| E1 | P1 | **Booth difficulty preset** ("Booth/Easy"): no bombs, 90° direction tolerance (or direction-free "any" mode), slightly slower notes (9–10 m/s), RandomTest density ~0.6, max ~90 s | Non-gamers are the audience; human bot hitting 87% gets C; bombs add frustration without spectacle | Add `DifficultyProfile` ScriptableObject in BrandPack/Settings: noteSpeed, dirTolerance, bombs on/off, density; read in `Cfg`/`CutDetector`/generator |
| E2 | P1 | **Player-friendly scoring presentation**: headline "Blocks sliced 87%", rank from hit % (or thresholds SS 95/S 85/A 70/B 50 on hit %), keep Beat Saber score for the leaderboard; rank-aware titles ("Nice one" only for A+) | Results currently say "Accuracy 37.7%" + C for a decent run → bad booth memory | `ScoreManager`: expose `HitRatio`; `BuildResults` layout; rename label |
| E3 | P1 | **Inactivity timeouts + clean handover** (fixes B2/B16): 30 s on input screens, 20 s paused, auto-resume Attract after headset re-mount; wipe email | Booths run unattended between visitors | Track last-input time in `BoothFlow.Update`; `OnApplicationPause(false)` → if Attract resume, if Playing keep pause UI with countdown to abandon |
| E4 | P1 | **Safe operator access** (fixes B1): disable gesture during Countdown/Playing, require both grips + both thumbstick clicks (or A+B+X+Y) for 3 s, optional 4-digit PIN; confirm before destructive buttons | Visitors squeeze grips | `HandleOperatorGesture` state guard + extra buttons in `XRInputs` |
| E5 | P1 | **10-second onboarding** before the first notes: 3 big slow blocks with ghost-swing hints ("RED = LEFT hand, swing DOWN"), controller-handedness check ("hold up the RED saber") | First-timers don't know arrows = direction or colour = hand; most booth misses are "wrong saber/way" | Prepend tutorial notes (beats 0–8) with a flag that disables scoring; show hint text near lanes |
| E6 | P1 | **Brand logo on the front face** of each block (around/under the arrow) + brand-tinted floor grid | It's a "logo smashing" product; logo is currently only on side faces (`Assets.BuildNoteAtlas`), invisible to player and TV; FinTech still has a blue grid | Second UV island on the front face; tint `BS_Floor` with brand colours in `TintEnvironment`; warn if logo `!isReadable` |
| E7 | P1 | **Fix memory per song** (B4) and pre-validate songs at scan (B12) | Day-long uptime on Quest | Destroy previous clip on StopRun; check audio/difficulty file existence + `colorNotes>0` in `SongLibrary.Scan` |
| E8 | P2 | **Spectator/TV mode**: separate cast camera (third-person over the player or front view of lanes), 2–3× larger HUD text, live top-5 sidebar, big combo/score ticker, QR code to the leaderboard | The TV is the crowd magnet; current first-person cast is dominated by sabers/debris and 6-px text | Second camera rendering to the desktop/mirror (`Camera.stereoTargetEye = None`) with its own HUD layer |
| E9 | P2 | **Leaderboard design**: per-song boards (or only one booth song), daily boards using `EventId`, best score per name, show song + hits %, bigger attract leaderboard | Fair competition; prize "top score at 8pm" needs per-day boards | Key boards by `brandId_eventId_songId`; `Top()` group by name |
| E10 | P2 | **Lead capture**: explicit opt-in toggle, SKIP equal weight, quick keys "@gmail.com" ".com", hide prize wording when `prizeText` empty, CSV adds brand, event, consent text hash + timestamp; operator "PURGE EMAILS" | GDPR-style compliance and better conversion | `BuildEmailEntry`, `ScoreEntry.consentAt`, `ExportCsv` columns |
| E11 | P2 | **Throughput**: song cap/fade at ~90 s, operator "single-song mode" (skip song select), show duration in song list, Results skip on trigger, leaderboard 10 s | Target ~2 min per visitor; current cycle = name+email+select (~30–60 s real) + 47–60 s song + 7 s + 20 s | `Beatmap.Duration` clamp + `Conductor` fade; Settings flag |
| E12 | P2 | **Game feel**: debris falls away/sideways (B11), miss feedback (brief red vignette + combo-break sound), word feedback (PERFECT/GREAT/GOOD) instead of raw 104/111 numbers for non-gamers, pops ≥1.2 m away, rank text coloured by rank | Numbers mean nothing to first-timers; feedback for misses is only a grey "MISS" text | `JuiceManager.OnScore/OnMiss` |
| E13 | P2 | **Operator panel**: RECENTER (yaw+XZ) button and auto-recenter at countdown (B17), list skipped songs with reasons, RESCAN SONGS, controller battery, "board recovered from backup" warning (B14), lock Brand row during a run (B8) | Operators need to self-diagnose on the floor | `BuildOperator` additions |
| E14 | P3 | UI layering fix (B6/B7): text material per panel layer or disable underlying screen while operator is open; blocking colliders on panels | Clean operator UX | |
| E15 | P3 | Pool prewarm from map stats; generator: keep bombs ≥1 beat from any note in an adjacent column; optional "no bombs" | Avoid hitches / unfair bombs | |
| E16 | P3 | Name entry: auto-suggest "PLAYER###" button for people who don't want to type; profanity filter allow-list | Faster handover, fewer false blocks | |

## 4. Notes / not tested
- **No VR headset**: everything under "VR-only risks", B1, B3, B16, B17 and the haptic/laser/passthrough paths are code-review findings, not observed.
- **Mouse play by a human was not tested** (harness uses the bot). Desktop assist (auto colour switch) and Tab/right-mouse switching are untested.
- Harness limitations found: it bypasses `SubmitName`/`SubmitEmail` validation (rejected names "sh1t"/"-email" still played and were stored — artifact, not a product bug); Windows drops empty CLI args, so `-name ""` became `-name -email` (empty-name path verified by code: `WordFilter.Clean` → "Type a name first"); `debrisSlices` in the report is cumulative across runs/attract; screenshots of page 2+ of song select, the load-error panel and the pause panel are not captured.
- Frame times are from a desktop shared with concurrent Unity builds; no perf issue except dense-map pool overflows. Quest 3 GPU/CPU cost (particles 1500 max, 40 rigidbody debris, TextMesh per pop) is untested.
- Unicode names (Zoë 日本) render on Windows; CJK rendering on Quest (Android font fallback for `LegacyRuntime.ttf`) unverified.
- Persistent data restored after testing: `leaderboard_demo.json` restored from backup, my exports/corrupt backups/fintech board removed, `Songs\` left empty. Copies of all post-test files are in `QA/runs/persistent_after_tests/`. PlayerPrefs brand was left at `demo` (my last runs used `-brand demo`, see B27).
