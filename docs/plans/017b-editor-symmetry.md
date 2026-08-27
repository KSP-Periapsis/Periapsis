# 017b-editor-symmetry.md — Place once, copies follow

**Status: IN IMPLEMENTATION (playtested).** 017 is Editor-verified on
`editor-catalogue-attach`. The Goal and “What we are trying to achieve”
sections below are the product spec from hangar playtesting. Mirror
even-splits around the parent’s **rendered** cylinder (body-local +Y);
Radial is 2× same-side 180°. Older guesses (orbit about craft origin,
pick up the whole group, copy onto grouped siblings at 1×, hardcoded
assembly axes, Radial N-fold) are superseded.

## Goal

In the hangar, place a part (or a whole branch of parts) once, and have
the editor stamp extra copies around the part you are snapping to.
**Mirror** even-splits around that parent’s cylinder. **Radial** is
2× only: a 180° pair that moves both copies toward the same side.
Count 1 is a single part. Pick-up is a tree branch. No `.craft` write
in 017b; groups live on the draft so 018 can emit `sym` / `symMethod`
later.

## What we are trying to achieve

This is a hangar building aid, not a file-format exercise. The craft is
a **tree**: a tank with something stuck on it is one branch. Symmetry
is a **placement tool** that stamps extra copies of whatever is in your
hand around the part you are attaching to. It is not “the group is the
unit of everything.”

### Placement tool

- A strip on screen: **Mirror** or **Radial**. **R** flips the two.
  Count **1** means no extras — one ghost, one commit.
- Extra ghosts appear **only while snapped to another part**. Free-floating
  in empty space is one ghost. Do not sprinkle copies around the hangar
  origin.
- Count 2+ is **hull / edge attach only** (`node_attach`). Never stack
  nodes. Pivot is always the **parent you are snapping to**.
- **Hull angle snap** (toolbar **Snap**, **C** to toggle): the in-hand
  part's azimuth around the parent cylinder locks to **8 meridians**
  (45°). Height along the tank stays free. Extra copies still fan with
  the current Mirror/Radial count from that snapped pose — only the
  first part is quantized. **Alt** held bypasses snap for this hover.
- **Mirror** is an **even split around a cylinder**. The axis is the
  snap parent’s own cylinder (detect it from that part — a standing
  tank and a lying-down tank use different world axes because the
  *parent* is oriented differently). Copies are equally spaced on that
  ring. Count **1 / 2 / 3 / 4 / 6 / 8**. **X** walks that list. 2× is
  opposite sides of the cylinder; 3× is three around it; and so on.
  Three tanks around an existing tank is **Mirror**, not Radial.
- **Radial is 2× only** (plus 1 = off). Same stack as Mirror (height
  along the tank is shared). The pair goes toward **world ±X** when the
  target tank stands along Y, and **world up/down** when it is lying
  down. Hide or ignore count 3/4/6/8 while Radial is selected; **X** on
  Radial is 1 ↔ 2.
- Do not hardcode assembly +Y / +X / +Z as “the” Mirror or Radial
  axis. Read the axis from the parent part.
- A **branch** in hand (picked-up tank plus the part stuck on it, or a
  Shift-duplicate of a subtree) fans as a **whole tree**. Each ghost is
  the full branch; commit stamps N copies of that tree. Count 1 still
  places just the one branch.

### The craft is a tree

- Clicking a part picks up **that branch**: the clicked part and
  everything attached under it. Not the parent chain into the core.
- If that part is one of a symmetry set, the **other copies (and their
  branches) are deleted**. You keep the branch you clicked. Cancel
  restores only that branch. There is no separate “break symmetry”
  button — pick-up is the break.
- Count **1** onto a part that is already in a set stays **1**. The
  existing group does not force extras, and the new part does not join
  that group.
- Onto a grouped part you may use **only 1× or the same N as that
  group**. Matching N copies the in-hand part (or whole branch) onto
  each sibling — mirroring the tree, not fanning around the one parent
  you clicked. Any other count is treated as 1×. The new copies are
  their own group.

