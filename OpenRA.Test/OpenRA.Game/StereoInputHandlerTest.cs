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

namespace OpenRA.Test
{
	[TestFixture]
	sealed class StereoInputHandlerTest
	{
		sealed class RecordingInputHandler : IInputHandler
		{
			public MouseInput Last;
			public Modifiers LastModifiers;
			public KeyInput LastKey;
			public string LastText;

			public void ModifierKeys(Modifiers mods) { LastModifiers = mods; }
			public void OnKeyInput(KeyInput input) { LastKey = input; }
			public void OnTextInput(string text) { LastText = text; }
			public void OnMouseInput(MouseInput input) { Last = input; }
		}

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

		[TestCase(TestName = "Keys, text, and modifiers are passed on unchanged")]
		public void PassesOtherInput()
		{
			var inner = new RecordingInputHandler();
			var handler = new StereoInputHandler(inner);

			handler.ModifierKeys(Modifiers.Ctrl);
			Assert.That(inner.LastModifiers, Is.EqualTo(Modifiers.Ctrl));

			handler.OnKeyInput(new KeyInput { Key = Keycode.A, Event = KeyInputEvent.Down });
			Assert.That(inner.LastKey.Key, Is.EqualTo(Keycode.A));

			handler.OnTextInput("a");
			Assert.That(inner.LastText, Is.EqualTo("a"));
		}
	}
}
