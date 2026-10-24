# Task 623: part mods (umbrella)

Plan: `623-part-mods.md`. Not approved; do not implement. Each phase becomes its own plan and task doc when started.

## Phase checklist

- [ ] 1 Stock filter (`KspCorpus` stock view) for every install-backed test and census; boot mod report.
- [ ] 2 Config database over all `GameData`; catalogues read from it; `Squad/` path constants removed.
- [ ] 3 Tier a: unified model/texture URL resolver, computed drag cubes for parts missing from `PartDatabase.cfg`, mod resources/tech.
- [ ] 4 Patch dialect spec in `docs/` (public docs + corpus census only) and parser.
- [ ] 5 Patch apply with passes, `:NEEDS`, `:HAS`, arithmetic; report.
- [ ] 6 Unknown modules inert + notice; missing-part craft/save handling; verbatim round-trip.
- [ ] 7 Tier c: config-only switcher module.

## Rules for every phase

- No mod file content in the repo; tests read the install and return early without it.
- Never read or load a mod DLL or the patcher's source.
- Stock tests must pass with mods installed.
- Run full `dotnet test Periapsis.sln` (two `Passed!` lines) and the `mods` harness scenario at completion.
