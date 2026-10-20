# 403-crew-interiors.md — Crew interiors and the first-person (IVA) view

**Status:** DONE (2026-10-20). Godot head (Unity frozen, ADR-017); the reader and the rules are in `data/` and `sim/`. **Branch:** `403-crew-interiors`. Picks up the backlog stub `crew-iva-portraits`; what is left of it stays there.

## Goal

A person aboard can be seen where they sit. Pressing C in flight steps the camera from the external view into first person in the first occupied seat of the controlled craft, then into each further seat in turn, then back to the external view. In first person the player sees the part's own interior built from the install's data (the room's shell, its seats and its props: gauges, switches, the pilot's stick) with the crew sitting in their seats, animated by plan 352's clips; the mouse turns the head; the windows show the real outside world (the craft's other parts, the ground, the sky) because the camera is inside the one world. The interior is built only while it is looked at and freed when the view leaves it; an external view costs nothing for it.

## Problem

- Plan 352 left the crew as live portraits on a backdrop of their own; nothing draws a part's interior, a seat, or a first-person camera (`docs/plans/backlog/crew-iva-portraits.md`).
- The data is in the install and unread: each crewed part's `INTERNAL { name }` names a space in a `Spaces` folder; the space (`internal.cfg`, or `mk1pod_Internal.cfg`) lists `MODEL` blocks, `InternalSeat` modules (the transform a person sits at), `InternalCameraSwitch` modules (window cameras) and several hundred `PROP` placements; each prop is a `Props` folder `prop.cfg` with a model. Nothing in the config says how the room's axes sit in the part's, or what an instrument does.

## Solution

