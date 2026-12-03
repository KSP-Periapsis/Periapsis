# 1870: MechJeb ascent to orbit (Kerbal X, native mod host)

Branch `1870-mechjeb-orbit`, from `1867-mechjeb-engage` (38a44314). Not pushed, not merged.

## Goal

Run the MechJeb ascent scenario (`-mods-autopilot ascent`) with the native host on and the full mod list, Engage pressed, and report the
ascent: max apoapsis, final periapsis, heading at 1 to 5 km, time to a periapsis above 70 km (or where it fails). Fix host causes of failure.

## Setup

- Install `<modtest-install>` (read only). `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = the full `-mods` list
  (comma list, the same string as `-mods`; it contains MechJeb2, MechJebForAll, ModuleManager.4.2.3.dll, 000_Harmony, KerbalEngineer,
  001_ToolbarControl and 000_ClickThroughBlocker). `PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`, `-mod-log info`.
- Launch: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, fresh `-saves`, `-content-settings`,
  `-out`, temp under `C:\tmp\p1870-*`. Cap 25 minutes wall clock per run.
- The install has no `PartDatabase.cfg` (`PartDatabase.cfg not loaded ... most parts will have no drag data`). Not changed here.

## Findings

1. **Autopilot core and Engage are present.** The MechJeb log shows `Prelaunch -> Ascend` in both runs, so MechJebForAll's patch
   (`@PART[*]:HAS[@MODULE[ModuleCommand]]:NEEDS[MechJeb2]`, a `MechJebCore` on each command pod) reached the Kerbal X. The `autopilotCores`
   and Engage-press lines are in the harness JSON, which runs did not write (see 4).
2. **Flight-computer check:** `editor check failed: no mod exception: 62` in both runs. Non-fatal; the scenario went on. The 62 are the
   per-frame exceptions listed in finding 5.
3. **The stage-stats error (the coordinator's item).** `MechJebModuleCustomInfoWindow` and `MechJebModuleNodeExecutor` throw
   `KeyNotFoundException: The given key ' (Part)'` every frame (run 1: 2,000+ lines by the first 40 s; run 2: 5,900+ by the end).
   The key is the engine's `ToString()` of a part whose name is empty.
   - Cause found in the stand-in: `modhost/Stubs/UnityEngine.CoreModule/Objects.cs` `Object.ToString()` returned the private `_name` field,
     not the virtual `name` (a component's name is its game object's). A part printed `" (Part)"`.
   - **Fixed** in the stand-in: `ToString()` now reads `name`. Test `modhost/Tests/ObjectNameStandInTests.cs` (2 tests, pass).
   - **Not fixed in practice.** Run 2, with this change built in, still throws the same key every frame. So a part with an empty name still
     reaches the lookup by a path that does not go through `Object.ToString()` (or its name is still empty when the sim reads it).
     The source of that key is open. Next step: find where the sim builds the key (the `SimVesselBuilder` input: our `IShipconstruct.Parts`
     list, `Vessel.parts`, or a part added by `CreateBarePart`/`MirrorBareParts`) and log the part names it sees.
4. **Harness JSON not written.** Both runs were stopped at the 25 minute cap (run 1 by me at about 02:31, run 2 at about 03:00) before the
   scenario's last step, so `harness-editor-part-mods.json` (autopilotCores, Engage, the samples) was never written. The results below are
   from the `[ascent-sample]` log lines.
5. **Mod exceptions (62 at the flight check, 5,900+ in the log by the end):** TweakScale `Scaletype==null` on most parts; FAR
   `NullReferenceException` in `SetupICrossSectionAdjusters`; Kopernicus `DrawIcons` `TypeLoadException` (muted after 10 frames);
   `PSystem.systemScale` and `SunFlare.Instance` missing fields. Not fixed here.

## Ascent results (log lines, not the harness JSON)

Sample time `t` is UT; the first sample (on the pad) is t=11694 in both runs. Altitudes and apsides are metres as the sample prints them.

| | Run 1 | Run 2 |
|---|---|---|
| Max apoapsis | 96,964 km (t=11953) | 211,435 km (t=11953) |
| Apoapsis at 80 km target | t=11813 (80,049 m) | t=11802 (80,001 m) |
| Periapsis above 70 km | t=11929 (70,108 m), 235 s after the first sample | t=11930 (72,195 m), 236 s after the first sample |
| Final periapsis (last sample) | 79,680 m (t=11953, run stopped at cap) | 105,645 m (t=12014, last with a value) |
| Heading at 1 to 5 km | 90.8 to 91.3 deg | 90.8 to 91.1 deg |
| Engine (from the samples' thrust field) | 2,400 kN to about t=11810, then 0 kN while apoapsis holds at 80 km; burn again from about t=11911; 250 kN at the end | 1,800 to 1,500 kN to about t=11880, then 0 kN, then 1,500 kN and 250 kN from about t=11930 |

**Outcome:** the vehicle reached 80 km apoapsis, then the periapsis crossed 70 km at about 235 s after the first sample. Apoapsis
then ran away (96,964 km in run 1, 211,435 km in run 2, both at t=11953) and reads NaN afterwards, so the orbit is not closed: the
craft is not held to the 80 km target. Heading held 90 to 91 deg at 1 to 5 km (east). So the ascent **does reach a periapsis above
70 km** but **does not reach a stable orbit**. Circularisation is not what the autopilot does here. Cause not found (the runaway
happens after the first burn cut; the guidance and our throttle/burn path are the suspects).

## Changes

- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: `Object.ToString()` reads `name` (virtual), as the engine does.
- `modhost/Tests/ObjectNameStandInTests.cs` (new): a component prints its game object's name; a game object prints its own.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the change).
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter ObjectNameStandInTests`: 2 passed.
- Quick tier: see the commit report.

## Not verified / open

- The `' (Part)'` KeyNotFoundException still fires after the ToString fix (finding 3). Open.
- Apoapsis runaway after the first cut (findings Outcome). Open.
- `autopilotCores` non-empty and Engage pressed: shown by `Prelaunch -> Ascend` in the log, not by the JSON (not written).
- TweakScale, FAR, Kopernicus and missing `PartDatabase.cfg` (finding 5). Open.
