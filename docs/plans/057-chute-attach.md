# 057-chute-attach.md — Surface attach onto pods, radial orientation, pod-top chute

**Status:** DONE. Depends on 056 (merged to `main` as `9d55821`). Branch
`057-chute-attach`, cut from `main` after 056.

## Goal

The player can build the basic recovery craft: a pod with a chute on top, or radial chutes on its
sides, each sitting the right way round. Three open editor bugs block that (`known-bugs.md`: "Mk2-R
chute will not surface-attach to a pod", "Radial chutes attach inside-out and turn the wrong way on
round tanks", "Editor: cannot attach a chute to the pod top on a loaded craft").

---

## Current state (investigated 2026-09-27)

### A. Nothing can surface-attach onto a pod
`PlacementController.EvaluateSurfaceCandidate` (`PlacementController.cs:701`) requires the **target**
part to have its own `node_attach`, then passes both nodes to `AttachmentCompatibility.Evaluate`,
which checks position 1 on both parts. The Mk1 pod has no `node_attach`, and its position 1 is `0`
(`attachRules = 1,0,1,1,0`). So the pod can never be a surface-attach target, whatever is in hand.

Position 1 correlates with *having* a `node_attach` (330/343, `format-docs/01` §9 item 2), which
concerns the part's ability to attach *by* its surface node, not whether it accepts other parts. What
decides "others may surface-attach onto me" is **not specified**. Positions 3 and 4 have "no clean
single-fact correlation" (`01` §9), and observation `Q-01-02` has not been run.

New measurement for this plan: position 3 is `0` on **149 of 565** five-value `attachRules` in the
install. That group is almost entirely leaf accessories: antennas, lights, sensors, RCS blocks, solar
panels, radial chutes, engines, fuel lines, struts, docking ports. Pods, tanks and structural parts
carry `1`. That supports the hypothesis **position 3 = "accepts surface attachments"**, at `[H]` (a
category pattern, not a structural fact, and no behavioural check).

### B. Radial chutes go on inside-out
The surface pose (`PlacementController.cs:630–641`) turns the in-hand part so that its `node_attach`
direction points along **−normal** (into the target), matching the stack rule (child node faces the
parent node). There is no axis flip anywhere between cfg, mesh and pose.

A mesh-centroid measurement across the install (throwaway probe, not committed) does not give one
convention. On parts with one `.mu`, the mesh body lies **along** the `node_attach` direction on 48
parts and **against** it on 73. Another 8 are within 2 cm, and 212 were skipped because their folder
has more than one `.mu`. The two groups split *within* radial parts:
- **Along:** `parachuteRadial`, `radialDrogue`, radial engines, radial tanks, sensors, batteries.
- **Against:** `radialDecoupler`, fins, struts, solar panels, antennas.

A global sign flip would fix the chutes and could break the second group. The centroid is a weak
oracle (the root transform is not applied, and long parts skew it), so which parts are actually wrong
has to be **seen**, not inferred (per the "dump assets for visual ID" practice).

"Turns the wrong way around the curve" is most likely the same inversion: a part facing inward
mirrors its roll as it moves round the cylinder. Block 2 re-checks it after the fix, not separately.

### C. Chute on the pod top of a loaded craft
Not reproduced. Already ruled out (`known-bugs.md`): file content, node occupancy in the draft, attach
rules, node sizes. **Also ruled out now:** an instance-index / entry-index mismatch.
`EditorAssemblyDraft.Snapshot` emits parts in entry order (`EditorAssemblyDraft.cs:1134`),
`VesselEditorController.RebuildPreview` passes that list straight through, and
`EditorPreviewRenderer.UpdateFromSnapshot` builds instance *i* from part *i*. No code-level suspect
is left, so this needs the exact repro steps before any change.

---

## Solution

### 1. Surface-attach target rule (A)
- A part accepts surface attachments when its `attachRules` position 3 is `1`. Its own `node_attach`
  is **not** required: the attach point is the ray hit on its collider.
- The in-hand side stays as today: it needs a `node_attach` and position 1.
- The verdict is tagged `AttachmentConfidence.Guessed`, with a comment citing this plan's 149/565
  measurement and `Q-01-02`. The rule lives in `AttachmentCompatibility` (data), with tests.
  `PlacementController` only calls it.
- Parts whose `attachRules` are missing or not five values keep today's behaviour.

### 2. Radial orientation (B), decided by looking
- **User check first:** I place one part from each measured group on a tank in the editor:
  `parachuteRadial`, `radialDrogue`, `radialDecoupler`, `basicFin`, `solarPanels5`, `batteryPack`,
  `sensorThermometer`, `strutCube`. You say which sit inside-out.
- If exactly the "along" group is wrong, the rule is "align the node direction with **+normal** for
  parts whose mesh lies along it". That needs a per-part decision derived from the model, and it is
  written up with its measurement.
- If **all** are wrong, the fix is a single sign flip. If **only chutes** are wrong, it is something
  chute-specific (for example the chute's own model transforms). Each outcome is its own small change.
  I will not write the fix until the check is done.

### 3. Pod-top chute on a loaded craft (C) — repro first
- **User repro** on this branch after Block 2, since the surface rule change touches the same snap
  code: fresh start, load `orbit.craft`, pick a chute, hover the pod top. Does the ghost snap at all?
  Does the click place it? The existing `[Periapsis.Move]` traces are read from that run.
- A fix is written only once the traces point at a cause. If the repro no longer fails, the entry is
  closed as "not reproducible after 057", with the steps tried.

### Not in scope
- Behaviourally closing `Q-01-02`. This plan uses position 3 at `[H]` and says so.
- Any other attach-rule position, or node size classes.
- Chute landing speed and canopy rendering (separate known-bugs entries).

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Parts/AttachCompatibility.cs` | Modify | Surface-target rule on position 3; no target `node_attach` needed |
| `tests/Periapsis.Data.Tests/AttachCompatibilityTests.cs` | Modify | Pod-as-target legal, position-3=0 target illegal, confidence Guessed |
| `unity/.../VesselEditor/PlacementController.cs` | Modify | Surface target without its own node; orientation fix (after the user check); C fix only if the repro finds a cause |
| `docs/plans/known-bugs.md` | Modify | Close or update the three entries |

## Implementation Order

1. Orientation check with the user (Block 2's list). Blocks A and C do not depend on it and can go first.
2. A: data rule and tests, then the editor call.
3. C: the user repro with traces; a fix only if a cause is found.
4. B: the fix chosen by the check.
5. Sync plugins, run the suites, update docs.

## Verification

- Data and sim suites green, including the new attach-rule tests.
- In the editor (user):
  - a Mk2-R goes onto the Mk1 pod's side;
  - radial chutes sit outside-out on a round tank and follow the curve correctly;
  - the parts from the check list that were right before are still right;
  - a chute goes on the pod top of a freshly loaded `orbit.craft`.
- Parts with position 3 = `0` (for example a solar panel) refuse surface attachments.

## Risk / Trade-offs

- **Position 3 is `[H]`.** If it is wrong, some parts will accept or refuse surface attachments
  incorrectly. The failure is visible and local, it is tagged Guessed in code, and `Q-01-02` settles it.
- **Orientation may be per-part.** If the check shows a mixed picture, the fix needs a derived
  per-part rule, which is more code than a sign. That is why the check comes first.
- **C has no suspect left in code.** It may stay open after this plan. It is closed only on a
  reproduced cause or a documented failed repro.
