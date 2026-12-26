# Stereo Phase 1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Subagents see the upstream `AGENTS.md` and refuse, so do the work in the main session or state the owner's authorisation in the brief.

**Goal:** A real stereo mode for the 3840x1080 glasses: a clean interface in both eyes, and a world with smooth, crack-free depth.

**Architecture:** The game lays itself out for one 1920x1080 eye. Every sprite batch is drawn twice, into the left and right halves of double-width buffers. Only the world batches get a per-vertex shift. All numeric decisions live in one pure, unit-tested class, and the shader mirrors its shift formula.

**Tech Stack:** C# on .NET 10, OpenGL through SDL2, GLSL in `glsl/`, NUnit.

**Spec:** `docs/superpowers/specs/2026-12-25-stereo-sbs-feasibility.md`, corrected by `docs/superpowers/specs/2026-12-26-phase0-results.md`. Where they disagree, the results win.

**Working reference:** `docs/superpowers/plans/2026-12-26-stereo-phase0-spike-final.patch`. It ran and was judged on the glasses. Read it for the shader and the depth formula. Do not apply it: its scissor-and-offset split is replaced here.

## Global Constraints

- Fork only: `SDNick484/OpenRA`, default branch `bleed`. Never push to, or open issues or PRs on, `OpenRA/OpenRA`. Run `gh repo set-default SDNick484/OpenRA` once per clone and pass `-R SDNick484/OpenRA` to every `gh pr` command.
- One task is one branch from `bleed` and one PR, merged by the owner. Commit and push only when the owner asks.
- `make check`, `make tests`, and `make test` pass before each PR. Use `DEPENDENCIES=system` on all of them on Gentoo.
- On multilib Gentoo, every such build links the 32-bit freetype. After each build run `ln -sfn /usr/lib64/libfreetype.so.6 bin/freetype6.so`.
- With `Stereo` off, rendering is unchanged.
- Per-eye image 1920x1080, window 3840x1080, left half to the left eye.
- Defaults: separation `0.01`, convergence `1.0`, height gain `0.33`. Separation is limited to 0 to `0.037`.
- The interface stays at zero separation.
- Never commit game content or replays. No names, LAN addresses, or hostnames in tracked files.

## Out of scope, by phase

- **Phase 2:** mouse position and the cursor. Until then the mouse does not line up in stereo, so test with replays.
- **Phase 3:** selection boxes and health bars at unit depth. Until then they sit at screen depth.
- **Phase 6:** ra chrono vortex and d2k sonic blast.
- A rare short crack on steep ts slopes, seen once at closest zoom, is accepted for now.

## Review Focus

1. **Stereo on, but the window is not wide** (laptop panel, wrong display): the game must look normal, not squeezed. Pinned in Task 2 (`IsActive`) and Task 7.
2. **Interface scale other than 1:** both halves must still match. Pinned in Task 3, Step 7.
3. **Clipped interface parts** (scroll lists, radar) must clip in both eyes and never spill into the other half. Pinned in Task 2 (`EyeRect`) and Task 7.
4. **Map edges:** nothing beyond the map may show in one eye only. Pinned in Task 3, Step 4 and Task 7.
5. **Zooming through a change of world scale** must not jump, flash, or run out of buffer. Pinned in Task 5 tests and Task 7.

## Checking without glasses

`docs/superpowers/tools/capture_frame.sh` runs the game on a virtual 3840x1080 screen and saves one frame. `docs/superpowers/tools/stereo_disparity.py` measures left/right separation in it. Both were tested on 2026-12-26. Needed: Xvfb, ImageMagick with X support, numpy, Pillow, installed ts content, and any ts replay recorded on the same code.

Frames taken in separate runs are not pixel-identical, because the replay clock and animations differ. Compare the two halves of one frame, not two frames.

## Files

| File | Responsibility |
|---|---|
| `OpenRA.Game/Graphics/StereoMath.cs` (new) | All stereo decisions as pure functions |
| `OpenRA.Test/OpenRA.Game/StereoMathTest.cs` (new) | Their tests |
| `OpenRA.Game/Settings.cs` | Five stereo settings |
| `OpenRA.Game/Renderer.cs` | Per-eye size, buffers, eye replay, scissors, compositing |
| `OpenRA.Game/Graphics/SpriteRenderer.cs` | Draw each batch once per eye |
| `OpenRA.Game/Graphics/PlatformInterfaces.cs`, `Sdl2GraphicsContext.cs`, `ThreadedGraphicsContext.cs` | `SetViewport` |
| `glsl/combined.vert` | The shift |
| `TerrainSpriteLayer.cs`, `TerrainRenderer.cs` | Ground slope flag for ts |
| `OpenRA.Platforms.Default/Sdl2PlatformWindow.cs` | Open on the chosen display |

