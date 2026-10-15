// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// A harness scenario that drives the boot flow itself (the <c>boot</c>, <c>hub</c> and <c>settings</c> scenarios, plans 272 and 273): <see cref="BootFlow"/> tells it
/// which screen (the install picker or the start menu) it has just shown, and it takes it from there.
/// </summary>
public interface IBootFlowCheck
{
    /// <summary>The flow shows a screen.</summary>
    void OnScreen(Control screen);
}
