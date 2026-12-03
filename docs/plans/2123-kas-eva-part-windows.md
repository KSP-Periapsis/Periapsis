# 2123: a KAS part's window opens on EVA, and "Attach to a vessel" links two craft

**Status:** owner asked for the fix (2026-11-30), no stop for approval. Branch `2123-kas-eva-part-windows` (from `experimental-native-modssupport`, tip 443b51d6).

## Problem (owner, 2026-11-30)

A person on EVA beside a craft: a right click on the pod opens the pod's window; a right click on a KAS telescopic joint (and, as found, the tow bar, the winch and the
cable brace) closed the pod's window and opened none.

## Diagnosis (evidence)

Run with the modded install (`PERIAPSIS_MOD_CORPUS`) on a pod with a telescopic joint and a tow bar below it, the person outside (`Kas_part_window_on_eva_offers_the_attach_buttons`):

- The head did what it should: the click reached `HandleWorldClick` and `PartWindows.Open`; the model had **no rows**, so there was nothing to show. `GetAvailableActions` of the joint was empty.
- The module listing (every event of every KAS module of the joint, printed before the fix) shows each one as `guiActiveUnfocused = True`, `unfocusedRange = 2`, `externalToEVAOnly = True`, and `active = True` for the ones that apply (Extend to max, Retract to min, the link mode, "Attach to a vessel"). Not the attribute-only theory, not the range: the events are marked right and active.
- The cause is one filter, `NativePart.Events` (`modhost/Runtime/NativeModuleProvider.cs`): for a vessel the player does not control it kept `guiActiveUnfocused && !externalToEVAOnly`. In the original `externalToEVAOnly` means "offered to a person outside only", not "never": KAS marks every one of its unfocused events so, so every one was dropped. The session never told the provider that the viewer is a person.

## Change

