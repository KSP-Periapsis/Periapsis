# 017c-editor-offset-and-rotate.md — Nudge an attached part, keep the tree

**Status: IN IMPLEMENTATION.** Click-vs-pick-up is **locked** (Place /
Move / Rotate tools). Re-Root is specified so the strip matches the
original editor, then **left unimplemented**. Translation cap is
**1.0 m** from the attach-time pose (`EditorAssemblyDraft.OffsetLimitMetres`)
— playtest and lock. 017b hangar symmetry is playtested on
`editor-catalogue-attach`. This is not a new attach mode and not 018 I/O.

## Goal

A hangar **tool strip** chooses what a left-click on an already-attached
part means: **Place** (today’s pick-up), **Move** (slide on the node),
**Rotate** (spin on the node). The part stays a child of the same parent
on the same attach nodes. Coloured handles (RGB = the part’s own axes)
are the drag targets. Translation is capped at a distance from the node
that we will **playtest**, not guess; rotation is uncapped. A symmetry
copy makes the **same move relative to its own parent** — pull one 2×
tank off the core and its twin also recedes from the core.

A fourth button, **Re-Root**, sits on that strip so the chrome matches
the original editor. It does nothing in this plan.

## Why this is its own plan

017 pick-up **detaches**. Offset must **not**. 017b copies poses at
commit time; it does not edit a live group. Mixing this into 017b would
reopen pick-up and grouping. 018 only needs the final `AssemblyPose`s
the draft already stores.

## Current state this plan builds on

- Each draft entry already has an assembly pose **plus** parent/node
  keys. Attach-at writes a pose independently of the geometric mating
  pose, so an offset is a pose rewrite, not a new parent.
- Pick-up is a left-click on a placed collider (`PlacementController`
  idle → `DetachBranchBreakingSymmetry`). That click is **Place**-mode
  behaviour. Move and Rotate reuse the same raycast but must **not**
  detach.
- Poses are **absolute** in assembly space. Children of the moved part
  have their own poses; if only the clicked entry moves, engines stuck
  on that tank stay behind. The whole **subtree** has to take the same
  assembly delta.
- Symmetry groups (`SymmetryGroupId`) name the other copies. They may
  share one parent (ring around a tank) or sit on **different** parents
  (tree copied onto grouped tanks). "Away from the parent" is **not**
  a shared world translation.

## What we are trying to achieve

### Tool strip

Four buttons, default **Place**. Same highlight language as the
symmetry strip (green = on). This strip **redefines idle left-click**
on a part that is already in the tree:

| Tool | Click an attached part | Drag |
|------|------------------------|------|
| **Place** | Pick up that branch (017 today: detach, ghost in hand, siblings in a group are deleted) | In-hand follow / snap / commit |
| **Move** | Select it; show **translation arrows** only. Stay in the tree. | Drag an arrow: offset, clamped |
| **Rotate** | Select it; show **rotation rings** only. Stay in the tree. | Drag a ring: spin, uncapped |
| **Re-Root** | **No-op.** Button is visible and disabled (or inert). Do not change the draft root. | — |

Catalogue row / in-hand ghost **forces Place**: you cannot be placing a
new part while Move or Rotate is the click tool. Switching to Place
clears a Move/Rotate selection. Escape in Move/Rotate deselects; Escape
in Place still cancels the in-hand part.

A **parked** part (not connected to the root tree) is never a
Move/Rotate target. Idle click on it **always Place** — pick it up —
even if Move or Rotate is the highlighted tool. The strip does not
change; only that click is treated as Place.

The **root** is in the tree. Move/Rotate **do** select it (first tank
placed is the root — a dead click felt like the tool was broken).
Clamp is from its place-time pose. Place still picks it up.

Right-drag remains camera. Still right-click drop remains **in-hand
Place** only.

### Gizmo

- Move and Rotate are **separate tools**, not six handles at once.
  Move = three arrows. Rotate = three rings.
- Colours follow the usual axis convention: **red X, green Y, blue Z**.
- The axes are the **selected part's own** axes, not world/hangar axes
  and not the parent's. That is what makes 2× "both recede from the
  core" work: dragging the outward arrow on one copy is the outward
  arrow on the other copy too.
- Empty space click deselects. Right-drag stays camera. WASD/QE stay
  **in-hand Place** only.

### Attachment stays

- Parent entry, parent node, child node, group id: unchanged.
- The part is still on that node in the tree. Occupied-node rules still
  treat the stack/surface node as taken. This is not a re-snap and not
  a pick-up.
- Visual: the node discs stay where the parent says; the child sits
  offset/rotated from the mating pose.

### Translation limit, rotation free

- Measure translation from the **natural mating pose** (where
  `ComputeChildPose` / the last snap would have put the attach node),
  not from the hangar origin and not from the parent CoM.
