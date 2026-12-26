# Side-by-side stereo for OpenRA on XR glasses: feasibility report

Date: 2026-12-25. Code read at `bleed` commit `858393b` (2026-11-22). Fork-only work: nothing here is intended for upstream.

## Verdict

**Feasible, and Tiberian Sun is the right first target.** The renderer already carries a usable depth value on every world vertex in every mod, so a second eye is a vertex-shader shift, not a new renderer. The cheapest proof is about 110 lines of throwaway code, already written as a patch, and can be judged on the glasses in an evening.

**How good it can look:** a shallow but real diorama. The ground recedes continuously from the bottom of the view to the top, raised terrain and aircraft come forward, and units and buildings stand at the depth of their feet with correct overlap in each eye. Expect the depth of a 3DS game at a middle slider setting, not a tabletop at arm's length. The limit is physical: the comfortable range on these glasses is about 40 pixels of total separation (see Comfort).

**What it costs:**

- Phase 0 is three files and about 110 lines, look-only.
- A playable build is engine work in roughly ten files, in six to eight small PRs. Most of the effort is the interface, cursor, and selection overlays, not the world.
- Runtime cost is double the world draw calls with no extra scene preparation on the CPU.
- It cannot be a mod, and upstream will not take it, so it is a fork to keep rebased. The files involved changed zero to five times each in the last twelve months.

## Corrections to the first-read findings

| First-read finding | What the code says |
|---|---|
| Branch is `main`; latest tag `release-20250330` | Branch is `bleed`. Newest tags are playtests, latest `playtest-20261026`. The engine now targets .NET 10 (`Directory.Build.props:21`). |
| One shader pair draws nearly everything | Confirmed. World and interface use two separate instances of the same shader (`Renderer.cs:106`), so a uniform set on the world instance cannot leak into the interface. |
| Voxels have their own shaders | True, but only for drawing each voxel into an offscreen sheet before the frame. In the world pass a voxel is a flat sprite (`ModelRenderable.cs:178`). |
| `EnableDepthBuffer` is ts-only | Confirmed (`mods/ts/mod.yaml:107`). Setting it elsewhere changes nothing, see Flat mods. |
| `depthMargin` 0 turns per-pixel depth off | Confirmed (`SpriteRenderer.cs:284-291`). The vertex depth is still supplied; only the projection zeroes it. |
| Sort key is `Pos.Y + Pos.Z + ZOffset` | Confirmed (`WorldRenderer.cs:25`). A renderable's `ZOffset` is sort-only and never reaches the vertex (`SpriteRenderable.cs:92-96`). |
| Post-processing means the world is rendered to a texture | Confirmed. The world goes to `worldBuffer`, is drawn into `screenBuffer` as one sprite, then the interface is drawn over it (`Renderer.BeginWorld`, `BeginUI`, `EndFrame`). |

## 1. What depth means in this renderer

`WorldRenderer.Screen3DPosition` (`WorldRenderer.cs:415`) turns a world position into screen pixels:

- `x = TileSize.Width * pos.X / TileScale`
- `y = TileSize.Height * (pos.Y - pos.Z) / TileScale`
- `z = TileSize.Height * pos.Y / TileScale`

So **depth is the screen row of the point's footprint on a flat ground**. Height moves a point up the screen and leaves depth alone. Two useful consequences:

- `z - y` is the point's elevation in pixels, available per vertex with no extra data.
- A flat ground has depth equal to screen row, so depth is continuous and monotonic from the top of the view (far) to the bottom (near).

How it reaches the shader:

- `SpriteRenderable.ScreenPosition` adds the sprite's pixel offset and subtracts half its size, including a Z size (`SpriteRenderable.cs:92`).
- A sprite's Z size is `height * ZRamp` (`Sprite.cs:28-38`). `Util.FastCreateQuad` gives the bottom two vertices `z + size.Z` (`Util.cs:57-59`).
- `ZRamp: 0` is an upright cutout at one depth. `ZRamp: 1` lies on the ground, with depth following screen row.
- Sequence `Offset` has a Z component that moves the whole quad in depth (`DefaultSpriteSequence.cs:489`).
- `combined.vert` computes `gl_Position = (aVertexPosition - Scroll) * p1 + p2`. With a depth margin, `Scroll.z` is the scroll row and `p1.z` scales depth so the top of the view is far (`SpriteRenderer.SetViewportParams`).
- `combined.frag` writes `gl_FragDepth`, adding a per-pixel offset from a depth sprite when the sequence has one. A channel value of 1.0 is 255 pixels of depth.

