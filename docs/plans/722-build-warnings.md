# 722 - Remove most build warnings

**Goal.** A clean build tells the truth: a new warning stands out because the old ones are gone. Fix warnings at the
source, change no behaviour, turn nothing off globally (no `NoWarn`, no `TreatWarningsAsErrors` change).

**Scope.** Every project in `Periapsis.sln` (data and sim for both `net8.0` and `netstandard2.1`, the two test
projects, `tools/Headless`, `tools/Validate`) and `godot/Periapsis.Godot.csproj`. Not `unity/` (frozen), not
`docs/analysis-tools/`.

**Method.** `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj
--no-incremental`, warnings collected as unique source sites (the same site is reported once per target framework, and
the Godot build repeats the data/sim warnings, so raw line counts are about twice the site counts: 154 and 77 raw
lines before, against 133 and 47 unique sites in the projects' own code).

## Census

Unique warning sites. Before: 180 (133 in `Periapsis.sln` + 47 in the Godot project). After: 6.

| Project | Before | After |
|---|---|---|
| Periapsis.Data | 16 (CS8603 10, CS8629 2, CS8600, CS8604, CS8601, CS0168) | 0 |
| Periapsis.Sim | 7 (CS8602 2, CA2013 2, CS8603, CS8604, CS8601) | 3 (CS8604, CA2013 x2) |
| Periapsis.Data.Tests | 54 (xUnit2009 26, xUnit2013 8, CS8604 6, CS8602 3, CS8625 3, xUnit1031 3, CS8600 3, xUnit1025, CS0219) | 0 |
| Periapsis.Sim.Tests | 56 (CS8602 32, CS0219 4, xUnit2013 4, CS8625 3, CA2013 2, CS8604 2, xUnit2000 2, xUnit1031, CS8629, xUnit2004, CS8073, CS8600, CS0649, xUnit2012) | 3 (CS8073, CA2013 x2) |
| Periapsis.Godot | 47 (CS8602 18, CS8604 10, CS8605 7, CS0414 3, CS0169 3, CS0108 3, CS0649, CS8793, CS8600) | 0 |
| Periapsis.Headless, Periapsis.Validate | 0 | 0 |

By code, before: CS8602 55, xUnit2009 26, CS8604 20, xUnit2013 12, CS8603 11, CS8605 7, CS8600 6, CS8625 6, CS0219 5,
CA2013 4, xUnit1031 4, CS0414 3, CS0169 3, CS0108 3, CS8629 3, CS8601 2, xUnit2000 2, CS0649 2, xUnit2012, CS8793,
CS0168, CS8073, xUnit1025, xUnit2004 (one each).

## What changed

- **Nullability at the source.** `PartCatalogue.TryGet` now says `[NotNullWhen(true)] out PartDefinition?`, which
  removed a dozen callers' warnings at once. `DecodedTextureCache.LoadTexture` returns `DecodedTexture?` (it already
  returned null on every failure). Redundant `?? ""` and `is not null` tests that made the analysis forget a
  non-null value were removed where the value is provably non-null (`MuMeshExtractor`, `DemoFreePlaySession`
  spawn and `StepElectrical`); the `StepElectrical` null guard was dead (its one caller passes a non-null local).
  Locals declared nullable where the code does handle null (`AssetWorkspace`, `RotorAero`, `FacilityCatalogueTests`).
  `!` only where a value is set earlier in the same flow (comment beside it).
- **Godot `Boot.cs`.** The nullable analysis forgets what a field holds after each `yield return` of the load
  iterator, and after an `is not null` test it takes the field as maybe-null again. Four `Debug.Assert(... is not
  null)` statements re-state what the iterator already guarantees (assigned before the yield, never reset). They
  compile out of release builds and change nothing at run time.
- **Unused code.** Removed never-read fields and locals (`_massRow`, `_goToDone`, `_groundFound`,
  `_padFirstSeconds`, `_finishedJets`, `_spinAboutRightSumRad`, `Figure.Wanted`, `Phase387.T0`, four test locals,
  an unused `catch (Exception ex)` name).
- **Hiding.** `new` on `Boot.Ready`, `PartPreviewRenderer.Ready`, `ManoeuvrePanel.Handle` (they already hid the
  inherited member; this says so).
- **xUnit analysers.** `Assert.True(x.Contains/StartsWith/EndsWith)` to the string asserts, `Equal(1|0, x.Count)` to
  `Single`/`Empty`, `Equal(true, ...)` to `True`, expected-first argument order, blocking `Task.WaitAll`/`.Wait()` to
  `await` in three `async Task` tests. One duplicate `[InlineData]` row removed (`PatchDialect659Tests.Arithmetic`;
  one fewer test case, the same data twice).
- **Deliberate nulls in tests** (`SaveTexture(null!)`, `ExecuteAction(..., null!, ...)`) carry `null!` with a comment.

Small behaviour edges, all in a previously-crashing case: a null `Flight.MapViewNode` in two harness checks is now
skipped instead of throwing; `PauseCheck` reports a failed check instead of throwing when the pause menu is missing;
`BodyNodes` logs `0 textures` for a missing shared catalogue instead of throwing; `FacilityTreeBuild` skips the by-name
material lookup for a node with no name; `DemoFreePlaySession.PlaneType` treats a missing part catalogue as "no part
found".

## Left, and why (6 sites)

1. **`DemoFreePlaySession.Abundance.cs(99)`, CA2013 x2: a real bug, not a style warning.** `WorldVessel` is a `record
   struct`, so `ReferenceEquals(vessels[i], entry)` boxes both and is always false. `IndexOfVessel` always returns -1,
   so the abundance cache is never written or read (every call recomputes). Fixing it (`Equals`, or an index passed
   in) turns the cache on, which changes timing and could change what a stale cache entry returns: a behaviour
   decision, so it is left. Worth its own small plan.
2. **`EditorMirrorImage561Tests.cs(111)`, CA2013 x2: same defect in a test.** `ReferenceEquals(tilt, tilts[0])` on a
   `Quat` is always false, so `wide` is always true and the "first tilt" branch of the sweep is never taken. Fixing it
   changes what the test measures.
3. **`StageWalk.cs(157)`, CS8604.** `Walk(..., partCatalogue = null)` passes the catalogue to
   `BuildThrusterGroups`, which needs one. A null catalogue with an active engine throws there today. Making the
   parameter required, or returning early, is an API decision.
4. **`CommNetSession429Tests.cs(262)`, CS8073.** `FirstOrDefault` over a struct list never gives null, so the "this
   craft has no hibernating core" early return can never run and the test goes on with a default part. Fixing it
   means deciding what the test should do for a craft without one.

`NoWarn` is not used anywhere. No Godot-generated warnings remain (the Godot source generators emit none in this
build); `tools/Headless` and `tools/Validate` build clean.

## Verification

- Clean builds (`--no-incremental`) of `Periapsis.sln` and `godot/Periapsis.Godot.csproj`: 0 errors, 6 warnings
  (the sites above; the Godot build repeats the three from sim).
- `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Periapsis.Data.Tests 1520 passed, 0 failed;
  Periapsis.Sim.Tests 5443 passed, 0 failed (two `Passed!` lines).
- Harness smoke `-harness pad-idle` (temporary saves and settings, `PERIAPSIS_QUALITY=0`, dummy audio): loaded,
  stepped, wrote its JSON and PNG, process exited on its own.

## Outcome

Warning sites 180 to 6; the six left are listed above and are real defects or API decisions, not noise. Worth
follow-up plans: the always-false `ReferenceEquals` on `WorldVessel` (abundance cache never used).