---

### Task 1: Open on the requested display

**Files:** Modify `OpenRA.Platforms.Default/Sdl2PlatformWindow.cs` (window creation, near `SDL_CreateWindow`).

**Interfaces:** none.

The window manager can move a window that only goes full screen after creation. On MATE it landed on the primary display whatever `Graphics.VideoDisplay` said. A borderless window is not the fix: that always landed on the second display.

- [ ] **Step 1:** On Linux, when `windowMode == WindowMode.PseudoFullscreen`, add `SDL_WINDOW_FULLSCREEN_DESKTOP` to the flags passed to `SDL_CreateWindow`. Leave the later `SDL_SetWindowBordered` and `SDL_SetWindowFullscreen` calls alone.
- [ ] **Step 2:** Run `make DEPENDENCIES=system`, relink freetype, then `make check`, `make tests`, and `make test`, all with `DEPENDENCIES=system`. Expected: all pass.
- [ ] **Step 3 (owner, two displays):** Launch with `Graphics.VideoDisplay=0`, then `1`. Expected: it opens on that display each time, and menu buttons react exactly under the mouse.
- [ ] **Step 4:** Offer the PR: "Open fullscreen windows on the requested display".

### Task 2: Settings and stereo maths

No change in behaviour. This task fixes the names and numbers the rest relies on.

**Files:** Create `OpenRA.Game/Graphics/StereoMath.cs` and `OpenRA.Test/OpenRA.Game/StereoMathTest.cs`. Modify `GraphicSettings` in `OpenRA.Game/Settings.cs`.

**Interfaces, produced** (`public static class StereoMath`, namespace `OpenRA.Graphics`; `eye` is 0 for left and 1 for right):
- `const float MaxSeparation = 0.037f`
- `bool IsActive(bool enabled, Size window)`
- `Rectangle EyeRect(Rectangle rect, int eye, int eyeWidth)`: clamp horizontally to `[0, eyeWidth]`, then move right by `eye * eyeWidth`
- `float SignedHalfSeparation(int eye, float separation, bool swapEyes)`: separation clamped to `[0, MaxSeparation]`, halved, negative for the left eye, sign flipped by `swapEyes`
- `float EyeShift(float signedHalfSeparation, float convergence, float heightGain, float viewHeight, float row, float elevation)`
- Settings: `bool Stereo = false`, `float StereoSeparation = 0.01f`, `float StereoConvergence = 1f`, `float StereoHeightGain = 0.33f`, `bool StereoSwapEyes = false`, each with a `[Desc]`

- [ ] **Step 1: Write the failing tests** (float comparisons within `0.001`)

```csharp
Assert.That(StereoMath.IsActive(true, new Size(3840, 1080)), Is.True);
Assert.That(StereoMath.IsActive(false, new Size(3840, 1080)), Is.False);
Assert.That(StereoMath.IsActive(true, new Size(1920, 1200)), Is.False);
Assert.That(StereoMath.IsActive(true, new Size(2560, 1080)), Is.False); // 21:9 monitor

Assert.That(StereoMath.EyeRect(new Rectangle(100, 5, 200, 50), 0, 1920), Is.EqualTo(new Rectangle(100, 5, 200, 50)));
Assert.That(StereoMath.EyeRect(new Rectangle(100, 5, 200, 50), 1, 1920), Is.EqualTo(new Rectangle(2020, 5, 200, 50)));
Assert.That(StereoMath.EyeRect(new Rectangle(1900, 0, 100, 10), 0, 1920), Is.EqualTo(new Rectangle(1900, 0, 20, 10)));
Assert.That(StereoMath.EyeRect(new Rectangle(-30, 0, 100, 10), 1, 1920), Is.EqualTo(new Rectangle(1920, 0, 70, 10)));
Assert.That(StereoMath.EyeRect(new Rectangle(2000, 0, 100, 10), 0, 1920).Width, Is.Zero);

Assert.That(StereoMath.SignedHalfSeparation(0, 0.01f, false), Is.EqualTo(-0.005f));
Assert.That(StereoMath.SignedHalfSeparation(1, 0.01f, false), Is.EqualTo(0.005f));
Assert.That(StereoMath.SignedHalfSeparation(0, 0.01f, true), Is.EqualTo(0.005f));
Assert.That(StereoMath.SignedHalfSeparation(1, 0.5f, false), Is.EqualTo(0.0185f)); // comfort ceiling
Assert.That(StereoMath.SignedHalfSeparation(1, -1f, false), Is.Zero);

Assert.That(StereoMath.EyeShift(0.005f, 1f, 0f, 720, 0, 0), Is.EqualTo(3.6f));      // top recedes
Assert.That(StereoMath.EyeShift(0.005f, 1f, 0f, 720, 720, 0), Is.Zero);             // bottom at the screen
Assert.That(StereoMath.EyeShift(-0.005f, 1f, 0f, 720, 0, 0), Is.EqualTo(-3.6f));
Assert.That(StereoMath.EyeShift(0.005f, 1f, 0.33f, 720, 0, 100), Is.EqualTo(3.435f)); // height comes forward
```