**Is it good enough for parallax?** Yes. It is exact for the ground, and it treats everything upright as a plane facing the viewer. A true camera pitched at the art's angle would have upright things lean slightly toward the viewer with height. That lean can be added in the shader from `z - y` as a tunable gain, so it is a choice, not a limit.

**Scale of the effect.** With a 30 pixel budget across a 1080 pixel view, depth converts to separation at about 0.03 pixels per pixel of depth:

| Feature | Depth extent | Separation it earns |
|---|---|---|
| Ground, top to bottom of view | whole view | 30 px |
| A 100 px deep building | 100 px | 3 px |
| Four terrain levels in ts | about 48 px | 1.4 px |
| A vehicle | about 20 px | 0.6 px |

One pixel is about 1.3 arc minutes on these glasses, far above the eye's stereo threshold, so the small numbers are still visible as relief. The ground slope is the dominant cue.

## 2. Flat mods (ra, cnc, d2k)

**Turning `EnableDepthBuffer` on does nothing today.** The depth margin is `TileSize.Height * MaximumTerrainHeight` (`Game.cs:216-219`), and `MaximumTerrainHeight` defaults to 0 (`MapGrid.cs:113`). A zero margin forces every vertex to depth 0. The depth test then runs with `GL_LEQUAL` on equal values, every fragment passes, and the image matches draw order.

**Forcing a real margin would break things.** Ground-hugging sprites in these mods (craters, bibs, shadows, resources) default to `ZRamp: 0`, so each is an upright plane at its centre row and would hide the feet of anything standing on its upper half. ts avoids this with thousands of per-sequence and per-tile `ZRamp` and `DepthSprite` entries that the flat mods do not have. I did not test this; it follows from the code.

**They do not need it.** Approach A below works on draw order alone:

- Terrain tiles default to `ZRamp: 1` in every mod (`DefaultTerrain.cs:39`), so the ground already recedes continuously.
- Every world effect I checked supplies depth through `Screen3DPosition`: beams, contrails, railguns, shroud, terrain layers.
- Draw order is already the true depth order, and it is the same for both eyes.

So approach C, as posed, is unnecessary. Shifting whole sprites by sort key would be strictly worse than the per-vertex depth that is already there.

The cost of skipping `ZRamp` annotations is small: a ground decal treated as an upright plane is wrong by at most half its height in depth, which is under half a pixel for a crater and about one pixel for a large bib.

## 3. Upright, flat, or both

The engine already separates these with `ZRamp`, in all mods.

| Thing | How it is drawn | Stereo result |
|---|---|---|
| Terrain, ts shroud and fog | `ZRamp: 1` | Lies on the ground and shears with it |
| Units, infantry, trees | `ZRamp: 0` | Upright cutout at foot depth |
| ts buildings | `Offset` with Z, plus `DepthSprite: isodepth.shp` | Per-pixel depth for overlap; see note |
| ts smudges, bridges, many civilian objects | `ZRamp` and depth sprites in the sequence yaml | Lie flat or carry relief |
| Flat-mod craters, bibs, shadows | default `ZRamp: 0` | Small upright planes, error under about 1 px |
| Voxel units (ts) | flat sprite, pushed forward by a hack | Cutout, slightly forward of its true depth |

**Do the ts depth sprites solve the "both" case?** For overlap, yes. For parallax, only partly. A ts building quad sits at the depth of its front corner (for example `Offset: 0, -36, 36`), and the depth sprite pushes pixels back per fragment. A vertex shift moves the whole building by its front-corner depth, so it reads about one pixel nearer than its footprint and has no internal relief. Per-pixel relief needs a small fragment-shader addition (approach D).

