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
using OpenRA.Primitives;

namespace OpenRA.Graphics
{
	/// <summary>
	/// Every numeric decision of the side-by-side stereo mode.
	/// An eye is 0 for the left eye and 1 for the right eye.
	/// </summary>
	public static class StereoMath
	{
		/// <summary>The largest separation that is comfortable to look at.</summary>
		public const float MaxSeparation = 0.037f;

		/// <summary>
		/// Stereo is only drawn in a window that is shaped like two images side by side.
		/// On any other window the game is drawn normally, even with the setting enabled.
		/// </summary>
		public static bool IsActive(bool enabled, Size window)
		{
			return enabled && window.Width >= 3 * window.Height;
		}

		/// <summary>
		/// Moves a rectangle given in the coordinates of one eye into that eye's half of the window.
		/// It is cut off at the edges of the eye so that it never reaches into the other half.
		/// </summary>
		public static Rectangle EyeRect(Rectangle rect, int eye, int eyeWidth)
		{
			var left = Math.Clamp(rect.Left, 0, eyeWidth);
			var right = Math.Clamp(rect.Right, 0, eyeWidth);
			return Rectangle.FromLTRB(left + eye * eyeWidth, rect.Top, right + eye * eyeWidth, rect.Bottom);
		}

		/// <summary>
		/// Half of the separation, limited to 0..<see cref="MaxSeparation"/>:
		/// negative for the left eye and positive for the right eye, or the reverse when the eyes are swapped.
		/// </summary>
		public static float SignedHalfSeparation(int eye, float separation, bool swapEyes)
		{
			var half = Math.Clamp(separation, 0f, MaxSeparation) / 2;
			var leftEye = eye == 0;
			return leftEye != swapEyes ? -half : half;
		}

		/// <summary>
		/// The horizontal shift, in view pixels, of a point for one eye.
		/// The row is counted from the top of the view. A point on the convergence row is not shifted.
		/// Rows above it move back behind the screen, and elevation brings a point forward.
		/// </summary>
		public static float EyeShift(float signedHalfSeparation, float convergence, float heightGain, float viewHeight, float row, float elevation)
		{
			return signedHalfSeparation * (convergence * viewHeight - row - heightGain * elevation);
		}

		/// <summary>
		/// How many buffer pixels the world is drawn with per world pixel:
		/// the smallest whole number that gives the world at least the resolution of the output.
		/// A shift of the world then moves in steps no larger than an output pixel.
		/// </summary>
		public static int WorldScale(int viewportHeight, int outputHeight)
		{
			if (viewportHeight <= 0)
				return 1;

			return Math.Max(1, (outputHeight + viewportHeight - 1) / viewportHeight);
		}

		/// <summary>
		/// The smallest world buffer that holds both eyes side by side at any zoom, before it is rounded up to a power of two.
		/// Each eye has one extra pixel for scrolling. While the viewport is smaller than the eye it is drawn at
		/// <see cref="WorldScale"/>, which keeps it under twice the eye. A larger viewport is drawn at a scale of 1.
		/// </summary>
		public static Size WorldBufferSize(Size maxViewport, Size eye)
		{
			var width = Math.Max(maxViewport.Width + 1, 2 * eye.Width);
			var height = Math.Max(maxViewport.Height + 1, 2 * eye.Height);
			return new Size(2 * width, height);
		}

		/// <summary>
		/// Maps a mouse position in the window, which is two eyes wide, to the coordinates of one eye.
		/// The whole width of the window covers the eye once, so the mouse crosses it at half speed.
		/// </summary>
		public static int2 MouseToEye(int2 window)
		{
			return new int2(window.X / 2, window.Y);
		}

		/// <summary>
		/// Maps a mouse movement in the window to the coordinates of one eye.
		/// Odd movements are rounded away from zero, so that a movement of one pixel is not lost.
		/// </summary>
		public static int2 DeltaToEye(int2 delta)
		{
			return new int2((delta.X + Math.Sign(delta.X)) / 2, delta.Y);
		}
	}
}