### What this is not

- Not “pick one wing, both wings come with you.” That fought the tree.
- Not “stick an engine on one radial tank and it appears on all of
  them unless the count is 1.” 1× must stay 1×.
- Not copies around the craft origin. Around the **target part**.
- Not stack-node symmetry. Around = on the hull.
- Not `.craft` I/O (`sym` / `symMethod` / `mir`) — 018.

## Scope decisions

1. **Mirror owns the ring counts; Radial is 2× only.** Mirror: 1 / 2 /
   3 / 4 / 6 / 8 even-split around the parent cylinder. Radial: 1 or 2.
   Corpus (`01` §12.6.1) legal *group* sizes stay 2, 3, 4, 6, 8; 1 is
   the tool off-state, not a group. A Radial pair is still a group of 2.
2. **In-memory groups on `EditorAssemblyDraft` now; no file I/O.** 018
   writes `sym` / `symMethod` (W8). Loading a stock craft *as* groups is
   018 once the draft can hold them.
3. **Pivot is the snap parent, not the craft origin. Axis comes from
   that parent.** Mirror = even split around the parent’s cylinder
   axis (detect from the parent part’s orientation / length). Radial
   2× = 180° but both copies toward the same side — not the opposite
   points on that cylinder. Do not invent a second hangar plane; do
   not bake “Mirror is always +Y.”
4. **Onto a grouped part: 1× or the same N as the group.** 1× is a
   single child on the clicked member. Matching N copies the tree onto
   every sibling (`MapByParent`). Other counts are not allowed.
5. **Pick-up is a tree branch and breaks the set.** Clicked part + its
   subtree come with you; other group members and *their* subtrees are
   deleted. Size 1 is not a group. Shift-duplicate copies a subtree
   only and does not delete siblings. A held branch can be placed with
   the current count (full trees, not just the root).
6. **Do not interpret `mir`.** `[H]` in `01` §12.6.1; 018 may round-trip
   the literal. 017b never reads it.
7. **`symMethod` is last-used tool, not group proof.** Persist method +
   count on the draft session even for ungrouped parts.

## Current state this plan builds on

- **017 placement.** `EditorAssemblyDraft` is a mutable tree: root, attach,
  attach-at, free-place, detach-subtree, restore. No group field. Occupied
  stack nodes are exclusive; `node_attach` is not. `PlacementController`
  snaps a single in-hand clone, commits one entry, Shift-click duplicates
  a subtree, pick-up takes a subtree. Extra clones already exist for
  subtree ghosts (`_inHandExtraClones`) — symmetry ghosts should reuse
  that slot, not a third instantiation path.
- **Frames.** Poses in the draft are assembly space. The editor hover path
  mates in rendered body space and converts back with
  `CraftAssembly.BodyToAssemblyPose`. Symmetry operators belong in
  **assembly space** (pure sim, no Unity). Apply them to assembly poses,
  then let the existing snapshot/preview path render. Do not reimplement
  the assembly↔body change of basis.
- **`.craft` symmetry keys (`01` §12.6.1).** `sym` is a fully-connected
  set: each member lists every *other* member (`N−1` lines). `symMethod`
  is `Mirror` or `Radial` on every part. Poses are independent baked
  values — the original game does not re-detect geometry. A writer that
  only stores final poses loses editability. 017b must not drop groups
  on the floor of the draft.