**Reader (`data/Interior`, shared, new).**
- `InternalSpaceDefinition` (name, `MODEL` blocks with their texture replacements and placement, seats, window camera switches, placed props), `InternalPropDefinition` (the prop's model: its `MODEL` block, else the `model.mu` beside the config), `InternalSpaceCatalogue.Load(gameData)` (every `Spaces` and `Props` folder under GameData, one and two levels down so the expansions are read), `InternalNameOf(part)`. The overlay `Mask` and `Border` models of the shared overlay folder belong to the original's picture-in-picture frame and are not built. A space with no `MODEL` block (the deprecated first pod's) uses `model.mu` beside its config.
- `InteriorFrame.InteriorToPart` `[P]`: the quarter turn about x then half turn about y that puts the room's axes in the part's. No file states it. It is measured over the 23 crewed parts with an interior (see Outcome) by scoring each of the 24 axis-aligned turns by how much of the room's shell lies inside the part's hull, and checked by the pictures.

**Rules (`sim/Presentation/IvaRules.cs`, new).** `IvaSeating.Occupied` (who sits in which seat of which part, in assembly order; more people than seats seats the first), `IvaCycle` (external, seat 0 .. n-1, external; the same person's seat is kept when the seats change), `IvaLookRules` `[H]` (turn and zoom limits).

**Godot (`godot/Scripts/Iva`, new).**
- `InteriorNodes` builds a space from its models and props with the model builder the parts use: a node under the part's holder placed by `InteriorFrame`, the shell and props as meshes (a depth-mask or glass surface is not drawn, it only exists in the original to hide the outside), the model's own lamps switched on at a low energy, the seats found by name in the built tree. Props are drawn at rest (an instrument's module is not read).
- `IvaView` is the state machine: the C key (`camera.cycle_iva`, bound to C in the shared catalogue) steps `IvaCycle`; entering builds the interior of the seat's part (once per part, freed on leaving), seats a figure in each seat from `CrewFigureLibrary.CreatePortrait` (so they play plan 352's body, head and face layers, with the vessel's g-load mood), hides the part's exterior while its interior is looked through, hides the viewer's own head (the figure's own `IVA EyeTransform` node is the eye), and each frame moves the camera to the eye with the mouse-look rotation on top of the seat's facing. The right button turns the head; the wheel zooms; the map view, a staging that changes the seats, or a control switch to a person ends the view.
- A harness scenario `iva` (`IvaCheck`): per space the three target parts (the Mk1 Command Pod, the Mk1 Cockpit, the Mk1-3 Pod) are entered, pictures taken, counts and costs read.

**Performance.** Nothing is built until the key is pressed; entering builds one part's interior and its figures (each figure ~80 ms, built one per frame); leaving frees them. Figures seated in a part update at 20 Hz and only the nearest few in a big cabin. The view's own frame cost is measured in the harness.

**Not done on purpose (stays in the backlog stub).** Live instruments (`InternalNavBall`, altimeters, switches), the window camera switches (the head's wheel and `[`/`]` do not jump between a space's own camera nodes), other crewed parts' interiors seen from outside, the slim-suit in-cockpit rigs, the five unbound clips.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Interior/*.cs` | New | Space, prop and catalogue readers; the room-to-part turn `[P]` |
| `data/Model/MuReader.cs`, `MuMeshExtractor.cs`, `MuTextureTable.cs` | Modify | Camera chunk is 45 bytes; the close marker after it is read |
| `data/Settings/InputActionCatalog.cs` | Modify | `camera.cycle_iva` on C |
| `sim/Presentation/IvaRules.cs` | New | Seating, cycle, look limits |
| `godot/Scripts/Iva/InteriorNodes.cs`, `IvaView.cs`, `IvaCheck.cs` | New | The interior as nodes; the view; the scenario |
| `godot/Scripts/CrewFigureActor.cs` | Modify | Head hiding for first person, seated tick at a rate |
| `godot/Scripts/ModelBuilder.cs` | Modify | Skip depth-mask surfaces on request |
| `godot/Scripts/VesselNodes.cs`, `FlightInput.cs`, `OrbitCamera.cs`, `Boot.cs`, `Harness.cs` | Modify | Part holder by id, the key, the camera override, wiring, scenario |
| `tests/Periapsis.Data.Tests/InternalSpace403Tests.cs`, `InternalFrame403Tests.cs`, `tests/Periapsis.Sim.Tests/IvaRules403Tests.cs` | New | Reader census; the frame's measurement; the rules |
| `docs/32-internal-spaces.md`, `docs/00-project-plan.md`, `godot/README.md`, `docs/plans/backlog/*` | New / modify | The format as read, the `[P]` rule, the remainder |

## Implementation Order

1. Reader and its census; the frame measurement. 2. Sim rules. 3. `InteriorNodes` and a first picture of the Mk1 pod's room with the part's exterior beside it to fix the frame. 4. `IvaView`, the key, the camera override. 5. Figures seated, head hiding, mood. 6. Harness scenario, pictures of the three parts, costs. 7. Coverage of all crewed parts. 8. Docs; targeted then full tests; merge.

## Verification

- Data: every crewed part with an interior resolves its space, models, seat transforms and props (23 of 23 parts, 62 of 62 seats, 824 of 824 placed props); the frame turn is the best uniform turn of the 24.
- Sim: the seating, the cycle, the limits.
- Harness `iva`: for each target part the view is entered, the camera is at the eye (inside the room's shell), each seat has a figure whose seat transform it sits at, the window pictures show the outside; the cycle returns to the external view; the interior is freed on leaving (node count back to the start); frame cost with and without.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| The room-to-part turn is measured, not stated | Medium | Labelled `[P]`; checked against the pictures on the three targets; the harness reports the shell's share inside the hull for every crewed part |
| Interiors drawn with the sun's light, not the original's internal lighting | Low | The model's own lamps are lit; the look is judged by the pictures |
| A 16-seat cabin builds 16 figures | Medium | Built one a frame, updated round-robin at a low rate |
| Props are static | Low | Said so; instruments stay in the backlog stub |

## Future Enhancements

1. Live instruments and switches. 2. Window camera nodes. 3. Slim-suit in-cockpit rigs. 4. Other vessels' interiors through windows.

## Outcome

(Pictures show install content and are not committed.)

- **Coverage (`iva-spaces`, install-backed):** 24 crewed parts, 23 with a room; **23 of 23 rooms built, 62 of 62 seats found, 824 of 824 props placed, 23 of 23 eyes inside their room**, a figure in each seat of the small rooms. Per-space table in `docs/32` section 7. Data census: 23 of 23 models parse, 62 of 62 seat transforms are nodes of their space's models.
- **The three targets (`iva`):** Mk1 Command Pod, Mk1 Cockpit and Mk1-3 Pod: the panel with gauges, switches and navball in front of the eye, the sky or the pad through the windows, neighbours seated beside, the viewer's head hidden, the C key cycling every seat and back, the part as it was after (node counts 371, 568, 822 equal before and after). Mouse look, zoom and the step out are in place; the harness turns the head by `SetLook`. A room lost under the view (a vessel rebuild) is built again within a frame (step `rebuilt`).
- **Found on the way (data bug):** the `.mu` camera chunk (tag 30) is 45 bytes and its object's close marker follows it; it had been read as one 49-byte chunk, so every camera object swallowed its later siblings (88 cameras in 20 interior models). Seats inside their rooms: 58 of 58 after, 49 of 58 before; the room-to-part turn then fits best on 22 of 23 parts (mean share 0.979, next 0.958). `docs/02` section 8.9.1 "Correction", `MuReader`, `MuMeshExtractor`, `MuTextureTable`.
- **Cost:** room build 66 to 117 ms the first time (18 ms again), the viewer's figure about 15 ms, the others one a frame; in the seat 0.3 ms a frame for one person, 0.9 to 1.2 ms for three; frame 16.8 to 18.2 ms, 16.7 to 18.4 and 17.0 to 18.8 on a shared machine. Nothing is built before the first press.
- **Tests (2026-10-20, `PERIAPSIS_KSP_INSTALL` set, full `dotnet test Periapsis.sln`):** Data 1318 of 1318, Sim 3564 of 3564. New: 9 Data (`InternalSpace403Tests`, `InternalFrame403Tests`), 8 Sim (`IvaRules403Tests`).
- **Not done:** live props, window cameras, the room's own lighting and overlay, slim-suit rigs (stub `crew-iva-portraits`). Some props draw a white quad where the original renders an image.

