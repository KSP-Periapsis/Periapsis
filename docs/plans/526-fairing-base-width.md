# 526 - Fairing base drawn width, shell cleared on pick-up, rounded nose

Owner report 2026-10-23: the AE-FF1.5 (1.875 m) fairing shell "starts too wide". Corrected by the owner: the shell is right, the base part was drawn at the size of the 1.25 m base.

## Diagnosis

`fairingSize1p5` reuses the AE-FF1 mesh and scales it in its `MODEL` block (`scale = 1.5, 1.0, 1.5`). No head read a `MODEL` block's scale line (only `rescaleFactor`), so the base was drawn at 1.0 x: 0.656 m wide against a 0.9375 m `baseRadius`. The other bases (`fairingSize2`, `3`, `4`) have their own meshes (their scale lines sit on the truss model) and were already right.

## Changes

- `data/Parts/PartModelBlockScale.cs`: reads the first model-naming `MODEL` block's `scale` per axis. `ModelBuilder.Build` takes it as `blockScale`, passed by the editor templates and the flight vessel builder.
- `EditorAssemblyDraft.DetachTakingIds` (the pick-up path): a taken entry's built shell is cleared; the player rebuilds it after placing the base.
- `data/Craft/FairingNose.cs`: pure shape of the nose that closes a shell. A cubic from the last ring to the axis, leaving along the last segment (tangent-continuous), arriving square to the axis, six rings, height equal to the last radius. `FairingShellNodes.BuildPanel` appends it to the drawn profile (mesh only; the stored profile, mass and drag are unchanged) in place of the flat disc.
- `editor-fairing` harness scenario now runs on `fairingSize1p5` and shoots the closed nose (`editor-fairing-7-closed-nose.png`).

## Tests (`FairingBaseSize526Tests`)

Scale line read per axis; every base's drawn widest radius against `baseRadius` (0.656/0.625, 0.984/0.9375, 1.281/1.25, 2.144/1.875, 2.858/2.5: a rim stands 5 to 14 % proud, the bug was 0.70 x); pick-up clears the shell; nose is monotone, tangent at the start and square at the axis.

## Outcome

Tests pass (install-backed, 4 of 4); `editor-fairing` harness passes; the screenshot shows the AE-FF1.5 base ring at the shell's width and a rounded nose. Not done: the part's drag cube and mesh bounds do not yet use the block scale (same 1.5 x on x/z only for this one part).
