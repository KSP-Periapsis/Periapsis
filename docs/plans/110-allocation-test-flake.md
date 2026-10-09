# 110-allocation-test-flake.md — The elevation-sampler allocation test no longer flakes

**Status:** DONE (2026-10-10).
**Branch:** `110-allocation-test-flake`
**Fixes:** known-bugs "One unexplained `Periapsis.Data.Tests` failure".

## Problem

The full-suite run during plan 109's finish failed one Data test, 701 of 702, finally naming the flake the known-bugs
entry had been waiting for: `BodyElevationSamplerAllocationTests.RenderElevation_AllocatesNothingPerSample`. It passed
15 of 15 runs in isolation and roughly 14 of 15 full-suite runs this session. The test counted
`GC.GetAllocatedBytesForCurrentThread()` once across a 10,000-sample sweep after warming up a different, fixed
sample. The runtime can occasionally allocate on the test thread inside that window: a branch first reached in the
measured sweep is compiled there, and tiered compilation's call counting starts late under a loaded parallel run.
That one-off allocation reads as a regression. The plan 058 guard the test exists for is an allocation on every call.

## Solution

Warm up with the measured sweep itself, then take the least of three counts and require it to be 0. A real
per-sample allocation shows in every count.

## Outcome

- Mutation check: a deliberate `new int[1]` in `TryGetRenderElevationMetres` fails the test with 320,000 bytes; with
  the mutation removed it passes.
- The flake rate cannot be shown to be zero in a session (about 1 in 15 full runs before); the reasoning above is why the
  minimum-of-three count removes it, not a measurement.
