# 509-loading-backdrop.md - The loading screen's backdrop stays opaque

**Status:** DONE (2026-10-22). Branch `509-loading-backdrop`.
**Fixes:** the owner report (2026-10-22, after plan 486) that the editor and a craft launch show the scene building in behind the loading bar.

## Cause

Plan 486 kept the screen until the bar was full, but `Boot.BeginTransition` (the editor and the launch from the hub) made the screen with `LoadingScreen.DimOverScene` = 0.72: the screen's own backdrop was 28 % see-through for its whole life, so the editor or flight scene building behind was visible, not only at the reveal. 486's harness checked when the screen went, not how opaque it was.

## Fix

Transitions use `LoadingScreen.DimOpaque` (1.0). `LoadingScreen.BackdropAlpha` exposes the drawn opacity; the `loading` harness records the lowest opacity seen while the screen is up and fails a load that is not from the menu (editor, launch, save load) if it dropped under 0.999. A load from the menu keeps its translucent screen over the menu's own planet scene, by design.

## Outcome

`-harness loading` (Low quality, 1280x720) passes with the new check. Not run: the check against the old 0.72 value (the cause is the constant itself).

## Files

`godot/Scripts/Boot.Loading.cs`, `godot/Scripts/Ui/LoadingScreen.cs`, `godot/Scripts/Boot/LoadingCheck.cs`, `docs/plans/509-loading-backdrop.md`.
