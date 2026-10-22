# 498 - First stage press warm-up

**Fixes:** the known-bugs entry text "The first press adds 7 to 20 ms of code and data touched for the first time" (plans 456, 468), removed from the large-craft stage press entry.

## Problem
On the 600-part craft the first presses compiled and built things on the main thread: the HUD's stage-burn analysis (20 to 54 ms of tier-0 on-stack-replacement jits), the ground probes' cast, array-interface and span generics, `VesselNodes` generics, and the looping engine streams (about 8 ms of copying decoded samples into the engine on the first engine light).

## Solution
- `[MethodImpl(512)]` (aggressive optimisation) on the loop-heavy methods a press reaches: `StageBurn.Run`, `StageWalk.Walk`, `FlightStageAnalysis.Analyse`/`BuildFlightInventory`, `BoxClearanceBelowCentre`, `SupportPointCache.RescanBlock`, both ground probes' `TryCast`.
- `JitWarmup.WarmByCalling`: `PrepareMethod` alone did not stop `TryCast` and others compiling on the main thread; running them once on the warm-up thread did. It runs the probes, the array interfaces and list span for every struct named as an array or list element in a signature or field (192), generic maths, an index sort, and prepares `VesselNodes`' generic helpers over its list element types. More types in `Data/jit-warm-types.txt`.
- `FlightSound`: the looping stream of each engine and RCS clip is made one per frame once decoded, and a silent positional player is played with the staging warm-up.
- Profiler scopes `snd.*`; `PERIAPSIS_JIT_TRACE_TYPES` logs what `Prepare` did for named types.

## Outcome (600-part craft, press 2, laptop, shared machine)
| | before | after |
|---|---|---|
| press 1 jit | 20 ms | 0 |
| press 2 jit | 2.3 to 3.8 ms, 10 methods | 0 |
| ground contact | 2.7 ms | 1.2 ms |
| sound | 7 ms (loops 8 in a noisy run) | 2 ms |
Physics: 600-part craft altitude 2587.3261 m before and after (the brief's 2587.3252 is not what this harness gives, on either); Kerbal X 3896.5028 m. Warm-up thread 9.5 s to about 11 s of compile before the listed types.
