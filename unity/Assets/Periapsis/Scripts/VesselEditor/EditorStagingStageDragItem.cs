// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Drag source for reordering a whole stage row (docs/plans/018-editor-staging.md — dragging
    /// the header of a stage row moves the entire stage, not one part). Holds
    /// <see cref="StageIndex"/> so <see cref="EditorStagingDropZone.OnDrop"/> can call
    /// <c>EditorAssemblyDraft.MoveStage</c> when it finds this component (rather than
    /// <see cref="EditorStagingDragItem"/>) on the dropped object. Attached only to a stage row's
    /// header — not its member chips, so dragging a chip still moves just that part — and never
    /// to the Unstaged row, which has no stage index to drag.
    /// </summary>
    public class EditorStagingStageDragItem : EditorStagingDragVisual
    {
        public int StageIndex;
    }
}
