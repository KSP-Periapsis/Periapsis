# 022c-interactive-markers.md — Interactive Markers

**Status: implemented.** Markers, synthesized hover/click, hub hint UI. Labels retuned in `022e`:
world-space TMP (font size 30) parented under SimHost so the body mesh cannot shrink them.
**Created:** 2026-08-30
**Part of:** `docs/plans/022-scene-flow-and-interaction.md` (read it first — architecture and shared decisions live there)
**Depends on:** `022a`, `022b`

## Goal

The structures at the space center become places you can go. Hovering one highlights it and names
it; clicking the assembly building opens the editor; clicking the pad launches the selected craft.
The loop is still one-way after this part — coming back is `022d`.

## Problem

`022b` leaves the site inert: correct geometry, correct rotation, nothing to do. The world scene
also has no UI that belongs to the hub, so there is nowhere to say "you have no craft selected".

## Solution

**`InteractiveMarker`** is one clickable structure and owns everything about being clickable: a
collider sized to its mesh, a billboarded TextMeshPro label above it, a hover state that scales to
1.1× and raises the material's emission, and hover/click sounds. It exposes a click event; it knows
nothing about what clicking means.

**Sound is synthesized, not shipped.** No audio assets exist in this project and none may come from
the reference install (`CLAUDE.md`, prohibition 6). The hover and click sounds are short envelopes
generated into an `AudioClip` at runtime. Hover must fire once on entry, not every frame the pointer
rests on a structure.

**Visual specifics stay serialized** — colour, size, hover scale, glow strength — so the look is
tuned in `022e` without a code change.

**Marker actions live in the controller, not the marker.** `SpaceCenterController` wires each
structure's click:

- *Assembly building* → load the `VesselEditor` scene. One-way for now.
- *Launch pad* → if `WorldState.SelectedCraftPath` is set, call the spawn-on-pad entry point `022a`
  added to `DemoFreePlayHost` and switch to Flight; otherwise show the hub's message. A missing craft
  is a message, never an exception, and never a silent no-op.

**`SpaceCenterUI`** carries the hub's own screen text: which controls do what, and the "no craft
selected" message. Visible only in SpaceCenter mode, following the construction style of the existing
UI scripts rather than introducing a new UI approach.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs` | New | Collider, label, hover scale/glow, hover/click sounds, click event |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterUI.cs` | New | Hub hint text and the no-craft message |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | Modify | Attach markers to structures; wire clicks to actions |

## Implementation Order

1. `InteractiveMarker` standalone, click logging its label. Testable in any scene.
2. Runtime-synthesized hover and click clips.
3. `SpaceCenterUI`.
4. Wire markers onto `022b`'s structures and connect the two actions.

## Verification

**Functional**

| Step | Expected |
|------|----------|
| Hover a structure | Scales to 1.1×, glows, hover sound once per entry — not once per frame |
| Move off | Scale and emission restore exactly |
| Click | Click sound; action fires |
| Click the assembly building | `VesselEditor` loads |
| Click the pad with a craft selected | Craft spawns on the pad, physics runs, Flight mode |
| Click the pad with nothing selected | Hub message; no spawn; no exception |
| Labels at any camera angle | Always face the camera, legible against terrain and sky |

**Regression:** the rotation check from `022b` still passes with markers attached — a billboarded
label must not drag its structure out of body-fixed placement. Editor → Launch unaffected.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Hover scaling fights the screen-size floor `022b` applies each frame | Medium | Apply hover scale on a child transform, so the placement code keeps sole ownership of the structure's own transform |
| Synthesized audio sounds unpleasant | Low | Short, quiet envelopes; volume serialized; `022e` tunes them |
| Pointer hit detection across the two camera rigs | Medium | Markers are interactive only in SpaceCenter mode; disable their colliders on exit |
| Clicking through UI onto a structure behind it | Low | Check the pointer is not over UI before dispatching, as the existing UI scripts do |
