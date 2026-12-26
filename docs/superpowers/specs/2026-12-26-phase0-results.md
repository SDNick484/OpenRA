# Phase 0a and Phase 0 results

Started: 2026-12-26. Item numbers match the hardware checklist in
`2026-12-25-stereo-sbs-feasibility.md`. "Machine" means read from the system.
"Owner" means seen on the glasses.

## Setup

| Item | Value |
|---|---|
| Glasses | Viture Pro XR (USB `35ca:101d`), USB-C |
| GPU | AMD Krackan, Radeon 860M (`1002:1114`), amdgpu, Mesa 26.3.2 |
| Desktop | Gentoo ~amd64, OpenRC, MATE on Xorg |
| .NET SDK | 10.0.113 |
| Laptop panel | `eDP`, 1920x1200 at +0+0, primary |
| Glasses output | `DisplayPort-1`, 3840x1080 at +1920+0. SDL display index 1. |

The spec's fill-rate figures are for the 780M and 890M, not this GPU.
Phase 0 item 9 is the real check.

## Phase 0a

| # | Question | Result | Source |
|---|---|---|---|
| 1 | Does `xrandr` list 3840x1080, and at which rates? | Yes. 60.00 Hz only, and it is the only mode listed. It was already active when first checked. | Machine |
| 2 | Does the output re-enumerate when the mode changes? | Yes, each way. The connector drops for about 1.6 s and returns with a different EDID and mode list. 2D offers 1920x1080 at 60 to 120 Hz (it chose 120), 3D offers only 3840x1080 at 60. USB stays connected. Xorg and MATE restored the output at +1920+0 both times with no manual step and no moved windows. Switch to 3D before launching the game, not during it. | Machine, Owner |
| 3 | Is the left half in the left eye? | Yes. Left eye all red, right eye all blue, no strip of the other colour and no border. No eye swap needed. | Owner |
| 4 | Sharp to the edges in both eyes? | Yes. 1 px lines, 20 px text, and the 1 px border are clear in all nine positions in both eyes. The two halves merge comfortably. | Owner |
| 5 | Are MATE panels and compositing kept off that output? | Panels: yes, none on the glasses, both are set to monitor 0. Compositing: Marco's compositor is on, with no visible effect on still images. Not yet tested with motion. | Owner, Machine |

Task 1 passes. 3840x1080 works at 60 Hz with the correct eye order.

## Phase 0

### Task 2: stock build

| Step | Result | Source |
|---|---|---|
| 1. `make DEPENDENCIES=system` | Build succeeded, 0 warnings, 0 errors. All four system libraries found, but see the freetype note below. | Machine |
| 2. `make test` | Exit 0, no yaml errors or warnings. | Machine |
| 3. ts content | Installed, 192 files, 72 MB, in `~/.config/openra/Content/ts`. Stock ts runs on the laptop panel at 1920x1200. | Machine, Owner |
| 4. Record a replay | Partial. They All Float, 3 min 51 s, one test bot, real height differences. No aircraft, and little or no long up-and-down movement. Stock game looked good. Enough for Task 3; a fuller one is needed for Task 4 items 2 and 6. | Owner, Machine |
| 5. Replay path | `~/.config/openra/Replays/ts/{DEV_VERSION}/ts-2026-12-26T081120Z.orarep` (the braces are literal, so quote it) | Machine |
| 4b. Fuller replay for Task 4 | `~/.config/openra/Replays/ts/{DEV_VERSION}/ts-2026-12-26T090108Z.orarep`, map They All Float. Has long up-and-down moves, slopes, aircraft, and a busy scene. Mouse lined up on the laptop panel after the window fix. | Owner, Machine |

**Freetype note.** The first launch crashed with `DllNotFoundException: freetype6`
(wrong ELF class). `configure-system-libraries.sh` searches `/usr/lib` before
`/usr/lib64` and does not check architecture, so on multilib Gentoo it linked the
32-bit freetype. `make` and `make test` do not catch this. Every
`make DEPENDENCIES=system` recreates the bad link, so run this after each build:

    ln -sfn /usr/lib64/libfreetype.so.6 bin/freetype6.so

### Task 3: spike, off the glasses

