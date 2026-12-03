# 2114: a B9 subtype finds its attach node when the editor builds the part

**Branch:** `2114-b9-subtype-nodes`. **Status:** done, not merged.

## Problem

Owner, 2026-11-30 (editor, modded install, native mod host): searching the part list showed B9PartSwitch's own "Serious Warning" dialog: "Initialization errors on ModuleB9PartSwitch (moduleID='meshSwitch') on part truss-octo-angled-01 subtype '45 Degrees': No attach nodes matching 'top02' found", the same for '30 Degrees' / 'top03', and for truss-octo-angled-crew-01. The config defines `node_stack_top01`, `top02`, `top03`, and each subtype names its own; the original game shows no warning.

## Cause

`NativeModuleProvider.EnsureConfigAttachNodes` builds the stand-in part's (and prefab's) stack nodes from `PartDefinition.GetAttachmentNodes()`. That list is the data layer's view for the definition's bound B9 subtypes: `AttachmentNode.ParseAll(PartDefinition)` removes the nodes the bound subtypes do not enable (`B9State.HiddenNodes`, plan 1390) and applies their node edits (plan 679). The definition the part list passes is bound to the default subtype (90 Degrees, `top01`), so the prefab held `top01` and `bottom` only. B9's own initialisation, run on that prefab when the part list's search describes the part, looks for each subtype's node in `part.attachNodes`, found none for `top02`/`top03` and raised the dialog. The original's prefab holds every config node; the switcher itself enables and disables them on the instance.

## Change

- `AttachmentNode.ParseUnswitched(PartDefinition)` (data): the part's config stack and surface nodes with the bound variant's edits and the node scale, without the B9 hidden nodes and edits.
- `EnsureConfigAttachNodes` reads that list. The data layer's bound definition still hides the other subtypes' nodes for the editor's stacking (unchanged).
- Test `B9PartSwitchFromDllTests.Subtypes_find_their_attach_nodes_on_every_editor_build` (and `_crew`): describe (the search), read the fields twice (second search), then place the part and switch through every subtype; no warning or "Initialization errors", every subtype's node on the stand-in, and the bound definition offers exactly the chosen subtype's top node.

## Outcome

- Before: both tests failed with the warning for `top02` and `top03` (and the popup line `B9PartSwitchSeriousWarning`). After: both pass, no warning in the log.
- `B9` test classes: 7 of 7 pass (corpus). TweakScale, KAS, editor-ship, editor-DLL-action and Procedural Parts classes: 42 of 44 pass; the 2 others fail only in `CorpusGuard` (the shared mod corpus's `FARSettingsScenarioModule.cfg` and logs were changed by another process during the run, plan 1659), not in their bodies.
- Quick tier: Data 1392, ModHost 570 (8 skipped), Sim 6278 passed, 0 failed. `godot/Periapsis.Godot.csproj` builds with 0 warnings, 0 errors.

## Open

- The stand-in part keeps all three top nodes after a switch (the DLL does not remove the others in our host); the draft's stacking uses the data layer's bound definition, which shows one. Whether the original's part keeps only the chosen subtype's node at flight time was not checked.