1. **The window.** `IExternalPart.Events(controlled, byPerson)` (default: the old list); the provider keeps an `externalToEVAOnly` event when `byPerson`, and the event carries its `unfocusedRange` (`ExternalControl.ReachMetres`). `AddExternalActions` asks with `byPerson` = a person is controlled and the part is on a craft, and shows the event off with "too far away" beyond its range (the winch's window on EVA lists its events, off while the person is farther than 2 m).
2. **The linking mode needs the mouse.** KAS's "Attach to a vessel" holds one input lock (`KASInteractiveJointUberLock`) while it waits for a click on a target part, reads `Mouse.HoveredPart` and the left button, and cancels on Escape. `InputClaim` is now up for **any** controlled person while that lock is held (KIS or not): the claim has the pointer flag and Escape as a key, so the head sends the camera, the pointer and the buttons (the existing forwarder: nothing new in the head), and its own flight keys and Escape stand aside. One dictionary lookup per frame when no mod is linking (the old search of every part for a person with no KIS, which ran every frame, is now cached by root and part count).
3. **Things that had to be true for KAS's mode to work** (each found by running it, none by guessing):
   - `NativeModuleProvider.Hover`: the hover and camera clocks started at `long.MinValue`, so the clock difference **overflowed negative**: the hover throttle skipped every unforced call (only the harness's forced `KisFlightHover` ever worked: in the head nothing was ever hovered), and the parts took rays before any camera had been sent.
   - A `mesh = model.mu` part has the file's root object **as** its `model` transform (the original's loader renames it); we put it one level below, so KAS's path `plugNode/srcPartJoint` found nothing and the telescopic renderer threw in `OnStart` and on entering the linking state. The children now sit under `model` for the legacy `mesh` key only (after the clips are bound; the root's turn and scale go to `model`).
   - The part is active from the press of an event that starts a linking mode (the engine sends `OnUpdate`, which KAS's linking reads the pointer in, to active parts only) [H].
   - Stand-in members: `GameParameters.FlightParams.CanAutoSave`, `Physics.SphereCastAll` (the sweep along a link: the ground along the centre and the part colliders' bounds grown by the radius [H]), `Vessel.IsAnchored`, `ResetRBAnchor`, `MakeActive`.
4. **The link.**
   - *Undocked:* `PartJoint.Create` made nothing, so a bar joined nothing. It now makes one rigid `ConfigurableJoint` (marked `PeriapsisRigidBar`; every axis locked is also an unconfigured joint's default) on the host part connected to the target's body, and `SpecOf` turns it into a rigid vessel link between the two parts (`DemoFreePlaySession.VesselLinks`).
   - *Docked:* KAS couples the parts with `Part.Couple`. `Part.Couple` now turns the coupled part's tree round to hang from it (the original re-roots), `OnPartCoupled` (plan 2120) already moves the stand-in parts and now names the two parts it joined in `ExternalCoupleRequest`; the session merges the two vessels where they stand (`MergeVesselsAtJoin`): the world's own dock merge in its grapple mode (join two named parts, re-pose nothing; plan 606) with the vessels' current poses given (`World.TryDock(..., hostPose, targetPose)`), the landed ground point moved with the centre of mass, the piece removed (`ShiftIndicesAfterRemoval`, split out of `RemoveVesselCore`). A hook reeled home to the part it came off (plan 2120) keeps its old path (no part ids in the request).

Coordination with plan 2122 (winch rope ends, `NativeModuleProvider.Decouple.cs`): the one change there is the `ExternalCoupleRequest(...)` call in `OnPartCoupled` gaining the two part ids; the rope solving is not touched. The KIS files are not touched (`NativeModuleProvider.Input.cs` is the shared claim: the KIS path is the same code with the new linking branch added).

## Tests (`modhost/Tests/KasFromDllTests.cs`, `PERIAPSIS_MOD_CORPUS`)

- `Kas_part_window_on_eva_offers_the_attach_buttons`: the joint's window lists Extend to max, Retract to min, the link mode and "Attach to a vessel"; the tow bar offers "Attach to a vessel"; the pod offers Board and not the attach button.
- `Kas_eva_attach_to_a_vessel_by_click_joins_two_craft_undocked`: the button, the claim (pointer flag), the hover on the other craft's strut port, KAS accepting the target, a click: three vessels and one rigid vessel link.
- `Kas_eva_attach_to_a_vessel_by_click_merges_two_craft_docked`: the link mode set to DOCKED from the window, the same click: two vessels, the craft one vessel of five parts, no link.
- `Kas_winch_window_on_eva_offers_its_events`: the winch's window on EVA.
- **Fails without the fix: seen.** With the `sim/`, `modhost/Runtime` and `modhost/Stubs` changes stashed all three of the first tests fail (the window test at "Attach to a vessel" not found; the other two at the first press).
- Quick tier with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set: Data 1393, Sim 6312, ModHost 628, 0 failed. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.

## Outcome

On EVA the window of a KAS part shows what the original's shows (the joint and the tow bar: Extend to max, Retract to min, the link mode, "Attach to a vessel"; the winch: its cable events and "Open winches GUI", off beyond 2 m). "Attach to a vessel" starts KAS's linking mode, the camera and pointer reach it, a click on a strut port links the two craft, undocked as a rigid bar between two vessels, docked as one vessel.

## Open

- **The person's grab of the winch's connector** (`KASLinkTargetKerbal`, "Pickup connector"): the kerbal's own event has no window flags in the original's listing (gui and unfocused both off); how the original offers it was not found, so the grab and the plug are not done. The winch's window offers Detach and Eject connector and the cable events.
- **Not run with a real mouse or in the head** (the tests send the same states the forwarder sends); Escape cancelling KAS's link while the head's pause menu also takes Escape was not looked at.
- A merge is refused (the vessels stay linked as before, the stand-in parts already moved) when a part id is on both vessels; real craft ids are unique.
- The merged vessel's per-part records come from the world's dock merge; the two craft's separate thrust, staging and action groups were not checked after a KAS merge.
- Sphere casts against a part use the collider's axis-aligned bounds, so a turned neighbour blocks a link a little more than in the original.
- A spring or limited joint on a strut or the tow bar (steering, angle limits) is not simulated; only the rigid bar is.
