# 1913: TweakScale's prefab reads at load (investigated, not fixed)

**Status:** investigated on branch `1913-tweakscale-prefabs-at-load` (from `origin/experimental-native-modssupport`, `b505efd7`). **No code committed**: no variant met the goal (TweakScale 4 to 0, no new sites, no big load-time cost) at once. This commit is the findings only. Not pushed.

## 1. Problem

A full-mods `-harness launch` still logs four TweakScale coroutine NullReferenceExceptions (plan 1908, section 2): `TweakScale.PrefabDryCostWriter.WriteDryCost`, and the three companions' `SanityCheck`s (Waterfall, FS, KIAS). The native host builds a part's prefab only at spawn (`NativePartHost.Create` → `PrefabOf`), while the original game builds every part's prefab while it loads. The coroutines walk `PartLoader.LoadedPartsList` from their first frame and read `partPrefab.Modules`, which is null for every part at that time. Plan 1908 measured this on `B9_Adapter_C125` (the first part read): `Timeout waiting for B9_Adapter_C125.prefab.Modules`, then the NRE.

Baseline digest (this branch, unchanged): `modExceptions.total` **5** = the four TweakScale sites + one Kopernicus `Logger..cctor` IOException (the file lock of parallel runs, plan 1908 section 1; absent in several runs here, so not counted against TweakScale).

## 2. Method

- Build: `dotnet build godot/Periapsis.Godot.csproj` in the worktree (0 warnings).
- Run: `Godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot --log-file <run>/godot.log --max-fps 30 --audio-driver Dummy --headless -- -harness launch -install <modtest-install> -saves <run>/saves -content-settings <run>/content.json -game-settings <run>/game.json -out <run> -mods <list> -mod-log info`, with `PERIAPSIS_MODHOST_NATIVE=1` and `PERIAPSIS_MODHOST_NATIVE_MODS=<list>`.
- `<list>` is the mod list of plan 1891 ("Mod list used"). Plan 1910 names "the list of plan 1905", which records no list; this one is the closest recorded full set.
- Install `<modtest-install>` read only; each run has fresh saves and settings under its own folder.
- The machine is shared with other agents. Session bootstrap times of the same code vary by tens of seconds between runs; only the prefab-stage times below differ by an order of magnitude, so only those are read as cost.
- The IL token scan for the TweakScale binding was done with `docs/analysis-tools/modsigs` (plan 1610): `Scale.dll` binds `PartLoader.get_LoadedPartsList`, `PartLoader.getPartInfoByName`, `AvailablePart.partPrefab` (field), `Part.get_Modules`, `PartModuleList.GetModules<TweakScale>`, and the coroutine wait messages. The four sites are NREs, not `MissingMethodException`, so none is a missing stand-in; each binding was not checked one by one against the stand-ins.

## 3. Variants and digests

Each variant changes only the prefab build at load (`BuildPrefabsAtLoad`, run once in `EnsureWorld` before the loading addons start). "Prefab stage" is the wall time of building all 1,435 part prefabs of the install's catalogue.

