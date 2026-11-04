# Backlog: mod support queue after plan 1464

Owner, 2026-11-02: support popular mods generically (any public information may be used, including published mod source; never decompile
DLLs; temporary test installs go under the temp folder). Plans 1387, 1440 to 1452 and 1464 took the near-future packs, SystemHeat, SCANsat, the
modding doc, per-game mod lists, hidden parts, the lift fans' hover assist and rotors, the intake door and the SCANsat resource display. Visual mods (EVE,
Scatterer, Parallax) are out of scope for now (plan 1387 section 7).

What is left (the modules plan 1464 chose not to build, on the modded test copy: 20 of 928 parts still carry one, 11 module names):

| Module | Parts | What it would take |
|---|---|---|
| `ModuleMultiJettison` | 8 | a jettison of named panels on staging with debris; cosmetic (20 kg of aeroshell panels), needs a generic debris spawn |
| `WBI*Controller`/`WBIServoManager` (sample arm and crane) | 2 | the mod's own servo plugin (`WBILightController`, `WBIMagnetController`, `WBIRotationController`, `WBITranslationController`); plan 469's servos cover a different module family |
| legacy NF Electrical reactors, fuel and recycler | 10 | nothing: `category = none`, hidden in the original |

Gaps inside what plan 1464 built (each is `[H]`, see its section 3): hover acts on one part, not its symmetry counterparts; a group that mixes a hovering engine with an ordinary one shares one throttle;
the rotor spinner has no reverse-thrust toggle and no turn to a neutral angle; the intake has no off switch.
