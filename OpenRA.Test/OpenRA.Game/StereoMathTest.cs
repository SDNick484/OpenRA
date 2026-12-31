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
using NUnit.Framework;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Test
{
	[TestFixture]
	sealed class StereoMathTest
	{
		const float Tolerance = 0.001f;

		[TestCase(TestName = "Stereo is active only when enabled on a side-by-side sized window")]
		public void IsActive()
		{
			Assert.That(StereoMath.IsActive(true, new Size(3840, 1080)), Is.True);
			Assert.That(StereoMath.IsActive(false, new Size(3840, 1080)), Is.False);
			Assert.That(StereoMath.IsActive(true, new Size(1920, 1200)), Is.False);

			// A 21:9 monitor is wide, but it is not two images side by side.
			Assert.That(StereoMath.IsActive(true, new Size(2560, 1080)), Is.False);
		}

		[TestCase(TestName = "A rectangle inside one eye moves to that eye's half")]
		public void EyeRectMovesToEyeHalf()
		{
			Assert.That(StereoMath.EyeRect(new Rectangle(100, 5, 200, 50), 0, 1920), Is.EqualTo(new Rectangle(100, 5, 200, 50)));
			Assert.That(StereoMath.EyeRect(new Rectangle(100, 5, 200, 50), 1, 1920), Is.EqualTo(new Rectangle(2020, 5, 200, 50)));
		}

		[TestCase(TestName = "A rectangle never reaches into the other eye's half")]
		public void EyeRectIsClampedToEye()
		{
			Assert.That(StereoMath.EyeRect(new Rectangle(1900, 0, 100, 10), 0, 1920), Is.EqualTo(new Rectangle(1900, 0, 20, 10)));
			Assert.That(StereoMath.EyeRect(new Rectangle(-30, 0, 100, 10), 1, 1920), Is.EqualTo(new Rectangle(1920, 0, 70, 10)));
			Assert.That(StereoMath.EyeRect(new Rectangle(2000, 0, 100, 10), 0, 1920).Width, Is.Zero);
		}

		[TestCase(TestName = "Each eye gets half the separation with opposite signs")]
		public void SignedHalfSeparationPerEye()
		{
			Assert.That(StereoMath.SignedHalfSeparation(0, 0.01f, false), Is.EqualTo(-0.005f).Within(Tolerance));
			Assert.That(StereoMath.SignedHalfSeparation(1, 0.01f, false), Is.EqualTo(0.005f).Within(Tolerance));
			Assert.That(StereoMath.SignedHalfSeparation(0, 0.01f, true), Is.EqualTo(0.005f).Within(Tolerance));
		}

		[TestCase(TestName = "Separation is limited to the comfort ceiling and never negative")]
		public void SignedHalfSeparationIsClamped()
		{
			Assert.That(StereoMath.SignedHalfSeparation(1, 0.5f, false), Is.EqualTo(0.0185f).Within(Tolerance));
			Assert.That(StereoMath.SignedHalfSeparation(1, -1f, false), Is.Zero);
		}

		[TestCase(TestName = "The top of the view recedes and the bottom sits at the screen")]
		public void EyeShiftByRow()
		{
			Assert.That(StereoMath.EyeShift(0.005f, 1f, 0f, 720, 0, 0), Is.EqualTo(3.6f).Within(Tolerance));
			Assert.That(StereoMath.EyeShift(0.005f, 1f, 0f, 720, 720, 0), Is.Zero.Within(Tolerance));
			Assert.That(StereoMath.EyeShift(-0.005f, 1f, 0f, 720, 0, 0), Is.EqualTo(-3.6f).Within(Tolerance));
		}

		[TestCase(TestName = "Elevation brings a point forward")]
		public void EyeShiftByElevation()
		{
			Assert.That(StereoMath.EyeShift(0.005f, 1f, 0.33f, 720, 0, 100), Is.EqualTo(3.435f).Within(Tolerance));
		}

		[TestCase(TestName = "Stereo is off by default and its defaults are within the limits")]
		public void SettingsDefaults()
		{
			var settings = new GraphicSettings();
			Assert.That(settings.Stereo, Is.False);
			Assert.That(settings.StereoSeparation, Is.EqualTo(0.01f));
			Assert.That(settings.StereoSeparation, Is.LessThanOrEqualTo(StereoMath.MaxSeparation));
			Assert.That(settings.StereoConvergence, Is.EqualTo(1f));
			Assert.That(settings.StereoHeightGain, Is.EqualTo(0.33f));
			Assert.That(settings.StereoSwapEyes, Is.False);
		}

		[TestCase(TestName = "The world scale is the smallest whole number that reaches output resolution")]
		public void WorldScale()
		{
			// Default zoom
			Assert.That(StereoMath.WorldScale(720, 1080), Is.EqualTo(2));

			// Closest zoom
			Assert.That(StereoMath.WorldScale(360, 1080), Is.EqualTo(3));
			Assert.That(StereoMath.WorldScale(1080, 1080), Is.EqualTo(1));
			Assert.That(StereoMath.WorldScale(1079, 1080), Is.EqualTo(2));

			// Far zoom
			Assert.That(StereoMath.WorldScale(1440, 1080), Is.EqualTo(1));
		}

		[TestCase(TestName = "The world buffer holds both eyes at every zoom")]
		public void WorldBufferSizeFitsEveryZoom()
		{
			var eye = new Size(1920, 1080);
			var max = new Size(2560, 1440);
			var buffer = StereoMath.WorldBufferSize(max, eye);

			// Every zoom must fit, including the extra pixel per eye
			for (var h = 240; h <= max.Height; h++)
			{
				var w = h * 16 / 9;
				var k = StereoMath.WorldScale(h, eye.Height);
				Assert.That(2 * (w + 1) * k, Is.LessThanOrEqualTo(buffer.Width), $"Width at viewport height {h}");
				Assert.That((h + 1) * k, Is.LessThanOrEqualTo(buffer.Height), $"Height at viewport height {h}");
			}
		}

		[TestCase(TestName = "The world buffer is no larger than 8192x4096 once rounded up")]
		public void WorldBufferSizeIsBounded()
		{
			var buffer = StereoMath.WorldBufferSize(new Size(2560, 1440), new Size(1920, 1080));
			Assert.That(buffer.Width, Is.LessThanOrEqualTo(8192));
			Assert.That(buffer.Height, Is.LessThanOrEqualTo(4096));
		}

		[TestCase(TestName = "The comfort ceiling is 0.037")]
		public void MaxSeparation()
		{
			Assert.That(StereoMath.MaxSeparation, Is.EqualTo(0.037f));
		}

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

		[TestCase(TestName = "An annotation at the map origin does not belong to a place in the world")]
		public void HasWorldPosition()
		{
			// Interface sprites that are drawn as annotations report the origin, and must stay at the depth of the screen
			Assert.That(StereoMath.HasWorldPosition(WPos.Zero), Is.False);
			Assert.That(StereoMath.HasWorldPosition(new WPos(0, 0, 1)), Is.True);
			Assert.That(StereoMath.HasWorldPosition(new WPos(1024, 2048, 0)), Is.True);
		}
	}
}