| run | variant | prefab stage | digest total | TweakScale sites | other sites |
|---|---|---|---|---|---|
| base | branch as is | none | **5** | 4 (NRE) | IOException 1 |
| a1 | every prefab built at load, full (model, colliders, all modules loaded under the loading scene's flags) | 120 s | 12 | **0** | ReStock `ModuleRestockModifyMaterials` "Cannot get texture" 8 (`System.Exception`, logged on `tick done`); Firespitter `FSfuelSwitch.setupTankList` ArgumentOutOfRange 3; IOException 1 |
| a4 | light: modules made, not loaded; no model | 4.3 s | 489 | 51 NRE (`UpdateFirst` 31, `IsPartMatchesPrefab` 20) + KSPe `TimedMessageBox.Update` MissingMethod 10 | IOException 1 |
| a5 | light: all modules loaded at load; no model | 166 s | 104 | not read | ReStock `LaunchClamp.LateUpdate` NRE 20; `LookAtConstraint` 16+ |
| a6 | light: only the scale family's modules loaded at load; no model | 225 s | 66 | **0** | ReStock `LookAtConstraint` "Missing rotator transform" ~50; Firespitter 3; `System.Exception` 8; `LaunchClamp.OnLoad` NRE 1 |
| a7 | as a6, model built first (the original's order) | 215 s | 11 | **0** | Firespitter 3; `System.Exception` 8 |
| a8 | as a7, and the scale family's modules are loaded with the part's entry kept (not cleared) | **10.9 s** | 1719 | `OnLoad` → `SetupPrefab` NRE 20, `UpdateFirst` 31, `IsPartMatchesPrefab` 20; KSPe `TimedMessageBox` 10 | Firespitter 3; `System.Exception` 8 |

Session bootstrap, ms (same machine, noisy): base 60,684; a1 186,182; a4 87,046; a5 264,663; a6 329,805; a7 316,069; a8 110,941.

TweakScale's `NULL ConfigNode for  (unholy characters on the name?). Trying partConfig instead!` warnings in the logs: base 0, a1 3,651, a4 0, a5 3,651, a6 3,651, a7 3,651, a8 0. Each warning goes through the head's log with a C# backtrace.

## 4. What the runs show

1. **The TweakScale sites are the missing prefab, and building it fixes them.** a1, a6 and a7 have no TweakScale NRE at all; the four sites of the baseline are gone in each.
2. **Loading the modules at load is what costs time.** a4 (no module load) takes 4.3 s; every variant that loads the modules at load takes 120 to 225 s. The one change between a7 and a8 is whether the part's entry (`AvailablePart`, `part.partInfo`) is cleared while the module loads (`LoadPrefabModules` clears it, as the spawn-time prefab did since plan 1633, because B9PartSwitch threw with the entry set). a7 clears it and costs 215 s with 3,651 TweakScale warnings; a8 keeps it and costs 10.9 s with no warnings.
3. **The warnings are TweakScale reading the name the entry gives, and getting nothing.** This is consistent with the cost in point 2 (each warning writes a backtrace). It is a hypothesis: the warning output was not timed on its own.
4. **a8 is not a fix either.** With the entry kept, TweakScale's `OnLoad` reaches `SetupPrefab` and throws on a null it reads from the prefab (20 sites), and `UpdateFirst`/`IsPartMatchesPrefab` then throw on the same prefabs. The NRE is the same kind of gap as plan 1908's, one step later. Which member is null has not been read (method bodies were not read here; the IL token scan of `Scale.dll` lists its member references, and the null read is among them).
5. **Model before module load matters for ReStock.** a6 (no model) gives ReStock's `LookAtConstraint` "Missing rotator transform" in about 50 places; a7 (model first) has none. ReStock reads its transforms at `OnLoad`, which the original's loader runs after the model exists.
6. **Two sites are independent of TweakScale and come with any load-time module load:** Firespitter `FSfuelSwitch.setupTankList` ArgumentOutOfRange (3 in every full or scale-loaded variant), and 8 `System.Exception` logged on `tick done` (ReStock's texture messages in a1's log; not re-checked in a7 or a8). Each needs its own look before a load-time build can pass "no new sites".

## 5. Decision

No variant is committed as code. The cheap one (a8, 10.9 s) breaks TweakScale in a new way; the variant that works for TweakScale (a7) adds 11 digest entries and about 200 s to the load. The experiment patch (the a8 state of `modhost/Runtime/NativeModuleProvider.cs` and `modhost/Runtime/NativeWorld.cs`) is kept outside the repository, not on this branch.

## 6. Open (next plan)

1. Find the member `TweakScale`'s `OnLoad` → `SetupPrefab` reads from the prefab that is null under a8. Read it as IL member references (`modsigs` on `Scale.dll`, the method's own references by offset), not from source. Give the scale family's prefab that member (or keep the entry for it, as a8 does) and re-run.
2. Then re-measure the load-time build: target a prefab stage under about 20 s, TweakScale digest 0, and the new sites (Firespitter `setupTankList` 3, the 8 `System.Exception`) either fixed or named in a stand-in plan.
3. Check whether the warnings' cost is real: the same build with TweakScale's warning output muted (not in the repository) would show it.
4. `PrefabOf` at spawn: a light prefab is completed (model built) by its first spawn; that path has not run under a real spawn (the harness launch spawns the Kerbal X, which uses stock parts only). Test it with a mod part before any load-time build is kept.

## 7. Tests

None run: no code is committed. The brief's quick-tier and targeted tests apply to a code change; this commit only adds this document.