## 4. Voxels

`model.vert` cannot help directly. `ModelRenderer` draws each voxel into an offscreen sheet every frame, before the world pass, and `ModelRenderable.Render` then draws that sheet region as a flat sprite. A comment there says the depth data is not passed through for lack of texture channels, and the sprite is offset forward as a workaround (`ModelRenderable.cs:149-157`).

True per-eye geometry is possible by drawing each voxel twice with a sheared `View` matrix. It would buy under one pixel of relief on a typical unit for double the voxel work. Not recommended; revisit only if units look flat on the glasses.

## 5. Interface and cursor

| Element | Where it is drawn | Depth it should have |
|---|---|---|
| Chrome, sidebar, radar, menus | `Ui.Draw()` in the interface pass (`Game.cs:741`) | Screen depth |
| Selection boxes, health bars, target lines, labels | `WorldRenderer.DrawAnnotations()`, also in the interface pass, in screen coordinates (`Game.cs:739`) | World depth of their unit |
| Placement previews and other above-shroud overlays | World pass, after the depth buffer is disabled (`WorldRenderer.cs:310-318`) | Follow the world automatically if they supply depth; not checked per class |
| Mouse cursor | SDL hardware cursor by default; software cursor via `Cursor.Render` when `Graphics.DisableHardwareCursors` is set (`Game.cs:747`) | Depth of what is under it |

Consequences:

- **The hardware cursor must be off.** It would appear in one eye only. The setting already exists.
- **Annotations need work.** Left at screen depth, a selection box would sit up to 15 pixels off its unit in each eye, in opposite directions. Each annotation renderable has a world position when it is prepared, so its separation can be recorded then and applied when it is drawn.
- **Picking does not change.** If the cursor is drawn with the same separation as the point under it, then "under the cursor" is the same world point in both eyes, and `Viewport.ViewToWorld` works on the unshifted position as it does now.
- **Cursor depth** is the ground depth at the cursor's screen row, which is exact on flat ground. Over a tall building it should use the hovered actor's foot depth instead, or the cursor will read as behind the wall it points at. Over chrome it returns to screen depth.
- **Mouse coordinates need one mapping.** The window is 3840 wide but the game is 1920 wide. `Sdl2Input.cs:46-57` already rescales mouse positions in one place; halving X there is the simple option, at the cost of halved horizontal mouse speed. Relative mouse mode is the fallback if that feels wrong.

## 6. Fog, shroud, and screen-space effects

| Effect | Status in stereo |
|---|---|
| ts shroud and fog | Survive. Drawn in the world pass at ground height with `ZRamp: 1` (`ShroudRenderer.cs:206`, `mods/ts/sequences/misc.yaml:585-599`). |
| Flat-mod shroud | Probably fine. Tiles are upright planes one tile apart in depth, a sub-pixel step. Not verified on screen. |
| Tint, flash, menu fade | Survive. They read and write the same pixel (`texelFetch` at `gl_FragCoord`), so one full-buffer pass covers both eyes. |
| Chronoshift (ra) | Likely the same; I did not read its shader. |
| Chrono vortex (ra), sonic blast (d2k) | Need work. They position themselves with their own `Scroll`, `p1`, `p2` uniforms (`ChronoVortexRenderer.cs:87-103`) and must be drawn per eye with the shift. |
| Weather overlay | Unknown. It uses the world colour renderer from the viewport centre; I did not check what depth it supplies. |

ts uses only the menu fade from this list, as far as I found.

One cost to know: each post-process pass copies the whole world buffer first (`Renderer.GetRenderBufferSnapshot`). With two eyes in the buffer that copy doubles while an effect is active.

## 7. Aspect and layout

- **Zoom is already right.** It is defined by window height (`Viewport.cs:86-97`), and the window is 1080 high.
- **Width is the problem.** The world viewport and the interface both size themselves from the window width, so today a 3840 wide window gives a 32:9 world and a 3840 wide interface.
- **There are two choke points.** `Renderer.Resolution` (18 references) and `Renderer.NativeResolution` (10 references) both read the window size. Returning the per-eye size from them in stereo mode gives a 1920x1080 layout everywhere, including `WINDOW_WIDTH` in chrome yaml (`Widget.cs:305`).
- **Each eye then gets its own viewport** in a double-width buffer, drawn at 1:1 with no squeeze.

