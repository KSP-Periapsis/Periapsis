# 560-symmetry-modes-owner.md - Radial 2x is the plane mirror, Mirror is the opposite side

Owner decision 2026-10-23, correcting plan 558. Owner, verbatim: "I said radial should act like a mirror, mirror mode should place a part exactly on the opposite side."

**Owner design choice (labelled):** the names are the owner's, and may differ from the original game's (where Mirror is the left/right reflection and Radial the rotation). Both buildings.

- **Radial 2x:** the twin is plan 558's `MirrorTwin`, the reflection across the plane through the vessel's axis (VAB: the vertical plane, normal X; SPH: the vertical plane along the craft). Forward and height stay, only the offset across the plane flips; orientation is the reflected frame with plan 540's per-part negated axis. Radial 3x and more stay rotational.
- **Mirror (2x):** `EditorSymmetry.OppositeTwin`: the position of the half turn about the axis (offset along the axis kept, girth offset negated; axis = hangar vertical in the VAB, the parent's own in the SPH). Orientation is the primary's mirror image across the plane perpendicular to the girth offset, with the 540 negated axis, so a gear on the fuselage side is right side up (it is the same plane as Radial's for a side mount). On the axis there is no twin.

## Change

`EditorSymmetry.ImagesAbout` routes Mirror to `OppositeTwin` and Radial count 2 to `MirrorTwin`; `EditorSymmetryCopies.Collect` now goes through `ImagesAbout` with the part's flags for both (the old Mirror special case is gone; a 2-image twin on the primary is dropped). `AimOppositeTwin` stays unused.

## Outcome

Tests updated: `EditorMirror390Tests` (Radial 2x plane at five azimuths with forward/up moves carried; Mirror opposite side with outward mount axis and proper rotation; SPH both), `EditorSymmetryTests`, `EditorPlacementTests`, and the `EditorSphSymmetry540Tests` sweep (264 cases, both buildings, install-backed: Radial 2x plane, Radial 3/4 rotation, Mirror opposite with the negated axis). Editor/symmetry/plane/gear filter: 480 green with the install.
