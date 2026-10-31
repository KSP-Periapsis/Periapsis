# Backlog: move the harness checks into a harness folder, by topic

**Owner, 2026-10-30:** queued ("could we keep them in a harness folder?").

The Godot harness scenarios are 166 `*Check*.cs` files spread over `godot/Scripts` and its subfolders, beside the game code.
`EditorCheck` alone is 40 partial-class files, and 11 files across the head are named after the plan that added them
(`EditorCheck.Move764.cs`, `Placement754`, `Reattach755`, `Sym633`, `Sym638`, `Drill664`, `Elevon665`, ...), which says
when a check was written, not what it checks.

**Do:**
- Move every harness file (the scenario classes, their partial files, `Harness.cs`, `HarnessDefaults`, `HarnessJson` and
  other harness-only helpers) under `godot/Scripts/Harness/`, one subfolder per area (`Editor/`, `Flight/`, `Map/`, `Hub/`,
  `Tracking/`, `Career/`, `Eva/`, ...). Game code stays where it is; nothing the game uses moves.
- Fold the plan-numbered partial files into topic files (`EditorCheck.Symmetry.cs`, `EditorCheck.Attach.cs`, ...).
  Their command-line flags get topic names, with the old flags kept as aliases so plan docs and AGENTS.md still work.
- Move each `.cs.uid` with its script; check no scene references a moved script by path.
- Update `godot/README.md`'s harness section and AGENTS.md references to the new paths.

**Done when:** the head builds with 0 warnings, every harness scenario runs as before (a smoke run of each scenario's
default), and `godot/Scripts` outside `Harness/` holds no harness-only file.

## Outcome (plan 780)

Moved the scenario checks under `godot/Scripts/Harness/` by area (`Flight`, `Effects`, `Terrain`, `Science`, `Eva`, `Audio`, `Iva`, `Hub`, `Map`, `Boot`) with `git mv`, `.cs.uid` files with their scripts; `Harness.cs`, `HarnessDefaults.cs`, `HarnessJson.cs` at the folder root. Five plan-numbered partial files renamed to topic names (`MissionControlCheck.ContractLines`, `.PartTest`, `.Rescue`, `.ContractNumbers`, `MapCheck.TargetMarkers`). No scene or test references a script path. Scenario names and flags unchanged. Not done (see `backlog/harness-folder-rest.md`): `EditorCheck*`, the tracking-station checks, a few harness-only helpers, flag aliases.
