# 1638 task: modhost slice 24

Plan: `1638-modhost-slice24.md`. Branch `1638-modhost-slice24` from `origin/experimental-native-modssupport`.

## Steps
- [x] Mod exceptions grouped by type, first frame and the mod's own frame (`ModLogDigest`, with the member referenced just before the throw); the head
      prints the whole trace of each group's first (`NativeModuleProvider.LogLineIsFirstOfGroup`); `editor-part-mods` reports `modLogLines`,
      `modErrorLines` and `modLogGroups`.
- [x] Layer test `ModSetEditorTests`: every part of the 16 folders through the editor ship, alone and under a pod, exceptions grouped.
- [x] Fixes: prefab copy of interface/abstract-typed items (B9), effects only in a flight (SmokeScreen), legacy `mesh` model for parts with no MODEL
      node (Firespitter), engine stand-in's `Activate`/`Shutdown` events and `fuelFlowGui`/`realIsp`/`finalThrust`/`status`/`statusL2` fields,
      `PartModule.Awake` protected.
- [x] Harness: compound parts held (never a root) and parts whose model is in an absent mod counted apart, not failed.
- [x] Flight: `-harness launch` with Kerbal X on the 16-mod copy.
- [x] Census: calls into a game-side type on a value of another game-side type checked as a base use; `PartLoader` a `LoadingSystem`, `ROC` a behaviour.
- [x] Backlog (main's code): `part-model-in-absent-mod.md`, `restock-clamp-measure-outside-tree.md`.
- [ ] Goals 3 and 4 (career progress in the head; RPM screen output) moved to plan 1639 by the coordinator.
