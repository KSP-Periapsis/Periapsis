# 1640 task: modhost slice 26

Plan: `1640-modhost-slice26.md`. Branch `1640-modhost-slice26` from `origin/experimental-native-modssupport`.

## Steps
- [x] Harness scenes with the 16-mod copy and the native layer on (`PERIAPSIS_MODHOST_NATIVE=1`): hub, tracking, map, launch, warp, editor, quicksave;
      mod exception lines (`[modhost-native]`) counted per scene before and after.
- [x] Parts whose model lives in an absent mod: the layer leaves them out with one logged reason each (`NativeModuleProvider.AbsentModelFolder`,
      `LeftOut`); `ModSetEditorTests` gives them to the editor ship and asserts one reason line per part.
- [x] The 46 distinct missing members: the 17 into the older single engine assembly name closed (`UnityEngine` maps to the core stand-in); the 29 left
      are the Steam controller bridge's Steam API, listed with the reason.
- [x] The corpus grew during the slice (27 to 47 DLLs): the pinned-count test made corpus-independent; the UI and bundle stand-ins this
      slice wrote were dropped on the rebase in favour of plan 1641's, which landed first.
- [ ] Career save round trip with every mod's state checked (SCANsat coverage, B9 subtypes, SystemHeat loops, DBS data): not done; the flight
      quicksave round trip was run (see plan).
