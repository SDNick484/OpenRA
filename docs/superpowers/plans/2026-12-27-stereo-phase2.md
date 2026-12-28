# Stereo Phase 2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Subagents see the upstream `AGENTS.md` and refuse, so do the work in the main session or state the owner's authorisation in the brief.

**Goal:** A playable stereo skirmish: the mouse points at what it appears to point at, and the cursor is seen by both eyes at the depth of the ground under it.

**Architecture:** The window is two eyes wide, but the game is laid out for one. Mouse positions are halved in X on their way from the platform to the game, in one wrapper around the input handler. Stereo forces the software cursor, which the interface pass already draws once per eye. The cursor then gets a small opposite shift per eye, through a new renderer call that Phase 3 will reuse for selection boxes. All numbers come from `StereoMath`, with unit tests.

**Tech Stack:** C# on .NET 10, OpenGL through SDL2, GLSL in `glsl/`, NUnit.

**Spec:** `docs/superpowers/specs/2026-12-25-stereo-sbs-feasibility.md` (section 5), corrected by `docs/superpowers/specs/2026-12-26-phase0-results.md` and `docs/superpowers/specs/2026-12-27-phase1-results.md`. Where they disagree, the later file wins. Outline: Phase 2 in `2026-12-25-stereo-sbs.md`.

## Global Constraints

- Fork only: `SDNick484/OpenRA`, default branch `bleed`. Never push to, or open issues or PRs on, `OpenRA/OpenRA`. Pass `-R SDNick484/OpenRA` to every `gh pr` command.
- One task is one branch from `bleed` and one PR, merged by the owner. Commit and push only when the owner asks.
- `make check`, `make tests`, and `make test` pass before each PR. Use `DEPENDENCIES=system` on all of them on Gentoo.
- On multilib Gentoo, every such build links the 32-bit freetype. After each build run `ln -sfn /usr/lib64/libfreetype.so.6 bin/freetype6.so`.
- With `Stereo` off, or on a window that is not wide enough, input and the cursor are unchanged.
- Per-eye image 1920x1080, window 3840x1080, left half to the left eye.
- Defaults: separation `0.01`, convergence `1.0`, height gain `0.33`. Separation is limited to 0 to `0.037`.
- The interface stays at zero separation. Only the cursor leaves screen depth, and only over the world.
- Picking is unchanged: `Viewport.ViewToWorld` keeps using the unshifted mouse position.
- Never commit game content or replays. No names, LAN addresses, or hostnames in tracked files.

## Changes from the outline

1. **The mouse is mapped in `OpenRA.Game`, not in `Sdl2Input.cs`.** The platform code does not know whether stereo is active. `Renderer.EndFrame` is the single place that hands the input handler to the platform, so a wrapper there covers every event.
2. **The cursor takes the depth of the ground at its screen row, not of the hovered actor.** At separation `0.01` a 100 px tall building differs from the ground behind it by about 1 px in total, and at the `0.037` limit by under 4 px. The hovered-actor rule is left out until Task 4 says the cursor reads as behind a wall.

## Out of scope

- **Phase 3:** selection boxes, health bars, and target lines at unit depth.
- **Phase 4:** hotkeys and a settings panel.
- Tooltips and anything else attached to the mouse stay at screen depth.
- Relative mouse mode. Only if Task 4 finds the halved horizontal speed unacceptable.
- Terrain height under the cursor. Four ts levels change the cursor's depth by about 0.6 px in total at `0.01`.

## Review Focus

1. **Stereo on, window not wide** (laptop panel): the hardware cursor and full mouse speed, as before. Pinned in Task 1 (`EndFrame` wraps only when `StereoActive`), Task 2 (same condition), and Task 4, Step 7.
2. **The mouse at the far right of the window** must reach the right edge of the eye, so that edge scrolling and the sidebar work. Pinned in Task 1 tests (`3839` maps to `1919`).
3. **Slow mouse movement** must not be rounded to nothing. Pinned in Task 1 tests (a delta of 1 stays 1).
4. **The scroll wheel** must not be changed by the mapping. Pinned in Task 1 tests.
5. **The cursor at the left or right edge of an eye** must be cut off there and never show in the other eye. Covered by the existing per-eye scissor; checked in Task 4, Step 3.
6. **A cursor shift left on by mistake** must not move the interface in the next frame. Pinned in Task 3, Step 4 (`BeginUI` resets it).

