// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Drag source for one part row in the staging panel (docs/plans/018-editor-staging.md —
    /// staging is drag-and-drop only, no 3D-viewport click-to-select). Holds
    /// <see cref="EntryId"/> the same way <see cref="PartCatalogueCell"/> holds a part name, so
    /// the drop side (<see cref="EditorStagingDropZone.OnDrop"/>) can read it back off
    /// <c>PointerEventData.pointerDrag</c> rather than a captured closure. All the actual drag
    /// visual/ghost behaviour lives in the shared <see cref="EditorStagingDragVisual"/> base.
    /// </summary>
    public class EditorStagingDragItem : EditorStagingDragVisual
    {
        public string EntryId;
    }
}
