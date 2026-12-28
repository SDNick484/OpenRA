# Phase 1 results: Task 7, judged on the glasses

Started: 2026-12-27. Step numbers match Task 7 in
`../plans/2026-12-26-stereo-phase1.md`. "Machine" means read from the system.
"Owner" means seen on the glasses.

## Setup

| Item | Value |
|---|---|
| Code | fork `bleed` at `2b4dac1752` (PRs #1 to #8 merged) |
| Build | `make DEPENDENCIES=system`, 0 warnings, 0 errors, freetype relinked |
| Glasses output | `DisplayPort-1`, 3840x1080 at 60 Hz, at +1920+0 |
| Laptop panel | `eDP`, 1920x1200 at +0+0, primary |
| Replay | `ts-2026-12-26T090108Z.orarep` (They All Float, the fuller Phase 0 replay) |
| Settings | defaults: separation `0.01`, convergence `1.0`, height gain `0.33` |

## Task 7

| Step | Question | Result | Source |
|---|---|---|---|
| 1 | One clean sidebar, timer, and radar in both eyes? | Yes. The window opened on the glasses with `Graphics.VideoDisplay=1`. The interface is clean in both eyes, and nothing looked wrong. The Phase 0 replay plays on this code. | Owner |
| 2 | Anything in one eye only at the map edges, zoomed in and out? | No. The edges look good at default zoom, full zoom-out, and full zoom-in. The Phase 0 must-fix (terrain beyond the map in one eye) is gone. | Owner |
| 3 | Any jump, flash, or change in depth while zooming through the range? | No jumps or flashes. Zoom is smooth through the whole range. Depth change and cracks at single zoom levels were asked about and not reported. | Owner |
| 4 | FPS at far zoom (Phase 0: 37 to 50) | Near 60 at every zoom level, including the farthest, with occasional minor drops (to about 57). `WFB Size` 8192x4096 at far zoom, down from 16384x4096 in Phase 0. Zooming in did not change performance. | Owner |
| 5 | ts shroud edge | Good. Nothing looked off, no shimmering, and both eyes felt fine. `0` steps through player views and `=` returns to the full world view. | Owner |
| 6 | Separation `0.01` against `0.02` | `0.01` preferred: the ground felt better there. Same choice as Phase 0, now with the interface in both eyes. Keep `0.01` as the default. | Owner |
| 7 | Strain after ten timed minutes | Time confirmed: 12 min 9 s from launch to quit (`time`, includes loading), at separation `0.01`, on a new 15 minute replay, `ts-2026-12-27T184632Z.orarep`. No eye strain. | Machine, Owner |

**Units under a tunnel (seen in Step 7).** Enemy units under a tunnel occasionally popped
into view as if they were not under it. It showed in both eyes alike. The owner then
watched the same replay on the laptop panel with `Graphics.Stereo=False` and saw the same
fault, so it is not caused by stereo mode. Not compared against a build without the
stereo PRs, so the ts mod itself is the likely cause, not a confirmed one. No action
in this project.

| Step | Question | Result | Source |
|---|---|---|---|
| 8 | Laptop panel with stereo on: normal game, lists clip properly? | Yes. With `Graphics.Stereo=True Graphics.VideoDisplay=0` the game is completely normal on the 1920x1200 panel, and a full 15 minute skirmish was played and recorded that way. Scrolling a list in Settings works as expected, with nothing drawn outside the list. | Owner |

## Review Focus items from the plan

| # | Condition | Result |
|---|---|---|
| 1 | Stereo on, window not wide: normal game | Pass (Step 8) |
| 2 | Interface scale other than 1 | Not checked on the glasses. Covered only by the capture check in Task 3, Step 7. |
| 3 | Clipped interface parts clip in both eyes | Checked on the laptop panel only (Step 8). A scrolling list was not tried in stereo, because the mouse does not line up until Phase 2. The radar looked clean in both eyes (Step 1). |
| 4 | Nothing beyond the map in one eye | Pass (Step 2) |
| 5 | Zooming through a change of world scale | Pass (Step 3) |

## Decision

Phase 1 passes when a replay is watchable for ten minutes with a clean interface.

All eight steps pass. Measured against that line: watchable for a timed 12 minutes with no
eye strain (yes), clean interface in both eyes (yes). **Pass**, decided by the owner on 2026-12-27. The next step is Phase 2 (mouse and cursor).

Carried to later phases:

- Phase 2: recheck Review Focus item 3 in stereo once the mouse works, by scrolling a
  list with the glasses on.
- Selection boxes and health bars at screen depth were not commented on. Phase 3 as planned.
- `settings.yaml` now holds `Stereo: True`. That is harmless on the laptop panel (Step 8).