- [ ] **Step 2:** Run `dotnet build OpenRA.Test/OpenRA.Test.csproj -c Debug` and expect a compile error for `StereoMath`.
- [ ] **Step 3:** Implement. `IsActive` is `enabled && window.Width >= 3 * window.Height`. `EyeShift` is `signedHalfSeparation * (convergence * viewHeight - row - heightGain * elevation)`.
- [ ] **Step 4:** Run `make tests DEPENDENCIES=system`. Expected: all pass, including the new ones.
- [ ] **Step 5:** Run `make check` and `make test`, then offer the PR: "Add stereo settings and maths".

### Task 3: A flat side-by-side frame

Both eyes show the same complete game, with no depth yet. This is the largest task and the one that gives a clean interface.

**Files:** Modify `Renderer.cs`, `SpriteRenderer.cs`, `PlatformInterfaces.cs`, `Sdl2GraphicsContext.cs`, `ThreadedGraphicsContext.cs`.

**Interfaces:**
- Consumes: `StereoMath.IsActive`, `StereoMath.EyeRect`.
- Produces: `IGraphicsContext.SetViewport(int x, int y, int width, int height)` in physical pixels of the bound buffer; on `Renderer`: `public bool StereoActive { get; }`, `internal int EyeCount(SpriteRenderer r)`, `internal void BeginEye(SpriteRenderer r, IShader shader, int eye)`, `internal void EndEyes(IShader shader)`.

- [ ] **Step 1: Per-eye size.** Set `StereoActive` once in the `Renderer` constructor, after the window exists, from `IsActive(graphicSettings.Stereo, Window.NativeWindowSize)`. If the setting is on but inactive, write one line to the `graphics` log. When active, `Resolution` and `NativeResolution` return half the window width. The buffers and `EndFrame` keep using `Window.SurfaceSize`, which stays full width.
- [ ] **Step 2: `SetViewport`.** `glViewport` in `Sdl2GraphicsContext`; in `ThreadedGraphicsContext` follow the `EnableScissor` pattern.
- [ ] **Step 3: Draw per eye.** In `SpriteRenderer.Flush` and `DrawVertexBuffer`, loop over `renderer.EyeCount(this)` around the draw calls only. Vertices upload once, and `batches` still counts once. `EyeCount` returns 2 only when stereo is active, the frame is not compositing (Step 5), and the renderer matches the pass: `WorldSpriteRenderer` in the world pass, `SpriteRenderer` in the UI pass. `BeginEye` calls `SetViewport` with the bound buffer's full size, moved right by the eye's origin: `eye * surfaceWidth / 2` for the screen buffer, `eye * eyeStride` for the world buffer. `EndEyes` restores the full viewport and disables the scissor, so post-process passes still cover both eyes.
- [ ] **Step 4: Scissors.** In stereo, `Renderer.EnableScissor` and `DisableScissor` flush and update `scissorState` but do not touch the context. `BeginEye` applies `EyeRect(current scissor, or the whole eye if none, eye, eyeWidth)`. For the UI, pass effective (unscaled) coordinates to `Context.EnableScissor`, which applies the UI scale itself. For the world, convert to buffer pixels first. This keeps the map-bounds scissor in both eyes, which the spike lost.
- [ ] **Step 5: World buffer and compositing.** The buffer holds two eyes side by side. Each eye uses `viewport + 1` pixels for the existing fractional scroll, so `eyeStride = viewport width / WorldDownscaleFactor + 1`. Allocate `2 * (maximum viewport width + 1)` before rounding to a power of two, and make the downscale loop compare against half the buffer width. Keep one world sprite per eye. `BeginUI` draws each into its half of the screen buffer with that half scissored. A private `compositing` flag is set around the world draw in `BeginUI` and the screen draw in `EndFrame`, so neither is repeated per eye. Work out `renderScale` from the eye width, not the window width.
- [ ] **Step 6: Capture.**

