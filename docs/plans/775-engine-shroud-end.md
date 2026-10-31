# Plan 775: an engine's shroud ends at its bottom node

**Fixes:** the known-bugs entry "Engine shroud shows on the Reliant but not the Swivel" (removed; its text was backwards).

**Report (owner, corrected):** the Swivel is right. The Reliant (`liquidEngine_v2`) draws its shroud (engine fairing) over a decoupler attached below it; the original does not.

**Finding:** the two parts' `ModuleJettison` (`jettisonName = fairing`, `bottomNodeName = bottom`), nodes (`node_stack_bottom` at y = -1.63) and variants (Shroud / TrussMount / Bare) are identical, so the config is not the difference. The model is: the object `fairing` has its own scale in the model, 0.609 in the Swivel and 0.653 in the Reliant. Drawn with a decoupler below, the Swivel's shroud ends on the node (overhang 0.000 m) and the Reliant's runs 0.118 m past it, into and around the decoupler. The old Reliant `liquidEngine` shows the same (the sweep before the change: `liquidEngine2` 0.069 m, `liquidEngine2-2` 0.054 m, `toroidalAerospike` 0.042 m, the rest 0.03 m or less).

**Rule:** a shroud named by a `ModuleJettison` whose `bottomNodeName` is `bottom` ends at `node_stack_bottom`. When the drawn shroud (vertices, in the part's frame, along the stack axis) hangs more than 0.05 m below that node, `PartVisibility` scales it in height about its top until its lowest point is on the node; a shroud that ends within 0.05 m of the node (the 2 cm authored into most engines) or above it is left as authored. The scale always starts from the transform the model came with, so it is applied once however often the part is refreshed.

**Change:**
1. `godot/Scripts/PartVisibility.cs`: `EndShroudAtBottomNode` (called from `Apply` when the shroud is shown).
2. `godot/Scripts/Editor/EditorCheck.Shroud.cs`: `-harness editor-variants -shroud775 sweep` stacks every part with a shroud under a tank, with and without a decoupler below, and fails when the shroud is hidden with a decoupler, drawn with nothing below, or runs more than 0.05 m past the node. Result after the change: the three over-long engines are at 0.000 m, 0 failures.
3. `docs/plans/known-bugs.md`: the entry removed.