| Step | Result | Source |
|---|---|---|
| 1. Branch and apply | `stereo-spike-throwaway` created from `stereo-docs`. Patch applied cleanly, three files. | Machine |
| 2. Build | Succeeded, 0 warnings, 0 errors. Freetype relinked. | Machine |
| 3. Yaml checks | All eight mods exit 0. | Machine |
| 4. Stereo off is the stock image | Yes, looks normal. Tuning file path printed as expected. | Owner |
| 5. Bad tuning file is harmless | No crash and no errors. Owner thinks nothing changed on screen (not certain). | Owner |
| 6. Split on the laptop panel | Yes, two copies with a clean centre seam. Returned to normal when the file was removed. No errors. | Owner |

### Task 4: on the glasses

**Window placement note.** `Graphics.VideoDisplay=1` alone opened the game on the
laptop panel. The engine picked the right display (`Desktop resolution: 3840x1080`),
but a window created with a border is moved by Marco and then goes full screen on
the primary display. Reproduced with a small SDL test. First fix, borderless at creation, was
wrong: it always landed on the glasses, even when the laptop panel was asked for, and the
size mismatch there put the mouse out of line. Working fix: pass
`SDL_WINDOW_FULLSCREEN_DESKTOP` at creation for `PseudoFullscreen` in
`Sdl2PlatformWindow.cs`. Correct on both displays in the SDL test. This change is not in the
patch file. Phase 1 needs a proper version.
Running with `Graphics.VideoDisplay=1` also saves `VideoDisplay: 1` to
`settings.yaml`. Run once with `Graphics.VideoDisplay=0` to undo it.

**Terracing (depth stepping), measured.** Owner saw flat ground that looked raised in
places. A captured frame at `0.02 1.0 0.0`, default zoom, was block-matched between
the two halves. Separation across the map area takes only the values 0, 3, 6, 9, 12,
15, 18, and 21 px, in bands about 140 px tall, where a smooth slope of 0 to 21 px was
expected. Cause: the world is drawn at art resolution, so each eye's shift rounds to a
whole art pixel. Both eyes round at the same rows, which makes each step two art pixels
(3 screen px here). This is risk 3 in the spec, and it affects the ground, not only
moving units as the spec says.

**Spec correction.** The spec says ts terrain is `ZRamp: 1`. That is only the code
default. All 3133 tiles in `mods/ts/tilesets/temperate.yaml` set `ZRamp: 0` and
`ZOffset: -12` (written by `LegacyTilesetImporter.cs:151`), so each tile has one fixed
depth. That adds a step of about 0.4 screen px per cell row at 0.02: small beside the
3 px steps, but it will remain after the resolution fix.

**Terracing and cracks, fixed in the spike.** Three changes on the throwaway branch,
none of them in the patch file:

1. World buffer at twice art resolution (`STEREO_SS=1|2|4`, default 2). Depth maths
   keeps the original buffer size. Memory use for that buffer goes up four times.
2. Half a buffer pixel of offset on one eye, so the eyes round at different rows.
3. For the terrain layer only, the stereo shift slopes across each ground tile instead
   of using the tile's single depth (`STEREO_GROUND=0` turns it off). The depth test
   is untouched. All ground tiles in both ts tilesets are `ZRamp: 0`, so this is uniform.

Measured at `0.02 1.0 0.0`: separation now changes in 1 px steps instead of 3, and in
the sampled rows is within about 1.5 px of the ideal slope. With change 3 off, the same
view shows diagonal cracks; with it on they are gone. Changes 1 and 2 alone made cracks
thinner but more frequent, so output resolution on its own is not enough for ts. Phase 1
should carry all three ideas. Owner, after seeing it: "helped tremendously" (said
while change 3 was still being built).

Known spike limit: strips of terrain show outside the map bounds, probably because the
per-eye scissor replaces the map-bounds scissor. Phase 1 already plans for this.

**Far zoom and post-process (Task 4 steps 6 and 7).** At full zoom-out the world still
merges, with no terraces or cracks. Near the map edges, things beyond the world show,
in one eye each. This is the map-bounds limit noted above, now seen by the owner, and it
is a must-fix for Phase 1 because one-eye content is uncomfortable. The Escape menu
darkens both eyes equally.