```bash
docs/superpowers/tools/capture_frame.sh /tmp/flat.png ts "<REPLAY>" 25 Graphics.Stereo=True Graphics.DisableHardwareCursors=True
magick /tmp/flat.png -crop 1920x1080+0+0 +repage /tmp/l.png
magick /tmp/flat.png -crop 1920x1080+1920+0 +repage /tmp/r.png
magick compare -metric AE /tmp/l.png /tmp/r.png null:
```

Expected: `0` differing pixels. Look at `/tmp/l.png`: a complete game with options at top left, the whole timer at top centre, and the radar at top right.

- [ ] **Step 7:** Repeat Step 6 with `Graphics.UIScale=1.25`. Expected: `0` again, with a larger interface.
- [ ] **Step 8:** Capture without `Graphics.Stereo=True`. Expected: the ordinary 3840-wide game, as on `bleed`. Repeat Step 6 with `ra`.
- [ ] **Step 9:** Run all checks, then offer the PR: "Draw the game side by side for both eyes".

### Task 4: Depth

**Files:** Modify `glsl/combined.vert`, `Renderer.cs`.

**Interfaces:**
- Consumes: `BeginEye`, `EndEyes`, `SignedHalfSeparation`.
- Produces: uniforms `vec3 StereoEye` (x: constant offset in world pixels, y: signed half separation, z: `convergence * viewport height`) and `float StereoHeightGain`. All are zero outside the stereo world pass.

- [ ] **Step 1:** After the existing `gl_Position` line:

```glsl
// Mirrors StereoMath.EyeShift. Depth is the ground row (z), elevation is z - y.
float stereoZ = aVertexPosition.z;
float stereoRow = stereoZ - Scroll.y;
float stereoElevation = stereoZ - aVertexPosition.y;
gl_Position.x += (StereoEye.x + StereoEye.y * (StereoEye.z - stereoRow - StereoHeightGain * stereoElevation)) * p1.x;
```

- [ ] **Step 2:** `BeginEye` sets both uniforms for the world renderer only, reading the settings each frame. `EndEyes` zeroes them.
- [ ] **Step 3:** Capture ts with `Graphics.Stereo=True Graphics.StereoSeparation=0.02 Graphics.StereoHeightGain=0`, then run `python3 docs/superpowers/tools/stereo_disparity.py /tmp/f.png 0.02`. Expected: the median falls from about 20 at the top to about 0 at the bottom, **in visible 3 px steps**. Task 5 removes those.
- [ ] **Step 4:** Check that the interface has no separation: crop the radar panel from both halves and compare. Expected: its frame matches exactly.
- [ ] **Step 5:** Run all checks, then offer the PR: "Shift the world per eye by depth".

### Task 5: Draw the world at output resolution

Phase 0 showed 3 px terraces at art resolution. A fixed 2x removed them, but far zoom fell to 37 to 50 FPS. This uses the smallest whole-number scale that reaches output resolution, so far zoom stays at 1x.

**Files:** Modify `StereoMath.cs`, `StereoMathTest.cs`, `Renderer.cs`, `SpriteRenderer.cs` (`SetViewportParams`).

**Interfaces, produced:**
- `int StereoMath.WorldScale(int viewportHeight, int outputHeight)`
- `Size StereoMath.WorldBufferSize(Size maxViewport, Size eye)`: the smallest size that holds both eyes at any zoom, before rounding to a power of two
- `SpriteRenderer.SetViewportParams(Size sheetSize, int downscale, float depthMargin, int2 scroll, int upscale = 1)`

- [ ] **Step 1: Write the failing tests**

```csharp
Assert.That(StereoMath.WorldScale(720, 1080), Is.EqualTo(2));   // default zoom
Assert.That(StereoMath.WorldScale(360, 1080), Is.EqualTo(3));   // closest zoom
Assert.That(StereoMath.WorldScale(1080, 1080), Is.EqualTo(1));
Assert.That(StereoMath.WorldScale(1079, 1080), Is.EqualTo(2));
Assert.That(StereoMath.WorldScale(1440, 1080), Is.EqualTo(1));  // far zoom

// Every zoom must fit, including the extra pixel per eye
var eye = new Size(1920, 1080);
var max = new Size(2560, 1440);
var buffer = StereoMath.WorldBufferSize(max, eye);
for (var h = 240; h <= max.Height; h++)
{
	var w = h * 16 / 9;
	var k = StereoMath.WorldScale(h, eye.Height);
	Assert.That(2 * (w + 1) * k, Is.LessThanOrEqualTo(buffer.Width));
	Assert.That((h + 1) * k, Is.LessThanOrEqualTo(buffer.Height));
}

// No larger than 8192x4096 once rounded up
Assert.That(buffer.Width, Is.LessThanOrEqualTo(8192));
Assert.That(buffer.Height, Is.LessThanOrEqualTo(4096));
```

