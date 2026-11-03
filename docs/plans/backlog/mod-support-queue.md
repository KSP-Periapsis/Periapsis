# Backlog: mod support queue after plan 1452

Owner, 2026-11-02: support popular mods generically (any public information may be used, including published mod source; never decompile
DLLs; temporary test installs go under the temp folder). Plans 1387 and 1440 to 1452 took the near-future packs, SystemHeat, SCANsat, the
modding doc, per-game mod lists and hidden parts. Visual mods (EVE, Scatterer, Parallax) are out of scope for now (plan 1387 section 7).

What is left (the modules plan 1452 section 2 chose not to build, on the modded test copy: parts that still carry one):

| Module | Parts | What it would take |
|---|---|---|
| `WBIHoverController` | 5 | a vertical-speed hold assist for lift fans with its key bindings |
| `WBIPropSpinner` | 5 | a node-spin driver in the heads (rotor with the throttle, blurred rotor swap); cosmetic |
| `ModuleMultiJettison` | 8 | a jettison of named panels on staging with debris; cosmetic |
| `AnimatedIntake` | 1 | the intake door's close animation |
| `WBI*Controller`/`WBIServoManager` (sample arm and crane) | 2 | the mod's own servo plugin |
| `SCANresourceDisplay` | 5 | the part's own resource display switch |
| legacy NF Electrical reactors, fuel and recycler | 10 | nothing: `category = none`, hidden in the original |
