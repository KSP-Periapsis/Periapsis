// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.EventSystems;
using Periapsis.Sim.Craft;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Drop target for one row of the staging panel — a numbered stage row
    /// (<see cref="Stage"/> set), or the Unstaged row (<see cref="Stage"/> null)
    /// (docs/plans/018-editor-staging.md). Resolves the dropped item at drop time (not captured
    /// when the row was built, since a row that received a drop is about to be rebuilt anyway),
    /// off <c>PointerEventData.pointerDrag</c> — either an <see cref="EditorStagingDragItem"/>
    /// (a single part, reassigns/clears its stage) or an <see cref="EditorStagingStageDragItem"/>
    /// (a whole stage row, reorders it). A stage-row drag onto the Unstaged row (<c>Stage</c>
    /// null) is ignored — there is no "unstage a whole stage" operation.
    /// </summary>
    public class EditorStagingDropZone : MonoBehaviour, IDropHandler
    {
        public EditorAssemblyDraft Draft;
        public int? Stage;

        public void OnDrop(PointerEventData eventData)
        {
            if (Draft == null || eventData.pointerDrag == null)
                return;

            var stageDrag = eventData.pointerDrag.GetComponent<EditorStagingStageDragItem>();
            if (stageDrag != null)
            {
                if (Stage.HasValue)
                    Draft.MoveStage(stageDrag.StageIndex, Stage.Value);
                return;
            }

            var partDrag = eventData.pointerDrag.GetComponent<EditorStagingDragItem>();
            if (partDrag == null || string.IsNullOrEmpty(partDrag.EntryId))
                return;

            if (Stage.HasValue)
                Draft.AssignStage(partDrag.EntryId, Stage.Value);
            else
                Draft.ClearStage(partDrag.EntryId);
        }
    }
}
