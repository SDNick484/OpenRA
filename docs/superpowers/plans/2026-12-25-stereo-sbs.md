# Side-by-Side Stereo Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove or kill side-by-side stereo for OpenRA on XR glasses with a throwaway look-only build, then, if it passes, build a playable stereo mode for Tiberian Sun in small PRs.

**Architecture:** Every world vertex already carries a depth (the screen row of its footprint). Each world batch is drawn twice, once per eye, into its own half of the frame, and the vertex shader shifts X by an amount derived from that depth and from elevation. The interface is drawn to both eyes unshifted.

**Tech Stack:** C# on .NET 10, OpenGL through SDL2, GLSL in `glsl/`, Gentoo on Xorg for the test machine.

**Spec:** `docs/superpowers/specs/2026-12-25-stereo-sbs-feasibility.md`

## Global Constraints

- Fork only. `origin` is upstream; never push to it. Add a fork remote before the first PR.
- Never commit game content. Content lives in the support directory, outside the repository.
- The Phase 0 branch is throwaway. It is never merged and never pushed.
- .NET SDK 10. Build with `make` or `make DEPENDENCIES=system`.
- Per-eye image is 1920x1080; the window is 3840x1080.
- Comfort budget: total separation 0 to +30 px behind the screen in normal use, hard ceiling 40 px. No more than 19 px in front.
- Zero-parallax plane defaults to the bottom edge of the view.
- The interface stays at screen depth.
- One PR per change from Phase 1 onward. `make test` and `make check` pass before each.
- Anything that needs the glasses is a checklist item for the owner, not an automated test.

## Review Focus

Conditions the spec implies that no build step exercises. Each is pinned to a step in Task 3 or Task 4.

1. **Stereo off must be the stock image.** With no tuning file, the game renders exactly as before. (Task 3, Step 4)
2. **A malformed tuning file must not crash.** Garbage in `stereo.txt` turns stereo off and the game keeps running. (Task 3, Step 5)
3. **A window that is not 3840 wide must not crash.** On the laptop panel the spike still splits the view; it only looks wrong. (Task 3, Step 6)
4. **Far zoom must keep the halves aligned.** When the world buffer is downscaled, the split stays at the centre. (Task 4, Step 6)
5. **A post-process pass must cover both eyes.** The ts menu fade darkens both halves equally. (Task 4, Step 7)

---

## Phase 0a: hardware check, no code

### Task 1: Confirm the glasses show a correct side-by-side image on Xorg

**Files:** none.

**Interfaces:**
- Produces: the glasses' output name, the working mode line, and which half goes to which eye. Task 4 uses all three.

- [ ] **Step 1: Put the glasses in 3D mode and list modes**

Run: `xrandr --query`
Expected: the glasses' output lists `3840x1080`. Note the output name and the refresh rates offered.

- [ ] **Step 2: Set the mode beside the laptop panel**

Run: `xrandr --output <GLASSES> --mode 3840x1080 --rate 60 --right-of <PANEL>`
Expected: the glasses show the right-hand part of the desktop, split across the eyes.

- [ ] **Step 3: Make a test image**

Run:
```bash
magick -size 1920x1080 xc:'#202020' -fill white -pointsize 400 -gravity center -annotate 0 L /tmp/l.png
magick -size 1920x1080 xc:'#202020' -fill white -pointsize 400 -gravity center -annotate 0 R /tmp/r.png
magick /tmp/l.png /tmp/r.png +append /tmp/sbs.png
```
Expected: `/tmp/sbs.png` is 3840x1080.

- [ ] **Step 4: Show it full screen on the glasses**

Run: `mpv --fs --fs-screen=1 --image-display-duration=inf /tmp/sbs.png`
Expected: closing the right eye shows only `L`. If it shows `R`, the halves are reversed; record that.

- [ ] **Step 5: Record the results**

Fill in items 1 to 5 of the Phase 0a hardware checklist in the spec.

**Stop here if** the 3840x1080 mode cannot be made to appear. Nothing later can be tested.

---

## Phase 0: throwaway look-only stereo