- [ ] **Step 2:** Run and see them fail to compile, then implement. `WorldScale` is `max(1, ceil(output / viewport))`. While the viewport is smaller than the output, `viewport * scale` stays under twice the output, which gives the bound for `WorldBufferSize`.
- [ ] **Step 3: Use the scale.** Only in stereo. Buffer pixels per world pixel become `upscale / downscale`, which affects the sprite rectangles, `eyeStride`, the world scissor, and `fractionalOffset`. In `SetViewportParams`, `p1.x` and `p1.y` are multiplied by `upscale`. The depth scale must not change with it: use `2 / (downscale * (sheetSize.Height / (float)upscale + depthMargin))`. Compute `upscale` in `BeginWorld` from the current viewport height, and refresh the shader when it changes.
- [ ] **Step 4: Round the eyes apart.** Set `StereoEye.x` to `0.5 / upscale` for the right eye and 0 for the left, so that the two eyes do not step at the same rows.
- [ ] **Step 5:** Repeat Task 4, Step 3. Expected: values change by 1 px at a time and stay within about 2 px of `expect` on flat ground. Raised ground differs by design.
- [ ] **Step 6:** Capture with `Debug.PerfText=True` and read `WFB Size`. Expected: no larger than `8192 x 4096` (the spike used `16384 x 4096`).
- [ ] **Step 7:** Run all checks, then offer the PR: "Draw the stereo world at output resolution".

### Task 6: Close the cracks in ts ground

Every ts ground tile is stored with one fixed depth (`ZRamp: 0`), so neighbours shift apart and leave diagonal cracks. Slope the shift, and only the shift, across each tile. The depth test must not change.

**Files:** Modify `glsl/combined.vert`, `SpriteRenderer.cs`, `TerrainSpriteLayer.cs`, `OpenRA.Mods.Common/Traits/World/TerrainRenderer.cs`.

**Interfaces, produced:** `float StereoGround` uniform (tile height, or 0); `DrawVertexBuffer(..., BlendMode blendMode, float stereoGround = 0f)`; `public float StereoGround` on `TerrainSpriteLayer`.

- [ ] **Step 1:** In the shader, vertices 0 and 1 are the top edge of each quad:

```glsl
float stereoZ = aVertexPosition.z - ((gl_VertexID & 3) < 2 ? StereoGround : 0.0);
```

- [ ] **Step 2:** `TerrainRenderer` sets its layer's `StereoGround` to `wr.TileSize.Height` when `map.Grid.Type == MapGridType.RectangularIsometric`. Shroud, resource, and smudge layers leave it at 0. Reset the uniform to 0 after the draw.
- [ ] **Step 3:** Capture ts at separation 0.02 before and after, and view the same patch of open ground at 200%. Expected: dotted diagonal lines before, none after.
- [ ] **Step 4:** Capture `ra`. Expected: no change, because its ground tiles already slope.
- [ ] **Step 5:** Run all checks, then offer the PR: "Close cracks between ts ground tiles in stereo".

### Task 7: Judge it on the glasses (owner, on the laptop)

Put the glasses in 3D mode before launching. Record results in a new `docs/superpowers/specs/` file.

- [ ] **Step 1:** Launch a replay with `Graphics.Stereo=True Graphics.VideoDisplay=1`. Expected: one clean sidebar, timer, and radar, seen by both eyes.
- [ ] **Step 2:** Scroll to every map edge, zoomed in and out. Expected: nothing shows in one eye only.
- [ ] **Step 3:** Zoom slowly through the whole range. Expected: no jump, flash, or change in depth.
- [ ] **Step 4:** Read the FPS at far zoom with `Debug.PerfText=True`. Expected: close to 60. Phase 0 had 37 to 50.
- [ ] **Step 5:** Look at the ts shroud edge, which Phase 0 did not check: pick a player in the replay's shroud list.
- [ ] **Step 6:** Compare separations `0.01` and `0.02` again, now that the interface is clean.
- [ ] **Step 7:** Watch for ten timed minutes and note any strain.
- [ ] **Step 8:** Launch on the laptop panel with `Graphics.Stereo=True Graphics.VideoDisplay=0`. Expected: the normal game. In Settings, scroll a list and check that it clips properly.

**Phase 1 passes when** a replay is watchable for ten minutes with a clean interface. Then detail Phase 2 (mouse and cursor), which makes it playable.
