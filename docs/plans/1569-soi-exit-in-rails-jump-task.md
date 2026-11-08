# Task 1569: sphere exit inside a long rails jump

Plan: `1569-soi-exit-in-rails-jump.md`.

- [x] `sim/World/World.cs` `EarliestSoiEntry`: also take `PatchedPropagation.TryNextChange` for a vessel whose body has a parent.
- [x] `SoiEncounterSearchTests`: jump against small steps (negative control run: 3 of 3 fail without the change).
- [x] Delete the known-bugs entry.
- [ ] Quick tier plus `SoiEncounterSearchTests`, `RailsWarp*`, `PatchedPropagation*` tests; build `godot/`.