The spike draws the centre half of the normal 3840-wide world view into each eye. The interface is not split, so menus are unusable with the glasses on. That is why Phase 0 watches a replay.

### Task 2: Build `bleed`, install ts content, and record a replay

**Files:** none modified.

**Interfaces:**
- Produces: a working build and one ts replay file path. Task 4 plays it.

- [ ] **Step 1: Build**

Run: `make DEPENDENCIES=system`
Expected: `Build succeeded`. If a system library is missing, the packages are `media-libs/freetype:2 media-libs/libsdl2 media-libs/openal virtual/opengl dev-lang/lua:5.1`.

- [ ] **Step 2: Run the yaml checks**

Run: `make test`
Expected: no errors for any mod.

- [ ] **Step 3: Launch ts on the laptop panel and install content**

Run: `./launch-game.sh Game.Mod=ts`
Expected: a content prompt on first launch. Choose the source you own, or the freeware download. Content installs under `~/.config/openra/`.

- [ ] **Step 4: Record a replay**

Play a skirmish against bots for about five minutes on a map with cliffs. Build a base, some aircraft, and move units up and down the view. Then quit.

- [ ] **Step 5: Find the replay**

Run: `find ~/.config/openra -name '*.orarep' -newermt '1 hour ago'`
Expected: one path. Keep it for Task 4.

### Task 3: Apply the spike and check it off the glasses

