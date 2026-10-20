# 439 - Node drag preview at most every 100 ms

**Status:** DONE (2026-10-20). Godot head and shared `sim/`. Branch `439-node-drag-100ms`. Follows plan 435.

## Problem (owner)

Plan 435 made the planned-orbit preview rebuild every frame during a handle or retime drag. At about 200 fps that is too often; about every 100 ms is enough.

## Solution

`OrbitLines.DragRebuildIntervalSeconds` (0.1 s of wall time). During a drag the minimum rebuild interval is the larger of it and plan 385's budget-derived interval. The throttle only defers: the plan hash is compared on every call, so the last dragged value is built once the interval has passed (even if the pointer has stopped), and the release (quality change) builds the full-quality line at once, unthrottled.

## File Changes Summary

| File | Change |
|------|--------|
| `sim/Presentation/OrbitLines.cs` | `DragRebuildIntervalSeconds`; drag interval floor |
| `tests/Periapsis.Sim.Tests/Plan385Tests.cs` | Every-frame test now asserts the 100 ms hold, the deferred last value and the release rebuild |
