# 2126: KAS's strut, telescopic joint, pipe and brace links hold and break

**Status:** implemented on branch `2126-kas-rigid-joints` (from `experimental-native-modssupport`, tip 5ff6f206). The owner approved the work (2026-12-01), no stop for plan approval. Task doc: `2126-kas-rigid-joints-task.md`.
**Fixes:** the known-bugs entry "Kerbal Attachment System: strut and pipe joints not built (plan 1751)", its bullets on the rigid links and the telescopic pipe's pad throw (what is left of it is rewritten there).

## Problem

KAS's struts (`KAS_TJ1`, `KAS_TJ2`), the tow bar (`KAS_TB60`), the pipes (`KAS_RTS1`, the port pylons) and the cable braces (`KAS_PCB1`, `KAS_CH1`) build PhysX joints
(`ConfigurableJoint`, `SpringJoint`) through the KAS DLL. The owner counts "a strut does not hold" as a release blocker.

## Diagnosis (evidence; probes on the real DLL, `KasFromDllTests.Joints`)

Most of the machinery was already there: plans 1760, 2122 and 2123 turn a mod's joint between two parts of different vessels into a `VesselLink` (a rigid link for the rigid bar `PartJoint.Create` makes, a rope for a limited joint). The links were missing three things:

1. **No break force.** Every link was unbreakable. KAS gives each module a `linkBreakForce` (kN: strut and tow bar 600, brace 100, pipe 1, winch 200). For a rigid strut KAS does not reach the joint with it (its `SetBreakForces` is never called for the stand-in's bar: the module sees no stock part joint), so the joint's `breakForce` stayed infinity. `OnJointBreak` does nothing in KAS for that joint either.
2. **A free joint became a rope of infinite length** (the flexible telescopic joint `KAS_TJ2` ends up with every axis free and no limit): a link that acts on nothing.
3. **The pipe's set-up does not throw in a flight.** `KASRendererTelescopicPipe`'s null prefab only throws in the bare host of `Kas_parts_tick_on_the_pad_without_logged_exceptions` (no model hook); `Kas_craft_on_the_pad_raises_no_exceptions` logs 0 exceptions and is now strict.

Pipes (`KAS_RTS1` to a port pylon: limited joint, limit 30 m, `breakForce` 1) and braces (`KAS_PCB1` to `KAS_CH1`: limit 3.19 m, `breakForce` 100) already made ropes of the right length; they lacked the break.

## Change

- `IExternalVesselLinks`: `Link(..., breakForceNewtons)`, `IsHeld(handle)`, `BrokenForce(handle)` (defaults keep other providers as they were).
- `VesselLink.BreakForceNewtons`, `PeakForceNewtons`, `BrokenAtNewtons`; `ApplyVesselLinks(deltaTime)` takes the impulse each solve applied (`VesselTether.Solve` returns it), divides by the tick and removes the link when the force exceeds its break force (`DemoFreePlaySession.VesselLinkBreak.cs`). [H]: the force is the velocity impulse the link carries; the position correction is not counted (a link made between slightly wrong anchors must not tear itself).
- `NativeModuleProvider.Joints.cs`: a joint's break force in newtons (`breakForce` kN x 1000; a rigid bar with none reads the owning module's configured `linkBreakForce` [H]); `ReapBrokenLinks` each step: a link the flight broke takes its joint with it (`OnJointBreak` sent, joint destroyed, the part's link source asked to let go through its public `BreakCurrentLink`, actor "Physics").
- `SpecOf` carries the break force; a limited joint with an infinite limit joins nothing.
- Harness: `-harness kas-cable` with `PERIAPSIS_KAS_STRUT=1` (`PERIAPSIS_KAS_STRUT_NOLINK=1` is the negative control).

## Tests

- `VesselLinkBreakTests` (Sim): a rigid link holds below its break force and breaks above it; the provider can see it.
- `KasFromDllTests.Joints` (ModHost, KAS's own DLL): the undocked telescopic link carries KAS's 600 kN; the flight's break makes KAS let go; pipe (1 kN rope, 30 m) and brace (100 kN rope); a telescopic joint inside one craft holds under thrust; a rigid strut pulls a craft pulled from 1.3 m to 3 m back to 1.287 m, and with no link it stays at 3.000 m (negative control).

## Outcome

See the report and the commit. Open: the flexible telescopic joint (`KAS_TJ2`) and the tow bar's `activeJoint` set up free joints the stand-in cannot read as a link (no rod, no angle limit), angular limits and spring/damper are not simulated (links are point-mass), the head harness mode was compiled but not run (no engine binary in the session).

**Hook test (follow-up 2):** `Kas_hook_hangs_on_the_cable_rises_and_lowers_with_it_and_docks_at_zero` failed because the hook's vessel was not merged but deleted: a rope that lifts a held piece off the ground puts it in physics inside the tick, and the rails step after `ApplyVesselLinks` took it as stage debris below the surface ("Stage debris destroyed"). `DemoFreePlaySession` now adds the pieces unpacked this tick to the rails step's skip set. Both `Kas_hook*` tests pass (they failed before the change). **Fixes:** the known-bugs bullet on the hook test (deleted). The tow bar's head refusal is the harness's placement (the port is not on the bar's axis, so KAS's 60 degree check fails); `kas-strut: refused` logs the places.
