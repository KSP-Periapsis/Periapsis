# Plan 719 - Editor: a part held at any count goes onto every member of the target's symmetry group

**Fixes:** known-bugs "Editor: a 3x part attached to a Mirror 2x part places only one part" (entry deleted).

**Problem.** Holding a part at Mirror 3x over a member of a Mirror 2x group and attaching places one part. The original takes the target's count: the held part goes onto every member of the group (owner confirmed).

**Cause.** `EditorSymmetryCopies.Collect`, on a grouped parent, returned no copies unless `draft.RadialCount == members.Count` ("only the same count as the group copies the tree"). A tool count different from the group's gave no copies, so only the primary landed (the warning "no symmetry copies" fired). Radial only offers 1x and 2x (plan 561), so it matched a 2-member group by luck.

**Change.** On a grouped parent the tool's count is ignored except 1x (off, one part): the primary's pose is carried onto every other member of the group, by the unchanged `CarryToSibling`. No Mirror or Radial geometry is touched (owner rule). `CommitPose` already keys on the group, not the count.

**Tests.** `EditorGroupCount719Tests`: held 2x/3x/4x Mirror and Radial 2x over a 2-member group give the one sibling copy; 1x gives none. Harness: `editor-fixes` and the `-sym638` modes unchanged.

**Follow-up (v3).** While a held part hovers a member of a symmetry group, the symmetry bar shows the group's size (the x2 segment and the state line) instead of the chosen count, and returns to the chosen count when the hover leaves or the part is placed. `draft.RadialCount` is never changed; only the display (`SymmetryBar.ShownCount`, fed by `HoveredGroupSize` in `VesselEditor`).
