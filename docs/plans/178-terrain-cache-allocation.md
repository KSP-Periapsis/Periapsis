# 178-terrain-cache-allocation.md — Terrain disk cache counts what the disk allocates

**Status:** DONE (2026-10-12). The cache charges each chunk file 8,192 bytes (4 KiB units), so the cap bounds disk use.
**Branch:** `178-terrain-cache-allocation`
**Fixes:** known-bugs "Quadtree terrain disk cache uses ~2× its byte cap on NTFS".

## Goal

The terrain chunk cache's 500 MB setting bounds the disk space it takes, not only the bytes it writes.

## Problem

`data/Geometry/TerrainChunkCache.cs` counts each file's length (`FileBytes` = 4,392) against `_capBytes`, both in
`Store` (`_approxBytes`) and in `Trim` (sum of `FileInfo.Length`). On NTFS a 4,392-byte file takes two 4 KiB clusters
(8,192 bytes). Plan 058 measured 8,330 files: 36.6 MB of data, 69 MB allocated. So the cache can occupy ~1.9× its cap.

## Solution

Charge every chunk file its size rounded up to a 4 KiB allocation unit, in both places that count. That is a
conservative constant (4 KiB is the NTFS default and common elsewhere), so no platform query is needed. One private
helper does the rounding, used by `Store`, `Trim` and the deletions in `Trim`. `ApproxBytes` then reports the
allocated estimate, and its XML doc says so. Packing chunks into tile files (the entry's other idea) is not needed.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Geometry/TerrainChunkCache.cs` | Modify | Allocation-rounded accounting |
| `tests/Periapsis.Data.Tests/TerrainChunkCacheTests.cs` | Modify | Pin it |
| `docs/plans/known-bugs.md` | Modify | Remove the entry |

## Verification

- Unit: after storing N chunks, `ApproxBytes` equals N × 8,192, and the cap is enforced in those units. Example: with a
  cap of 10 × 8,192 bytes, storing 20 chunks leaves at most 10 files, where the old count would have kept 18.
- Regression: the existing cache tests stay green.

## Outcome

New tests `ApproxBytes_CountsAllocatedSizePerFile` and `Cap_IsEnforcedInAllocatedUnits` both fail with the rounding
removed. `Trim_EvictsOldestFirstAcrossHashDirectories` had a cap of 1.5 × `FileBytes`, now 1.5 × 8,192 (same intent:
room for one file). Suite: Data 738, Sim 2114, green. Not checked live: the change is accounting only, and no
Unity code changed. The next in-game cache trim deletes down to 90 % of the cap in the new units.
