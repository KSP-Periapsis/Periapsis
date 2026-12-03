# Plan 1754: KAS links (struts, pipes, winch cables) on the native layer

**Status:** partly done on branch `mod-kas-3` (owner's request, 2026-11-18, follow-up to `docs/plans/1751-mod-kas.md`). The core
two-body constraint exists and is tested. It is not yet wired to KAS's joints or to the flight session, and no harness run was taken.

## Problem

A KAS strut, pipe or winch cable is a PhysX joint between two bodies. The native layer's stand-ins hold a joint as a placeholder that joins nothing,
so no strut holds and no winch pulls (`1751`, Outcome round 2). Two things were asked: a strut between two parts of one craft, and a winch cable or
strut between two craft, which the sim has no counterpart for.

## Findings (this round)

- **The joint prefab is not shipped in KAS 1.12.** The zip (SHA-256 `364afce9...eb6`, verified) has `GameData/KAS/Models/` with `CommonConnector`,
  `HingeJoint`, `Piston`, `Port1`, `Pylon` and `RigidJoint`, and no `Models/Joint`. The DLL's only reference to `KAS/Models/Joint/model` is the default
  joint model name of the telescopic pipe renderer (`MakeJointModel`), found in its UTF-16 string table next to `KAS/Models/Piston/model`. The parts
  that use joints name their own: TJ1 and RigidJoint, TB60/TJ2 and HingeJoint (`part.cfg`). So the missing prefab is a default KAS itself leaves
  unset in this release; the null is the telescopic pipe's, not the struts'. Not decided here: whether KAS builds it procedurally when the prefab is
  absent (its code is not read in this round). `GameDatabase.GetModelPrefab` still returns what the host has, so the null remains logged.
- **Same-craft strut.** The sim already carries a strut as a craft part: `CraftAssemblyPart.StrutTargetInstanceId` from the craft file's PARTDATA,
  read by `StressTopology.Build` (`JointStressSolver`, plan 1618). What a KAS link is at runtime (its target set by the player, stored in the module's
  persisted link state) is not yet mapped into that field. Not done.
- **Cross-craft link.** No constraint between two vessels existed in the sim (the grapple latch merges the vessels into one). Built as the core piece
  below.

## What was built

- **`sim/Physics/VesselTether.cs`**: an engine-neutral link between two bodies (`TetherBody`: position, velocity, inverse mass). Kinds: `Rope`
  (acts only when stretched past its rest length, pulls, never pushes) and `Rigid` (holds the distance both ways). The solve is an impulse on the
  relative velocity along the line, plus a projection of the distance error split by the inverse masses; an anchored end (inverse mass 0) does not
  move. A winch is `Reel(metresPerSecond, seconds)` (or `SetRestLength`): the rest length changes and the rope pulls the bodies together. Point
  masses: the link acts at the centre of mass and changes no spin [H]. It names no mod (ADR-019) and integrates no stiff spring, so it is exact per
  call and does not need a sub-tick.
- **`tests/Periapsis.Sim.Tests/VesselTetherTests.cs`**: 12 tests on hand-made bodies (no install): a slack rope does nothing; a stretched rope pulls
  to its rest length and stops separation; a rigid link holds the distance both ways and removes closing speed; an anchor takes no correction;
  reeling shortens and paying out lengthens the rest length (never below zero); a two-craft rope under 1 g over 2000 ticks at 10 Hz stays within the
  rest length (worst gap after each solve below 1e-6 m); a rigid link under a sideways push holds its length; coincident bodies give no impulse and
  no NaN.

## Not done

- **Wiring to KAS.** The native stand-ins (`modhost/Stubs/UnityEngine.PhysicsModule/Joints.cs`) do not yet create a `VesselTether` when
  `connectedBody` belongs to another vessel, and no vessel step in `DemoFreePlaySession` runs the link. The solver is unit-tested only.
- **Same-craft KAS joint to `StressTopology`.** Not mapped (see Findings).
- **NullReferenceExceptions in `AbstractLinkPeer.InitModuleSettings` and `KASLinkTargetBase`.** Not identified: the DLL has no PDB, and the null field
  was not found by testing the stand-in members (the round 2 status stands). The telescopic-pipe null is explained above, not fixed.
- **Harness.** Not run. The double-precision editor at `<godot-build>/godot/bin/` was not used in this round, so there is no
  flight or winch screenshot.

## Outcome (2026-11-18)

- Checks: `dotnet test tests/Periapsis.Sim.Tests --filter VesselTetherTests` 12 passed. Quick tier on the solution (`Periapsis.sln`, `Tier!=Install&Tier!=Slow`,
  exit 0): Data 1311 passed, ModHost.Native 67 passed, Sim 6174 passed and 1 skipped (the 6162 of round 2 plus the 12 new tests). 0 `warning CS` lines
  in the run.
- Not measured: the KAS joint stand-ins, the flight session and the harness (no winch or strut was run in a flight).
- Install copy: `C:\tmp\mod-kas3-install` (5.6 GB copy of the reference install with `GameData/KAS`, `GameData/CommunityCategoryKit` and
  `GameData/ModuleManager.4.2.2.dll` from the verified zip). Deleted before the report.
- Warnings: none from the sim project's build output in the targeted run.
