# 390 task: mirror symmetry

Read `docs/plans/390-mirror-symmetry.md`, AGENTS.md, plans 327 and 353. Branch `390-mirror-symmetry`. Shared `sim/` and the Godot head (Unity frozen).

1. Swap `EditorSymmetryMethod` by meaning (Mirror = reflected twin, Radial = ring); rename `RadialOpposite` to `MirrorTwin`.
2. Add `EditorSymmetry.AimOppositeTwin`; use it for the VAB in `EditorSymmetryCopies` (hover and commit).
3. Bar text, harness labels; tests `EditorMirror390Tests`.
4. Run: targeted tests, `-harness editor-symmetry`, build sim (all targets) and godot, full `dotnet test` once.