- Cap the offset length. Playtest start: **1.0 m** from the attach-time
  pose (`OffsetLimitMetres`). Tune in the hangar, then lock the constant
  here. Do not invent a formula from part size until that test says we
  need one.
- Rotation has **no** cap. Any number of turns, any axis.

### Subtree

- Offset/rotate the selected part **and everything attached under it**,
  as one rigid branch, the same way pick-up already treats a branch.
- Do not walk the parent chain. The core stays put.

### Symmetry copies

- Editing one grouped part edits **every other member of that group**,
  each in **its own parent frame**.
- The delta is the selected part's **local** translation/rotation
  (the gizmo drag), applied to each sibling as a local transform, then
  that sibling's subtree follows.
- Worked example: Mirror 2× tanks on opposite hulls. Drag the selected
  tank along its outward axis. The other tank moves along **its**
  outward axis. Both get further from the parent. A world-axis drag
  that moved both copies the same hangar direction would walk one in
  and one out — that is the failure mode this rule exists to prevent.
- Same-parent ring (3×/4×/8× around one tank): same local delta on
  each copy, so they all climb, recede, or spin together around that
  tank.
- Different-parent group (branch copied onto grouped tanks): same
  local delta on each copy relative to **that copy's parent**.
- Count-1 / ungrouped: only the selected branch moves.
- This is **not** pick-up. Other copies are not deleted.

### What this is not

- Not pick-up (that still breaks the group and takes the branch in
  hand).
- Not a new snap to a different node.
- Not re-running Mirror/Radial even-split from scratch (that would
  walk copies around the ring). Local delta on each existing pose.
- Not offsetting parked parts — they have no node. Clicking one still
  **picks it up** (Place), whatever tool is selected.
- Not leaving the root unselectable — Move/Rotate work on it (place-time
  clamp). Place still picks it up.
- Not **Re-Root** (changing which entry is index 0 / the craft root).
  The button exists so the strip is complete; behaviour is a later plan.
- Not `.craft` `attPos` / extra keys beyond the pose the draft already
  has. 018 writes whatever `AssemblyPose` is sitting there.

## Scope decisions

1. **Part-local RGB gizmos**, not world axes. Required by the 2×
   "both recede" example. A later world/parent-axis toggle is a
   future enhancement, not v1.
2. **Live while dragging**, clamped every sample, committed to the
   draft on mouse-up (or continuously — either is fine if the preview
   matches the draft at the end of the drag). Escape during a drag
   restores the pose at mouse-down.
3. **Offset limit is playtested**, one scalar for v1, from the natural
   mating pose. Document the number in this plan once it feels right.
4. **Move/Rotate on the root tree, including the root.** Parked parts
   have no node to offset from; a click on one is always Place
   (pick-up), ignoring the highlighted tool. The root uses the same
   gizmos; clamp is from its place-time pose.
5. **Click meaning is the active tool** (locked). Place = pick-up.
   Move = translate gizmos. Rotate = rotate gizmos. Re-Root = shown,
   disabled, no draft change.
6. **Re-Root is documented, not built.** Do not parent-walk, do not
   shuffle `Entries[0]`, do not retarget `ParentEntryId` of former
   siblings. A later plan can light the button.

## Open questions (do not block the strip)

1. **Gizmo vs orbit:** right-drag is camera. Left-drag on a handle is
   Move/Rotate. Left-click empty deselects. Still-right-click drop
   stays in-hand Place only.
2. **Stack vs hull:** same gizmos on both. Limit still from the mating
   pose. Hull-snap meridians (017b) are a **placement** aid; they do
   not re-quantize an offset after the fact.
3. **Keys for Place/Move/Rotate** (the original editor binds them).
   Not required for v1; the buttons are enough. Do not bind Re-Root.

## Solution

A hangar **editor tool** (Place / Move / Rotate, default Place) lives
on a small strip next to symmetry. Re-Root is on that strip, inert.
`PlacementController` idle click **branches on the tool**, then on
whether the hit is in the root tree: Place always detaches as today;
Move/Rotate select only an attached child; a parked hit **detaches
anyway** (Place). Catalogue pick and in-hand state snap the tool back
to Place.

A gizmo controller owns the selected entry and draws either arrows or
rings.

On handle drag: convert the mouse delta to a part-local translation or
rotation; apply it to the selected entry's assembly pose and, with the
same assembly-space rigid motion, to `GetSubtree` descendants; if the
entry is grouped, apply the **same part-local** delta to each other
group member and *their* subtrees (each member uses its own current
pose as the local frame). Clamp translation so the selected part's
offset from its natural mating pose stays inside the playtested
radius; apply the clamp in that part's parent frame, then rebuild
sibling poses from the clamped local delta so the group cannot
desync. Rebuild the preview every sample, same as after attach.

