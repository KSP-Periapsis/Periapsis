// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>Small helpers the flow scenarios (<see cref="HubCheck"/>, <see cref="SettingsCheck"/>) share: the command line and synthetic input that goes through the viewport as a player's does.</summary>
public static class FlowCheckInput
{
    /// <summary>The value after <paramref name="name"/> in <paramref name="args"/>, or null.</summary>
    public static string? Arg(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    /// <summary>A mouse move to <paramref name="at"/> (viewport pixels).</summary>
    public static void Motion(Viewport view, Vector2 at) =>
        view.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });

    /// <summary>A left click: the cursor moves there, presses and releases in this frame.</summary>
    public static void Click(Viewport view, Vector2 at)
    {
        Motion(view, at);
        view.PushInput(new InputEventMouseButton
        {
            Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left,
        });
        view.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = false });
    }

    /// <summary>A key event through the input singleton, so <see cref="Input.IsKeyPressed(Key)"/> sees it as it would a real key.</summary>
    public static void Key(Key key, bool pressed) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });
}