- **No parser for `sym` yet.** `data/Craft` does not read these keys.
  That stays 018 unless a tiny typed enum for `Mirror`/`Radial` is
  useful in `sim/` now (it is: the draft's last-used method).

## Solution

### 1. Pure operators, Unity-free

A small sim type computes the N poses of a symmetry family
(`ImagesAbout`). The hangar mates and draws parts in **body** space
with mesh-local +Y as the stack, so the cylinder is **that parent’s
body-local +Y**, not assembly +Y. Mirror: N-fold even split about that
axis (N in {2,3,4,6,8}). Radial: only N=2, 180° about the outward
axis so both copies stay on the same side of the cylinder (waist
attaches that would not move get a quarter-turn around the cylinder
instead of Mirror’s antipode). Cite `01` §12.6.1 for Mirror group
sizes. No Unity types.

### 2. Group membership on the draft

Each draft entry may belong to at most one group (an opaque id). A
group is the set of entries sharing that id — fully connected in memory,
matching how `sym` will be written (every member names every other).
Operations:

- Creating a group from a set of just-placed entries (size ≥ 2).
- Looking up the group for an entry (empty if ungrouped).
- Removing an entry updates the others; if fewer than two remain, the
  group dissolves.
- Last-used method and last-used radial count live on the draft (session
  tool state), independent of whether the current in-hand part is grouped.

Pick-up in 017 walks a **subtree**. 017b: clicking a grouped part
**deletes the other group members (and their subtrees)** and then picks
up only the clicked subtree. Shift-duplicate stays subtree-only and
does not delete siblings. Do not walk parent-chains into the core.

### 3. Placement: extra ghosts, then N commits

While placing, if the tool is Mirror or Radial-N>1, spawn extra preview
clones (same `PartRegistry` path as subtree ghosts) at the operator
images of the in-hand pose. They follow the cursor/snap of the primary;
they are not independently snappable.

On commit:

- Place the primary as 017 already does (attach, attach-at, or free),
  including its in-hand subtree if the user is holding a branch.
- For each other image: attach another copy of that same tree to the
  **same snap parent** (hull), at the operator pose. Skip a copy that
  cannot land. If two or more **roots** landed, form a group of those
  roots; matching descendants across copies get their own groups.
- Occupied-node skip stays for stack nodes; `node_attach` is never
  exclusive.

If the primary is being attached **onto a part that is already in a
group**, count 1 places only that one child (decision 4). Count 2+
fans extras around *that* parent (hull-mount), forming a new group —
they do not join the parent’s group.

### 4. Tool UI

A small code-built strip (same construction style as `PartCatalogueUI`:
no prefabs), not under a folder named `Editor/`. Mirror / Radial.
Mirror shows count 1 / 2 / 3 / 4 / 6 / 8 (**X** walks that list).
Radial shows 1 / 2 only (**X** is 1 ↔ 2). **R** toggles Mirror ↔
Radial; switching onto Radial with count 3+ clamps to 2. Do not steal
WASD/QE (in-hand rotate) or right-drag (camera). Persist the choice on
the draft for the session so the next part starts with the same tool
(`symMethod` as last-used).

### 5. What 018 will consume (forward reference only)

Each grouped entry's id, part name, pose, parent/node, and the set of
other members' ids. Method on every entry (grouped or not). 018 maps
entry ids to `partName_instance` tokens and emits `sym` lines as the
fully-connected set. 017b does not write files and does not parse
`.craft`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorSymmetry.cs` | New | Pure Mirror / Radial pose images in assembly space. |
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | Group id on entries; create/lookup/dissolve groups; last-used method and count; pick-up = break group, take subtree. |
| `tests/Periapsis.Sim.Tests/EditorSymmetryTests.cs` | New | Mirror even-split about parent cylinder; Radial 2× same-side 180°; Mirror counts 2/3/4/6/8 only. |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` | Modify | Group create/dissolve; pick-up deletes siblings and takes the clicked branch. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` | Modify | Extra ghosts from operators; branch copies; 1× stays 1×; pick-up breaks the set. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/SymmetryToolbar.cs` | New | Code-built Mirror (1/2/3/4/6/8) / Radial (1/2); X count, R mode. |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Add the toolbar to the vessel-editor scene. |
| `docs/00-project-plan.md` | Modify | Record 017b once merged (M2 editor row). |

## Implementation Order

1. `EditorSymmetry` + tests. No Unity. Unblocks placement math.
2. Draft group membership + last-used tool state + tests. Still no Unity.
3. `PlacementController`: ghosts only on snap; hull-only when N>1;
   full-tree copies; pick-up breaks the set. Do not fight subtree
   extras with a second clone list unless a held branch must fan.
4. `SymmetryToolbar` + SceneBuilder + X count + R axis.
5. Manual Editor verification (below). Human-only.

## Verification

### Unit / `dotnet test`

- Mirror N about a parent cylinder: N poses equally spaced on the
  ring; axis follows the parent pose (standing vs lying-down disagree).
  Rejected Mirror counts (5, 7, …) error. Radial rejects N other than
  1 or 2.
- Mirror 2× vs Radial 2× of the same primary: not the same poses.
  Mirror 2 = opposite sides of the cylinder; Radial 2 = both toward
  the same side.
- Group of 4: each member's lookup returns the other three; removing
  down to 1 dissolves.
- Pick-up of one grouped part with a child: siblings (and their
  children) gone; taken set is the clicked part plus its child.

### Manual (Editor)

1. Count 1: placing is unchanged from 017 (one ghost, one commit),
   including onto a part that is already in a set.
2. Mirror 2×: twins on **opposite sides** of the parent cylinder.
   Radial 2×: 180°, but **both toward the same side** — not that
   opposite pair.
3. Mirror 3 around a standing tank: three hull copies even-split
   around **that** tank’s cylinder, not the hangar origin. Ghosts only
   while snapped. Repeat with the parent lying down: the ring follows
   the parent, not a baked world axis. Radial has no 3×.
4. Pick up one of those three that has a child: you hold that branch;
   the other two are gone; the center tank stays. You can place that
   branch again with Mirror 2+.
5. On Mirror, X walks 1/2/3/4/6/8. On Radial, X is 1 ↔ 2. R flips
   Mirror/Radial.
6. Right-drag still orbits; still right-click still drops; WASD/QE
   still rotate the primary (copies follow).

### Regression

Existing 017 attach, free-place, pick-up subtree, Shift-duplicate of an
**ungrouped** part, surface-attach, and `dotnet test Periapsis.sln`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Mirror vs Radial 2× looking identical | High | Mirror 2 = even split on the parent cylinder; Radial 2 = both toward the same side. Playtest both |
| Wrong axis on a lying-down parent | High | Detect the cylinder from the parent part; do not hardcode assembly +Y |
| 180° orbit flipping “up” | High | Even-split around the cylinder must not map stack-up to stack-down |
| Omitting illegal copies makes a "Radial-4" group of 3 | Low | Occupied-node skip; UI does not promise N if N cannot land |
| Groups vs attachment trees are easy to mix up | Medium | Pick-up = this branch, delete the other copies. Tests say so |
| 018 could still drop `sym` if the draft shape is awkward | Low | Shape is the fully-connected set §12.6.1 describes; 018 cites this plan |
| `mir` ignored | Low | `[H]`; out of scope |

## Future Enhancements

1. Break-symmetry / make-group from existing ungrouped parts.
2. Load stock `sym` into these groups (018).
3. Interpret `mir` once observed.
4. SPH-style horizontal mirror plane, if a second editor orientation
   ever exists.
5. Auto-struts / fuel lines following groups.
6. Offset/rotate gizmos on an attached part, with group copies moving
   in each parent’s frame — `docs/plans/017c-editor-offset-and-rotate.md`.

## Out of scope

- `.craft` read/write of `sym` / `symMethod` / `mir` (018).
- Staging (`istg`, `sidx`, …) — 018 / `01` §12.6.2.
- Break-symmetry tool (pick-up already breaks the set), user-picked
  custom axes (axis comes from the parent).
- Offset/rotate of a still-attached part (017c).
- Radial counts other than 1 or 2.
- Reproducing original editor chrome or default keybindings beyond
  X (count) and R (Mirror/Radial).
- Launch / FreePlay Factor (already moved to 018).
