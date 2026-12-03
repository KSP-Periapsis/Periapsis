# Plan 1790: the native mod layer's exception mute per instance

**Status:** done on branch `mod-native-perf-3`, squashed into `experimental-native-modssupport`.
**Branch only:** `experimental-native-modssupport`. Never `main`.
**Follows:** plan 1786 (its exception mute was per behaviour type: one bad part muted every part of its type).

## Scope

The owner's direction (via the coordinator, 2026-11-18): do not focus on performance now. This plan does one change: the exception mute.
The per-scope speed work of the brief (pose-nodes, np.world-tick, mod-renders, np.gui) is deferred; see "Remaining costs".

## Problem

Plan 1786 muted a whole behaviour type for one message after one instance failed `TypeMuteAfterFrames` (10) frames in a row. Parts of one type
usually fail in the same frames, but a mod whose one bad part fails alone would silence the type on every part of the craft.

## Change

- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`:
  - The mute is recorded per instance (`_mutedInstances`, keyed by behaviour and message) after `TypeMuteAfterFrames` (10) frames in a row.
  - The type is muted (`_muted`, as before) only when at least `TypeMuteMinInstances` (3) of its instances are muted for that message, or all of its
    instances are (a type with one or two instances mutes with its last one). The walk of the behaviours to count instances runs once per mute, not per call.
  - `MutedMethods` gets the type's key, or the key with ` (instance)` for an instance-only mute. The log line says which of the two happened and how many instances.
- `modhost/Tests/ModExceptionCapTests.cs`:
  - The existing test counts its own method's entries in `MutedMethods` (the list is the session's, shared with the other tests in the collection).
  - `ModExceptionMuteScopeTests`: (1) one broken part of four is muted per instance and its three healthy siblings keep receiving `Update`;
    (2) three broken parts of one type mute the type, and a part added later is never called.

## Measurements

Pad-idle, Kerbal X, all 51 mod folders of the mod-test copy (`-mods`), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=1`, 600 frames, one run each.
Before = the plan 1786 build (run in this batch, the same mod set); after = this build.

| | before (plan 1786 type mute) | after (plan 1790 instance mute) |
|---|---|---|
| `modExceptions.total` | 349 | 354 |

The count is the same within a few exceptions because the pad-idle failures are whole types (every part of Kopernicus's `SinkingBugFix`,
`TerrainQualitySetter`, `RuntimeUtility`, `StarLightSwitcher` and KSPTextureLoader's `TextureLoader` fails in the same frames, so each of
these types is muted on all its instances at once). The new rule changes only the case where some instances of a type fail and others do not,
which this scenario does not contain. Its benefit is for a mod with one bad part among healthy ones. One run each; single runs on the shared
machine vary, so 349 and 354 are not a measured difference.

The pad-idle harness exits 1 with the layer on (the altitude check, the same in the plan 1786 build; not investigated here). The JSON is written.

## Tests

- Solution quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): all three `Passed!` lines, 0 failed. Data 1318 passed; ModHost.Native 108 passed; Sim 6187 passed, 1 skipped.
- Warnings: `dotnet build modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Remaining costs (deferred, not changed here)

The numbers are from plan 1786's run and the one run of this batch (layer on, pad-idle; ms per frame after warm-up):

- `pose-nodes` about 6.3 ms; it contains `mod-renders` (about 3.6 ms: `RenderObjects` is read on every step, since the step sets it dirty, and
  each read walks every renderer). A gate on the renderers' writes (a revision counter on the stand-in setters) was started and reverted for scope;
  it is the first candidate.
- `np.world-tick` about 3.4 ms (the mods' messages and the engine tick); `np.gui` about 3.2 ms (the `OnGUI` pass plus the window conversion;
  the mods' own `OnGUI` scopes sum to about 0.3 ms, so the rest is the recorder and conversion, not measured further).
- `mod.routines` is a count (the number of coroutines, about 1.8), not milliseconds; plan 1786's table read it as a cost.
- `pn.bodies` about 1.3 ms.
- Allocation about 1.5 MB a frame, with about 0.5 gen0 collections a frame.

## Outcome

The exception mute is per instance; the type is muted with at least three muted instances or with all of them. Two tests cover both rules and the
quick tier passes. The pad-idle exception count is unchanged within noise (349 before, 354 after): this scenario's failures are whole types. The
performance targets of the brief (layer on within 2x of layer off) are not addressed by this plan; the remaining costs above are the next work.
