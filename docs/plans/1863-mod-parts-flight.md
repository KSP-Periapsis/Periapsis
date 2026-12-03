# 1863: do the mod parts work in flight?

**Status:** on branch `1863-mod-parts-flight` (worktree `C:/tmp/p1863-sw`, removed after the commit). Committed locally, not pushed, not merged.
Base: `1857-last-kopernicus-far` (`5e3f1eb7`).

## What was added

`-harness editor-part-mods -mods-part-flight <part[,part]>` (`godot/Scripts/Harness/Editor/EditorCheck.ModPartFlight.cs`, dispatched in `EditorCheck.PartMods.cs`):
one craft per run, a stock probe core as the root, `battery-25` and the named part on a ring (an engine named in `PartFlightFeed` hangs under its own argon tank).
Launched on the pad with the sun up (`-sun-elevation 70`). Each named part's enabled buttons are pressed once at 5 s. At 0, 10 ... 60 s the readouts of each part,
the craft's electric charge pool and whether it thrusts are written to `partFlight.rows`. A craft with no engine starts with every electric charge tank drained
(a full pool shows no production). The window info is written at 0 s and 60 s.

## Per-part table (KSP-modtest install, the 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`)

| Part | Result | Evidence (harness JSON, `partFlight.rows`) |
|---|---|---|
| Near Future Solar, `nfs-panel-deploying-advanced-1x2-wv4-1` | **works** | "press deploy: ok"; EC pool 0 at 10 s, then 6.3 / 22.6 / 40.1 / 57.3 / 74.6 at 20 ... 60 s. Window at 60 s: "Sun: 56%, 2.24 EC/s", deploy button now "Retract panel" |
| Near Future Solar, `nfs-panel-static-truss-1` | **not measured** | Run before the drain change: the battery pool was already full (12010 of 12010), so no production could show. The part has no buttons and no readouts. Not rerun |
| Near Future Electrical reactor `nfe-reactor-0625-1` + SystemHeat `systemheat-sink-1` | **broken** | Log, every step: `[SystemHeat][ModuleSystemHeatFissionReactor]: Reactor has no fuel!`. The EC pool stays 0 for 60 s. Loop and core readouts are empty ("System Temperature=-", "Core Temperature=", "Storage Capacity Used="). The reactor's buttons (Enable Reactor, Enable Manual Control, ...) and the sink's "Release Heat" return "ok" with no visible change. Window temperatures stay at 288 K |
| DMagic `dmscope` (Scope) | **unverified** | Buttons "Log Visual Observations" and "Toggle Shutter" return "ok". No readouts before or after; the science result is not read by this harness, so whether data was filed is not known |
| Near Future Propulsion `ionArgon-0625` (argon tank stacked under the core) | **broken, cannot launch** | Run 5: the craft never reaches flight. The editor's autosave and mass path throw every frame: `ModuleB9PartSwitch.get_CurrentSubtype()` ArgumentOutOfRange (no subtype chosen). Run 6, after the harness chose the switch's subtype in the part window (as the part sweep does): `Cannot assign subtype because no subtype with name = '0.625m' exists`. The craft still never launched |
| WildBlueIndustries converter / inflatable | **not in install** | `GameData/WildBlueIndustries` has only `SampleArm.cfg` and `SampleCrane.cfg` (sample arm and crane). No converter or inflatable to test |

Not run (time): Near Future Electrical battery alone and capacitor (`capacitor-25`), SystemHeat exchanger, DMagic magnetometer and surface laser.

Mod exceptions per run were 31 in every launched craft (`modExceptions`). They are the Kopernicus, TweakScale, FAR and DynamicBatteryStorage groups already listed in plan 1857; this plan did not change them.

## Host causes, ranked (not fixed in this plan)

1. **Part-switch subtype names (ionArgon-0625, and probably every B9 part with a non-default switch).** The editor sends the display title (`0.625m`) to the DLL, which
   matches the config name only (`B9PartSwitch.Matches` and `SavedForDll` in `modhost/Runtime/NativeModuleProvider.cs` already map a title to its config name for
   saved crafts, not for a live choice). A part placed with no subtype chosen also throws in `get_CurrentSubtype` on every editor frame. This blocks the launch,
   so it is the biggest one. The next step: find the live editor choice path (the choice reaches the DLL through the external field / kept module), and map the title
   to the config name there, plus a default subtype index for a fresh part.
2. **Reactor fuel (`nfe-reactor-0625-1`).** The mod says "Reactor has no fuel!" while `EnrichedUranium` is defined (`CommunityResourcePack/CommonResources.cfg`, density 0.01097)
   and the part's own `RESOURCE { name = EnrichedUranium amount = 10 }` is in its config. The craft's inventory or the part's resource list drops it before the mod reads it.
   Not traced. Check whether the native host's part resource list (`PartResource`, `modhost/Stubs/Assembly-CSharp/Resources.cs`) has the tank.
3. **Science readout (DMagic).** The harness does not read the science data or any experiment state, so a DMagic press cannot be verified. A readout of the
   experiment (filed data, the experiment's status) is needed before the Scope can be called working or broken.

## Process notes

- Runs 1 to 6 used the brief's command with `-harness editor-part-mods -mods-part-flight <part>`. Run 5 and run 6 (ion) were stopped by hand after the
  editor stalled (the autosave exception repeated every frame, no launch); only the Godot processes started for those runs were stopped.
- The machine is shared; one flight run took 4 to 15 minutes wall time.

## Tests

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) with `PERIAPSIS_KSP_INSTALL=<KSP install>`: three `Passed!` lines, Failed 0 in each: ModHost.Native 220, Data 1335, Sim 6192 (1 skipped, an install-tier test).
`dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
