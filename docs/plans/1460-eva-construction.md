# 1460: EVA construction mode (inventory roadmap step 9)

**Status:** IN PROGRESS (owner said go ahead, 2026-11-03). Roadmap step: [`inventory/09-eva-construction.md`](inventory/09-eva-construction.md). Plans 451 (pick up, place, kits) and 460 (inventory performance) built what this stands on. Godot head only.

## Problem

A person outside can carry parts and put them on the ground (plan 451) but cannot build: no part can be attached to, moved on or taken off a vessel in flight.

## Rules (public wiki "EVA Construction Mode" page, version 1.11; the install has no keys for them, so every number below is `[P]` and a setting)

- **Engineers only.** Any other crew member has the inventory window but cannot build.
- **Reach about 10 m** to the part or vessel worked on.
- **Mass limit by gravity.** A lone engineer on Kerbin's surface lifts 60 kg; the limit grows as gravity falls (Mun 380 kg, Minmus 1.2 t: 60 kg x 9.81 / g). Each other person outside within reach adds another 60 kg (scaled the same way). **In space there is no limit.** (`ConstructionMassLimit`, `ConstructionKgAtHomeGravity`.)
- **The root part cannot be moved or removed.** A part that holds other parts cannot be picked (single parts only, no subassemblies). `[P]` wiki: "only single parts can be handled".
- No symmetry. No construction on a command seat. A ladder is fine.
- Welding is out of scope.

## Design

1. **Slice 1, the sim.** `sim/Craft/PartAttach.cs` is the pure rule: leaf test, `Detach`, `Attach` (stack node through `EditorPlacement`'s mate rules and ghost pose, surface through `EditorSurfaceAttach`), links on both parts, a new `PartBlockList` each time (AGENTS.md: lists are replaced, never edited). `World.ReplaceParts` carries the per-part records of a vessel (every `KeepForParts` map) and its dry mass and tanks, and shifts the rails and the held ground point by the centre-of-mass change. The session's `ConstructionAttach`/`ConstructionDetach` wrap it with the gates, drop the vessel's physics copy (`_unpacked`) and, for the primary vessel, go through `CommitFreshPrimaryParts` with its follow-path caches.
2. **Slice 2, placement from inventory.** The item comes out of the person's own slots or a container within reach; the gate order is mode, engineer, reach, mass limit, mate legality; nothing changes on a refusal.
3. **Slice 3, moving.** A part off one node onto another is detach plus attach as one step that puts the part back where it was on a refusal.
4. **Slice 4, the UI.** A crane button in the crew window toggles the mode; a grid of the carried items; the editor's gizmo reuse for offset and rotate; a harness scenario that places and removes a part on EVA.

## Labelled guesses (`[H]`)

Where a removed part goes (into the person's slots when it is storable and fits, else it lies beside the person as a free item, as plan 451 places one); the contents of a stored part are not kept (a stored part has no tank contents in the snapshot this build reads); parts that "cannot be manipulated in space regardless" are not known (no key in the install) and none is refused.

## Tests

See the task doc.
