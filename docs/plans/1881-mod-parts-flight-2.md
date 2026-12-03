# 1881: do the mod parts work in flight? (second sweep)

**Status:** on branch `1881-mod-parts-flight-2` (worktree `C:/tmp/p1881-sw`, removed after the commit). Committed locally, not pushed, not merged.
Base: `1880-mechjeb-sim-links` (`5c432402`). Neither host cause below is fixed; the harness gained a science readout, a second science press and an engine feed.

## What changed in the harness

`-harness editor-part-mods -mods-part-flight <part[,part]>` (`godot/Scripts/Harness/Editor/EditorCheck.ModPartFlight.cs`):

- every tested part's stored science (`ScienceStateOf`: the stored `ScienceData` titles and amounts, and each experiment module's deployed flag and data) is written at 0 to 60 s as `<part> science`;
- every enabled "Log ..." button is pressed a second time at 10 s (a magnetometer or scope may refuse the first press before it is out);
- `nflv-engine-ar1-1` is an engine that hangs under `nflv-fueltank-5-1` (LiquidFuel and Oxidizer), added to the feed tables.

Unchanged: `battery-25` is always on the ring and is excluded from the tested list, so its row is its pool, not its own readouts.

## Runs

Install `<modtest-install>`, the 60-entry mod list of the brief, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `-sun-elevation 70`, `--max-fps 30`, `--audio-driver Dummy`, fresh temp `-saves`. Each run flew 60 s on the pad.

| Run | Parts | Result |
|---|---|---|
| r1 | capacitor-25, dmmagBoom, dmscope, nfs-panel-static-truss-1, docking-nose-0625-1, M2X_UST | 6 parts launched, 19 mod exceptions (all TweakScale, Kopernicus, FAR, SCANsat, KSPCommunityFixes groups, as in 1863) |
| r2 | nfe-reactor-0625-1, systemheat-sink-1, dmmagBoom, dmscope | 16 mod exceptions, none from SystemHeat |
| r3 | nflv-engine-ar1-1 | launched, 15 mod exceptions |

## Per-part table

| Part | Result | Evidence (harness JSON, `partFlight.rows`) |
|---|---|---|
| NF Electrical capacitor `capacitor-25` | **works** | Press "Discharge Capacitor" at 5 s: "Status=Discharging 3200.00 EC/s" at 10 s, pool 0 to 12010 (full) by 10 s. Press "Enable Recharge": "Status=Recharging 32.00 EC/s" from 20 s, pool 11939.5 (20 s), 11683 (30 s), 10920 (60 s). Caveat: the capacitor held charge outside the pool (the launch drain only empties pool tanks), so the 10 s fill is the capacitor's own store, not a source. |
| NF Electrical battery `battery-25` | **not measured separately** | It is the craft's pool holder in every run (pool capacity 12010 with the capacitor, 12070 with the reactor). It has no readouts of its own. |
| NFE reactor `nfe-reactor-0625-1` | **works as an EC source; heat readouts broken** | No "Reactor has no fuel!" line in r2 (0 matches in the log). Pool 9.7 EC at 10 s, 200 at 20 s, 629 at 30 s, 1102 at 40 s, 1575 at 50 s, 2049 at 60 s: about 33 EC/s, steady, no runaway. Buttons "Enable Reactor" and "Enable Hibernation" ok; "Enable Manual Control" skipped by the harness (plan 1873). |
| SystemHeat radiator / sink `systemheat-sink-1` with the reactor | **broken: no heat output** | Every sample in r2: "System Temperature=-", "Loop Temperature=-", "Core Temperature=" (blank), "Storage Temperature=", "Storage Capacity Used=" (blank). The loop temperature cannot be shown to rise or level. "Release Heat" ok. No SystemHeat exception in the log. |
| NF Solar static truss `nfs-panel-static-truss-1` | **not measured** | No buttons, no readouts. Its EC could not be told apart from the capacitor's recharge in r1. |
| DMagic magnetometer `dmmagBoom` | **unverified** | "Toggle Magnetometer" ok; "Log Magnetometer Data" ok at 5 s and again at 10 s. No science filed (science none at every sample). Readout only "Ore[Surf]=" (blank). Whether the extend happened is not shown. |
| DMagic scope `dmscope` (the science part) | **refused by the mod on the pad (correct), not verifiable here** | The log: "[DMagic] [screen] This telescope is not suitable for use during atmospheric flight or on the surface, try again in space." (2 lines, r2). The harness saw "ok" because the host returns no refusal to ExecuteAction. No data can be filed on the pad. |
| NF Launch Vehicles engine `nflv-engine-ar1-1` | **works (thrust seen at 0 s)** | Fed from `nflv-fueltank-5-1` (LF and Ox). "thrusting True" at 0 s with throttle 1. The harness's own first press at 5 s was "Shutdown engine" (ok), so "thrusting False" from 10 s is the press, not the engine. No thrust magnitude was sampled. |
| Deploy part `docking-nose-0625-1` (NF Construction docking) | **no deploy action** | Its window offers only "Lights on" (press ok). No deploy or extend action, so the deploy animation cannot be tested here. |
| Mk2 Expansion fuel switch `M2X_UST` | **not measured** | No buttons. The harness's LFO lookup found no subtype named "LFO" (the names are `#LOC_M2X_...` keys), so it chose the first subtype ("#LOC_M2X_ServiceBay_STR", title "Structural"). The fuel switch was not tested. |

