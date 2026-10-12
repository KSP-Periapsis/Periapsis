# 178 task — terrain cache allocation accounting

Read `docs/plans/178-terrain-cache-allocation.md` and `AGENTS.md`.

## Block

1. `data/Geometry/TerrainChunkCache.cs`: add a public constant for the 4 KiB allocation unit and a private static
   helper that rounds a byte length up to it. Use it wherever file sizes are counted against the cap: the
   `Interlocked.Add` in the store path, the `files.Sum` in `Trim`, and the `len` subtracted per deleted file. Update the
   XML docs of `ApproxBytes` and the `capBytes` constructor parameter to say that the cap counts allocated size
   (plan 178).
2. `tests/Periapsis.Data.Tests/TerrainChunkCacheTests.cs`: read the existing tests for the fixture pattern (temp
   directories, cleanup). Add tests:
   - `ApproxBytes` equals count × 8,192 after storing a few distinct chunks.
   - With a cap of 10 × 8,192, storing 20 distinct chunks leaves at most 10 `.chunk` files on disk. Compute the
     expectation from the constants, not from the code under test.
3. `dotnet test Periapsis.sln`, all green. Then `powershell -File unity/sync-plugins.ps1`.

## Acceptance

- [x] both new tests pass; the second fails if the rounding is removed
- [x] full suite green

Stop before committing. Report the files and test counts.
