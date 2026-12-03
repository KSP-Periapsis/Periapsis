# 2120: a KAS hook hangs on its cable, goes down and up with it, and docks again at 0 m

## Problem (owner, 2026-11-30)

After Release (plan 2118) the grappling hook hangs on the winch's cable. Then:

1. Extending the cable: the hook is gone instead of being lowered.
2. Retracting to 0 m: the winch reads 0 m but about 0.5 m of cable is still drawn.

## Diagnosis (evidence)

The vanishing itself was not reproduced in any scripted run (vessel count, hook part, rope link all stayed; the owner's autosave still holds the hook vessel). What was found instead is a chain of inconsistencies between the flight and what the mod sees, each of which makes "hook goes down with the cable" and "no cable at 0 m" impossible:

- **The stand-in parts of a second vessel were placed wrongly.** The provider posed every vessel at the sim's position (its centre of mass) with its parts at their raw craft-frame poses, so the active vessel's parts were `R*pose` and another vessel's parts `pos + R*pose`: a vessel's parts were off by its own centre of mass (the hook vessel, cut from the craft, keeps the craft's frame: 2.2 m on the owner's craft). KAS draws its cable between the winch and hook transforms, so the drawn cable was the flight's offset, not the cable (0.47 m at 0 m; the hook 2.24 m from the winch on a 1.38 m cable).
- **The rope was measured between vessel centres**, not between the winch and the hook (a 2.5 m error on the owner's craft).
- **A hook on the ground stayed there**: a held piece is a fixed end for a rope, so a retracting winch could only drag it along the ground, never lift it.
- **Nothing put the hook back.** At 0 m KAS's connector never locked (the hook was 0.74 m from its docked pose), `Part.Couple` did not exist, and the flight had no merge back.
- **A hook just released collided with the craft it hangs from**: the sim's bounding spheres of the winch's part held it there after the second release (hook at 0.2 m while the cable was 14 m), so Extend did not lower it.
- Looked for and not found: a draw range that hides a far held piece (the head's only draw range for other vessels is the asteroid's, 100 km); a removal of the hook vessel on a cable change (the debris removal paths run only on a crash, an unload in the air or a recovery). The hook's real disappearance in the owner's game is therefore not explained; the changes below fix every state the hook could be wrong in that was found.

## Change

- `sim/Presentation/DemoFreePlaySession.VesselLinks.cs`: a link carries the two part ids it is tied to (`IExternalVesselLinks.Link(..., partIdA, partIdB)`); the rope is solved between the parts' positions (each end's centre-of-mass offset, turned by its attitude, is added for the solve and taken off after). A held piece (not the controlled vessel) whose rope is taut and pulls it up (the other end above it by 25 % of the distance) leaves its hold and is a free body again (`TryWakeHeldForRope`); a part lying on the ground, or pulled sideways, stays held. A piece tied by a rope to the controlled craft does not collide with it (`IsRopedTo`, the original's cable parts ignore the craft they hang from).
- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: `ApplyExternalCouples` / `MergePieceBack`: the piece's part joins the host's part list at its own pose (what `Part.decouple` took off is where it hung), its dry mass and tanks come with it, the rope and the piece's vessel go, the primary's flight state is rebuilt as a split does. The view of a vessel that is not controlled carries its centre of mass (`CentreOfMassAssembly`).
- `sim/World/ExternalModules.cs`: `ExternalCoupleRequest`, `IExternalModuleProvider.TakeCoupleRequests` / `ConfirmCouple` (defaults: none), `IExternalVesselLinks.Link` with part ids (default: the old link).
- `modhost/Stubs/Assembly-CSharp/Aerodynamics.cs`: `Part.Couple(Part)` (the parent and the nodes `decouple` took off are put back; `onPartCouple`, `onPartCoupleComplete`), `Part.PeriapsisFormerParent`.
- `modhost/Runtime/NativeModuleProvider.Decouple.cs`: `OnPartCoupled` (inverse of `OnPartDecoupled`: the stand-in parts return to the host vessel, the registries follow), the couple requests, `NativeWorld.ForgetVessel` for the emptied piece vessel.
- `modhost/Runtime/NativeModuleProvider.VesselLinks.cs`: a cable joint is tied to its two parts; a distance joint whose limit is shrinking below 3 cm between a cut-off part and the part it came off (`TryReelHome`) couples the part back (generic: it reads the part's own record, not a mod's names; a cable paying out from nothing is not a coupling, its limit grows).
- `modhost/Runtime/NativeModuleProvider.cs`: another vessel's stand-in frame moves by the difference of the two centres of mass (the active vessel's parts are posed from its origin), so the parts of two vessels are where they are against each other.
- Harness (`-harness kas-cable`, `PERIAPSIS_KAS_EXTEND=1`): Retract, then Extend on the hook craft, pictures `kas-hook-*.png`, a fixed camera frame (`PERIAPSIS_KAS_CAM_UP`, `_BACK`).

## Tests (`modhost/Tests/KasFromDllTests.cs`, `PERIAPSIS_MOD_CORPUS`)

- `Kas_hook_hangs_on_the_cable_rises_and_lowers_with_it_and_docks_at_zero` (a winch on the side of a tank, 4 m above the pad): locked at start; Release: two vessels, the hook falls 4.2 m and rests on the ground held; Retract to 1.5 m: the hook is lifted, not held, 1.381 m from the winch on a 1.379 m cable (what KAS draws its cable between); Extend to 2.3 m: 2.358 m on 2.356 m, lower than before; Retract to 0: one vessel, the hook in the winch's vessel, no rope, the cable drawn 0.000 m (it was 0.47), KAS's connector locked again by itself; Extend again: two vessels, the hook lowers (0.27, 1.10, 2.50 m at 1, 2, 3 s on the growing cable) and rests on the ground 4.21 m below as the first time. Tolerance 10 % or 0.35 m (the cable's ends are the nodes, ours are the parts' origins).
- `Kas_hook_window_buttons_keep_the_hook_a_vessel_of_its_own`: the owner's craft (read from their save) through the window's buttons.
- **Fails without the fix**: with the source changes stashed the main test fails at the first Retract (the hook is 3.24 m from the winch on a 1.38 m cable; it stays on the ground).
- Quick tier: Data 1393, Sim 6302, ModHost 614, all passed; the KAS, KIS, vessel-link, decouple and winch tests (43) and the Sim link, tether, debris and external-module tests (123) pass. `dotnet build Periapsis.sln` and the Godot head: 0 warnings (the two `xUnit2013` warnings of plan 2118's tests are fixed).

## Outcome

- Drawn cable at 0 m: 0.470 m before, 0.000 m after. Hook against cable: 3.24 m on 1.38 m before, 1.381 m on 1.379 m and 2.358 m on 2.356 m after.
- The hook comes off the winch at Release, falls, is lifted by Retract, lowers with Extend, and rejoins the winch's vessel at 0 m.

## Open

- A hook released over air with the winch farther from the craft than its spheres, or swinging into the craft, is not simulated beyond the rope and the ground (no collision with the craft while roped).
- The rope's ends are the parts' origins, not KAS's nodes: up to 0.35 m of difference between the cable and the hook's distance.
- The owner's actual disappearance is not reproduced; if it still happens, a log of the run is needed (`DemoFreePlaySession` stderr, the harness `kas-hook` lines).
- A piece of more than one part is not merged back (`MergePieceBack` refuses it); a hook is one part.
