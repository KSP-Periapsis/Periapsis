// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Hangar click tool (docs/plans/017c-editor-offset-and-rotate.md).
/// Place = pick-up; Move / Rotate = offset gizmos on an attached child.
/// ReRoot (plan 393): a click makes the clicked part the root, <see cref="EditorAssemblyDraft.ReRoot"/>.
/// </summary>
public enum EditorHangarTool
{
    Place = 0,
    Move = 1,
    Rotate = 2,
    ReRoot = 3,
}