## 8. Comfort

Sources are listed at the end. Numbers are total left-right separation for a 1920 pixel eye image.

- **Budget:** the one degree rule, the divergence limit, and the depth-of-focus limit all land near 40 pixels behind the screen, assuming the glasses' image sits at about 4 m. That distance is not confirmed for either device.
- **Recommended working range:** 0 to +30 pixels behind the screen. No more than about 19 pixels in front, briefly, and never touching a frame edge.
- **Zero-parallax plane:** the bottom edge of the view. The ground meets the screen there and everything else recedes. This keeps the interface at screen depth without conflict and avoids window violations on three edges.
- **Horizontal field of view** is about 40 degrees, not 46. The vendors quote the diagonal.
- **Live controls needed:** separation, convergence row, height gain, and an eye swap. Rapid changes in depth are a leading cause of discomfort, so the cursor's depth should ease between values.

## 9. Performance

Approach A replays each world batch a second time with a different uniform and viewport. Vertex generation and upload happen once.

- **GPU:** twice the world draw calls, and the same pixel count as an ordinary 3840x1080 window. That is about 0.25 gigapixels per second per full layer, against third-party fill-rate figures of 86 to 116 for the 780M and 890M. I found no direct benchmark for this workload.
- **CPU:** unchanged scene preparation; a few dozen extra draw calls.
- **Memory:** a double-width world buffer. At the far zoom limit that is 8192x2048, about 64 MB colour plus depth.

I expect no problem on the laptop, the desktop, or a Steam Deck. The engine's own performance graph (`render_world`, `batches`) will confirm it in Phase 0.

## 10. Maintenance and upstream

