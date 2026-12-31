# Phase 2 results: Task 4, judged on the glasses

Started: 2026-12-28. Step numbers match Task 4 in
`../plans/2026-12-27-stereo-phase2.md`. "Machine" means read from the system.
"Owner" means seen on the glasses. "Not reported" means the owner played without
remarking on it; it was not tried as a separate step.

## Setup

| Item | Value |
|---|---|
| Code | fork `bleed` at `0f0fa02b39` (PRs #9 to #12 merged) |
| Build | `make DEPENDENCIES=system` on the laptop, FreeType relinked by hand (see below) |
| Launch | `./launch-game.sh Game.Mod=ts Graphics.Stereo=True Graphics.VideoDisplay=1 Game.LockMouseWindow=True` |
| Window | 3840x1080, window scale 1.00 (launch log) |
| Settings | defaults: separation `0.01`, convergence `1.0`, height gain `0.33` |

## Task 4

| Step | Question | Result | Source |
|---|---|---|---|
| 1 | Does every menu, list, and button work under the cursor? | Yes. "The game plays well and the mouse behaves as one would expect." Nothing was reported as off. | Owner |
| 2 | Hotkeys list in Settings: rows cut off cleanly at the list edges in both eyes? | Yes. It looked fine. This closes Review Focus item 3 of Phase 1, which could not be checked without a mouse. | Owner |
| 3 | Cursor at each edge of the view: cut off there, never in the other half? Edge scrolling on all four sides? | Nothing odd noticed at the edges. Edge scrolling on each side was not reported separately. | Owner |
| 4 | Cursor from the bottom of the world to the top: stays on the ground, no double image? Onto the sidebar and back without a jump? | Not reported as a separate step. The cursor never read as behind what it pointed at, and nothing odd was noticed on the sidebar. | Owner |
| 5 | Select units, order moves, place a building: is what is clicked what the cursor appears to touch? | Yes, the mouse behaves as expected. One thing looked a little odd: see "Selection on a building" below. | Owner |
| 6 | Is the halved horizontal mouse speed acceptable for a full game? | Yes, acceptable. Relative mouse mode is not needed. | Owner |
| 7 | Laptop panel with `Graphics.Stereo=True Graphics.VideoDisplay=0`: hardware cursor at normal speed? | Not run in this phase. | |
| 8 | Ten timed minutes: any strain? Does the cursor ever read as behind a building it points at? | Played for several minutes; the time was not measured. No eye strain. The cursor was not noticed behind a building. | Owner |

**Selection on a building (seen in Step 5).** With a building selected, the selection
appeared "more over it". The owner called it minor. The likely cause is that selection
boxes and health bars are still drawn at screen depth, while the building sits back with
the ground, so the box floats in front of it. That reading was not checked on the glasses.
It is the subject of Phase 3.

Three checks were added after the code review:

| Check | Result | Source |
|---|---|---|
| Cursor over raised ground: does it read as behind the terrain? | Not noticed. | Owner |
| Drag from the world onto the sidebar | Nothing odd noticed. | Owner |
| Esc to the menu without moving the mouse | Nothing odd noticed. | Owner |

## Checked off the glasses

On a virtual 3840x1080 screen, with the pointer moved by a scratch script and a ts replay
playing, on `bleed` plus PRs #11 and #12:

| Pointer, in one eye | Cursor, right eye minus left | Flat-ground formula |
|---|---|---|
| World, row 100 | 10 px | 9.8 px |
| World, row 540 | 6 px | 5.4 px |
| World, row 1000 | 0 px | 0.8 px |
| Radar, row 100 | 0 px | 0 px |
| World again, row 100 | 10 px | 9.8 px |

The cursor's separation moves in steps of 2 px, because each eye is shifted by a whole
pixel. The ground under it measured 10 px at row 72 and about 0 px at row 972, and 1 to
2 px less than the flat-ground formula lower down and to the right. A later capture of a
high part of the same map measured the ground 2 to 3 px closer than the formula, and
health bars placed with the terrain's height matched it within 1 px. So the cause is
terrain height, and over high ground the cursor, which uses the flat-ground formula, sits
up to 3 px of separation behind the ground. The owner did not notice this on the glasses.

`make check`, `make tests`, and `make test` passed with `DEPENDENCIES=system` on the
laptop for both PRs (521 unit tests on PR #11, 529 on PR #12).

## System libraries

On the laptop the first launch stopped while loading fonts:
`bin/freetype6.so: wrong ELF class: ELFCLASS32`. `configure-system-libraries.sh` searched
`lib` before `lib64` and linked the 32-bit FreeType. This is the fault the Phase 2 plan
works around by relinking after every build. `make check` and `make test` do not show it,
because neither opens a font. PR #13, merged on 2026-12-29, puts the `lib64` directories
first; with it, `make DEPENDENCIES=system` on the laptop links all four libraries to 64-bit
files and the relink is no longer needed.

## Review Focus items from the plan

| # | Condition | Result |
|---|---|---|
| 1 | Stereo on, window not wide: hardware cursor and full mouse speed | Not checked on the laptop panel (Step 7). On the virtual screen, a 1920x1080 window with `Graphics.Stereo=True` shows one normal view and no software cursor. Unit tests cover the mouse mapping. |
| 2 | The mouse at the far right reaches the right edge of the eye | Unit test. Nothing reported on the glasses. |
| 3 | Slow mouse movement is not rounded to nothing | Unit test. Nothing reported on the glasses. |
| 4 | The scroll wheel is not changed | Unit test. |
| 5 | The cursor at an eye's edge is cut off and never shows in the other eye | Nothing odd noticed (Step 3). |
| 6 | A cursor shift left on by mistake does not move the interface | `BeginUI` resets it. On the virtual screen the interface is identical in both eyes with the cursor at depth. No automated test. |

## Decision

Phase 2 passes when a skirmish is playable for ten minutes.

Measured against that line: playable (yes, by the owner's report), no eye strain (yes),
ten timed minutes (not measured; "several minutes"). On 2026-12-29 the owner asked to
start Phase 3 on this result. The ten timed minutes and the laptop panel run move to
Task 2 of the Phase 3 plan.

Carried to later phases:

- Phase 3: selection boxes and health bars at the depth of their units. The owner now
  sees the difference on a selected building.
- Step 7 (laptop panel) and the ten timed minutes were not done. Both are steps of
  Phase 3, Task 2.
- Terrain height under the cursor, if the cursor ever reads as behind high ground.
- Small items from the code review, none seen on the glasses:
  - `StereoMath.Ease` approaches its target and never lands on it exactly, so the cursor
    stays in a batch of its own for a few seconds after it reaches the interface.
  - In the map editor, a drag scroll drops the cursor to screen depth.
  - A drag from the world onto the sidebar keeps ground depth, and after Esc the cursor
    keeps ground depth until the mouse moves.
  - On a fast vertical move the cursor's depth trails by about half a pixel per eye.
  - Each distinct depth passed to `Renderer.SetScreenDepth` costs a flush. Phase 3 has to
    group overlays by depth, or carry depth per vertex, before it draws many of them.
  - No cursor is drawn on loading screens in stereo.