## Host causes, ranked (not fixed in this plan)

1. **SystemHeat loop temperatures are never filled (`ModStateProbe.Loops` empty or null).** All temperature readouts of the sink and the reactor are null in every sample, while the reactor produces EC. The heat mod's vessel module (`SystemHeatVessel`) is the suspect: plan 1647 made it run on the loaded flight vessel, so the simulator may still be null or not ticked. Next step: in the harness, call `ModStateProbe.Loops(vessel)` at 0 and 10 s, and log the vessel module's `simulator` and `enabled` state.
2. **Refusals are reported as "ok" (DMagic, and every mod action).** `ExecuteAction` returns no status from the mod's own refusal, so a science press reads "ok" when the experiment refuses (the scope's surface message). A science part cannot be called working or broken from the press alone. Next step: read the mod's status message or the experiment's state (`ModuleScienceExperiment` / the DMagic module's flag) after the press, and fly the test in space (a rails or orbit fixture) for the scope and magnetometer.

Rest, not fixed:

- The launch drain empties the pool tanks only; a capacitor's own store still fills the pool at discharge (harness gap, row 1).
- The fuel-switch choice matches "LFO" by name; Mk2 switches are `#LOC_` keys, so the LFO choice never matches (harness gap).
- The docking part has no deploy action in its window (no test possible on this part; look for a deploy part with an animation action).
- The truss panel has no readouts, so its solar output cannot be shown on the pad.
- 15 to 19 mod exceptions per launch (TweakScale `SetupFromConfig`, Kopernicus `StarLightSwitcher`/`ShadowMan`, FAR, SCANsat), as in 1863.

## Install written by the runs (process problem)

The brief asked for `KSP-modtest` read only. The runs wrote into it: `GameData/001_ToolbarControl/PluginData/ToolbarControl.cfg`, `GameData/KerbalEngineer/Settings/*.xml` (6 files), `GameData/MechJeb2/Plugins/PluginData/MechJeb2/mechjeb_settings_*.cfg` (6 files), `GameData/SCANsat/PluginData/Settings.cfg`, `GameData/TriggerTech/KerbalAlarmClock/Plugins/PluginData/settings.cfg` (and its `.err` file), `GameData/ModuleManager.ConfigCache`, `ConfigSHA`, `Physics`, and about 100 `ContractConfigurator/log/ScanSatOfficial/*.log` files. Plan 1873's open item 2 records the same cause (the flight writes the mods' settings into the install). These files were not restored: there is no copy of their earlier content.

## Tests

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install): see the report for the `Passed!` count. `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
