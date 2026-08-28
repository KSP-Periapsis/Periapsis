# CLAUDE.md — Periapsis (engine implementation)

This is the **product repo**: a clean-room, independently-implemented KSP-like engine. Its own git
repository, separate from the parent workshop (`KSP/CLAUDE.md` governs that — clean-room *spec writing*,
a different activity from this one). Read `README.md` first for layout, build, and test commands; this
file is rules and workflow, not setup.

## Hard rules

- Never modify anything under `Kerbal Space Program/` (the reference install). Read-only corpus.
- Never redistribute game content — no texture, icon, or asset in any commit or release artifact.
- `sim/` has **zero references to `UnityEngine`** (ADR-002). Presentation-only in `unity/`.
- Unity scripts (`unity/Assets/**/*.cs`) compile as **C# 9**. Do not use C# 10+ syntax
  there (`with` on structs, file-scoped namespaces, `global using`, raw string
  literals, …). `sim/` and `data/` use `<LangVersion>latest</LangVersion>` and ship
  into Unity as **netstandard2.1** plugins (`unity/sync-plugins.ps1`); that is an API
  surface, not a language version — modern C# in those projects is fine.
- No decompiled or reverse-engineered source anywhere in this repo, in any form.
- No trademarks (game title, abbreviation, crew species, celestial body names) in project-authored
  text — prose, identifiers, UI strings, file names. Substitutes: `docs/06-terminology.md`. Exception:
  strings a loader must byte-match (shader names, `.mbm` magic bytes, asset paths) are quoted data
  literals, not prose.
- No hardcoded install path in tooling — always a runtime argument/setting.

## Docs

- `docs/` — implementer-facing specs (numbered `01`–`16`), refreshed from the workshop's
  `format-docs/` when a brief starts. Read before touching a format this repo already parses; cite
  rather than duplicate.
- `docs/00-project-plan.md` — the standing plan. **Update it when you finish something** — check the
  box, record the number and denominator, not just a checkmark.
- `docs/plans/` — one plan (`NNN-<slug>.md`) + task doc (`NNN-<slug>-task.md`) per non-trivial
  feature.
- `docs/plans/how-to-implement-a-plan.md` — **follow this for any non-trivial change** (>1 file, or
  any new file): branch → investigate → write plan+task doc, stop for approval → delegate
  implementation, stop before commit → review diff → commit only on explicit instruction. Check its
  "When to Skip Stages" table for trivial fixes. Standing override baked into that doc already: Stage
  5c is squash-merge into `main`, not `--no-ff`.

## Build & test

```
dotnet test Periapsis.sln
powershell -File unity/sync-plugins.ps1
```

Full command list in `README.md`. Always run `dotnet test` after touching `sim/`/`data/` before
declaring anything done.

Unity-side (`unity/Assets/**/*.cs`) has no equivalent automated check — `dotnet build` doesn't cover
it, and headless `Unity.exe -batchmode` typically can't be driven from an agent shell (licensing IPC
handshake fails even when the install is fine). Don't burn time retrying that; ask the user to verify
in the Editor themselves — this project already treats visual/Editor verification as something that
can't be delegated.

**Unity never sees `sim/`/`data/` source directly** — it references the precompiled
`Periapsis.Sim.dll`/`Periapsis.Data.dll` sitting in `unity/Assets/Periapsis/Plugins/` (gitignored,
per-checkout build output). `dotnet build`/`dotnet test` passing against the `net8.0` target does
**not** refresh those — a new type or method added to `sim/`/`data/` will compile and test clean on
the .NET side while Unity still throws `CS0246: The type or namespace name '...' could not be found`
against the stale DLL. Whenever a change to `sim/`/`data/` is about to be verified in the Unity
Editor, run `unity/sync-plugins.ps1` (or `.sh`) first — it rebuilds both projects for `netstandard2.1`
and copies the DLLs into `Plugins/`. Do this before telling the user to test in Unity, not after they
report a missing-type error.

## Workflow notes

- Never push without being asked, even after a commit/merge lands.
- After a squash merge, `git branch -d <feature-branch>` will always fail ("not fully merged") — that
  is expected, not an error. Confirm with the user before `-D`.
- If a "finish"/"ship it" signal arrives alongside a report that something in the plan's acceptance
  criteria doesn't work, ask which they mean rather than assuming.
- Never hand-edit a `.unity` scene file. Scenes under `unity/Assets/Periapsis/Scenes/` are generated
  by `unity/Assets/Periapsis/Editor/SceneBuilder.cs` (menu item `Periapsis/Build Scenes`) — a
  serialized field value baked into a committed scene does not update just because a MonoBehaviour's
  C# default changed. If a change requires the scene to be regenerated to take effect, say so and let
  the user run the rebuild themselves; don't touch the `.unity` file directly.
