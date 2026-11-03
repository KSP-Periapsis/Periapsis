# Task 1447: the rest of state-driven visuals

- [x] `ModuleRCSEmissive` (scalar driver, session scalar, nozzle meshes by authored name and descendants).
- [x] `ModuleAdvancedLookAtConstraint` (`LookAtRules`, `PartLookNodes`, no flattening).
- [x] animRate smoothing of the colour animator (`PartGlow.MoveLinear`).
- [x] Clip-length deploy time (`ClipLengthSeconds`).
- [x] RCS harness counts model emitters; `rcsEmissive*` and `look*` readouts in the `rcs` and `glow` reports.
- [x] `ModuleNotes` entries, `tools/modding-doc.ps1 --write`, `docs/42` section 9; row F5 of plan 1387.
- [x] Tests `ModuleStateVisualsTests` (8, one install-tier census); quick tier; godot 0 warnings.
