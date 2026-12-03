# 1687 task: modhost part mods as a player uses them

Plan: `1687-modhost-part-mods-sweep.md`.

## Blocks
- [x] Harness mode `-mods-part-sweep` (`EditorCheck.ModParts.cs`): test craft, editor part switch, every window, every button and slider once.
- [x] Diagnostics: `NativeModuleProvider.BodyStates()`.
- [ ] Fix the magnetometer overflow (needs the star's spin and the original body numbering; Not done).

## Runs
Corpus copy `C:/tmp/mc1687` (install data, Squad, SquadExpansion and the mods named, CommunityResourcePack, Harmony), `--max-fps 30`,
`--audio-driver Dummy`, temp saves and settings, `PERIAPSIS_QUALITY=0`.
`PERIAPSIS_MODHOST_NATIVE_MODS=DMagicOrbitalScience,NearFutureElectrical,NearFutureSolar,SystemHeat,Firespitter,B9PartSwitch,B9AnimationModules,
WildBlueIndustries,SmokeScreen,DynamicBatteryStorage`: passed, exit 0, 168.9 s; 14 parts launched, 12 with DLL modules; 704 mod exceptions
(703 magnetometer `OverflowException`, 1 Kerbal Actuators). DMagic alone (`-mods-part-list dmmagBoom`): 3 exceptions; `bodies` shows the star at
index 0 with spin 0 and Kerbin's counterpart at 4.

| Mod | Part(s) | Presses | Works | Throws | Nothing visible |
|---|---|---|---|---|---|
| DMagic | magnetometer, telescope, surface laser | 6 | science runs answer with DMagic's own situation rules (2 refused on the pad, correctly); laser run accepted | magnetometer `Update` every frame (overflow) | deploy/toggle buttons: animation not a readout |
| Near Future Electrical | 0.625 m reactor, MMRTG | 7 | enable reactor, manual control, hibernation change the window; safety override slider sets 1000 | 0 | transfer, jettison |
| Near Future Solar | blanket array | 0 | window opens | 0 | no enabled button |
| SystemHeat | heat sink, exchanger | 4 | release heat, disable exchanger, direction toggle change the window | 0 | outlet slider |
| Firespitter | nose engine, landing gear | 10 | engine activate, reverse thrust, motor, brakes, steering toggles, steer slider | 0 | transfer |
| B9PartSwitch | fuselage (flight), reactor mesh switch (editor) | 4 choices | editor model 3 <-> 4 meshes, mass and resources unchanged | 1 log error ('0.625m' subtype) | fuselage: no flight controls (editor-only switch) |
| Kerbal Actuators | sample arm | 15 | buttons taken | servo GUI: `DirectoryNotFoundException` (sequence folder) | 14 rotate buttons (no readout of the angle) |
| SmokeScreen | B9 VS1 engine | 5 | VTOL toggles cycle angle, mode, inversion | 0 | no particles (not throttled) |

- Quick tier and 0-warning rebuild: see the hand-back.
