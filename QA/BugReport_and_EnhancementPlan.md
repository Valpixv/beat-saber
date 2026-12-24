# Booth Saber: Bug Report & Enhancement Plan (v1 → v2)

Source: QA playtest of `build_v1` (12 harness runs, 16 edge-case songs, 4 corrupt leaderboards, code review). Full evidence is in `QA/tester_report.md` and `QA/runs/`.
Triage: **Fix** = done in v2. **Partial** = the part that's possible without a headset/PC-VR is done; the rest is noted. Items marked VR were found by reading the code and still need checking on a Quest 3.

## Part A: Bug report

| ID | Sev | Bug | Root cause | v2 fix | Status |
|---|---|---|---|---|---|
| B1 | High | Visitors can open the operator menu by squeezing both grips | Gesture had no state check and the 0.55 grip threshold is easy to hit | Gesture is now **both grips + both thumbstick clicks held 3 s**, with an optional 4-digit operator PIN. Destructive actions need a second press. | Fix (VR) |
| B2 | High | No idle timeout on name/email/song/pause screens; a half-typed email stays visible | Missing inactivity timer | 45 s idle on input screens and 30 s on pause → back to Attract, with name/email wiped and a visible 10 s countdown warning | Fix |
| B3 | High (VR) | The attract bot drives the sabers in the visitor's hands | Attract shared the player's sabers with the bot | In XR the visitor's sabers always follow the controllers. Attract becomes free-swing practice (blocks can be sliced, nothing is scored). Desktop/TV still shows the bot. | Fix (VR) |
| B4 | High | About 4 MB of audio leaks per song played | Each load made a new AudioClip that was never destroyed | The previous song's clip is destroyed when a new song loads or the booth returns to Attract, plus `UnloadUnusedAssets` | Fix |
| B5 | Med | "Accuracy 37.7%" and a C for someone who sliced 87% of blocks | Score÷max was labelled accuracy | Results lead with **Blocks sliced %**. In Easy difficulty the rank is based on blocks sliced; Standard keeps the plan's score-% rank. Score efficiency is shown second. | Fix |
| B6 | Med | Text behind shows through the operator panel | All text shared one material queued above every panel | The screen underneath is hidden while the operator menu is open | Fix |
| B7 | Med | Clicks go through the operator panel to buttons behind | Panels had no collider | Panels now block rays, and the screen underneath is disabled | Fix |
| B8 | Med | Changing brand mid-run removes all notes and the score goes to the wrong board | The note pools were rebuilt mid-run | The brand row is locked during Countdown/Playing, and `BrandManager` refuses to switch while a run is active | Fix |
| B9 | Med | Opening the operator menu during the countdown starts the run behind it | Only Playing was paused | Opening the menu in Countdown cancels it and returns to Song select afterwards | Fix |
| B10 | Med | The HUD title and progress bar overlap the attract panel | HUD was shown in Attract | HUD is hidden in Attract | Fix |
| B11 | Med | Debris flies at the player and covers the TV view | Halves were launched at −4.2 m/s toward the camera | Halves fall sideways and away, with a shorter life | Fix |
| B12 | Med | Broken songs are listed; visitors see "HTTP 404 + local path"; a zero-note map scores 0/C | The scan only parsed Info.dat | The scan now checks that the map parses, has more than 0 notes, the audio exists and its header matches the extension. Visitor errors are friendly; details go to the operator's **Song issues** page. | Fix |
| B13 | Med | One board for all songs: longer songs win | The board was keyed per brand only | Boards are **per song** (the screen shows the song name) and only a player's best score per name counts | Fix |
| B14 | Med | A wrong-shape or truncated board silently wipes the scores | JsonUtility returns empty on a type mismatch | A rolling `.prev` backup is kept on every save. Corruption is detected (non-empty text giving 0 entries), backed up, restored from `.prev`, and flagged in the operator menu. | Fix |
| B15 | Med | The calibration coroutine keeps running after leaving | It wasn't tracked | It's tracked and stopped on every state change; taps are ignored while the operator menu is open; the click source is restored | Fix |
| B16 | Med | Removing the headset freezes Attract, or leaves a run paused forever | Pause was handled in the conductor regardless of state | `BoothFlow` handles pause: Attract resumes on focus, and a paused run is abandoned after 30 s | Fix |
| B17 | Med (VR) | No recenter: lanes can come from the side | Lanes are fixed to the tracking origin | Auto-recenter (yaw + floor position) at every countdown, plus an operator **RECENTER** button | Fix (VR) |
| B18 | Med | Typing an email counted as consent; SKIP was hidden; prize wording without a prize | UX | Explicit consent checkbox; SKIP the same size as ENTER; the title depends on `prizeText`; consent time and text are stored and exported; **@gmail.com / .com** keys; operator **PURGE EMAILS** | Fix |
| B19 | Low | The filter blocks Nazir, Fagan, Dickson, Hancock, Grape | Substring matching | Two tiers: strong words match as substrings, ambiguous words only as whole words | Fix |
| B20 | Low | The random song label repeats the BPM and shows "Seed 1234" | Label strings | Artist is "Procedural"; duration is shown instead | Fix |
| B21 | Low | Off-centre keyboard row; SPACE does nothing on the email screen | Width assumed 10 keys | Width is computed from the real keys; the email keyboard swaps SPACE for `.com` / `@gmail.com` | Fix |
| B22 | Low | The player's own leaderboard row is unreadable | Pale text on a gold bar | Bold white text on a brand-accent bar, plus a "◀ YOU" tag | Fix |
| B23 | Low | TV text far too small | Text 0.035–0.06 m at 2–6 m | Text sizes go up 2–3× for the attract top-3, HUD title, COMBO and help, plus a live top-5 sidebar during play | Fix |
| B24 | Low | Live rank shows "0.0% C" at the start | Score arrived after the post-swing window | Live HUD uses blocks sliced % (starts at 100%) | Fix |
| B25 | Low | A generated bomb lands in a swing path | Bomb placement only checked the last cell | Bombs are removed if a note is within ±1 beat in the same or a neighbouring column (Easy difficulty has no bombs at all) | Fix |
| B26 | Low | Note pool overflows on dense maps (383 ms hitch) | Fixed prewarm of 24 | Pools are prewarmed to the map's measured peak of concurrent notes before the music starts | Fix |
| B27 | Low | The `-brand` flag is saved as the booth default | `Apply` always saved | The command-line brand is not saved | Fix |
| B28 | Low | Esc saves a partial run to the board | Esc went to Results | Esc aborts to Attract without saving | Fix |
| B29 | Low | Boards aren't per event; "TODAY'S BEST" is all-time | `EventId` unused | File is `leaderboard_<brand>_<event>.json`; operator **NEW EVENT BOARD** starts a fresh (e.g. daily) board | Fix |
| B30 | Low | Song-load errors are invisible to the operator | UI gap | Operator **SONG ISSUES** page lists each skipped folder with its reason, plus **RESCAN** | Fix |
| B31 | Low | Saber prefab not swapped with the brand; custom saber not tinted; a non-Read/Write logo goes missing | Gaps | Sabers are rebuilt on brand change; custom sabers are tinted; the logo is GPU-copied so Read/Write isn't required | Fix |
| B32 | Low | Names from file are not re-checked; long names overlap | Display trusted the file | Names are re-cleaned and truncated on display; empty names show as "PLAYER" | Fix |
| B33 | Low | Attract starts on the realtime fallback clock | DSP not running in the first 0.5 s, and the fallback was permanent | Stall detection only runs while audio plays, and the clock switches back to DSP (re-anchored to the audio position) when it resumes | Fix |
| B34 | Low (VR) | Hover flickers when both lasers point at the same button | Each hand un-hovered the other's button | Hover is set from the union of both lasers each frame | Fix |

