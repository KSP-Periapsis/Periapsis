# 1908: TweakScale's coroutine NullReferenceExceptions (the four launch digest sites)

**Status:** investigated; **not fixed**. One small correctness fix landed (a dotted part name, see section 4). Branch `1908-tweakscale-errors` (from `origin/experimental-native-modssupport`, `2cd52338`). Not pushed.

## 1. Problem

Digest of `-harness launch` with the full native mod set (`PERIAPSIS_MODHOST_NATIVE=1`, `-mods` as in plan 1905, `-mod-log info`), plan 1905's "digest" sites:

| # | site (digest key) | exception | before (run 1) | after (run 4) |
|---|---|---|---|---|
| 1 | `TweakScale.PrefabDryCostWriter.WriteDryCost` (coroutine) | NullReferenceException | 1 | 1 |
| 2 | `TweakScaleCompanion.Frameworks.Waterfall.SanityCheck` (coroutine) | NullReferenceException | 1 | 1 |
| 3 | `TweakScaleCompanion.FS.SanityCheck` (coroutine) | NullReferenceException | 1 | 1 |
| 4 | `TweakScaleCompanion.KIAS.SanityCheck` (coroutine) | NullReferenceException | 1 | 1 |
| | `modExceptions.total` (all sites) | | 7 | 8 |

The total differs by one because run 4 also logged Kopernicus `Logger..cctor` `IOException` (the file lock of parallel runs, left alone as the brief asked); run 1 did not log it. The four TweakScale sites are unchanged in both runs.

Runs (all in `C:\tmp\p1908-run*`, deleted before the report):

- run 1: branch head as of `2cd52338`, before any change. Baseline.
- run 2: prefab hook (section 3), with the dotted-name bug still present.
- run 3: prefab hook plus the dotted-name fix.
- run 4: the hook reverted; only the dotted-name fix kept. The after-state.

## 2. Cause (measured, not fully traced)

Each of the four coroutines reads the same part first, `B9_Adapter_C125`, and does this in order:

1. `Timeout waiting for B9_Adapter_C125.prefab.Modules` (logged by TweakScale's wait helper, four times, one per coroutine), then
2. `Exception on B9_Adapter_C125.prefab.Modules.Contains: NullReferenceException` raised in the coroutine's own `MoveNext` (the first mod frame in the digest's trace).

So the prefab the coroutine reads is null when it is read. The cause is in the stand-in, not in the mods:

- `AvailablePart.partPrefab` is filled only when a part is spawned (`NativeWorld.PrefabOf`, called from the spawn path). `PartLoader` stand-in's `Fill()` makes one `AvailablePart` per PART node with no prefab (`modhost/Stubs/Assembly-CSharp/World.cs`, "no prefab is built").
- The original loader builds every part's prefab while it loads, so a mod that walks `PartLoader.LoadedPartsList` at load finds one at each part. TweakScale's dry-cost writer and the three companions' sanity checks do exactly that, and they start at load (before the Kerbal X is spawned, log line `WriteDryCost: Started`, before `craft=... site=pad`). The first part they read has no prefab, nothing has built it, and the coroutine dies after its timeout.
- The companions' three `SanityCheck`s hit the same part and the same `Modules.Contains` line. They are not probing for Waterfall, FS or KIAS: the part is a B9 part and its prefab is the missing piece. So they are not the "absent mod, harmless log line" case the brief allowed for; the same root explains all four.

Not traced to the IL offset: the exact `Modules.Contains` receiver (`prefab` itself or a wait helper's predicate) is inferred from the timeout line and the NRE; the digest's "near" is `MoveNext:0`, so the IL offset is not in the trace. The inference is strong (a timeout, then the NRE at the same call), but not proven by an IL read.

## 3. What was tried (not kept)

**Prefab on first read** (run 2, run 3). `PartLoader.LoadedPartsList` (for parts with a `TweakScale*` module) and `getPartInfoByName` call a new `GameHooks.PartPrefabWanted`, which the provider answers by building the prefab with a throwaway editor part (the editor's own path, `WithEditorPart`) and reading `NativeWorld._prefabs`. Result:

- Run 2: the timeouts went away, but the list was modified while the mod enumerated it (`InvalidOperationException` in the four coroutines). Cause: `PrefabOf` looked the part up by its dotted config name, found nothing, and appended a duplicate to the loader's list (section 4). Fixed in run 3.
- Run 3: the first part is now `B9_Body_Mk2_Cockpit`, still null. Building prefabs at load runs the parts' modules in the menu's scene flags, where they throw: CCK's `FilterManager.Awake` (16 + 12 + 1 + 1 `ArgumentOutOfRange`/`Exception`/`MissingFieldException`), TweakScale's `TSGenericUpdater..ctor` (7 NRE), Firespitter's `FSfuelSwitch.setupTankList` (12 in run 2). The hook was reverted. The after-state would need the prefab build to run under the loading scene's flags (plan 1836 notes the same for the real loader) and an answer for those modules.

Cost (run 3 vs run 1): total 56 vs 7. Not a fix.

## 4. What changed (kept)

- `modhost/Runtime/NativeWorld.cs`, `PrefabOf`: the lookup of the loader's `AvailablePart` uses the underscore name (`definition.Name.Replace('.', '_')`), as `Fill()` names them. A part whose config name has a dot (`definition.Name` keeps it) was not found, and was appended to `PartLoader.Instance.loadedParts`, a duplicate entry in a list the mods walk. Before the fix that append made run 2's enumeration throw. It is a latent bug of its own; in run 4 the digest does not change.

Nothing else. The stand-in hook, the `GameHooks` field and the provider method were reverted (`git checkout`), so the branch diff is this one line plus this doc.

## 5. Other digest sites, not touched

- `KSPTextureLoader.TextureHandleImpl.Destroy` `MissingMethodException` (x2 and the engine coroutine `TextureLoader.GcCoroutine`): the stand-in lacks `UnityEngine.Resources.UnloadAsset(UnityEngine.Object)` (`Method not found: 'Void UnityEngine.Resources.UnloadAsset(UnityEngine.Object)'` in the log). Not attempted: the stand-in member is the obvious fix and is in `modhost/Stubs/UnityEngine.CoreModule`, but it is a separate change.
- `Kopernicus.UI.MissingTexturesPopup.MissingTexturesWindow.Build` `TypeLoadException` (`Could not load type 'DragPanel' from assembly 'Assembly-CSharp'`): a stand-in type missing from `Assembly-CSharp`. Not attempted.
- `Kopernicus.Logger..cctor` `IOException`: left alone (brief).

## 6. Open

- The prefab-on-read path (section 3) is the real fix for the four TweakScale sites. Next step: build the prefab with the loading scene's flags and stand in the modules' load-time members it needs (CCK, TweakScale's `TSGenericUpdater`, Firespitter's tank list).
- Confirm the IL offset of the `Modules.Contains` call with an IL read of `PrefabDryCostWriter.WriteDryCost` (not done here).

## 7. Tests

Quick tier, `PERIAPSIS_KSP_INSTALL` = `<install>`: `Periapsis.Data.Tests` Passed 1335 (0 failed); `Periapsis.ModHost.Native.Tests` Passed 325, Skipped 1 (0 failed); `Periapsis.Sim.Tests` Passed 6196, Skipped 1 (0 failed). Build `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
