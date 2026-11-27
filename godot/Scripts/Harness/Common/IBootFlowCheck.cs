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

    /// <summary>Plan 2079: true when the check confirms the install folder on the picker itself. A harness run that reaches the picker without one ends there.</summary>
    bool PicksInstall => false;

    /// <summary>Plan 2079: true when the check answers the choice dialogs itself (the mod dialog). A harness run that shows one without it ends there.</summary>
    bool AnswersDialogs => false;
}
