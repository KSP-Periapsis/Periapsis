# 185-craft-header-census.md — Are the craft writer's `vesselType` and `missionFlag` wrong?

**Status:** DONE (2026-10-12). Census says no. No code change.
**Branch:** `185-craft-header-census`
**Fixes:** the `EditorAssemblyDraftCraftWriter` row of known-bugs "Smaller code-level wrongness".

## Census (the configured install's stock `Ships/VAB` and `Ships/SPH`, read through the running game, 59 files)

Header pairs before the first `PART`:

| Key | VAB (26 files) | SPH (33 files) |
|---|---|---|
| `vesselType` | `Debris` 23, `Ship` 1, absent 2 | `Debris` 17, `Plane` 2, absent 14 |
| `missionFlag` | a flag asset path 24, absent 2 | a flag asset path 19, absent 14 |

`vesselType` is mostly `Debris` even on stock rockets and planes, and absent from 16 of 59 files. So the editor does not
use it as the vessel's role. `missionFlag` names a flag asset of the installing game; Periapsis ships no flag
assets. The writer's `vesselType = Ship` (a value stock files carry) and empty `missionFlag` are therefore valid
choices, not stubs to fill. The writer's doc comment still calls them stubs. That wording is left for the next plan
that touches the file.
