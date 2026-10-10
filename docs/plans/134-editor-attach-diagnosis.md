# 134-editor-attach-diagnosis.md — Why the editor will not attach a part to a node

**Status:** DONE (2026-10-10). Found and fixed: part ids with a digit-suffixed name (`Decoupler_1_…`) were misread, so
a loaded craft put a part on the wrong node of its parent.
**Branch:** `134-editor-attach-diagnosis`
**Fixes:** known-bugs "Editor: cannot attach a chute to the pod top on a loaded craft".

## Problem

The owner could not add a parachute to the pod top of a craft loaded from a file written by the 051 writer. The file and
the attach rules were ruled out (known-bugs entry). The block is suspected in `PlacementController.EvaluateCandidate`:
the 0.5 m snap radius, the target part, `IsNodeOccupied`, `TryGetMatingNode` or `AttachmentCompatibility`. There is no
repro, because the harness cannot place parts.

## Solution

1. **Diagnostic.** `PlacementController.DiagnoseAttach(string partName, string targetEntryId)`. For every node of the
   target entry's part it reports, as `EvaluateCandidate` would decide with the named part in hand:
   - the key;
   - surface or stack;
   - `IsNodeOccupied`, and *by which entry*;
   - whether `TryGetMatingNode` finds a node on the held part, and which;
   - `AttachmentCompatibility.Evaluate` legal or not, with the reason;
   - the node's world position.

   No mouse, no ghost; a read-only check. Harness wrapper `EditorDiagnoseAttach(partName, entryId)`.
2. **Repro (reviewer, live).**
   - Build the test craft (`EditorBuildTestCraft`), diagnose `parachuteSingle` on the pod.
   - Save (`EditorSaveCraft`), reload (`EditorLoadCraft`), diagnose again.
   - Compare: any node whose state differs after the round trip is the bug.
3. **Fix** what the repro shows, with a test, if it is in sim/data (draft occupancy after load). A Unity-side fix gets a
   harness check.

## Verification

The diagnosis before and after the save/load round trip; the fix, or the negative result recorded.

## Outcome

- **Diagnostic.** `PlacementController.DiagnoseAttach` / harness `EditorDiagnoseAttach` lists every node of the target
  with: occupancy and its occupant, mating node, legality with confidence, world position, and whether it would
  snap. Read-only.
- **Repro.**
  - The harness test craft, round-tripped through save and load, was identical before and after (no repro).
  - The owner's own `orbit.craft` reproduced it. The pod's `node_stack_bottom` read **free** although its decoupler
    hangs below it, because the decoupler had been recorded on the pod's `node_stack_top`.
  - The file itself was right: `attN = bottom,Decoupler_1_758808388` on the pod.
  - Without the chute, which the owner later added, the pod's top read occupied: the reported symptom.
- **Cause.** `CraftAssembly.OtherInstanceId` took the *shortest* `name_digits` prefix (to strip stock geometry tails),
  so `Decoupler_1_758808388` became `Decoupler_1`, which matches no part. The parent-side `attN` went unmatched, and
  the loader's fallback reused the child's own node name on the parent. The same misread hit the `link`, `sym` and
  `srfN` lookups, and flight's occlusion links.
- **Fix.**
  - `OtherInstanceId(text, knownIds)`: the longest known part id that the text equals or starts with wins. The old
    pattern stays as the fallback. The loader and `CraftAssembly.Build` pass the file's ids.
  - New fallback `PickParentNodeByGeometry`: when the parent side is truly missing, take the parent's free stack node
    nearest the child's stack nodes. The child's node name is never reused.
- **Tests.**
  - 3 loader tests: the owner's snippet; without the chute the top is free; with no parent-side `attN` the geometry
    fallback picks the bottom.
  - `dotnet test`: Data 722, Sim 2001.
- **Live.** `orbit.craft` now loads with the pod's bottom held by `Decoupler_1` and its top by the chute. `Kerbal X`
  ascent: still orbit (70.1 × 115.6 km, was 110.8; its decoupler occlusion links now resolve).