**VR risks from the code review** (need a headset to confirm):
- **Saber pitch:** still adjustable in the operator menu. The default needs checking on a Quest (logged as V1).
- **Chest height:** now 0.66 × head height, clamped to 0.9–1.3 m, so the top row sits below eye level.
- **Wrong hands:** the new tutorial tells players red = LEFT.
- **Passthrough hiding the lane cue:** the lane rails now stay visible in passthrough; only the grid hides.
- **MISS pops too close:** they appear at 1.5 m.

## Part B: Enhancement plan

| ID | Pri | Enhancement | v2 scope | Status |
|---|---|---|---|---|
| E1 | P1 | **Difficulty profiles**: *Easy* (default: 10 m/s, 90° direction tolerance, no bombs, density 0.7, 90 s cap) and *Standard* (the plan's 12 m/s, 60°, bombs) | `DifficultyProfile` read by spawner, cut detector, generator and conductor; operator toggle | Fix |
| E2 | P1 | Friendly scoring presentation | See B5. PERFECT/GREAT/GOOD words in Easy mode; rank-aware titles | Fix |
| E3 | P1 | Inactivity timeouts and clean handover | See B2/B16 | Fix |
| E4 | P1 | Safe operator access | See B1, plus PIN | Fix |
| E5 | P1 | **10-second tutorial**: 4 slow practice blocks with "RED = LEFT hand · swing ↓" hints, not scored | New `Tutorial` state before the countdown; operator toggle | Fix |
| E6 | P1 | **Logo on the block's front face** + brand-tinted floor | Atlas front face shows the logo darkened under the white arrow; floor and lane tinted to the brand | Fix |
| E7 | P1 | Memory + song validation | See B4/B12 | Fix |
| E8 | P2 | Spectator/TV mode | Bigger HUD text + live top-5 sidebar (works in the desktop build and the Quest cast). A third-person camera needs PC-VR/Link; it's in the plan's "later" list. | Partial |
| E9 | P2 | Per-song, per-event boards, best per name | See B13/B29 | Fix |
| E10 | P2 | Lead-capture compliance | See B18 | Fix |
| E11 | P2 | Throughput | 90 s cap with fade-out; **single-song mode** (skips song select); duration in the list; a trigger skips Results; leaderboard 12 s | Fix |
| E12 | P2 | Game feel | Debris (B11), combo-break sound + red HUD flash, word feedback, rank colours | Fix |
| E13 | P2 | Operator diagnostics | RECENTER, song issues, RESCAN, controller battery, board-recovered warning, brand lock | Fix |
| E14 | P3 | UI layering | See B6/B7 | Fix |
| E15 | P3 | Pool prewarm + fair bombs | See B25/B26 | Fix |
| E16 | P3 | "Random name" button + filter allow-list | **QUICK NAME** button (e.g. SABER-427) | Fix |

**Later (needs hardware or a decision from you):**
- V1: check the saber pitch, haptic strength and passthrough on a Quest 3.
- V2: a third-person spectator camera over PC-VR/Link.
- V3: a QR code linking to an online leaderboard (needs a hosted URL).
- V4: Haptics Studio clips and the Meta XR Audio spatializer (the BrandPack slots exist).
- V5: Addressables brand bundles.

## Part C: v2 verification (2026-12-04)
- **Unit tests:** 26/26 passing (20 from v1 + 6 new: name filter, best score per name per song, corrupt-board recovery, Easy difficulty filtering and song cap, fair bomb placement).
- **Playtests:** five automated harness runs on the v2 build (`QA/v2/A`–`E`, screenshots in each).
  - Human bot, Easy difficulty: 87–100% of blocks sliced, ranked **S/SS**. In v1 the same bot got C at 37–44% "accuracy".
  - Perfect bot: 100% (SS) on both Standard and Easy difficulty.
  - All 7 broken test songs were kept out of the song list, each with a reason, and are listed on the operator's SONG ISSUES page.
  - 0 note-pool overflows, including on the extreme map with 16 notes per beat.
  - Rejected name and missing consent were both handled; no errors or warnings in the final runs.
  - The stalled audio clock now switches back to the audio clock automatically.
  - Frame time on desktop averaged 11.2 ms with p99 11.2 ms.
- **Still open:** the VR-only items (B1, B3, B16, B17, B34) are fixed in code but only confirmed by code review; V1–V5 above need a Quest 3 or a decision from you.
