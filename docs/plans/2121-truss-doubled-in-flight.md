# 2121: a B9 part draws all its profiles at once in flight (the Near Future truss)

**Status:** done on branch `2121-truss-doubled-in-flight`. **Fixes:** owner report 2026-11-30 (no known-bugs entry).

## Problem

Owner, real game: with the Cubic-Family Large Strut (`truss-micro-01`, Near Future Construction) "there are two of it, or some graphical glitch" after launch; the editor draws one.
Later reports: hovering lit both the straight and the leaning shape (one part), the triangular truss showed at the end, and all three subtypes (Cubic, Triangular, Planar) were drawn at once.
(The owner's craft also has a second, legitimately leaning strut: the craft file holds two `truss-micro-01` parts.)

## Diagnosis (evidence)

`truss-micro-01` has one model with three profile objects (`TrussSquareLong`, `TrussTriLong`, `TrussPlaneLong`) and a `ModuleB9PartSwitch` whose subtypes each show one.
`PartVisibility.ApplyObjects` hides the other two by name (plan 673), which is what the editor draws. A debug dump of the flight part's node tree on the owner's craft (modded install, native host) showed:

- before the fix: `choices=null hidden=TrussTriLong,TrussPlaneLong shown=TrussSquareLong`, but the clone's children were three nameless `MeshInstance3D`, all `visible=True`, no object named anything. The names the rule looks up did not exist.
- after the fix: `TrussPlaneLong` Node3D `visible=False`, `TrussSquareLong` `visible=True`, `TrussTriLong` `visible=False`.

Cause: `VesselNodes.FlattenTemplate` (plan 401, a speed-up: collapse a part model whose nodes nothing captures into meshes directly under the root) decides by shrouds, variants, captures and "nothing but plain transforms and meshes". It never looked at B9 subtype `transform` lines (or the mount layout of plan 753), which also look nodes up by name. The truss has no shroud, no variant and no captured node, so it was collapsed before `PartVisibility.Apply` ran, the hide found nothing, and every profile was drawn. The editor builds its models without this collapse, so it was right.
Not the cause: plans 2113/2114 (model objects of generated meshes, subtype nodes), 2120's frame shift, TweakScale, a second model copy or a radial twin. Plan 401's collapse is old; any B9 part that switches by transform without a shroud or variant was affected.

## Fix

- `PartDefinition.ShowsObjectsByName` (data layer): true when a B9 switcher names objects in any subtype (or disables transforms), or the mount layout hides or shows an object.
- `VesselNodes.FlattenTemplate` keeps the tree of such a part.
- Harness: `Harness.WriteReport` adds `switchedObjects` (every drawn part with such a switcher: each object the bound subtype hides or shows, whether it is drawn, parents included, or has no node) and the run fails when any is wrong. Runs with `pad-idle` or any flight scenario.

## Verification

- `B9Subtype679Tests.A_part_whose_switcher_names_objects_must_keep_its_model_objects_by_name`.
- `-harness pad-idle -craft <the owner's craft, copied> -install <modded copy> -mods <the owner's list>` with the native host: `switchedObjects` is `Wrong 0` with the fix (Tri and Plane hidden, Square drawn, both struts). With the guard bypassed (a temporary switch, removed) it read `Wrong 6`, every object "no node", and the run failed on it: the check fails without the fix.

## Outcome

One truss is drawn in flight, the same as the editor. Not done: a close-up picture (the pad-idle camera stands too far back to show the strut at a size that separates the profiles; the node dump and `switchedObjects` are the evidence).
pad-idle with a craft that has no launch clamp reports exit 1 from its clamp check regardless of this change.

## Follow-up: going EVA showed all three profiles again (owner, 2026-12-01)

Cause (found with a debug print of `PartVisibility.Apply`, a pad-idle run with the person out): the craft the person leaves is drawn by `OtherVesselNodes` from the same template and its stash, and its snapshot is built with `HiddenObjectsOfVessel`, which returned the modules' hidden-object sets for the controlled vessel only. The truss's set (`TrussPlaneLong,TrussSquareLong`, from the native host) went to `null` when the craft stopped being controlled, and `PartVisibility.ApplyModuleHidden` then put every object of the previous set "back to the model's own state" (visible), AFTER the B9 rule had hidden them. Not the cause: the flatten guard, the bound subtype (the other vessel's snapshot carried `Triangular`), the handover stash.
Fix: `PartVisibility.Apply` restores the previous module-hidden objects BEFORE the shroud, B9 and variant rules (so the rules win over the model's own state) and applies the new set last; `HiddenObjectsOfVessel` returns the kept sets (by part instance id) for every vessel, so a left-behind craft keeps drawing what a module hid.
Harness: `switchedObjects` now reads every drawn vessel (`OtherVesselNodes.Drawn`) as well as the primary, rows carry `primary:` or `vessel <index>:`; `PERIAPSIS_HARNESS_EVA=<out s>[,<board s>]` (any scenario that runs `Harness`, `pad-idle` is the cheap one) sends the first crew member outside and optionally back aboard, `evaSteps` in the report. Before the fix `pad-idle` with `PERIAPSIS_HARNESS_EVA=3` read `Wrong 2` for the left-behind craft (Square and Plane drawn); after it `Wrong 0`, and with `=3,7` (boarded again) `Wrong 0` for the primary.