## Checking without glasses

`docs/superpowers/tools/capture_frame.sh` saves one frame from a virtual 3840x1080 screen. Nothing moves the mouse there (`xdotool` is not installed), so the cursor is expected at the top left of each eye. That is enough to see that it is drawn in both halves. Everything about pointing and depth is an owner check in Task 4.

## Files

| File | Responsibility |
|---|---|
| `OpenRA.Game/Graphics/StereoMath.cs` | `MouseToEye`, `DeltaToEye`, `EyeSign`, `CursorDepth`, `Ease` |
| `OpenRA.Test/OpenRA.Game/StereoMathTest.cs` | Their tests |
| `OpenRA.Game/Input/StereoInputHandler.cs` (new) | Wraps an `IInputHandler` and maps mouse events to one eye |
| `OpenRA.Test/OpenRA.Game/StereoInputHandlerTest.cs` (new) | Its test |
| `OpenRA.Game/Renderer.cs` | Wrap the handler in `EndFrame`; `SetScreenDepth` |
| `OpenRA.Game/Graphics/CursorManager.cs` | Software cursor in stereo; cursor depth |
| `OpenRA.Game/Widgets/Widget.cs` | `IWorldSurface` marker interface |
| `WorldInteractionControllerWidget.cs`, `ViewportControllerWidget.cs`, `EditorViewportControllerWidget.cs` (in `OpenRA.Mods.Common/Widgets/`) | Carry the marker |

---

### Task 1: Map the mouse to one eye

**Status, 2026-12-27:** done on branch `stereo-mouse-map`. All checks pass on the laptop with system libraries (525 unit tests). Two small additions: scroll events keep their delta as an explicit case, and a second test covers keys, text, and modifiers. Task 3 needs this merged into `bleed` first, because it edits the same files.

**Files:**
- Modify: `OpenRA.Game/Graphics/StereoMath.cs`, `OpenRA.Game/Renderer.cs` (`EndFrame`)
- Create: `OpenRA.Game/Input/StereoInputHandler.cs`
- Test: `OpenRA.Test/OpenRA.Game/StereoMathTest.cs`, `OpenRA.Test/OpenRA.Game/StereoInputHandlerTest.cs` (new)

**Interfaces:**
- Produces: `StereoMath.MouseToEye(int2 window) -> int2`, `StereoMath.DeltaToEye(int2 delta) -> int2`, `sealed class StereoInputHandler(IInputHandler inner) : IInputHandler` in namespace `OpenRA`.

- [ ] **Step 1: Write the failing tests**

```csharp
[TestCase(TestName = "A mouse position in the window maps to one eye by halving X")]
public void MouseToEye()
{
	Assert.That(StereoMath.MouseToEye(new int2(0, 500)), Is.EqualTo(new int2(0, 500)));
	Assert.That(StereoMath.MouseToEye(new int2(1920, 10)), Is.EqualTo(new int2(960, 10)));
	Assert.That(StereoMath.MouseToEye(new int2(1921, 10)), Is.EqualTo(new int2(960, 10)));
	Assert.That(StereoMath.MouseToEye(new int2(3839, 1079)), Is.EqualTo(new int2(1919, 1079)));
}

[TestCase(TestName = "A mouse movement is halved in X, but a small one is never lost")]
public void DeltaToEye()
{
	Assert.That(StereoMath.DeltaToEye(new int2(0, 7)), Is.EqualTo(new int2(0, 7)));
	Assert.That(StereoMath.DeltaToEye(new int2(1, 0)), Is.EqualTo(new int2(1, 0)));
	Assert.That(StereoMath.DeltaToEye(new int2(-1, 0)), Is.EqualTo(new int2(-1, 0)));
	Assert.That(StereoMath.DeltaToEye(new int2(2, 0)), Is.EqualTo(new int2(1, 0)));
	Assert.That(StereoMath.DeltaToEye(new int2(3, -4)), Is.EqualTo(new int2(2, -4)));
	Assert.That(StereoMath.DeltaToEye(new int2(-3, 0)), Is.EqualTo(new int2(-2, 0)));
}
```

In `StereoInputHandlerTest.cs`, with a private `IInputHandler` that records the last `MouseInput`:

```csharp
[TestCase(TestName = "Mouse events are mapped to one eye, and the scroll wheel is passed on unchanged")]
public void MapsMouseInput()
{
	var inner = new RecordingInputHandler();
	var handler = new StereoInputHandler(inner);

	handler.OnMouseInput(new MouseInput(MouseInputEvent.Move, MouseButton.Left, new int2(3000, 200), new int2(4, 2), Modifiers.Shift, 0));
	Assert.That(inner.Last, Is.EqualTo(new MouseInput(MouseInputEvent.Move, MouseButton.Left, new int2(1500, 200), new int2(2, 2), Modifiers.Shift, 0)));

	handler.OnMouseInput(new MouseInput(MouseInputEvent.Scroll, MouseButton.None, new int2(3000, 200), new int2(0, -1), Modifiers.None, 0));
	Assert.That(inner.Last.Location, Is.EqualTo(new int2(1500, 200)));
	Assert.That(inner.Last.Delta, Is.EqualTo(new int2(0, -1)));
}
```

- [ ] **Step 2:** Run `dotnet build OpenRA.Test/OpenRA.Test.csproj -c Debug` and expect compile errors for the three new names.
- [ ] **Step 3:** Implement. `MouseToEye` is `(x / 2, y)`. `DeltaToEye` is `((dx + Math.Sign(dx)) / 2, dy)`. `StereoInputHandler` passes `ModifierKeys`, `OnKeyInput`, and `OnTextInput` straight to `inner`, and maps `Location` and `Delta` in `OnMouseInput`.
- [ ] **Step 4:** In `Renderer.EndFrame`, change `Window.PumpInput(inputHandler)` to pass `new StereoInputHandler(inputHandler)` when `StereoActive`. This is the only caller of `Window.PumpInput` that carries real input; confirm with `grep -rn 'PumpInput' OpenRA.Game`.
- [ ] **Step 5:** Run `make tests DEPENDENCIES=system`. Expected: all pass, including the three new ones.
- [ ] **Step 6:** Run `make check` and `make test`, then offer the PR: "Map the mouse to one eye in stereo".

There is no glasses check for this task alone: the hardware cursor is still drawn at the window position, so pointing only makes sense after Task 2.

### Task 2: Software cursor in stereo

**Files:**
- Modify: `OpenRA.Game/Graphics/CursorManager.cs:46`

**Interfaces:**
- Consumes: `Renderer.StereoActive`.

- [ ] **Step 1:** In the `CursorManager` constructor, set `hardwareCursorsDisabled` to `graphicSettings.DisableHardwareCursors || (Game.Renderer != null && Game.Renderer.StereoActive)`. Nothing else changes: with no hardware cursors, `Update` hides the system cursor and `Render` draws the sprite through `RgbaSpriteRenderer`, which the interface pass already draws once per eye.
- [ ] **Step 2:** Build, relink freetype, and capture:

```bash
docs/superpowers/tools/capture_frame.sh /tmp/c.png ts "$HOME/.config/openra/Replays/ts/{DEV_VERSION}/ts-2026-12-27T184632Z.orarep" 25 Graphics.Stereo=True
magick /tmp/c.png -crop 48x48+0+0 +repage /tmp/cl.png
magick /tmp/c.png -crop 48x48+1920+0 +repage /tmp/cr.png
magick compare -metric AE /tmp/cl.png /tmp/cr.png null:
```

Expected: `0`, and `/tmp/cl.png` shows the cursor. If neither crop shows a cursor, the virtual screen sent no mouse position; say so in the PR and leave the check to Step 3.

- [ ] **Step 3 (owner, glasses):** Launch `./launch-game.sh Game.Mod=ts Graphics.Stereo=True Graphics.VideoDisplay=1`. Expected: one cursor, seen by both eyes, and main menu buttons light up exactly under it. It crosses the eye at half the usual horizontal speed.
- [ ] **Step 4:** Run all checks, then offer the PR: "Use the software cursor in stereo".

### Task 3: Cursor at the depth of the ground

**Files:**
- Modify: `OpenRA.Game/Graphics/StereoMath.cs`, `OpenRA.Game/Renderer.cs`, `OpenRA.Game/Graphics/CursorManager.cs`, `OpenRA.Game/Widgets/Widget.cs`, and the three widget files listed under Files
- Test: `OpenRA.Test/OpenRA.Game/StereoMathTest.cs`