**Files:**
- Modify: `glsl/combined.vert`
- Modify: `OpenRA.Game/Graphics/SpriteRenderer.cs`
- Modify: `OpenRA.Game/Renderer.cs`
- Patch: `docs/superpowers/plans/2026-12-25-stereo-phase0-spike.patch` (applies cleanly to `858393b`; the C# compiled against that commit)

**Interfaces:**
- Produces: a tuning file, `stereo.txt` in the support directory, read once a second. Content is three numbers separated by spaces:
  - `separation`: total shift between the eyes per pixel of depth. About `pixels wanted at the top of the view / 1080`. `0` or a missing file is off. Negative reverses the eyes.
  - `convergence`: where the zero-parallax row sits, as a fraction of view height. `1.0` is the bottom edge.
  - `lean`: how much elevation brings a point forward. `0` is none; about `0.33` matches the ts camera angle.

- [ ] **Step 1: Branch and apply**

```bash
git switch -c stereo-spike-throwaway
git apply docs/superpowers/plans/2026-12-25-stereo-phase0-spike.patch
```
Expected: three files modified.

The whole shader change is these lines in `combined.vert`:

```glsl
uniform vec3 StereoEye;
uniform float StereoLean;
```
and, after the existing `gl_Position` line:
```glsl
float stereoRow = aVertexPosition.z - Scroll.y;
float stereoHeight = aVertexPosition.z - aVertexPosition.y;
gl_Position.x += (StereoEye.x + StereoEye.y * (StereoEye.z - stereoRow - StereoLean * stereoHeight)) * p1.x;
```

The C# does three things, all marked `STEREO-SPIKE`:
- `Renderer.StereoSpikePoll()` reads the tuning file, called from `BeginWorld`.
- `SpriteRenderer.Flush()` and `DrawVertexBuffer()` draw twice when `Renderer.StereoSpikeEyes(this)` returns 2, which is only for the world renderer during the world pass.
- `Renderer.StereoSpikeBeginEye(shader, eye)` sets the uniforms and scissors to that eye's half; `StereoSpikeEnd(shader)` restores both.

- [ ] **Step 2: Build**

Run: `make DEPENDENCIES=system`
Expected: `Build succeeded`.

- [ ] **Step 3: Run the checks**

Run: `make test`
Expected: same result as Task 2, Step 2.

- [ ] **Step 4: Confirm stereo off is the stock image**

Run: `rm -f ~/.config/openra/stereo.txt; ./launch-game.sh Game.Mod=ts Launch.Replay=<REPLAY>`
Expected: the console prints `STEREO-SPIKE: tuning file is <path>`. The game looks exactly as it did in Task 2. If the printed path is not under `~/.config/openra/`, use the printed path from here on.

- [ ] **Step 5: Confirm a bad tuning file is harmless**

With the replay running: `echo "banana" > ~/.config/openra/stereo.txt`
Expected: nothing changes and the game keeps running.

- [ ] **Step 6: Confirm the split on the laptop panel**

With the replay running: `echo "0.02 1.0 0.0" > ~/.config/openra/stereo.txt`
Expected: within a second the world becomes two side-by-side copies of the middle of the view, slightly different from each other. The interface is unchanged. No crash.

### Task 4: Judge it on the glasses

**Files:** none modified.

**Interfaces:**
- Consumes: output name and eye order from Task 1; replay path from Task 2; tuning file from Task 3.

- [ ] **Step 1: Launch on the glasses**

Run: `./launch-game.sh Game.Mod=ts Graphics.Mode=PseudoFullscreen Graphics.VideoDisplay=1 Launch.Replay=<REPLAY>`
Expected: the replay fills the glasses. If it opens on the laptop panel instead, try `Graphics.VideoDisplay=0`.

- [ ] **Step 2: Turn stereo on from a terminal on the laptop panel**

Run: `echo "0.02 1.0 0.0" > ~/.config/openra/stereo.txt`
Expected: the ground recedes toward the top of the view. If depth looks inside out, use `-0.02`.

- [ ] **Step 3: Find the comfortable separation**

Try `0.01`, `0.02`, `0.028`, and `0.037` in turn. Do not go above `0.037`; that is the 40 px ceiling.
Record the largest value that stays comfortable.

- [ ] **Step 4: Try the convergence row**

Try `1.0`, `0.85`, and `0.7` at your chosen separation.
Record which reads best. Values below `1.0` bring the bottom of the view out of the screen.

- [ ] **Step 5: Try lean**

Try `0.0`, `0.33`, and `0.6`.
Record whether buildings and cliffs gain presence or look bent.

- [ ] **Step 6: Check far zoom**

Zoom all the way out with the scroll wheel.
Expected: the two halves still meet at the centre of the frame, with no gap or overlap.

- [ ] **Step 7: Check a post-process pass**

Press Escape to open the menu.
Expected: both eyes darken equally. The menu itself will be split across the eyes; ignore that.

- [ ] **Step 8: Work through the Phase 0 hardware checklist**

Fill in items 1 to 11 in the spec. Item 11 repeats three checks in ra with a replay made the same way.

### Task 5: Decide, and clean up

**Files:** none kept.

- [ ] **Step 1: Decide**

Go ahead if the ground visibly recedes, units stand in front of what is behind them, and ten minutes is comfortable. Stop if the effect is too shallow to be worth it at a comfortable separation.

- [ ] **Step 2: Note what Phase 1 must fix first**

From the checklist, rank: depth stepping (item 6), tile cracks (item 7), floating buildings (item 8). The worst one moves earlier in the phases below.

- [ ] **Step 3: Remove the spike**

```bash
git switch bleed
git branch -D stereo-spike-throwaway
rm -f ~/.config/openra/stereo.txt
```
Expected: `git status` shows only `docs/`.

---

## Later phases: outlines

Each is detailed into tasks only after the phase before it passes on the glasses. Each bullet under "PRs" is one PR.

### Phase 1: a real stereo frame

**Enter when:** Task 5 says go.

**Delivers:** a watchable skirmish with a clean interface in both eyes.

**Decisions already made:**
- Settings live in `GraphicSettings` (`OpenRA.Game/Settings.cs`): `Stereo` (bool), `StereoSeparation`, `StereoConvergence`, `StereoHeightGain` (floats), `StereoSwapEyes` (bool).
- `Renderer.Resolution` and `Renderer.NativeResolution` return the per-eye size when `Stereo` is on.
- New context call `IGraphicsContext.SetViewport(int x, int y, int width, int height)`, implemented in `Sdl2GraphicsContext` and `ThreadedGraphicsContext`. The spike's scissor-and-offset trick is not carried forward.
- The world and screen buffers are double width. Both `SpriteRenderer` instances replay each batch per eye; only the world instance gets a non-zero separation.
- The shift formula moves into one C# function with unit tests in `OpenRA.Test`, and the shader mirrors it: `shift = eye * separation / 2 * (convergenceRow - row - heightGain * elevation)`.
- Scissor rectangles are stored in per-eye coordinates and offset at draw time, for both the map-bounds scissor and interface scroll panels.

**PRs:**
- Settings and per-eye resolution. Check: with `Stereo` on, the whole game lays out in a 1920x1080 area.
- `SetViewport` and double-width buffers with batch replay and the shader shift.
- Per-eye scissor, and the post-process snapshot sized to the wider buffer.

### Phase 2: mouse and cursor

**Enter when:** Phase 1 passes.

**Delivers:** a playable skirmish.

**Decisions already made:**
- Mouse X is mapped to per-eye coordinates in `Sdl2Input.cs`, where positions are already rescaled. Start with halving X. Move to relative mouse mode only if the halved speed feels wrong.
- Stereo forces the software cursor, the same path as `Graphics.DisableHardwareCursors`.
- The cursor's separation is the ground row under it, or the hovered actor's foot row, or zero over chrome. It eases between values over about 150 ms.
- Picking is unchanged.

**PRs:**
- Mouse mapping, with a unit test for the mapping function.
- Software cursor forced, drawn in both eyes.
- Cursor at depth.

### Phase 3: overlays at world depth

**Enter when:** Phase 2 passes.

**Delivers:** selection boxes, health bars, target lines, and labels that sit on their units in both eyes.

**Decisions already made:**
- `WorldRenderer.GenerateAnnotationRenderables` records each annotation's separation from `IRenderable.Pos` in a list parallel to `preparedAnnotationRenderables`.
- `WorldRenderer.DrawAnnotations` sets that separation on the interface shader before each renderable, flushing when it changes.
- Individual annotation classes are not edited.

**PRs:**
- Recorded separation and per-annotation uniform.
- Any above-shroud overlay found to sit at the wrong depth.

### Phase 4: tuning without a restart

**Enter when:** Phase 3 passes.

**Delivers:** hotkeys for separation, convergence, height gain, and eye swap, saved to settings.

**PRs:**
- Hotkeys, with a brief on-screen readout of the changed value.
- A checkbox and sliders in the display settings panel.

### Phase 5: ts polish

**Enter when:** Phase 4 passes. Order the items by the ranking from Task 5, Step 2.

**Candidates, each its own PR and each judged on the glasses:**
- Draw the world pass at output resolution in stereo mode, to remove depth stepping. Watch for the depth-sprite glitches the engine comment at `Renderer.cs:204-209` warns about.
- Per-pixel relief from depth sprites in `combined.frag`: offset the colour lookup by the separation the depth sprite implies.
- Voxel depth: remove the forward bias in `ModelRenderable.Render` for the stereo shift only.
- Weather overlay depth.

### Phase 6: ra, cnc, and d2k

**Enter when:** Phase 4 passes. Independent of Phase 5.

**PRs:**
- Chrono vortex and sonic blast drawn per eye with the shift (`ChronoVortexRenderer.cs`, `SonicBlastRenderer.cs`).
- Shroud check in each mod, and `ZRamp: 1` on any large ground sprite that visibly stands up.

### Phase 7: other machines

**Enter when:** Phase 4 passes.

**Delivers:** the same hardware checklist run on the desktop and on a Steam Deck in Desktop Mode, with any fixes found.

---

## Self-review notes

- **Spec coverage:** every phase in the spec's table has a section here. The spec's hardware checklist is used by Tasks 1 and 4, not repeated.
- **No tests in Phase 0** by design: it is a throwaway whose only test is the glasses. Unit tests start in Phase 1 with the shift formula and in Phase 2 with the mouse mapping.
- **Unverified in this plan:** the `mpv` screen index, the `Graphics.VideoDisplay` index for the glasses, and the replay directory are found by trying, as the steps say. The shader edit has not been run; only the C# was compiled.
