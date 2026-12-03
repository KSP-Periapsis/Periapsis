# Plan 1755: KAS links wired into the flight (step 1 of 3)

**Status:** step 1 done on branch `mod-kas-4` (owner's request, 2026-11-18, follow-up to `1751-mod-kas.md` and `1754-mod-kas-links.md`). Steps 2 and 3 are
not done; the findings below say why.

## Problem

`VesselTether` (plan 1754) is a tested two-body constraint, but no flight step ran it. A winch cable or a strut between two craft still had no effect
in a session.

## Goal (in order; each step merged only when solid)

1. Wire `VesselTether` into the flight: the session owns a list of links and steps them each physics tick after the vessels integrate, between two
   craft's bodies, or between a craft and an anchored point.
2. Native stand-ins: a KAS joint whose `connectedBody` belongs to another vessel creates a `VesselTether` (Rigid for Fixed, Rope for Spring or
   Configurable with a linear limit); destroying the joint removes it; changing the limit sets the rest length. A same-craft joint adds a strut to the
   craft's stress topology.
3. Harness flight screenshot of two craft linked by a KAS cable.

## Step 1: what was built

- **`sim/Presentation/DemoFreePlaySession.VesselLinks.cs`**: `VesselLink` (two vessel ids, or one id and an anchor point in the physics frame, and the
  `VesselTether`). The session's `VesselLinks` list, `LinkVessels(indexA, indexB, kind, restLength)`, `LinkVesselToAnchor(index, anchor, kind, restLength)`
  and `RemoveVesselLink`. A link names its vessels by `Pid`, so it follows a vessel whose index moves when another is removed.
- **`ApplyVesselLinks`** runs inside `MaintainNearbyPhysics`, after `ApplyDockingMagnet` (the primary and the unpacked neighbours have moved, and the
  unpacked states are written back before the skip set returns to rails), and also on the early return for a single craft, so a link to an anchor works
  alone. It reads each end's physics state (the primary's `ActivePhysics`, a neighbour's `_unpacked` entry), solves once, and writes both back. An anchored
  end has inverse mass zero. Mass comes from `PhysicsState.Mass` (kg).
- **Scope limit (known):** a link acts only while both of its vessels are in physics (the primary, or a neighbour inside the unpack bubble). A vessel that
  goes back to rails (beyond the pack range, landed, or held) is not held by its link. A link whose end is a landed craft does nothing. Holding those
  is a further step.
- **`tests/Periapsis.Sim.Tests/VesselLinkTests.cs`** (5 tests, no install needed): link refusal for the same or a missing craft; a rope between two craft
  (`TrySpawnOrbitalDockingPair`, about 40 m apart) never longer than its 30 m rest length after any tick over 20 ticks; a rigid link holds its length
  within 1e-6 m under the docking pull; an anchored rope holds the primary within 20 m of a point 60 m away; removal.

## Step 2: not done, and why

- **No bridge from a stand-in Rigidbody to a sim vessel.** The native runtime (`modhost/Runtime`) has no sim part id or vessel index anywhere (a grep
  for `PartInstanceId` and `VesselIndex` finds nothing there). A stand-in joint's `connectedBody` is a `Rigidbody` with a transform, but nothing maps that
  transform back to a sim vessel. That map and a way for the joint to hand a link request to the session are the missing parts.
- **KAS's link set-up does not reach a joint in the tests.** `Kas_parts_tick_on_the_pad_without_logged_exceptions` passes (run again in this round, 3 of 3
  KAS tests pass), but the round-2 exceptions in `AbstractLinkPeer.InitModuleSettings` and `KASLinkTargetBase` are still there, unidentified (no PDB).
  No test in the repo sets up a KAS winch link to a second craft, so no joint with a second body was observed in this round. Whether KAS creates its
  joint after a successful link set-up is not verified.
- **Same-craft strut.** Not mapped to `StressTopology` (see `1754-mod-kas-links.md`, Findings).

## Step 3: not done

No harness scenario for a KAS cable exists: step 2 would have to produce the link first. The Godot editor at
`<godot-build>/godot/bin/` exists, but no screenshot was taken in this round.

## Outcome (2026-11-18)

- Step 1 checks: `dotnet test tests/Periapsis.Sim.Tests --filter VesselLinkTests` 5 passed. (Not run: the same tests with the `ApplyVesselLinks` call removed, as
  a negative control; the rope test's 30 m bound is the check that the link acts.)
- KAS copy: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter KasFromDllTests` with `PERIAPSIS_MOD_CORPUS` and
  `PERIAPSIS_KSP_INSTALL` set to the KAS copy: 3 of 3 passed (no change in behaviour; the step touches only the sim).
- Quick tier on the solution: see the commit report (run result recorded in the hand-back).
- Not measured: the flight session with a KAS joint (step 2), a harness screenshot (step 3).
