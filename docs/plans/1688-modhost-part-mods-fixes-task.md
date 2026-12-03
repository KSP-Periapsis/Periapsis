# 1688 task: modhost part mods fixes

Plan: `1688-modhost-part-mods-fixes.md`.

## Blocks
- [x] Original body numbering in the stand-in (`modhost/Runtime/BodyNumbering.cs`, `NativeWorld.Body`), whole system given at the first step; `BodyNumberingTests` (stock bodies in the sim's order plus two added-pack bodies).
- [x] The star's stored spin in the generated body config (`StockBodyConfigGenerator.ResolveRotationPeriod`; install test now 17 of 17).
- [x] The mods' `saves/<game>/` folder (`NativeModuleProvider.EnsureModSaveFolder`).
- [x] Part-switch subtype by config name into DLL parts (`NativeModuleProvider.SavedForDll`).
- [x] Sweep: every part switch, fuel switch left on `LFO`, throttle-up step with particle count and `partsweep-throttle.png`.
- [ ] SmokeScreen particles (engine gets no thrust on the ring craft; plan Not done).

## Run
Corpus copy `C:/tmp/mc1688` (install data, Squad, SquadExpansion, the mods named, B9_Aerospace, CommunityResourcePack, Harmony), `--max-fps 30`,
`--audio-driver Dummy`, temp saves and settings, `PERIAPSIS_QUALITY=0`, same `PERIAPSIS_MODHOST_NATIVE_MODS` as plan 1687: passed, exit 0;
14 parts launched, 12 with DLL modules; **0 mod exceptions** (plan 1687: 704); 0 "no subtype" lines in the log (plan 1687: 1). Bodies listed 0 to 16
in the original order, the star at 432,000 s.

| Mod | Presses | Threw | Refused | Nothing visible | Notes |
|---|---|---|---|---|---|
| DMagic | 6 | 0 | 1 | 4 | magnetometer toggle shows Bt/inclination/declination; refusals are DMagic's situation rules |
| Near Future Electrical | 7 | 0 | 0 | 2 | RTG window has no button |
| Near Future Solar | 0 | 0 | 0 | 0 | no enabled button |
| SystemHeat | 4 | 0 | 0 | 1 | |
| Firespitter | 10 | 0 | 0 | 1 | |
| B9PartSwitch | 1 | 0 | 0 | 1 | editor: reactor mesh 3/4 meshes, mass unchanged; fuselage fuel switch Structural 0.08 t none, LiquidFuel 0.1918 t 208 LF; blanket cell switch 1.22/1.525 t |
| Kerbal Actuators | 15 | 0 | 0 | 14 | servo window no longer throws |
| SmokeScreen | 5 | 0 | 0 | 0 | throttled: 0 particles, engine 0 kN |

Tests: quick tier (ModHost 46, Data 1,349, Sim 6,138 passed), `BodyNumberingTests`, `EditorShipTests`, `ModAutopilotTests`; 0 build warnings.