**Interfaces:**
- Produces:
  - `StereoMath.EyeSign(int eye, bool swapEyes) -> int`: `-1` or `1`.
  - `StereoMath.CursorDepth(float separation, float convergence, float eyeHeight, float cursorY) -> float`: half the separation, in interface pixels, of flat ground at that screen row. Positive is behind the screen.
  - `StereoMath.Ease(float current, float target, float elapsedMs) -> float`, with `public const float EaseMs = 50f`.
  - `Renderer.SetScreenDepth(float pixels)`: half the separation given to what the interface pass draws next. `0` is screen depth. Phase 3 uses this for annotations.
  - `public interface IWorldSurface` in `OpenRA.Widgets`: marks a widget through which the mouse points at the world.

- [ ] **Step 1: Write the failing tests** (float comparisons within `Tolerance`)

```csharp
[TestCase(TestName = "The left eye is shifted left and the right eye right, or the reverse when swapped")]
public void EyeSign()
{
	Assert.That(StereoMath.EyeSign(0, false), Is.EqualTo(-1));
	Assert.That(StereoMath.EyeSign(1, false), Is.EqualTo(1));
	Assert.That(StereoMath.EyeSign(0, true), Is.EqualTo(1));
	Assert.That(StereoMath.EyeSign(1, true), Is.EqualTo(-1));
}

[TestCase(TestName = "The cursor has the depth of flat ground at its screen row")]
public void CursorDepth()
{
	Assert.That(StereoMath.CursorDepth(0.01f, 1f, 1080, 0), Is.EqualTo(5.4f).Within(Tolerance));
	Assert.That(StereoMath.CursorDepth(0.01f, 1f, 1080, 540), Is.EqualTo(2.7f).Within(Tolerance));
	Assert.That(StereoMath.CursorDepth(0.01f, 1f, 1080, 1080), Is.EqualTo(0f).Within(Tolerance));
	Assert.That(StereoMath.CursorDepth(0.02f, 0.5f, 1080, 1080), Is.EqualTo(-5.4f).Within(Tolerance));

	// The separation is limited like the world's
	Assert.That(StereoMath.CursorDepth(1f, 1f, 1080, 0), Is.EqualTo(19.98f).Within(Tolerance));
}

[TestCase(TestName = "The cursor depth matches the world shift at any zoom")]
public void CursorDepthMatchesWorld()
{
	// A view of 540 world pixels on a 1080 pixel eye is a zoom of 2: screen row 300 is world row 150
	var half = StereoMath.SignedHalfSeparation(1, 0.02f, false);
	var world = StereoMath.EyeShift(half, 1f, 0.33f, 540, 150, 0) * 2;
	Assert.That(StereoMath.CursorDepth(0.02f, 1f, 1080, 300), Is.EqualTo(world).Within(Tolerance));
}

[TestCase(TestName = "A depth eases toward its target and arrives")]
public void Ease()
{
	Assert.That(StereoMath.Ease(0f, 10f, 0f), Is.EqualTo(0f).Within(Tolerance));
	Assert.That(StereoMath.Ease(0f, 10f, 50f), Is.EqualTo(6.321f).Within(Tolerance));
	Assert.That(StereoMath.Ease(0f, 10f, 150f), Is.EqualTo(9.502f).Within(Tolerance));
	Assert.That(StereoMath.Ease(0f, 10f, 100000f), Is.EqualTo(10f).Within(Tolerance));
	Assert.That(StereoMath.Ease(4f, 4f, 16f), Is.EqualTo(4f).Within(Tolerance));
	Assert.That(StereoMath.Ease(0f, 10f, -5f), Is.EqualTo(0f).Within(Tolerance));
}
```

