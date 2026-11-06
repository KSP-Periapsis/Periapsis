# Mod support into per-mod folders (backlog)

**Goal.** Apply the AGENTS.md rule "Mod support lives per mod" (owner, 2026-11-06) to the code that exists:

- Mod-only modules move to `sim/Mods/<ModName>/<ModuleName>.cs` (drawing side `godot/Mods/<ModName>/`): Firespitter (plan 1484:
  `FSengine`, `FSplanePropellerSpinner`, `FSalternator`, `FSwheel` and the accepted guide/window modules), DMagic (plan 1476),
  KerbalActuators and Near Future pieces, the mod modules of plan 1464.
- Mod modules that do a stock job become alias tables (`sim/Mods/<ModName>/Aliases.cs`) behind one module-family lookup:
  ReStock `ModuleRestockLaunchClamp` -> `LaunchClamp` (plan 1513), `ModuleRestockLinkedMesh` -> `CModuleLinkedMesh` (plan 1496,
  with its own transform key names). Every call site that names a stock module literally asks the lookup instead.
- The mod compatibility page (`docs/43`, `tools/modding-doc`) can then list a mod's support from its folder.

**Acceptance.** No behaviour change: quick tier, install tier and the `PERIAPSIS_MOD_CORPUS` mod tests pass unchanged; `-harness firespitter`
and the editor mod-part checks pass. A grep for the literal stock module names outside `Mods/` and the lookup finds no new name checks.
