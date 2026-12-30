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

using NUnit.Framework;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Test
{
	[TestFixture]
	sealed class TargetLineRenderableTest
	{
		[TestCase(TestName = "A target line without waypoints has a position")]
		public void PosWithoutWaypoints()
		{
			// The path of an idle actor is empty, and stereo reads the position of every annotation
			var line = new TargetLineRenderable([], Color.Green, 1, 2);
			Assert.That(line.Pos, Is.EqualTo(WPos.Zero));
		}

		[TestCase(TestName = "A target line is positioned at its first waypoint")]
		public void PosIsFirstWaypoint()
		{
			var line = new TargetLineRenderable([new WPos(1, 2, 3), new WPos(4, 5, 6)], Color.Green, 1, 2);
			Assert.That(line.Pos, Is.EqualTo(new WPos(1, 2, 3)));
		}
	}
}
