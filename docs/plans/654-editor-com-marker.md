# 654: the editor's centre-of-mass marker is the launch mass centre

**Fixes:** known-bugs entry "Editor: changing a tank's fuel amount does not move the CoM marker" (owner 2026-10-25; deleted from the list).

## Problem

The CoM dot sat mid-plane whatever the fuel and engines did, and a fuel edit left it where it was.

## Diagnosis

`EditorCentres.Compute` took the centre from `EditorAssemblyDraft.Snapshot`, which weighs each entry by its own `MassTonnes`. The editor's
placement calls `PlaceRoot(part.Name)` and friends without a mass, so every hand-built part had a null mass and was left out of the sum;
with no known mass the rule falls back to the average of the part positions (the "middle of the plane"). A craft loaded from a file carried
masses, but only dry ones: the fuel (`PartLaunchSettings.ResourceFills`, or the part's full tanks) and the people never entered, so a fuel edit
changed nothing. `RefreshCentres` was already called on a setting change; its input was the problem, not a stale cache.

## Change

- `EditorCentres.Compute(draft, catalogue, densities, crewKgByEntry)` weighs each connected part by `EditorStageAnalysis.ComputePartMasses`: the
  entry's mass (else the catalogue's config mass) plus the resource amounts as set (untouched tanks full) plus the seated people. The stage
  readout and the facility mass limits already used these wet masses, so the dV and the mass readouts followed fuel edits before and still do.
- `VesselEditor.RefreshCentres` passes the install densities and `CrewMassKgByEntry`.
- CoT and CoL read the engine positions, nozzle transforms and surfaces only (no mass): unchanged.

## Verification

- `tests/Periapsis.Sim.Tests/EditorCom654Tests.cs`: SPH and VAB, entries placed without a mass, a heavy engine at one end, a fuel edit moving the
  centre (to the exact wet mass-weighted point), the launch mass readout following a fuel edit.
- `-harness editor-plane` (Aeris 4A in the hangar): the marker is as far from the root as `CraftAssembly.Build(...).CentreOfMass` of the same file
  (7e-8 m), emptying every tank moves it 0.295 m, pictures `editor-plane654-full-tanks.png`, `editor-plane-empty-tanks.png`.
