# Task 1446: the modding surface document

Done in one pass (no delegation).

1. `sim/Docs/ModdingSurfaceDoc.cs`: block generators, `Apply`, `Stale`, hand-written module notes.
2. `docs/42-modding-surface.md` with the markers; `tools/ModdingDoc` plus `tools/modding-doc.sh` and `.ps1`.
3. `tests/Periapsis.Sim.Tests/ModdingSurfaceDocTests.cs`.
4. After adding a plugin module, contract type or expression function: add its note to `ModuleNotes` if it is a module, then run `tools/modding-doc.sh --write`.
