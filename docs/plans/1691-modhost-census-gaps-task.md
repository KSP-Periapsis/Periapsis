# 1691 task: modhost census gaps

Plan: `1691-modhost-census-gaps.md`.

## Blocks
- [x] Part sweep on the head (`-mods-part-sweep 1`, the ten part mods): exit 0, 0 mod exceptions, 0 at launch.
- [x] Window sweep on the head (`-mods-window-sweep`, twelve mod folders, MechJeb left out): exit 0, 0 mod exceptions.
- [x] Census: `ModLoadCensusTests` over the copy (63 DLLs; `TOTAL dlls loaded 63/63`, types 7695/7900, methods 66054/67964).
- [x] Per-folder census: `tools/ModdingDoc --mods-census` (47 folders, 919 parts, 919 with an unsupported-by-stock module).
- [x] Status table written into the plan's Outcome.
- [ ] Code fixes: none (see the plan's Outcome for why).

## Runs
Install copy `C:/tmp/mc1691` (a robocopy of the owner's `KSP-modtest`, 8.06 GB, GameData identical). Godot double-precision editor
`<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe`, head built Debug (0 warnings).
Flags: `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp `-saves`, `-content-settings`, `-game-settings` under `C:/tmp/w1691-run`.

- Part sweep: `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=DMagicOrbitalScience,NearFutureElectrical,NearFutureSolar,SystemHeat,Firespitter,B9PartSwitch,B9AnimationModules,WildBlueIndustries,SmokeScreen,DynamicBatteryStorage`. Exit 0. 14 parts launched (12 with DLL modules), 13 windows, 61 presses in the JSON `presses`. Per mod (threw / refused / nothing visible): DMagic 6 presses 0/1/4, NFE 7 0/0/2, SystemHeat 4 0/0/1, Firespitter 10 0/0/1, B9PartSwitch 1 0/0/1, Kerbal Actuators 15 0/0/14, SmokeScreen 5 0/0/0. NFS blanket and NFE RTG: no enabled button.
  Editor: reactor mesh switch 4 meshes (Inline) and 3 (Compact), mass 0.166 t, resources unchanged; throttle: 0 particles, not thrusting (SmokeScreen, other agent).
  Log: 3 B9TankSettings "already exists" lines at boot; 3 config files fail to parse; PartDatabase.cfg not found in the copy.
- Window sweep: same env with `000_ClickThroughBlocker,001_ToolbarControl,KerbalEngineer,TriggerTech,SCANsat,DMagicOrbitalScience,NearFutureElectrical,NearFutureSolar,NearFutureSpacecraft,NearFuturePropulsion,NearFutureLaunchVehicles,DynamicBatteryStorage`. Exit 0, `windowSweep.modExceptions` 0, no window threw. Nothing visible: KerbalEngineer toolbar (stack already up) 1, KAC Settings 7 and Add New Alarm 1, SCAN_BigMap 2, SCAN_ZoomMap 4, SCAN_Overlay 4, SCAN_Instruments 2; 12 KAC/SCAN controls skipped.
- Census: `PERIAPSIS_MOD_CORPUS=C:/tmp/mc1691 dotnet test modhost/Tests/...  --filter ModLoadCensusTests`: passed (2 tests). Output `C:/tmp/w1691-census.txt`.

## Checks
- Quick tier and 0-warning build: see the hand-back below.