- **It needs engine changes.** Shaders load from the engine's `glsl/` directory (`ShaderBindings.cs:52`), and the batch flush, framebuffers, input scaling, and resolution all live in `OpenRA.Game` and `OpenRA.Platforms.Default`. A mod can add a post-process pass, but it cannot reach the vertex shader or draw a batch twice.
- **Upstream will not take it.**
  - `AGENTS.md` is a blanket ban on agent contributions, merged 2026-10-28 in PR #22686. An earlier, softer draft (#22653) was closed.
  - A much smaller depth API request (#22669) was closed as not planned three days earlier.
  - Rendering extras have historically been pushed out to mod traits (#9087).
  - No issue or PR has ever discussed stereo output.
- **Fork upkeep looks light.** Commits in the last twelve months: `Renderer.cs` 5, `SpriteRenderer.cs` 4, `Viewport.cs` 4, `WorldRenderer.cs` 2, `ThreadedGraphicsContext.cs` 2, `CursorManager.cs` 1, and none for `combined.vert`, `Sdl2GraphicsContext.cs`, or `Sdl2Input.cs`.
- **The clone's only remote is upstream.** A fork remote is needed before any PR.

## 11. Building and running on Gentoo

- **SDK:** .NET 10. `dev-dotnet/dotnet-sdk-bin-10.0.113-r1` is stable on amd64.
- **Build:** `make` downloads prebuilt native libraries through NuGet. `make DEPENDENCIES=system` uses system libraries instead: `media-libs/freetype:2`, `media-libs/libsdl2`, `media-libs/openal`, `virtual/opengl`, and `dev-lang/lua:5.1` (`INSTALL.md`). Both run `fetch-geoip.sh`, which needs network.
- **Run:** `./launch-game.sh Game.Mod=ts` (or `ra`, `cnc`, `d2k`).
- **Checks without a display:** `make test` (yaml checks for all mods), `make check`, and `make tests` (unit tests).
- **Content for ts** (`mods/ts-content/installer/`): original GDI or Nod disc, Firestorm disc, The First Decade, the Steam Ultimate Collection (app 2229880), or the freeware packages the game downloads from openra.net mirrors. The Origin source reads the Windows registry.
- **ts is unfinished.** The project does not ship it in releases and does not support it. Known depth limits from its own PRs: actors clip under higher neighbouring cells on slopes, and lasers draw under walls.
- **The `::gentoo` ebuild** (`games-strategy/openra-20250330`) pins .NET 6 and release NuGet versions. It will not build `bleed`.
- **Settings that matter** (`Settings.cs`, `GraphicSettings`): `Mode`, `WindowedSize`, `FullscreenSize`, `VideoDisplay`, `DisableHardwareCursors`, `VSync`, `UIScale`.

## 12. Prior art

- **OpenRA:** nothing on stereo. The depth buffer was built in 2015 and 2016 as the route to Tiberian Sun (#7520, #11058, #11091, #11572, #11904).
- **C&C games:** nothing found for the Remastered Collection or the originals. The only hits are true-3D titles.
- **Sega 3D Classics (M2):** a few flat layers looked empty or like cardboard; continuous ground depth plus per-object depth worked. Floors read especially well.
- **3dSen:** hand-built per-game profiles, not automatic.
- **Depth reprojection (SuperDepth3D, Crysis 2):** the known weakness is revealed areas at depth edges, filled by stretching or blurring. Hard-edged pixel art is the worst case. That last point is my inference.
- **Nvidia 3D Vision guidance:** interface at screen depth, cursor at the depth of the object under it, hardware cursor unusable, screen-space effects corrected per eye.

## Approaches compared

| | A. Two eyes, per-vertex shift | B. One pass plus reprojection | C. Whole-sprite layers | D. A plus depth-sprite relief |
|---|---|---|---|---|
| Visual quality | High: no holes, crisp, correct overlap | Low to medium: smears at every sprite edge | Low: ground steps per tile | Highest: buildings gain relief |
| Effort | Medium | Medium to high | Low | A plus a small fragment change |
| Performance | 2x world draw calls | 1x world plus a full-screen pass | 1x | As A, one extra fetch on depth sprites |
| Upstream fit | None | None | None | None |
| Works in flat mods | Yes, on draw order | No depth to read | Yes | ts only |

**A is the recommendation.** Notes on the others:

- **B** fights the engine. The world depth is a renderbuffer, not a texture (`FrameBuffer.cs:46-57`); it is cleared twice mid-frame (`WorldRenderer.cs:297,306`); translucent sprites have no single depth; and flat mods have no depth at all.
- **C** is superseded by A, as explained in section 2.
- **D** is an optional later phase for ts.
- **Per-eye voxels** and a **true perspective camera** were considered and dropped: the first buys under a pixel, the second cannot work with art pre-rendered at one angle.
- **External injectors** of the ReShade kind need depth access and do not apply to an OpenGL game on Linux.

### How A fits this engine

1. **Stereo mode reports a per-eye size.** `Renderer.Resolution` and `NativeResolution` return 1920x1080; the window is 3840x1080.
2. **Buffers go double-width.** The world and screen buffers hold both eyes side by side.
3. **Each batch is drawn twice.** `SpriteRenderer.Flush` and `DrawVertexBuffer` set an eye uniform and a viewport, draw, then repeat for the other eye. Nothing upstream of the flush changes.
4. **The world shader shifts X.** The shift is `eye * separation * (convergence - row - gain * elevation)`, where `row` is depth below the top of the view and `elevation` is `z - y`.
5. **The interface is drawn to both eyes unshifted.** The same replay does it, with zero separation on the interface shader.
6. **Annotations and the cursor take a separation** from the world position they belong to.
7. **Input maps the mouse** into per-eye coordinates.

## Risks, ranked

1. **The glasses and Xorg.** Whether the 3840x1080 mode appears on the laptop, at what refresh, and which half goes to which eye are all unverified. Everything else depends on it. Test it before any code.
2. **The effect may feel shallow.** The comfortable budget is about 40 pixels. If the ground slope alone does not read as a diorama, nothing later will rescue it. Phase 0 answers this.
3. **Depth stepping.** The world is drawn at art resolution and scaled up 1.2 to 2.25 times afterwards, so an upright sprite's shift lands on whole art pixels. That gives roughly 15 to 25 distinct depth levels across the view, and a moving unit will tick sideways as it crosses them. The fix is to draw the world pass at output resolution in stereo mode; an engine comment warns that non-1:1 world rendering glitches with depth sprites (`Renderer.cs:204-209`).
4. **ts depth conventions.** Buildings and voxels sit forward of their footprint by a pixel or so of separation. Visible only if it bothers the eye; D fixes buildings.
5. **Interface, cursor, and input.** This is the largest block of work, and mouse feel is a judgement call.
6. **ts itself.** It is unfinished, so some depth errors will be the mod's own.
7. **Fork drift.** Low on current evidence.
8. **Performance.** Very unlikely to matter.

## Recommendation: which mod first

**ts.** It is the one you prefer, it has the most to show (terrain height, depth sprites, voxels), and its depth buffer is already on. ra costs almost nothing extra for the world, because A does not need the depth buffer; its own work is the chrono vortex pass and a check of the shroud. The Phase 0 hack runs in all four mods unchanged.

## Phases

The plan document details Phase 0. Later phases are outlines, each detailed once the one before passes on the glasses.

| Phase | What it delivers | Passes when |
|---|---|---|
| 0a | Hardware plumbing check, no code | 3840x1080 at 60 Hz shows a test image in the correct eyes |
| 0 | Throwaway look-only stereo, live tuning from a text file | The ground visibly recedes and it is comfortable for ten minutes |
| 1 | Real stereo frame: setting, per-eye size, double-width buffers, interface in both eyes | A skirmish is watchable with a clean interface |
| 2 | Mouse mapping, software cursor, cursor at depth | A skirmish is playable |
| 3 | Selection boxes, health bars, and labels at world depth | Overlays sit on their units in both eyes |
| 4 | Hotkeys and saved settings for separation, convergence, gain, eye swap | Tuning needs no restart |
| 5 | ts polish: depth-sprite relief, voxel depth, weather, output-resolution world pass | Judged by eye |
| 6 | ra, cnc, d2k: vortex and sonic passes, shroud check | Each mod plays without rivalry artifacts |
| 7 | Desktop and Steam Deck | Same checklist on each |

## Hardware checklist

Run on the laptop with the glasses. Record the answer to each.

**Phase 0a (no code)**

1. Put the glasses in 3D mode. Does `xrandr` list 3840x1080? At which refresh rates?
2. Does the output re-enumerate when the mode changes?
3. Show any side-by-side test image full screen. Is the left half in the left eye?
4. Is the image sharp to the edges in both eyes with your IPD setting?
5. Does MATE keep panels or compositing effects off that output?

**Phase 0**

1. Does the ground recede? Does the top of the view look farther than the bottom?
2. Do units stand in front of the ground behind them? Do aircraft float above it?
3. At what separation does it stop being comfortable? Note the value from the tuning file.
4. Is the convergence row better at the bottom edge or higher?
5. Does height gain help or does it make buildings look bent?
6. Do moving units tick sideways as they travel up and down the view? How distracting is it at close and far zoom?
7. Any hairline cracks between terrain tiles, or in the shroud edge?
8. Do ts buildings look like they float in front of their footprint?
9. Frame rate and `batches` from the performance graph, at far zoom in a busy scene.
10. Any eye strain or headache after ten minutes?
11. Repeat items 1, 6, and 7 once in ra.

**Phase 1 and later:** each phase's own "passes when" line, plus a repeat of comfort item 10.

## Could not verify

**Hardware**

- Refresh rate of the Viture Pro XR in 3D mode over direct DisplayPort. 60 Hz is assumed.
- Whether either device changes EDID or re-enumerates on Xorg, and whether a manual mode line is needed. XREAL behaviour was documented for the Air 2, not the Air 2 Pro.
- Which half goes to which eye. A forum thread about a reversed image exists but could not be read.
- The focal distance of either device's image. The 4 m figure comes from a forum answer about the original XREAL Air.
- Status of a proposed kernel quirk that would hide these outputs from Xorg.

**Code, by reading only (nothing was built or run)**

- That flat-mod vertex depth is sane for every renderable. I checked the main ones, not all.
- The chronoshift shader, the weather overlay's depth, and each above-shroud overlay.
- That a fractional shear leaves no cracks between terrain tiles. It should not, in exact arithmetic.
- That the interface shader tolerates the new uniforms at zero. It should; it is the same program.
- How settings are parsed from launch arguments. The names are confirmed; the syntax is by convention.
- Whether ts overrides the default zoom heights. I found no override.

**Outside sources**

- Fill-rate figures come from third-party databases that disagree with each other.
- Sky's stereo limits come from secondary sources.
- Nintendo's 3DS guidance is not public.
- The maintainers' reasoning for `AGENTS.md` is on Discord, not GitHub.
- No search of the OpenRA forum or Discord was possible.
- Two prior-art details (Crysis 2 reprojection, the M2 Mega Drive interview) rest on search snippets.

## Sources

**OpenRA**

- Depth buffer history: https://github.com/OpenRA/OpenRA/issues/7520 , https://github.com/OpenRA/OpenRA/pull/11058 , https://github.com/OpenRA/OpenRA/pull/11091 , https://github.com/OpenRA/OpenRA/pull/11572 , https://github.com/OpenRA/OpenRA/pull/11904
- Agent policy: https://github.com/OpenRA/OpenRA/pull/22686 , https://github.com/OpenRA/OpenRA/pull/22653
- Depth API request closed: https://github.com/OpenRA/OpenRA/issues/22669
- Rendering extras pushed to mods: https://github.com/OpenRA/OpenRA/issues/9087
- Contribution rules: https://github.com/OpenRA/OpenRA/blob/bleed/.github/PULL_REQUEST_TEMPLATE.md , https://github.com/OpenRA/OpenRA/wiki/Contributing
- .NET 10 move and ts status: https://www.openra.net/news/playtest-20261011/ , https://www.openra.net/about/

**Glasses**

- Viture Pro XR: https://www.viture.com/academy/xr-glasses/pro-one-series , https://www.viture.com/blog/developer/viture-xr-glasses-sdk-for-linux
- XREAL: https://docs.xreal.com/XREALDevices/XREAL%20Glasses , https://github.com/TAconsel/xr-display-mode , https://github.com/wheaney/XRLinuxDriver/discussions/35
- Kernel quirk request: https://gitlab.freedesktop.org/drm/misc/kernel/-/issues/53
- Steam Deck: https://www.steamdeck.com/en/tech/deck , https://github.com/wheaney/breezy-desktop

**Comfort**

- Banks et al., zone of comfort: https://www.eecs.yorku.ca/~rallison/papers/banks%20smpte%202011.pdf
- Shibata et al., viewing distance: https://spiedigitallibrary.org/conference-proceedings-of-spie/7863/1/Visual-discomfort-with-stereo-displays--effects-of-viewing-distance/10.1117/12.872347.short
- One degree rule: https://ar5iv.labs.arxiv.org/html/1703.04574
- Divergence and window violations: https://www.ncl.ac.uk/media/wwwnclacuk/pressoffice/files/pressreleaseslegacy/Basic_Principles_of_Stereoscopic_3D_v1.pdf
- Nvidia: https://archive.docs.nvidia.com/gameworks/content/technologies/desktop/nv3dva_best_practices.htm , https://archive.docs.nvidia.com/gameworks/content/technologies/desktop/nv3dva_stereoscopic_issues.htm

**Prior art**

- M2 on 3D Space Harrier: https://segabits.com/blog/2018/06/07/sega-blog-sega-3d-classics-3d-space-harrier-interview-with-developer-m2/
- 3D Streets of Rage 2: https://www.nintendolife.com/news/2015/07/m2_initially_felt_porting_streets_of_rage_2_to_3ds_was_impossible
- SuperDepth3D: https://github.com/BlueSkyDefender/Depth3D , https://github.com/BlueSkyDefender/Depth3D/wiki/Shader-Adjustments

**Gentoo**

- https://packages.gentoo.org/packages/dev-dotnet/dotnet-sdk-bin
- https://packages.gentoo.org/packages/games-strategy/openra
