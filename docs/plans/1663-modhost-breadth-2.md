# 1663: modhost breadth 2 (building-levels mod agreement, community fixes' ladder and state machines, small census items)

Branch `1663-modhost-breadth` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1663-modhost-breadth-2-task.md`. Follows plan 1660 (its "Not done" list).

## Goal
More mods working from their DLLs, no performance work:
1. The building-levels mod's (CustomBarnKit) limits reach our editor and hub, and the two readers of them agree.
2. KSPCommunityFixes: the missing `RetractableLadder` and the state-machine members it binds to.
3. The pointer fix of plan 1660 checked on the autopilot and flight-engineer windows.
4. The autopilot menu starts hidden on a fresh corpus copy.
5. Census: small shared items.

## Decision: one reader of the building limits for the career
There are two readers of `CUSTOMBARNKIT`: the port (`mods/CustomBarnKit/Sim/CustomBarnKitLevels.cs`, plan 1643, an `IFacilityLevelSource` the career's
editor and hub checks already read) and the mod's own `CustomGameVariables`, which since plan 1660 replaces the stand-in's `GameVariables` in the native
layer. **The career keeps reading the port**: it works with the native layer off (the default and `main`), is pure and is read once per game, while the
DLL's object lives only in the experimental layer and answers per call. The DLL's answers are held equal to the port's by a test
(`modhost/Tests/CustomBarnKitAgreementTests.cs`) at every career level of every limit both know (22 limits x 3 levels), read from the corpus's
patched database (the planet pack's patch makes the tracking station four levels).

That test found one real difference: for a building with a level count other than three, plan 1643's port read the first three values, the DLL reads the
level at the same fraction of the range (career level 2 of 3 = mod level 3 of 4, rounded half to even; a level-N unlock compares the fraction
(N-1)/(levels-1) against ours). The port now does the same [P: measured against the DLL]: a four-level station's top value (2e12 m DSN range) was never
reached before. The in-between mod levels still need a per-building level range in the career [H, not done].

## Outcome (2026-11-14)
See the task doc's Runs. Agreement 66/66. Census before (plan 1660): references 24,205/27,901, methods 66,037/67,964, distinct missing 3,442; after:
see Runs.

## Not done
- The in-between levels of a building with more than three levels (needs the career's level range per building).
- The aerodynamics mod's flight model (plan 1660's item).
- Pointer-backed unsafe utilities (`UnsafeUtility`, `NativeArrayUnsafeUtility`, `NativeSliceUnsafeUtility`; FAR.Base's 7 and the texture loader's):
  our `NativeArray<T>` is backed by a managed array, so a pointer to it needs pinning for the array's life [H: a native-memory backing is the fix].
- Most of KSPCommunityFixes' missing members are the targets of its Harmony patches into the game's internals (UI screens, loaders); Harmony cannot
  emit on this runtime (census `UNCOMPILED 0Harmony.dll`), so standing those in buys nothing.
