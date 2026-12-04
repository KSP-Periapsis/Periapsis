# Plan 2172: B9PartSwitch cannot find attach nodes that a part writes as NODE blocks

**Status:** fixed and measured on branch `2172-b9-attach-nodes` (not pushed).
**Fixes:** the known-bugs entry "B9PartSwitch: 32 initialization errors on Near Future launch vehicle parts in the editor, with B9's warning dialog" (deleted).

## Problem (owner report, 2026-12-04)

Full mod set, native host on, in the editor: B9PartSwitch's "Serious Warning" dialog lists `Initialization errors on ModuleB9PartSwitch (moduleID='meshSwitch')
on part command-mk4-1 subtype '375mHoles': No attach nodes matching 'jet1' found` (also `jet2` to `jet4`), and the same for Near Future launch vehicle parts
(`nflv-cluster-mount-upper-75-1`, `nflv-cluster-mount-lower-75-2`: 'Node_1'). The original loads these parts without the dialog.

## Cause

These parts write some attach nodes as part-level `NODE { name = jet1 transform = node0 size = 0 }` blocks (position taken from a model object), not as
`node_stack_*` lines. `NativeModuleProvider.EnsureConfigAttachNodes` builds the stand-in `Part.attachNodes` from `AttachmentNode.ParseUnswitched`, which
reads only the `node_stack_*` and `node_attach` lines. The data layer's own node list (`GetAttachmentNodes`) already adds the `NODE` blocks
(`TransformPlacedNodes`, plan 1563), but the stand-in did not, so a B9 subtype's `node = jet1` found nothing on the part. The editor shows it because the
part list's search and field reads build every part and initialise the switcher; the flight scenes only build the parts of a craft.

## Fix

`EnsureConfigAttachNodes` also adds a stack node for each `TransformPlacedNodes.BlocksOf(definition)` block, under the id the original gives it (the name
as written, case kept; `node_stack_top` is `top`), with the model object's position and direction when the data layer read them, else the part's origin (the
switcher looks nodes up by id), and the block's size. A node the part already has by that id is kept.

## Outcome

Full mod set (all GameData folders except Squad and SquadExpansion, plus ModuleManager), `-harness editor-part-mods -mods-shots command-mk4-1,nflv-cluster-mount-upper-75-1`
(`passed: true`): `Initialization errors on ModuleB9PartSwitch` lines **37 before, 0 after**. The `-mods-category-filters` scenario places no parts and logs
none either way, so it does not exercise this.

Tests: `B9PartSwitchFromDllTests.Subtypes_find_attach_nodes_written_as_node_blocks_pod` (`command-mk4-1`) and `..._mount` (`nflv-cluster-mount-lower-75-2`):
both fail before (B9 warns `No attach nodes matching 'jet1' found` ..., and the popup is raised), pass after; the 7 B9 modhost tests pass. Quick tier: Data 1397,
Sim 6368, ModHost.Native 674 passed, 0 failed. `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings.