Natural mating pose for the clamp: recompute from parent pose + parent
node + child node (`ComputeChildPose`) when those nodes exist; for
surface attaches that were placed at a hit (not a stack mating), use
the pose captured at commit as the "zero offset" rather than inventing
a second surface projector.

Sim-side, keep this as pose math on the draft (no UnityEngine in
`sim/`). Unity only draws handles and turns drags into a local delta.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | Select-time query for natural mating pose; apply a local delta to a branch; apply that delta across a group without dissolving it. |
| `sim/Craft/EditorSymmetry.cs` or a sibling type | Modify/New | Part-local delta mapped onto each group member. Tests can lock the 2× "both recede" case here. |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` | Modify | Branch follows; group members recede from their own parents; clamp; rotation uncapped; parent/node keys unchanged. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/` (tool strip) | New or extend `SymmetryToolbar` | Place / Move / Rotate / Re-Root. Re-Root visible, not wired. Same green highlight as symmetry. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/` (gizmo script) | New | Move: RGB arrows. Rotate: RGB rings. Drag → local delta. Not a flight gizmo. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` | Modify | Idle click is Place-pick-up, Move-select, or Rotate-select. Gizmo handles do not pick up. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify | Rebuild preview after an offset sample. |

## Implementation Order

1. Draft: local-delta on one branch; tests that children follow and
   parent/node keys do not change.
2. Draft: same delta across a group (shared parent and different
   parents); the 2× recede test.
3. Clamp from natural mating pose; playtest the scalar.
4. Tool strip (Place default, Move, Rotate, Re-Root disabled).
5. Gizmos + selection; wire drags to (1)–(3).
6. Idle click switched by tool; confirm Place pick-up, right-orbit,
   in-hand WASD, hull snap, and that Re-Root never mutates the draft.

## Verification

### Functional (Editor)

1. **Place:** click an attached tank — it leaves the tree (pick-up),
   same as 017.
2. **Move:** click that tank — gizmos (arrows), it stays a child. Pull
   an arrow: it slides, node still occupied. Pull further than the cap:
   it stops.
3. **Rotate:** rings, spin many turns, no clamp, still attached.
4. Engine on that tank: the engine rides with Move/Rotate.
5. Mirror 2× on a hull, Move: pull one copy away from the core; the
   other copy also moves away from the core, not in the same world
   direction.
6. Switch back to Place, click one 2× copy: pick-up still deletes the
   sibling (017b). Move must not have changed that.
7. **Re-Root** button does not highlight as a working tool and never
   changes `RootEntryId` or parent links.
8. Root part in Move/Rotate: gizmos, clamp from place-time pose. Place
   still picks the root up.
9. Parked part while Move or Rotate is highlighted: click picks it up
   (Place). No gizmo. The strip stays on Move/Rotate.

### Unit

- Group of two on opposite sides of one parent: local +outward on A
  increases both distances to the parent.
- Group of two on two sibling parents: each recedes from **its**
  parent.
- Clamp rejects a translation that would exceed the radius; rotation
  of any size is accepted.
- Parent/node keys identical before and after.

### Regression

017 attach, free-place, root pick-up, hull snap, 017b Mirror/Radial
ghosts and pick-up-breaks-group. `dotnet test Periapsis.sln`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Place click no longer picks up | High | Tool default is Place; only Move/Rotate change click |
| Re-Root wired by accident | High | Button disabled; no draft API for it in this plan |
| World gizmos invert 2× | High | Part-local axes only in v1 |
| Absolute poses leave children behind | High | Always transform `GetSubtree` |
| Clamp feels wrong | Medium | One scalar, hangar playtest, then write the number here |
| Gizmo vs placement raycast | Medium | Handles on Ignore Raycast for placement; their own mask while selected |
| Surface "natural pose" is fuzzy | Medium | Zero = pose at the moment of attach, not a re-projected hull hit |

## Future Enhancements

1. **Re-Root:** click an attached part, it becomes draft index 0; old
   parent chain inverts so the tree stays one piece. Explicitly **not
   this plan** — strip button only.
2. World-axis / parent-axis gizmo toggle.
3. Offset of parked parts (no node cap).
4. Keyboard shortcuts for Place/Move/Rotate, once the buttons feel
   right. Still no Re-Root key.
5. Persist a dedicated offset field in `.craft` if 018 finds one; until
   then the assembly pose is enough.

## Out of scope

- **Re-Root behaviour** (button chrome only).
- Changing which node the part is on.
- Pick-up, symmetry commit, hull 8-way snap (already 017 / 017b).
- `.craft` I/O (018).
- Reproducing original editor chrome beyond the four tool names.

## Depends on

- 017 (tree + attach-at poses).
- 017b (groups; local delta must not dissolve them).
