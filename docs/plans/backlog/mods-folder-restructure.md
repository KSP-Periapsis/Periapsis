# Mod support into per-mod folders (backlog)

**Goal.** Apply the AGENTS.md rule "Mod support lives per mod, in one top-level folder" (owner, 2026-11-06) to the code that exists:

- A top-level `mods/` folder, one folder per mod: `mods/<ModName>/Sim/` (a project referencing `sim/` and `data/`, no engine) and
  `mods/<ModName>/Head/` (referencing the presentation head; engine-neutral name) only when the mod draws something. One place per mod, so a mod written for Periapsis
  itself drops in the same way.
- A registry in the core (`sim/`) through which a mod registers its modules, aliases and drawing hooks; the core and the head never name a mod.
  Decide how the head finds the mod projects (project references listed in one file, or discovered by folder) and how a future third-party
  mod is loaded (same registry, built separately); write that down as an ADR.
- Mod-only modules move there: Firespitter (plan 1484: `FSengine`, `FSplanePropellerSpinner`, `FSalternator`, `FSwheel` and the accepted
  guide/window modules), DMagic (plan 1476), KerbalActuators and Near Future pieces, the mod modules of plan 1464.
- Mod modules that do a stock job become alias tables (`mods/<ModName>/Sim/Aliases.cs`) behind one module-family lookup:
  ReStock `ModuleRestockLaunchClamp` -> `LaunchClamp` (plan 1513), `ModuleRestockLinkedMesh` -> `CModuleLinkedMesh` (plan 1496,
  with its own transform key names). Every call site that names a stock module literally asks the lookup instead.
- The mod compatibility page (`docs/43`, `tools/modding-doc`) lists a mod's support from its folder.

**Acceptance.** No behaviour change: quick tier, install tier and the `PERIAPSIS_MOD_CORPUS` mod tests pass unchanged; `-harness firespitter`
and the editor mod-part checks pass; the builds keep 0 warnings on Windows, macOS and Linux (ADR-015). A grep for mod names in `sim/` and
`godot/` finds none, and a grep for the literal stock module names outside the lookup finds no new name checks.
