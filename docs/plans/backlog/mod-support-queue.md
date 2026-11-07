# Backlog: mod support queue after plan 1464

Owner, 2026-11-02: support popular mods generically (any public information may be used, including published mod source; never decompile
DLLs; temporary test installs go under the temp folder). Plans 1387, 1440 to 1452 and 1464 took the near-future packs, SystemHeat, SCANsat, the
modding doc, per-game mod lists, hidden parts, the lift fans' hover assist and rotors, the intake door and the SCANsat resource display. Visual mods (EVE,
Scatterer, Parallax) are out of scope for now (plan 1387 section 7).

Plan 1534 built `ModuleMultiJettison` (8 parts) with a generic debris spawn (`ObjectJettisonSpec`, `DemoFreePlaySession.ReleaseObjects`); open there: no stage card for a part whose only stage action is a jettison, and the default staging of the module is unknown `[H]`.

What is left (on the modded test copy; the WBI arm and crane are low value by the owner's decision, the rest need systems that do not exist yet):

| Module | Parts | What it would take |
|---|---|---|
| `WBI*Controller`/`WBIServoManager` (sample arm and crane) | 2 | the mod's own servo plugin (`WBILightController`, `WBIMagnetController`, `WBIRotationController`, `WBITranslationController`); plan 469's servos cover a different module family |
| legacy NF Electrical reactors, fuel and recycler | 10 | nothing: `category = none`, hidden in the original |
| DMagic `DMAnomalyScanner` | 1 | plan 1476 left it: needs the list of surface anomalies of a body and the distance to the nearest (the mod files the result under it) |
| DMagic `DMAsteroidScanner` | 3 | an asteroid interior scan on the ore-analysis system (plan 1476) |
| DMagic `DMSeismicHammer`, `DMSeismicSensor` | 2 | thumps and pods on the ground timed against each other by distance (plan 1476) |

Plan 1476 built DMagic Orbital Science's experiment modules (31 of the 36 loaded parts; see `1476-dmagic-science.md`); its gaps `[H]`: animation timing keys, several stored samples (`experimentLimit`), asteroid reports, bathymetry depth, the DMagic contract types (out of scope).

Gaps inside what plan 1464 built (each is `[H]`, see its section 3): hover acts on one part, not its symmetry counterparts; a group that mixes a hovering engine with an ordinary one shares one throttle;
the rotor spinner has no reverse-thrust toggle and no turn to a neutral angle; the intake has no off switch.
