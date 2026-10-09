# 103 task — the last .mu residual is a box collider

Read `docs/plans/103-radial-decoupler-plate.md` (the bytes and the reading), `AGENTS.md`, `docs/02-mu-model-container.md`
§5.1, §8.8–§8.9.1 and §10, and `docs/04-specification-standard.md` (labels; corrections in place).

Do **not** read or cite `docs/observations/OBS-2026-10-08-radial-decoupler-hierarchy.md` as evidence for anything in
this plan; it has a provenance exception and is not needed.

Read: `data/Model/MuMeshExtractor.cs` (the object-chunk switch around `case 24` / `case 23`, version-0 handling, header
recovery), `data/Model/ModelExtract.cs` (`ObjectNode`, its `BoxCollider` property and type), existing whole-corpus tests
in `tests/Periapsis.Data.Tests` (grep `MuMeshExtractor.ExtractFile`), `docs/analysis-tools/muprobe` (`Program.cs`
modes, the `walk` tag table).

## Block 1

1. Extractor: tag 6 reads six floats, size then centre, onto the object's box collider (reuse the existing type if its
   fields fit; otherwise a small new type next to it). Where tag 6 is valid (any version, or version 0 only) is decided
   by the census in step 2: allow it where it occurs.
2. Test `BoxColliderTag6_103Tests.cs` (corpus-guarded): count tag-6 chunks over all 702 files and print the files;
   `decouplerRadialHDM/model.mu` extracts with a non-empty material table, an object `base` with a non-collision mesh,
   and box collider size ≈ (0.04, 0.84, 1.796); corpus-wide header recovery count is 0.
3. `dotnet test Periapsis.sln` green; report counts and the test's printed census.

## Block 2

1. docs/02: close the §8.9 residual and the matching §10 item with the plan's byte table and reading ([P]); update the
   header status lines and the 701/702 progress row (add a row for this change). Short; do not restructure.
2. muprobe: if `walk` has its own tag table, add tag 6 and run `dotnet run --project docs/analysis-tools/muprobe --
   <install>/GameData walk` (install path: the KspCorpus locator's result; pass it as an argument). Report the result.
3. `powershell -File unity/sync-plugins.ps1`.

Do not commit; do not open the Unity Editor.

## Acceptance

- [x] Tag 6 read; census printed; decoupler file complete; 0 header recoveries
- [x] `dotnet test` green
- [x] docs/02 residual closed
- [x] Live: no magenta, plate drawn (reviewer)
