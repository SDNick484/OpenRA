# Stereo Phase 3 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Subagents see the upstream `AGENTS.md` and refuse, so do the work in the main session or state the owner's authorisation in the brief.

**Goal:** Selection boxes, health bars, target lines, and labels sit on their units in both eyes.

**Architecture:** These overlays are "annotations": `WorldRenderer` prepares them with the world and draws them in the interface pass, in screen coordinates, so today they sit at screen depth. Each one has a world position before it is prepared. `WorldRenderer` turns that position into a depth in whole interface pixels and keeps it beside the prepared annotation. When it draws them, it hands each depth to `Renderer.SetScreenDepth`, the call the cursor already uses. The annotation classes are not edited, and the shader does not change.

**Tech Stack:** C# on .NET 10, OpenGL through SDL2, GLSL in `glsl/`, NUnit, Python 3 with Pillow for the capture tools.

**Spec:** `docs/superpowers/specs/2026-12-25-stereo-sbs-feasibility.md` (sections 4 and 5, the row "Selection boxes, health bars, target lines, labels"), corrected by the results files of Phases 0, 1, and 2 in `docs/superpowers/specs/`. Where they disagree, the later file wins. Outline: Phase 3 in `2026-12-25-stereo-sbs.md`.

## Global Constraints

- Fork only: `SDNick484/OpenRA`, default branch `bleed`. Never push to, or open issues or PRs on, `OpenRA/OpenRA`. Pass `-R SDNick484/OpenRA` to every `gh pr` command.
- One task is one branch from `bleed` and one PR, merged by the owner. Commit and push only when the owner asks.
- `make check`, `make tests`, and `make test` pass before each PR. Use `DEPENDENCIES=system` on all of them on Gentoo.
- Since PR #13, a `DEPENDENCIES=system` build on multilib Gentoo links the 64-bit libraries. The relink of `bin/freetype6.so` that earlier plans ask for is no longer needed.
- With `Stereo` off, or on a window that is not wide enough, nothing changes: no depth is computed and annotations are drawn as before.
- Per-eye image 1920x1080, window 3840x1080, left half to the left eye.
- Defaults: separation `0.01`, convergence `1.0`, height gain `0.33`. Separation is limited to 0 to `0.037`.
- The interface stays at zero separation. Only the cursor and annotations leave screen depth.
- Never commit game content or replays. No names, LAN addresses, or hostnames in tracked files.

## Changes from the outline