**Interface in one eye (expected in the spike).** Owner noticed the build sidebar shows
only in the right eye. The spike splits the world but not the interface, which is still
laid out across the full 3840 px. Phase 1 covers this: per-eye layout, drawn in both eyes.

**For Phase 1: scale the world buffer to output resolution, not a fixed 2x.** The fixed
2x draws far more pixels than the glasses can show when zoomed out, where the art is
already being shrunk. Extra resolution is only needed when zoomed in.

**One leftover crack.** A capture at closest zoom shows a short diagonal crack on a steep
slope. The tile slope fix assumes level ground tiles, so ramps can still mismatch.
Minor, and not noticed by the owner.

### Hardware checklist

| # | Question | Result | Source |
|---|---|---|---|
| 1 | Does the ground recede? | Yes. Both eyes merge, and depth at 0.02 is obvious compared with 0.0001. It "varies": some flat ground looks raised, and those edges flatten while scrolling, so they are not part of the land. Zooming out helps little if at all. See terracing above. | Owner, Machine |
| 2 | Units in front of the ground? Aircraft above it? | Yes. Units and trees look good, and aircraft float above the ground. | Owner |
| 3 | Comfortable separation | 0.01, 0.02, 0.028, and 0.037 were all relatively comfortable in short looks. 0.01 felt best (about 11 px at the top of the view). Upper limit not found within the 0.037 ceiling. | Owner |
| 4 | Convergence row | No real difference between 1.0, 0.85, and 0.7 at separation 0.01, and nothing odd at the bottom edge. Keep 1.0. At 0.01 the largest change is only about 3 px, so this says little about stronger separations. | Owner |
| 5 | Height gain (lean) | Helps. 0.33 looked best of 0.0, 0.33, and 0.6 at separation 0.02. Buildings and cliffs gain presence and do not look bent. Still visible at 0.01. No new cracks or odd edges. Working settings are now `0.01 1.0 0.33`. | Owner |
| 6 | Units tick sideways? | No, with the spike fixes and `0.01 1.0 0.33`. Before the fixes, ground terracing was confirmed by measurement; units were not checked then. | Owner |
| 7 | Cracks between tiles or at the shroud edge? | Yes. Thin diagonal cracks at the false raised edges, where neighbouring tiles shift by different whole art pixels. Shroud edge not checked. Cracks and terraces both gone after the spike fix, including while scrolling. | Owner, Machine |
| 8 | Do buildings float? | No. Buildings look correct, confirmed again with the fuller replay. | Owner |
| 9 | Frame rate and batches | Default zoom and closer: steady 60 FPS (the display limit), 30 to 41 batches. Far zoom (viewport 5120x1440): mostly 43 to 50 FPS, lowest 37, sometimes 60. World buffer 16384x4096. Batches do not rise with zoom, so pixel count is the likely limit, and the spike's 2x world drawing the likely cause (not tested with `STEREO_SS=1`). Sampled every 4 s, 53 readings. Owner noticed the slowdown at far zoom but frames stayed at about 40 or more. | Machine, Owner |
| 10 | Eye strain after ten minutes | No major eye strain apart from the one-eye interface. Viewing time not tracked, so ten minutes is not confirmed. Separation 0.01 "felt fine given the limitations". Repeat in Phase 1 once the interface is in both eyes. | Owner |
| 11 | Repeat 1, 6, 7 in ra | Pass, on Mass Confliction (`ra-2026-12-26T092153Z.orarep`) starting at `0.01 1.0 0.33`. Ground recedes smoothly with no terraces or cracks, units move well, shroud edge "much cleaner". Depth similar to ts, maybe flatter. | Owner |

### Task 5: decision

**Go**, decided by the owner on 2026-12-26. Measured against the plan's go criteria: the ground visibly recedes (yes), units
stand in front of what is behind them (yes), ten minutes is comfortable (no major strain,
time not confirmed).

Ranking for Phase 1: (1) depth stepping and (2) tile cracks were the visible faults, and both
have a working fix in the spike. (3) Floating buildings were not seen.

The spike as finally tested is saved in
`../plans/2026-12-26-stereo-phase0-spike-final.patch`. It is reference only.

The spike branch is deleted. The next step is `../plans/2026-12-26-stereo-phase1.md`.
