#region Copyright & License Information
/*
 * Copyright (c) The OpenRA Developers and Contributors
 * This file is part of OpenRA, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using OpenRA.FileFormats;
using OpenRA.Graphics;
using OpenRA.Primitives;
using OpenRA.Support;

namespace OpenRA
{
	public sealed class Renderer : IDisposable
	{
		enum RenderType { None, World, UI }

		public SpriteRenderer WorldSpriteRenderer { get; }
		public RgbaSpriteRenderer WorldRgbaSpriteRenderer { get; }
		public RgbaColorRenderer WorldRgbaColorRenderer { get; }
		public IRenderer[] WorldRenderers = [];
		public RgbaColorRenderer RgbaColorRenderer { get; }
		public SpriteRenderer SpriteRenderer { get; }
		public RgbaSpriteRenderer RgbaSpriteRenderer { get; }

		public bool WindowHasInputFocus => Window.HasInputFocus;
		public bool WindowIsSuspended => Window.IsSuspended;

		public IReadOnlyDictionary<string, SpriteFont> Fonts;

		internal IPlatformWindow Window { get; }
		internal IGraphicsContext Context { get; }

		internal int TempVertexBufferSize { get; }
		internal int TempIndexBufferSize { get; }

		readonly IVertexBuffer<Vertex> tempVertexBuffer;
		readonly IIndexBuffer quadIndexBuffer;
		readonly Stack<Rectangle> scissorState = [];
		readonly ITexture bufferSnapshot;

		IFrameBuffer screenBuffer;
		Sprite screenSprite;

		IFrameBuffer worldBuffer;
		Sheet worldSheet;
		Sprite worldSprite;

		// In stereo the world buffer holds two eyes side by side: the left eye starts at 0 and the right eye at eyeStride.
		Sprite rightWorldSprite;
		int eyeStride;

		// In stereo the world is drawn with this many buffer pixels per world pixel, so that the shift per eye
		// moves in steps no larger than an output pixel. Always 1 without stereo.
		int worldUpscale = 1;

		// Set while a finished buffer is copied to its target, which must not be repeated per eye.
		bool compositing;
		Size lastMaximumViewportSize;
		Size lastWorldViewportSize;

		// Half the separation, in interface pixels, of what the interface pass draws next. See SetScreenDepth.
		float screenDepth;

		/// <summary>
		/// The game is drawn twice, side by side, for 3D glasses. The left half of the window is for the left eye.
		/// Set once at startup. <see cref="Resolution"/> and <see cref="NativeResolution"/> then describe one eye.
		/// </summary>
		public bool StereoActive { get; }

		public Size WorldFrameBufferSize => worldSheet.Size;
		public int WorldDownscaleFactor { get; private set; } = 1;

		/// <summary>
		/// Copies and returns the currently rendered state as a temporary texture.
		/// </summary>
		public ITexture GetRenderBufferSnapshot()
		{
			var size = renderType == RenderType.World ? worldSheet.Size : Window.SurfaceSize.NextPowerOf2();
			bufferSnapshot.SetDataFromReadBuffer(new Rectangle(int2.Zero, size));
			return bufferSnapshot;
		}

		SheetBuilder fontSheetBuilder;
		readonly IPlatform platform;
		readonly GraphicSettings graphicSettings;

		float depthMargin;

		Size lastBufferSize = new(-1, -1);

		Rectangle lastWorldViewport;
		Vector2 lastViewportLocation;
		ITexture currentPaletteTexture;
		int currentPaletteHeight = 0;
		IBatchRenderer currentBatchRenderer;
		RenderType renderType = RenderType.None;

		public Renderer(IPlatform platform, GraphicSettings graphicSettings, int vertexBatchSize)
		{
			this.platform = platform;
			this.graphicSettings = graphicSettings;
			var resolution = GetResolution(graphicSettings);

			TempVertexBufferSize = vertexBatchSize - vertexBatchSize % 4;
			TempIndexBufferSize = TempVertexBufferSize / 4 * 6;

			Window = platform.CreateWindow(new Size(resolution.Width, resolution.Height),
				graphicSettings.Mode, graphicSettings.UIScale, TempVertexBufferSize, TempIndexBufferSize,
				graphicSettings.VideoDisplay, graphicSettings.GLProfile);

			Context = Window.Context;

			var windowSize = Window.NativeWindowSize;
			StereoActive = StereoMath.IsActive(graphicSettings.Stereo, windowSize);
			if (graphicSettings.Stereo && !StereoActive)
				Log.Write("graphics", $"Stereo is enabled, but the {windowSize.Width}x{windowSize.Height} window " +
					"is not at least three times as wide as it is high. Drawing normally.");

			tempVertexBuffer = Context.CreateEmptyVertexBuffer<Vertex>(TempVertexBufferSize);
			quadIndexBuffer = Context.CreateIndexBuffer(Util.CreateQuadIndices(TempIndexBufferSize / 6));

			var combinedBindings = new CombinedShaderBindings();
			WorldSpriteRenderer = new SpriteRenderer(this, tempVertexBuffer, quadIndexBuffer, Context.CreateShader(combinedBindings));
			WorldRgbaSpriteRenderer = new RgbaSpriteRenderer(WorldSpriteRenderer);
			WorldRgbaColorRenderer = new RgbaColorRenderer(WorldSpriteRenderer);
			SpriteRenderer = new SpriteRenderer(this, tempVertexBuffer, quadIndexBuffer, Context.CreateShader(combinedBindings));
			RgbaSpriteRenderer = new RgbaSpriteRenderer(SpriteRenderer);
			RgbaColorRenderer = new RgbaColorRenderer(SpriteRenderer);

			bufferSnapshot = Context.CreateTexture();
		}

		static Size GetResolution(GraphicSettings graphicsSettings)
		{
			var size = (graphicsSettings.Mode == WindowMode.Windowed)
				? graphicsSettings.WindowedSize
				: graphicsSettings.FullscreenSize;
			return new Size(size.X, size.Y);
		}

		public void SetUIScale(float scale)
		{
			Window.SetScaleModifier(scale);
		}

		public void InitializeFonts(ModData modData)
		{
			if (Fonts != null)
				foreach (var font in Fonts.Values)
					font.Dispose();
			using (new PerfTimer("SpriteFonts"))
			{
				fontSheetBuilder?.Dispose();
				fontSheetBuilder = new SheetBuilder(SheetType.BGRA, modData.Manifest.RendererConstants.FontSheetSize);
				Fonts = modData.GetOrCreate<Fonts>().FontList.ToDictionary(x => x.Key,
					x => new SpriteFont(
						platform, x.Value.Font, modData.DefaultFileSystem.Open(x.Value.Font).ReadAllBytes(),
						x.Value.Size, x.Value.Ascender, Window.EffectiveWindowScale, fontSheetBuilder));
			}

			Window.OnWindowScaleChanged += (oldNative, oldEffective, newNative, newEffective) =>
			{
				Game.RunAfterTick(() =>
				{
					// Recalculate downscaling factor for the new window scale
					SetMaximumViewportSize(lastMaximumViewportSize);

					ChromeProvider.SetDPIScale(newEffective);

					foreach (var f in Fonts)
						f.Value.SetScale(newEffective);
				});
			};
		}

		public void SetDepthMargin(float depthMargin)
		{
			this.depthMargin = depthMargin;
		}

		void BeginFrame()
		{
			Context.Clear();

			var surfaceSize = Window.SurfaceSize;
			var surfaceBufferSize = surfaceSize.NextPowerOf2();

			if (screenSprite == null || screenSprite.Sheet.Size != surfaceBufferSize)
			{
				screenBuffer?.Dispose();

				// Render the screen into a frame buffer to simplify reading back screenshots
				screenBuffer = Context.CreateFrameBuffer(surfaceBufferSize, Color.FromArgb(0xFF, 0, 0, 0));
			}

			if (screenSprite == null || surfaceSize.Width != screenSprite.Bounds.Width || -surfaceSize.Height != screenSprite.Bounds.Height)
			{
				var screenSheet = new Sheet(SheetType.BGRA, screenBuffer.Texture);

				// Flip sprite in Y to match OpenGL's bottom-left origin
				var screenBounds = Rectangle.FromLTRB(0, surfaceSize.Height, surfaceSize.Width, 0);
				screenSprite = new Sprite(screenSheet, screenBounds, TextureChannel.RGBA);
			}

			// In HiDPI windows we follow Apple's convention of defining window coordinates as for standard resolution windows
			// but to have a higher resolution backing surface with more than 1 texture pixel per viewport pixel.
			// We must convert the surface buffer size to a viewport size - in general this is NOT just the window size
			// rounded to the next power of two, as the NextPowerOf2 calculation is done in the surface pixel coordinates
			var scale = Window.EffectiveWindowScale;
			var bufferSize = new Size((int)(surfaceBufferSize.Width / scale), (int)(surfaceBufferSize.Height / scale));
			if (lastBufferSize != bufferSize)
			{
				SpriteRenderer.SetViewportParams(bufferSize, 1, 0f, int2.Zero);
				lastBufferSize = bufferSize;
			}
		}

		public void SetMaximumViewportSize(Size size)
		{
			// Aim to render the world into a framebuffer at 1:1 scaling which is then up/downscaled using a custom
			// filter to provide crisp scaling and avoid rendering glitches when the depth buffer is used and samples don't match.
			// This approach does not scale well to large sizes, first saturating GPU fill rate and then crashing when
			// reaching the framebuffer size limits (typically 16k). We therefore clamp the maximum framebuffer size to
			// twice the window surface size, which strikes a reasonable balance between rendering quality and performance.
			// Mods that use the depth buffer must instead limit their artwork resolution or maximum zoom-out levels.
			Size worldBufferSize;
			var surfaceSize = Window.SurfaceSize;
			var eyeSurfaceSize = StereoActive ? new Size(surfaceSize.Width / 2, surfaceSize.Height) : surfaceSize;
			if (depthMargin == 0)
				worldBufferSize = new Size(Math.Min(size.Width, 2 * eyeSurfaceSize.Width), Math.Min(size.Height, 2 * eyeSurfaceSize.Height));
			else
				worldBufferSize = size;

			// Two eyes side by side, each with the extra pixel that BeginWorld adds for scrolling,
			// and with room to draw a small viewport at the resolution of the output
			if (StereoActive)
				worldBufferSize = StereoMath.WorldBufferSize(worldBufferSize, eyeSurfaceSize);

			worldBufferSize = worldBufferSize.NextPowerOf2();

			if (worldSprite == null || worldSheet.Size != worldBufferSize)
			{
				worldBuffer?.Dispose();

				// If enableWorldFrameBufferDownscale and the world is more than twice the size of the final output size do we allow it to be downsampled!
				worldBuffer = Context.CreateFrameBuffer(worldBufferSize);

				// Pixel art scaling mode is a customized bilinear sampling
				worldBuffer.Texture.ScaleFilter = TextureScaleFilter.Linear;
				worldSheet = new Sheet(SheetType.BGRA, worldBuffer.Texture);

				// Invalidate cached state to force a shader update
				lastWorldViewport = Rectangle.Empty;
				worldSprite = null;
			}

			lastMaximumViewportSize = size;
		}

		public void BeginWorld(Vector2 viewportLocation, Size viewportSize)
		{
			if (renderType != RenderType.None)
				throw new InvalidOperationException($"BeginWorld called with renderType = {renderType}, expected RenderType.None.");

			BeginFrame();

			if (worldSheet == null)
				throw new InvalidOperationException("BeginWorld called before SetMaximumViewportSize has been set.");

			var centerLocation = int2.FromVector(viewportLocation);
			if (worldSprite == null || viewportSize != lastWorldViewportSize || viewportLocation != lastViewportLocation)
			{
				lastViewportLocation = viewportLocation;
				lastWorldViewportSize = viewportSize;

				// Downscale world rendering if needed to fit within the framebuffer
				var vw = viewportSize.Width;
				var vh = viewportSize.Height;

				var bw = worldSheet.Size.Width;
				var bh = worldSheet.Size.Height;
				worldUpscale = 1;
				if (StereoActive)
				{
					// Each eye has half of the buffer
					bw /= 2;

					// The buffer is sized so that this fits, but never draw outside it
					worldUpscale = StereoMath.WorldScale(vh, Window.SurfaceSize.Height);
					while (worldUpscale > 1 && ((vw + 1) * worldUpscale > bw || (vh + 1) * worldUpscale > bh))
						worldUpscale--;

					// What is left in world pixels, less the one pixel of each eye that is needed for scrolling
					bw = bw / worldUpscale - 1;
					bh /= worldUpscale;
				}

				WorldDownscaleFactor = 1;
				while (vw / WorldDownscaleFactor > bw || vh / WorldDownscaleFactor > bh)
					WorldDownscaleFactor++;

				// We need to add 1 to scroll in order to handle interpixel 0-0.99 fractionalOffset.
				var s = new Size(vw / WorldDownscaleFactor + 1, vh / WorldDownscaleFactor + 1);
				var fractionalOffset = centerLocation.ToVector2() - viewportLocation;

				// If scaling by an integer factor (including 1:1) we must round the offset
				// to an integer number of screen-space pixels to preserve sharp pixel edges
				var renderScale = (StereoActive ? screenSprite.Size.X / 2 : screenSprite.Size.X) / (s.Width - 1f);
				if (float.IsInteger(renderScale))
					fractionalOffset = Vector2.Round(fractionalOffset * renderScale) / renderScale;

				// The sprite and its offset are in buffer pixels
				s = new Size(s.Width * worldUpscale, s.Height * worldUpscale);
				var spriteOffset = (fractionalOffset * worldUpscale).AsVector3();
				worldSprite = new Sprite(worldSheet, new Rectangle(int2.Zero, s), 0, spriteOffset, TextureChannel.RGBA);
				if (StereoActive)
				{
					eyeStride = s.Width;
					rightWorldSprite = new Sprite(worldSheet, new Rectangle(new int2(eyeStride, 0), s), 0, spriteOffset, TextureChannel.RGBA);
				}
			}

			worldBuffer.Bind();
			var rect = new Rectangle(centerLocation, viewportSize);
			if (lastWorldViewport != rect)
			{
				var topLeft = centerLocation - viewportSize.ToInt2() / 2;
				WorldSpriteRenderer.SetViewportParams(worldSheet.Size, WorldDownscaleFactor, depthMargin, topLeft, worldUpscale);
				lastWorldViewport = rect;
			}

			renderType = RenderType.World;
		}

		public void BeginUI()
		{
			// A depth that was left on by mistake must not move the interface
			screenDepth = 0f;

			if (renderType == RenderType.World)
			{
				// Complete world rendering
				Flush();
				worldBuffer.Unbind();

				// Render the world buffer into the UI buffer
				screenBuffer.Bind();

				var scale = Window.EffectiveWindowScale;

				// We added 1 to worldSprite now we need to subtract.
				var bufferScale = new Vector3(
					(StereoActive ? Resolution.Width : (int)(screenSprite.Bounds.Width / scale)) / (worldSprite.Size.X - worldUpscale),
					(int)(-screenSprite.Bounds.Height / scale) / (worldSprite.Size.Y - worldUpscale),
					1f);

				compositing = true;
				SpriteRenderer.EnablePixelArtScaling(true);
				if (StereoActive)
				{
					// Each eye's part of the world buffer goes to its own half of the screen buffer.
					// The extra pixel of an eye must not reach into the other half.
					BeginScreenEye(0);
					RgbaSpriteRenderer.DrawSprite(worldSprite, Vector3.Zero, bufferScale);
					Flush();
					BeginScreenEye(1);
					RgbaSpriteRenderer.DrawSprite(rightWorldSprite, Vector3.Zero, bufferScale);
					Flush();
					EndScreenEyes();
				}
				else
				{
					RgbaSpriteRenderer.DrawSprite(worldSprite, Vector3.Zero, bufferScale);
					Flush();
				}

				SpriteRenderer.EnablePixelArtScaling(false);
				compositing = false;
			}
			else
			{
				// World rendering was skipped
				BeginFrame();
				screenBuffer.Bind();
			}

			renderType = RenderType.UI;
		}

		public void SetPalette(HardwarePalette palette)
		{
			// Note: palette.Texture and palette.ColorShifts are updated at the same time
			// so we only need to check one of the two to know whether we must update the textures
			// also compare heights in case new palettes have been added
			if (palette.Texture == currentPaletteTexture && palette.Height == currentPaletteHeight)
				return;

			Flush();
			currentPaletteTexture = palette.Texture;
			currentPaletteHeight = palette.Height;

			SpriteRenderer.SetPalette(palette);
			WorldSpriteRenderer.SetPalette(palette);

			foreach (var r in WorldRenderers)
				r.SetPalette(palette);
		}

		public void EndFrame(IInputHandler inputHandler)
		{
			if (renderType != RenderType.UI)
				throw new InvalidOperationException($"EndFrame called with renderType = {renderType}, expected RenderType.UI.");

			Flush();

			screenBuffer.Unbind();

			// Render the compositor buffers to the screen
			// HACK / PERF: Fudge the coordinates to cover the actual window while keeping the buffer viewport parameters
			// This saves us two redundant (and expensive) SetViewportParams each frame
			compositing = true;
			RgbaSpriteRenderer.DrawSprite(screenSprite, new Vector3(0, lastBufferSize.Height, 0),
				new Vector3(lastBufferSize.Width / screenSprite.Size.X, -lastBufferSize.Height / screenSprite.Size.Y, 1f));
			Flush();
			compositing = false;

			// The window is two eyes wide in stereo, so mouse positions are mapped to the one eye the game is laid out for
			Window.PumpInput(StereoActive ? new StereoInputHandler(inputHandler) : inputHandler);
			Context.Present();

			renderType = RenderType.None;
		}

		public void DrawBatch<T>(IVertexBuffer<T> vertices, IShader shader,
			int firstVertex, int numVertices, PrimitiveType type)
			where T : struct
		{
			vertices.Bind();
			shader.Bind();
			Context.DrawPrimitives(type, firstVertex, numVertices);
			PerfHistory.Increment("batches", 1);
		}

		public void DrawQuadBatch<T>(IVertexBuffer<T> vertices, IIndexBuffer indices, IShader shader, int numIndices, int start)
			where T : struct
		{
			vertices.Bind();
			indices.Bind();
			shader.Bind();
			Context.DrawElements(numIndices, start);
			PerfHistory.Increment("batches", 1);
		}

		public void Flush()
		{
			CurrentBatchRenderer = null;
		}

		/// <summary>
		/// In stereo, gives what the interface pass draws next a depth: half its separation between the eyes, in interface pixels.
		/// Positive is behind the screen, negative is in front of it, and 0 is the depth of the screen, where the interface is.
		/// What was drawn before the call keeps its depth. Set it back to 0 afterwards. Does nothing without stereo.
		/// </summary>
		public void SetScreenDepth(float pixels)
		{
			if (!StereoActive || pixels == screenDepth)
				return;

			Flush();
			screenDepth = pixels;
		}

		public Size Resolution => EyeSize(Window.EffectiveWindowSize);
		public Size NativeResolution => EyeSize(Window.NativeWindowSize);

		Size EyeSize(Size window)
		{
			return StereoActive ? new Size(window.Width / 2, window.Height) : window;
		}

		/// <summary>How many times a batch of the given renderer must be drawn: once, or once per eye.</summary>
		internal int EyeCount(SpriteRenderer r)
		{
			if (!StereoActive || compositing)
				return 1;

			// Only the renderer that belongs to the pass draws into the buffer that is split between the eyes
			var passRenderer = renderType == RenderType.World ? WorldSpriteRenderer : renderType == RenderType.UI ? SpriteRenderer : null;
			return r == passRenderer ? 2 : 1;
		}

		/// <summary>
		/// Directs the following draw calls to one eye (0 is left, 1 is right) of the bound buffer.
		/// The viewport keeps its size and moves right for the right eye, so the same vertices can be drawn for both.
		/// The scissor is the current scissor, or else the whole eye, cut off at the edges of the eye.
		/// The world is also shifted sideways by its depth, by a different amount for each eye.
		/// The interface is not, except for what is drawn after <see cref="SetScreenDepth"/>.
		/// </summary>
		internal void BeginEye(SpriteRenderer r, IShader shader, int eye)
		{
			if (renderType != RenderType.World)
			{
				BeginScreenEye(eye);

				// The offset is in the renderer's own pixels, which for the interface are interface pixels
				if (screenDepth != 0f)
					shader.SetVec("StereoEye", StereoMath.EyeSign(eye, graphicSettings.StereoSwapEyes) * screenDepth, 0f, 0f);

				return;
			}

			var size = worldSheet.Size;
			Context.SetViewport(eye * eyeStride, 0, size.Width, size.Height);

			var rect = scissorState.Count > 0 ? WorldBufferRect(scissorState.Peek()) : new Rectangle(0, 0, eyeStride, size.Height);
			worldBuffer.EnableScissor(StereoMath.EyeRect(rect, eye, eyeStride));

			// The settings are read here so that a change takes effect on the next frame
			if (r == WorldSpriteRenderer)
			{
				var signedHalfSeparation = StereoMath.SignedHalfSeparation(eye, graphicSettings.StereoSeparation, graphicSettings.StereoSwapEyes);

				// Half a buffer pixel on one eye, so that the two eyes do not round to the next pixel at the same rows
				var phase = eye == 1 ? 0.5f * WorldDownscaleFactor / worldUpscale : 0f;
				shader.SetVec("StereoEye", phase, signedHalfSeparation, graphicSettings.StereoConvergence * lastWorldViewportSize.Height);
				shader.SetVec("StereoHeightGain", graphicSettings.StereoHeightGain);
			}
		}

		/// <summary>Ends drawing per eye, so that what follows covers the whole bound buffer again and is not shifted.</summary>
		internal void EndEyes(IShader shader)
		{
			if (renderType != RenderType.World)
			{
				EndScreenEyes();
				if (screenDepth != 0f)
					shader.SetVec("StereoEye", 0f, 0f, 0f);

				return;
			}

			shader.SetVec("StereoEye", 0f, 0f, 0f);
			shader.SetVec("StereoHeightGain", 0f);

			var size = worldSheet.Size;
			Context.SetViewport(0, 0, size.Width, size.Height);
			worldBuffer.DisableScissor();
		}

		void BeginScreenEye(int eye)
		{
			var size = screenSprite.Sheet.Size;
			Context.SetViewport(eye * (Window.SurfaceSize.Width / 2), 0, size.Width, size.Height);

			// Context.EnableScissor takes effective coordinates and applies the window scale itself
			var eyeSize = Resolution;
			var rect = scissorState.Count > 0 ? scissorState.Peek() : new Rectangle(0, 0, eyeSize.Width, eyeSize.Height);
			rect = StereoMath.EyeRect(rect, eye, eyeSize.Width);
			Context.EnableScissor(rect.X, rect.Y, rect.Width, rect.Height);
		}

		void EndScreenEyes()
		{
			var size = screenSprite.Sheet.Size;
			Context.SetViewport(0, 0, size.Width, size.Height);
			Context.DisableScissor();
		}

		Rectangle WorldBufferRect(Rectangle rect)
		{
			return Rectangle.FromLTRB(
				rect.Left * worldUpscale / WorldDownscaleFactor,
				rect.Top * worldUpscale / WorldDownscaleFactor,
				(rect.Right * worldUpscale + WorldDownscaleFactor - 1) / WorldDownscaleFactor,
				(rect.Bottom * worldUpscale + WorldDownscaleFactor - 1) / WorldDownscaleFactor);
		}

		public float WindowScale => Window.EffectiveWindowScale;
		public float NativeWindowScale => Window.NativeWindowScale;
		public GLProfile GLProfile => Window.GLProfile;
		public GLProfile[] SupportedGLProfiles => Window.SupportedGLProfiles;

		public interface IBatchRenderer { void Flush(); }

		public IBatchRenderer CurrentBatchRenderer
		{
			get => currentBatchRenderer;

			set
			{
				if (currentBatchRenderer == value)
					return;
				currentBatchRenderer?.Flush();
				currentBatchRenderer = value;
			}
		}

		public IFrameBuffer CreateFrameBuffer(Size s)
		{
			return Context.CreateFrameBuffer(s);
		}

		public IShader CreateShader(IShaderBindings bindings)
		{
			return Context.CreateShader(bindings);
		}

		public IVertexBuffer<T> CreateVertexBuffer<T>(T[] data, bool dynamic) where T : struct
		{
			return Context.CreateVertexBuffer(data, dynamic);
		}

		public void EnableScissor(Rectangle rect)
		{
			// Must remain inside the current scissor rect
			if (scissorState.Count > 0)
				rect = Rectangle.Intersect(rect, scissorState.Peek());

			Flush();

			// In stereo the scissor differs per eye, so BeginEye applies it from scissorState
			if (StereoActive)
			{
				scissorState.Push(rect);
				return;
			}

			if (renderType == RenderType.World)
				worldBuffer.EnableScissor(WorldBufferRect(rect));
			else
				Context.EnableScissor(rect.X, rect.Y, rect.Width, rect.Height);

			scissorState.Push(rect);
		}

		public void DisableScissor()
		{
			// Flush first: in stereo the pending batch reads its scissor from scissorState
			Flush();
			scissorState.Pop();
			if (StereoActive)
				return;

			if (renderType == RenderType.World)
			{
				// Restore previous scissor rect
				if (scissorState.Count > 0)
					worldBuffer.EnableScissor(WorldBufferRect(scissorState.Peek()));
				else
					worldBuffer.DisableScissor();
			}
			else
			{
				// Restore previous scissor rect
				if (scissorState.Count > 0)
				{
					var rect = scissorState.Peek();
					Context.EnableScissor(rect.X, rect.Y, rect.Width, rect.Height);
				}
				else
					Context.DisableScissor();
			}
		}

		public void EnableDepthBuffer()
		{
			Flush();
			Context.EnableDepthBuffer();
		}

		public void DisableDepthBuffer()
		{
			Flush();
			Context.DisableDepthBuffer();
		}

		public void ClearDepthBuffer()
		{
			Flush();
			Context.ClearDepthBuffer();
		}

		public void EnableAntialiasingFilter()
		{
			if (renderType != RenderType.UI)
				throw new InvalidOperationException($"EndFrame called with renderType = {renderType}, expected RenderType.UI.");

			Flush();
			SpriteRenderer.EnablePixelArtScaling(true);
		}

		public void DisableAntialiasingFilter()
		{
			if (renderType != RenderType.UI)
				throw new InvalidOperationException($"EndFrame called with renderType = {renderType}, expected RenderType.UI.");

			Flush();
			SpriteRenderer.EnablePixelArtScaling(false);
		}

		public void GrabWindowMouseFocus()
		{
			Window.GrabWindowMouseFocus();
		}

		public void ReleaseWindowMouseFocus()
		{
			Window.ReleaseWindowMouseFocus();
		}

		public void SaveScreenshot(string path)
		{
			// Pull the data from the Texture directly to prevent the sheet from buffering it
			var src = screenBuffer.Texture.GetData();
			var srcWidth = screenSprite.Sheet.Size.Width;
			var destWidth = screenSprite.Bounds.Width;
			var destHeight = -screenSprite.Bounds.Height;

			ThreadPool.QueueUserWorkItem(_ =>
			{
				// Extract the screen rect from the (larger) backing surface
				var dest = new byte[4 * destWidth * destHeight];
				for (var y = 0; y < destHeight; y++)
					Array.Copy(src, 4 * y * srcWidth, dest, 4 * y * destWidth, 4 * destWidth);

				new Png(dest, SpriteFrameType.Bgra32, destWidth, destHeight).Save(path);
			});
		}

		public void Dispose()
		{
			worldBuffer?.Dispose();
			screenBuffer.Dispose();
			bufferSnapshot.Dispose();
			tempVertexBuffer.Dispose();
			quadIndexBuffer.Dispose();
			fontSheetBuilder?.Dispose();
			if (Fonts != null)
				foreach (var font in Fonts.Values)
					font.Dispose();
			Window.Dispose();
		}

		public void SetVSyncEnabled(bool enabled)
		{
			Window.Context.SetVSyncEnabled(enabled);
		}

		public string GetClipboardText()
		{
			return Window.GetClipboardText();
		}

		public bool SetClipboardText(string text)
		{
			return Window.SetClipboardText(text);
		}

		public bool TryOpenUrl(string url)
		{
			return Window.TryOpenUrl(url);
		}

		public string GLVersion => Context.GLVersion;

		public int DisplayCount => Window.DisplayCount;

		public int CurrentDisplay => Window.CurrentDisplay;
	}
}
