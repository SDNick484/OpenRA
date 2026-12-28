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

using OpenRA.Graphics;

namespace OpenRA
{
	/// <summary>
	/// In side-by-side stereo the window is two eyes wide, but the game is laid out for one eye.
	/// This passes input on to another handler, with mouse positions and movements mapped to one eye.
	/// </summary>
	public sealed class StereoInputHandler : IInputHandler
	{
		readonly IInputHandler inner;

		public StereoInputHandler(IInputHandler inner)
		{
			this.inner = inner;
		}

		public void ModifierKeys(Modifiers mods) { inner.ModifierKeys(mods); }
		public void OnKeyInput(KeyInput input) { inner.OnKeyInput(input); }
		public void OnTextInput(string text) { inner.OnTextInput(text); }

		public void OnMouseInput(MouseInput input)
		{
			// The delta of a scroll event is the wheel movement, which has no X part to map
			inner.OnMouseInput(input with
			{
				Location = StereoMath.MouseToEye(input.Location),
				Delta = input.Event == MouseInputEvent.Scroll ? input.Delta : StereoMath.DeltaToEye(input.Delta)
			});
		}
	}
}
