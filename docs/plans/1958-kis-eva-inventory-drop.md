# 1958: a KIS item dropped from an EVA kerbal's inventory, and the pad-deck landing

**Status:** partly done. **Out of date on the blocker: plan 1959 gave the person a stand-in kerbal part with a KIS inventory (the "no stand-in part" text below is history), and plan 2119 (KIS on EVA) carries the work on from there.** The scene now has a one-seat pod and a person sent outside through the core's EVA call (`GoEva`), and a diagnostic reads what KIS sees on the kerbal. The kerbal has **no KIS inventory**, so the drag from the container into the kerbal's slot and the menu's Drop cannot be driven yet. That is the blocker (see Findings). Branch `1958-kis-eva-inventory-drop`, committed, not pushed.

## Goal

Plan 1956 found that KIS offers Drop only for an inventory of `invType` 2 (a kerbal's). The player's path is therefore: drag the wrench from the container into a kerbal's inventory, then right click it there and pick Drop. This plan adds an EVA kerbal to the `-mods-kis-gui` scene, checks what the stand-in gives that kerbal, drives the drag and the Drop through KIS's own GUI, and measures the landing (the 1943 check: the wrench rests on the pad deck after 10 s) and the plan 1951 surface lines (the wrench about 0 m, the craft about 1.6 m).

## What was added

- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, `-mods-kis-gui` only: a stock one-seat command pod (`mk1pod_v2`, `KisEvaPod`) on the sweep's ring. It is not in the sweep's press list (a stock pod's presses only send its person out and cost minutes of the run).
- The same file, at the start of the GUI block: the crew aboard the launched craft goes outside with `DemoFreePlaySession.GoEva` (the core's EVA support, the call the crew panel makes), then `NativeProvider.KisFlightKerbalInventories()` is read after 1 s into the report line `eva kerbal KIS`.
- `modhost/Runtime/NativeModuleProvider.KisFlight.cs`: `KisFlightKerbalInventories()` (diagnostic, reads only). For each stand-in part named `kerbalEVA` it reports whether KIS gave it a `ModuleKISInventory` and that module's `invType`; if there is no such part it says so.

## Findings

- **A person outside is a sim vessel, not a stand-in part.** `GoEva` makes a `VesselKind.Eva` entry in the sim (`DemoFreePlaySession.Eva.cs`). The native host has no part for it, so `KisFlightKerbalInventories` reports "no kerbal part in the stand-in world". KIS's inventory lives on a Unity `Part`, so there is no `ModuleKISInventory` for the kerbal to open, to draw, or to drop from.
- **KIS gives no inventory to `kerbalEVA` from config.** `GameData/KIS` (install `KSP-modtest`) has no `kerbalEVA` entry and no `invType` in any config (`MM-StockParts.cfg` and the part folders). So the inventory must come from the code path that sets `invType` (plan 1956's IL note). That path is not yet read.
- **The sweep sends the pod's person out itself.** With the pod in the sweep's press list, its `GoEva:<name>` press was accepted in run 1 and the rest of the pod's presses were refused (not controlled). That is why the pod is kept out of the press list.
- **Run time.** The `-mods-part-sweep` presses for one container take a long time on this machine (other agents' Godot runs share it): run 1 covered about 200 UT seconds in roughly 1.5 h. The runs below were slow for that reason, not for the pod.

## What is still missing (the next plan's first step)

1. A stand-in part for the EVA kerbal: a `NativePartHost` of the `kerbalEVA` definition (the sim's `EvaPartName`, read from `Prebuilt/kerbalEVA.cfg`), created when a person goes outside and removed when they board or die, positioned at the sim's person position each frame.
2. A `ModuleKISInventory` on that part with `invType` 2. KIS sets `invType` in its own code; the IL path must be read (`Kis_method_control_flow` on the inventory's `OnAwake`/`OnStart`/`OnLoad`, with `PERIAPSIS_IL_METHODS`) before choosing whether to set the field or to let the code set it.
3. Then the drag: left press on the container's slot (`KISAddonPickup.Pickup`, the stand-in's `Press` path with `Mouse` 0), release over the kerbal's slot, the kerbal's window open (`KisFlightOpenWindow`-style toggle on the kerbal's module), right click the item in the kerbal's slot, and the menu's Drop.
4. Then the 10 s read-back and the plan 1951 surface line for the wrench and the craft (the existing `-mods-kis-drop` close-up block).

## Measurements

No measurement was taken. Two `-mods-kis-gui` runs (install `KSP-modtest` read only, the 55-name plan 1891 list plus `KIS`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, fresh `-saves` and `-content-settings`, `-mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-gui -mods-kis-drop 0 -sun-elevation 70`) were stopped before the GUI step:

| run | what | result |
|---|---|---|
| 1 (`C:\tmp\p1958-runs\run1`, deleted) | the pod was in the sweep's press list | the sweep pressed the pod's `GoEva` (accepted, Tamon Glenton went outside) and then refused the pod's other presses; the run covered sim time 11673 to 11943 s and was far too slow. Stopped; the pod is now kept out of the press list. |
| 2 (`C:\tmp\p1958-runs\run2`, deleted) | the pod kept out of the press list | the run reached the sweep's KIS container press (ToggleInventoryEvent, accepted) and was still in the sweep at sim time 11928 s after about 2 h of wall time. The GUI step (the EVA send, the kerbal read, the right click, the menu's Drop) never ran. Stopped. |

Why the runs were slow: the machine ran about 16 other `dotnet` processes and two other Godot editors (shared with other agents). One sweep frame took tens of seconds, so the sweep alone did not finish in the time this plan had. This is a machine condition, not a result of the change.

So the 10 s landing (the wrench on the pad deck, the plan 1943 check) and the plan 1951 surface lines (wrench about 0 m, craft about 1.6 m) are **not measured here**. They need a run on a quieter machine, and they also need the kerbal's KIS inventory (above), without which the drop cannot come from a kerbal.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (run after the last code change).
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): ModHost.Native.Tests 378 passed, 7 skipped; Data.Tests 1347 passed; Sim.Tests 6215 passed, 1 skipped. No failures.
- No new unit test: the change is harness and diagnostic only. `KisFlightKerbalInventories` cannot be unit-tested without a stand-in kerbal part, which is the missing piece above.