- [ ] **Step 2:** Run and see them fail to compile, then implement. `CursorDepth` is `Clamp(separation, 0, MaxSeparation) / 2 * (convergence * eyeHeight - cursorY)`. Zoom drops out because a world shift in view pixels, times the zoom, is the same expression in screen pixels. `Ease` is `target + (current - target) * exp(-max(elapsedMs, 0) / EaseMs)`, which covers 95% of a change in 150 ms.
- [ ] **Step 3:** Run `make tests DEPENDENCIES=system`. Expected: all pass.
- [ ] **Step 4: `SetScreenDepth`.** A private `float screenDepth` in `Renderer`. `SetScreenDepth` returns at once without stereo or when the value is unchanged; otherwise it calls `Flush()` and then stores the value. `BeginUI` sets the field to 0. `BeginScreenEye` and `EndScreenEyes` gain the `IShader` parameter that `BeginEye` and `EndEyes` already have: the first sets `StereoEye` to `(EyeSign(eye, graphicSettings.StereoSwapEyes) * screenDepth, 0, 0)`, and the second sets it to zero. The shader needs no change: `StereoEye.x` is already a plain X offset in the renderer's own pixels.
- [ ] **Step 5: `IWorldSurface`.** Declare the empty interface in `Widget.cs` and add it to `WorldInteractionControllerWidget`, `ViewportControllerWidget`, and `EditorViewportControllerWidget`.
- [ ] **Step 6: Draw the cursor at depth.** In `CursorManager.Render`, before the `DrawSprite` call: the target is `CursorDepth(StereoSeparation, StereoConvergence, renderer.Resolution.Height, mousePos.Y)` when `Ui.MouseOverWidget is IWorldSurface`, else 0. Keep the eased value and the `Game.RunTime` of the last call in two fields, and ease by the time between calls. Call `renderer.SetScreenDepth(eased)`, draw, then `renderer.SetScreenDepth(0)`.
- [ ] **Step 7:** Capture as in Task 2, Step 2. Expected: still `0`. With no mouse movement nothing is hovered, so the cursor is at screen depth and both halves match. This shows the interface did not move.
- [ ] **Step 8:** Run all checks, then offer the PR: "Draw the stereo cursor at the depth of the ground".

**Not verified by reading:** which widget `Ui.MouseOverWidget` holds while the mouse is over open ground. If Task 4, Step 4 shows the cursor staying at screen depth over the world, log the type of `Ui.MouseOverWidget` once a second, and mark that class too.

### Task 4: Judge it on the glasses (owner, on the laptop)

Put the glasses in 3D mode before launching. Record results in a new `docs/superpowers/specs/` file.

- [ ] **Step 1:** Launch `./launch-game.sh Game.Mod=ts Graphics.Stereo=True Graphics.VideoDisplay=1 Game.LockMouseWindow=True` and start a skirmish from the menus with the glasses on. Expected: every menu, list, and button works under the cursor.
- [ ] **Step 2:** In Settings, scroll the Hotkeys list. Expected: rows are cut off cleanly at the list edges in both eyes. This is the Phase 1 Review Focus item that could not be checked without a mouse.
- [ ] **Step 3:** Move the cursor off each edge of the view. Expected: it is cut off at the edge in both eyes and never shows up in the other half. Edge scrolling works on all four sides.
- [ ] **Step 4:** Move the cursor slowly from the bottom of the world to the top. Expected: it sinks back with the ground and stays on it, with no double image. Move it onto the sidebar and back. Expected: it comes to screen depth and returns within a moment, without a visible jump.
- [ ] **Step 5:** Select units, order moves, and place a building. Expected: what is clicked is what the cursor appears to touch, at the top of the view as well as the bottom.
- [ ] **Step 6:** Judge the horizontal mouse speed. It is half the vertical speed. Record whether that is acceptable for a full game. If not, the next task is relative mouse mode.
- [ ] **Step 7:** Launch on the laptop panel with `Graphics.Stereo=True Graphics.VideoDisplay=0`. Expected: the normal hardware cursor at normal speed.
- [ ] **Step 8:** Play for ten timed minutes and note any strain, and whether the cursor ever reads as behind a building it points at.

**Phase 2 passes when** a skirmish is playable for ten minutes. Then detail Phase 3 (overlays at world depth), which reuses `Renderer.SetScreenDepth`.

---

## Self-review notes

- **Spec coverage:** section 5 of the spec asks for the hardware cursor off (Task 2), one mouse mapping (Task 1), the cursor at depth with easing and screen depth over chrome (Task 3), and unchanged picking (no task; a Global Constraint, checked in Task 4, Step 5). The hovered-actor depth is deferred, as explained under Changes from the outline.
- **Not run:** every code statement here comes from reading `bleed` at `2b4dac1752`. `Game.LockMouseWindow` exists in `Settings.cs`; its effect across two displays was not tried.
- **Unverified:** the widget under the mouse over open ground (Task 3), and whether the virtual screen shows a cursor at all (Task 2, Step 2).