1. **The depth is computed in screen coordinates.** `Viewport.WorldToViewPx` already turns a world point into interface pixels, so zoom and interface scale drop out, and the formula is the cursor's with one more term for elevation.
2. **The depth is rounded to whole interface pixels.** Sprites and text land on whole pixels anyway, and lines stay sharp. It also keeps the number of distinct depths small (6 at separation `0.01`, 21 at the `0.037` limit), and `SetScreenDepth` only starts a new batch when the depth changes. The cost is that an overlay can differ from its unit by up to 1 px of separation.
3. **The anchor row is clamped to the screen.** An annotation whose position is far off screen (a target line that starts above the view, or the map editor's selection, whose position is the map origin) would otherwise get a depth far outside what is on screen.
4. **Annotations are not sorted by depth.** They are generated in actor order, not screen order, so the depth can change from one annotation to the next, and each change starts a batch: up to one per actor in the worst case. Sorting would bound the batches to the number of distinct depths, but change which overlay is drawn on top. It is left out unless Task 2, Step 6 shows a drop in frame rate.
5. **An annotation that reports the map origin stays at screen depth.** Interface sprites drawn as annotations (the flash of a move order, the Red Alert GPS dots, the map editor's selection) are built without a world position. `StereoMath.HasWorldPosition` names the rule. Giving the flash and the dots a real position is a later PR.

## Out of scope

- **Phase 4:** hotkeys and a settings panel.
- **The flash of a move order and GPS dots** stay at screen depth (see change 5). At the top of the view the flash floats up to 5 px per eye in front of the ground, as it did in Phase 2.
- **One depth per annotation.** A target line takes the depth of its first point, so its far end can be up to 5 px per eye off the ground at `0.01`. A range circle stands upright at the depth of its centre instead of lying on the ground. Task 2 judges whether either matters.
- **The drag selection rectangle, tooltips, and anything else drawn by widgets** stay at screen depth.
- **Above-shroud overlays** (placement previews, rally points) are drawn in the world pass and already shift with the world if they supply depth. Task 2, Step 4 looks at them; a fix is its own PR only if one is found wrong.
- **`UIModelRenderable`** (voxel previews, `OpenRA.Mods.Cnc`) does not draw through the interface sprite renderer and keeps screen depth.
- The cursor at the depth of a hovered actor, and terrain height under the cursor. Nothing in the Phase 2 results asks for them.

## Review Focus

1. **Stereo off, or a narrow window:** annotations are drawn exactly as before. Pinned in Task 1, Step 5 (the depth list stays empty unless `StereoActive`) and checked in Task 1, Step 7.
2. **An annotation anchored far off screen** gets a depth from the nearest screen edge, not thousands of rows away. Pinned in Task 1 tests (`AnnotationDepthOffScreen`).
3. **A depth left on after the annotations** must not move the debug overlays or the interface drawn next. Pinned in Task 1, Step 5 (reset to 0 after the loop) and checked in Task 1, Step 6 (the interface is identical in both eyes).
4. **Aircraft and units on raised ground** come forward with their elevation, like their sprites. Pinned in Task 1 tests (`AnnotationDepthElevation`); judged in Task 2, Step 3.
5. **Many units selected across the whole view:** the frame rate holds. No automated test; Task 2, Step 6.

## Checking without glasses

The docs PR that carries this plan adds two tools to `docs/superpowers/tools/`. Run both from the repository root.

- `pointer_capture.sh OUTPREFIX MOD REPLAY SECONDS "X,Y X,Y,click ..." [game arguments]` is `capture_frame.sh` with a pointer: it moves the pointer on the virtual 3840x1080 screen, optionally clicks, and saves a frame per position. A click on the radar moves the camera.
- `bar_disparity.py FRAME.png` finds each full health bar in both eyes and prints its separation next to the separation of the picture just under it, where the unit is. It exits 1 when the two differ by more than 1 px, or when it finds no bar. It does not use the flat-ground formula: on raised ts terrain the world is up to 3 px closer than that formula gives.

`Game.StatusBars=AlwaysShow` shows a health bar on every unit, with no selection needed. On `bleed` at `0f0fa02b39` both tools were run on a ts replay: bars measured `0` over units that measured `3` and `6`. That is the failing state this phase fixes.

A machine with only a newer .NET runtime needs `DOTNET_ROLL_FORWARD=Major`, and one without installed content needs `XDG_CONFIG_HOME` pointed at a directory that holds `openra/Content/ts`.

## Files

| File | Responsibility |
|---|---|
| `OpenRA.Game/Graphics/StereoMath.cs` | `AnnotationDepth` |
| `OpenRA.Test/OpenRA.Game/StereoMathTest.cs` | Its tests |
| `OpenRA.Game/Graphics/WorldRenderer.cs` | Record a depth per annotation; apply it in `DrawAnnotations` |

---

### Task 1: Annotations at the depth of their units

**Files:**
- Modify: `OpenRA.Game/Graphics/StereoMath.cs`, `OpenRA.Game/Graphics/WorldRenderer.cs`
- Test: `OpenRA.Test/OpenRA.Game/StereoMathTest.cs`

**Interfaces:**
- Consumes: `Renderer.SetScreenDepth(float pixels)` and `Renderer.StereoActive` (Phase 2), `StereoMath.EyeShift`, `StereoMath.SignedHalfSeparation`, `StereoMath.CursorDepth`.
- Produces: `StereoMath.HasWorldPosition(WPos pos) -> bool`: false for `WPos.Zero`. `StereoMath.AnnotationDepth(float separation, float convergence, float heightGain, float eyeHeight, float groundY, float elevation) -> float`: half the separation in whole interface pixels, positive behind the screen. `groundY` is the screen row of the ground under the point and `elevation` is how far the point is drawn above that row, both in interface pixels.

- [ ] **Step 1: Write the failing tests** in `StereoMathTest.cs`, after `Ease`:

```csharp
[TestCase(TestName = "An annotation on flat ground takes the cursor's depth, in whole pixels")]
public void AnnotationDepth()
{
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 100, 0), Is.EqualTo(5f));
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 540, 0), Is.EqualTo(3f));
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 1000, 0), Is.EqualTo(0f));
	Assert.That(StereoMath.AnnotationDepth(0.01f, 0.5f, 0.33f, 1080, 1000, 0), Is.EqualTo(-2f));
	Assert.That(StereoMath.AnnotationDepth(1f, 1f, 0.33f, 1080, 0, 0), Is.EqualTo(20f));
	Assert.That(StereoMath.AnnotationDepth(-1f, 1f, 0.33f, 1080, 0, 0), Is.EqualTo(0f));
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 300, 0),
		Is.EqualTo(MathF.Round(StereoMath.CursorDepth(0.01f, 1f, 1080, 300))));
}

[TestCase(TestName = "Elevation brings an annotation forward")]
public void AnnotationDepthElevation()
{
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 540, 300), Is.EqualTo(2f));
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 1000, 600), Is.EqualTo(-1f));
}

[TestCase(TestName = "An annotation anchored off screen takes the depth of the nearest edge")]
public void AnnotationDepthOffScreen()
{
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, -5000, 0), Is.EqualTo(5f));
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 9000, 0), Is.EqualTo(0f));
}

[TestCase(TestName = "The annotation depth matches the world shift at any zoom")]
public void AnnotationDepthMatchesWorld()
{
	// A zoom of 2: world row 130 and elevation 40 are screen row 260 and elevation 80
	var half = StereoMath.SignedHalfSeparation(1, 0.01f, false);
	var world = StereoMath.EyeShift(half, 1f, 0.33f, 540, 130, 40) * 2;
	Assert.That(StereoMath.AnnotationDepth(0.01f, 1f, 0.33f, 1080, 260, 80), Is.EqualTo(MathF.Round(world)));
}
```

- [ ] **Step 2:** Run `make tests DEPENDENCIES=system`. Expected: the build fails with `CS0117` (`StereoMath` has no `AnnotationDepth`).
- [ ] **Step 3: Implement `AnnotationDepth`** in `StereoMath.cs`, after `CursorDepth`: `MathF.Round(Clamp(separation, 0, MaxSeparation) / 2 * (convergence * eyeHeight - Clamp(groundY, 0, eyeHeight) - heightGain * elevation))`. Run the tests again. Expected: `Passed: 533, Skipped: 2, Total: 535` (`536` and `538` with the two tests added after review: `HasWorldPosition` in `StereoMathTest.cs` and `TargetLineRenderableTest.cs`).
- [ ] **Step 4: Capture the failing state.** Build with `make`, then:

```sh
docs/superpowers/tools/pointer_capture.sh /tmp/bars ts REPLAY 60 "3420,96,click 3200,600" Graphics.Stereo=True Game.StatusBars=AlwaysShow
python3 docs/superpowers/tools/bar_disparity.py /tmp/bars-2.png
```

  Use a ts replay and radar positions that put units in the upper half of the view; change `3420,96` until `bar_disparity.py` lists bars above row 540, in one frame or several. Expected, before Step 5: every line reads `bar   0`, with `MISMATCH` wherever the picture under the bar is separated by 2 px or more, and exit status 1.
- [ ] **Step 5: Record and apply the depth** in `WorldRenderer.cs`.
  - A field `readonly List<float> preparedAnnotationDepths = [];` beside `preparedAnnotationRenderables`, cleared where that list is cleared.
  - A private `void AddAnnotation(IRenderable renderable)` that replaces the four `preparedAnnotationRenderables.Add(...PrepareRender(this))` calls in `GenerateAnnotationRenderables`. It adds the prepared renderable, and only when `Game.Renderer.StereoActive` it also adds `AnnotationDepth(renderable.Pos)`, or `0` when `StereoMath.HasWorldPosition` is false. Reading `Pos` is new for annotations: `TargetLineRenderable.Pos` threw on an empty path and now returns `waypoints.FirstOrDefault()`.
  - A private `float AnnotationDepth(WPos pos)`. With `var screen = Screen3DPosition(pos)`, the ground point is `Viewport.WorldToViewPx(new Vector3(screen.X, screen.Z, 0))` and the drawn point is `Viewport.WorldToViewPx(screen)`. It returns `StereoMath.AnnotationDepth` with the three stereo settings from `Game.Settings.Graphics`, `Game.Renderer.Resolution.Height`, the ground point's `Y`, and the ground point's `Y` minus the drawn point's `Y`.
  - In `DrawAnnotations`, when the depth list is not empty, call `Game.Renderer.SetScreenDepth(preparedAnnotationDepths[i])` before each `Render`. After the loop call `Game.Renderer.SetScreenDepth(0f)`, before the antialiasing filter is disabled and before the debug overlays.
- [ ] **Step 6: Capture again** after `make`, with the same commands and positions. Expected: every bar `OK` and exit status 0. A bar whose unit is hidden behind the sidebar is compared with the sidebar and reports `MISMATCH`; look at the frame before counting it as a fault. Then compare the interface between the eyes: `compare -metric AE <(magick /tmp/bars-2.png -crop 40x20+6+7 +repage png:-) <(magick /tmp/bars-2.png -crop 40x20+1926+7 +repage png:-) null:` prints `0`.
- [ ] **Step 7: Narrow window.** Run `docs/superpowers/tools/capture_frame.sh /tmp/narrow.png ts REPLAY 60 Graphics.Stereo=True Graphics.WindowedSize=1920,1080 Game.StatusBars=AlwaysShow`. Expected: one normal view with health bars, and no exception in the log.
- [ ] **Step 8:** Run `make check DEPENDENCIES=system && make tests DEPENDENCIES=system && make test DEPENDENCIES=system`. Expected: no warnings or errors, `Passed: 536`, and no errors from the YAML checks. Then offer the PR: "Draw stereo annotations at the depth of their units".

**Found in review:** not every annotation reports the position of its unit in `Pos`. The selection, bar, text, line, circle, and decoration annotations store one. `Animation.RenderUI` builds its sprites at the map origin, which covers `SpriteAnnotation` (order flashes) and `GpsDotEffect`; `EditorSelectionAnnotationRenderable` and `MarkerTileRenderable` also return the origin. Those keep screen depth (change 5). Any other class that looks wrong in Task 2 is fixed in its own PR.

### Task 2: Judge it on the glasses (owner, on the laptop)

Put the glasses in 3D mode before launching. Record results in a new `docs/superpowers/specs/` file.

- [ ] **Step 1:** Launch `./launch-game.sh Game.Mod=ts Graphics.Stereo=True Graphics.VideoDisplay=1 Game.LockMouseWindow=True`, start a skirmish, and select a building. Expected: the selection box and health bar sit on the building, not in front of it. This is the fault noted in the Phase 2 results.
- [ ] **Step 2:** Select a group of units spread from the top of the view to the bottom. Expected: every box and bar sits on its unit, with no double image at the top.
- [ ] **Step 3:** Select an aircraft or a jump jet unit in flight, and a unit on a cliff top. Expected: the bar stays on the unit.
- [ ] **Step 4:** Order a long move straight up the view and watch the target line, and the flash where you clicked, which is still at screen depth. Then start placing a building and look at the placement preview, and look at a range circle if a defence shows one. Record anything that floats or sinks, and whether it matters.
- [ ] **Step 5:** Drag a selection rectangle. It is at screen depth by design. Record whether that reads as wrong.
- [ ] **Step 6:** With the performance text on, select 40 or more units spread across the view. Expected: the frame rate stays near 60. If it drops, the next task is sorting annotations by depth.
- [ ] **Step 7:** Launch on the laptop panel with `Graphics.Stereo=True Graphics.VideoDisplay=0`. Expected: a normal game with the hardware cursor at normal speed. This also covers Step 7 of Phase 2, which was not run.
- [ ] **Step 8:** Play for ten timed minutes and note any strain. This also covers the ten minutes that Phase 2 did not time.

**Phase 3 passes when** overlays sit on their units in both eyes through a ten-minute skirmish. Then detail Phase 4 (tuning without a restart).

---

## Self-review notes

- **Spec coverage:** the spec asks that annotations take a separation from the world position they belong to (section 5, item 6). Task 1 does that for every annotation through one code path. Above-shroud overlays are "not checked per class" in the spec and stay that way until Task 2, Step 4.
- **Run, not only read:** on `bleed` at `0f0fa02b39`, `Game.StatusBars=AlwaysShow` shows bars in a replay, a click on the radar moves the camera, and `bar_disparity.py` reports `bar 0` for each bar. The only ts replay on the desktop is 70 seconds long, with one or two bars in view at a time, so Step 4 there needs more than one frame.
- **Not run:** Step 5 itself. The names it uses (`Screen3DPosition`, `Viewport.WorldToViewPx(in Vector3)`, `Game.Renderer.Resolution`, `IRenderable.Pos`) were read from `bleed` at `0f0fa02b39`.
- **Unit test count:** `bleed` has 529 passing tests and 2 skipped. Step 1 adds 4, and the review fixes add 3.
