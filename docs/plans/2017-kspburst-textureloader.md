# 2017: KSPBurst and KSPTextureLoader start-up errors on the standard mod list

**Status:** on branch `2017-kspburst-textureloader` (from `origin/experimental-native-modssupport`). Committed, not pushed, not merged.

The owner's full-list log showed three errors from the native mod host: KSPBurst's Burst package search failing on a missing
`UniLinq.Enumerable.Reverse`, KSPTextureLoader's debug menu skipped, and B9TankSettings' "already exists" lines. Each was reproduced in a
`-harness boot` run on the standard list, and counted before and after.

## Method

- Member references were read from the corpus DLLs with the committed `docs/analysis-tools/modil` (IL metadata, no decompilation) and the
  load census (`NativeLoadCensus`, the signatures `modsigs` reads). Nothing under `Assembly-CSharp.dll` of the game was opened.
- Boot runs: `-harness boot` on `KSP-modtest` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` both the
  standard list (`modhost/README.md`, 60 entries), fresh `-saves` and settings in `C:\tmp\p2017-runs\<run>`.
- The loop was: boot, read the next error, read its stack and the DLL's IL, add the member, rebuild the head, boot again.

## Causes and changes

1. **`UniLinq.Enumerable.Reverse` and `Concat` (KSPBurst), `All` (KSPCommunityFixes).** The stand-in
   (`modhost/Stubs/Assembly-CSharp/UniLinq.cs`) lacked the three members. The census listed them as `MISSING` with their exact signatures.
   Added as forwarders to `System.Linq.Enumerable`. Other `UniLinq.Enumerable` members the corpus binds (Any, Sum, Where, OfType, ...) were
   already present with the bound signatures: the census reports no other `UniLinq.` member missing.
2. **`KSPAssemblyDependency.name` (KSPBurst's dependency scan).** Once the Reverse member was present, KSPBurst's
   `AssemblyUtil.HasKSPBurstDependency` failed with `MissingFieldException`: it reads `name` with `ldfld`, and the stand-in had a property.
   Changed to a public field (`modhost/Stubs/Assembly-CSharp/Attributes.cs`).
3. **`KSPAssemblyDependency(string, int, int, int)` constructor.** The next failure was `MissingMethodException` on the four-argument
   constructor the corpus binds (KSPBurst's search, Kopernicus, KSPCommunityFixes, KSPTextureLoader, ROUtils). Added as an overload that
   forwards to the three-argument one. The census row for it is cleared for all five DLLs. Note for plan 2016 (Kopernicus): this overload is
   in `Attributes.cs`, shared with that work.
4. **`[KSPTextureLoader] Failed to initialize DebugUIManager`: not changed, harmless.** `DebugUIManager.Initialize` returns false when
   `KSP.UI.Screens.DebugToolbar.DebugScreenSpawner.Instance` is null. That is the stock debug toolbar's spawner, which the stand-in
   deliberately leaves null (plan 1857: "the stand-in spawns no screens"). Making it non-null would need a whole debug-screen prefab hierarchy
   (a scroll view, label, button and scrollbar prefabs, then the screens' own UI) for a developer menu that lists texture-loader debug screens
   in the stock debug toolbar. The mod's texture loading, its `TextureLoader@Instantly` addon and its `DebugMenuScreen` run regardless; only
   that one menu is not registered. The line stays in the log as the mod's own message.
5. **`B9TankSettings: The tank type LiquidFuel / LFO / Xenon already exists`: normal for this install, host loads each node once.** The three
   names are defined twice by the install's own files: `B9PartSwitch/DefaultTankTypes.cfg` and `Mk2Expansion/Resources/TankTypes.cfg`
   (LiquidFuel, LFO), and `Mk2Expansion/Resources/TankTypes.cfg` with `NearFutureConstruction/Patches/NFConstructionFuelTankTypes.cfg`
   (Xenon). B9 logs each duplicate once. The host's database hands each B9_TANK_TYPE node once: the three lines appear once each, and a
   second pass of the loader would name every tank type (`B9PartSwitchFromDllTests` asserts exactly these three names). Not a host bug.

## Counts (harness boot, standard list)

Log: `C:\tmp\p2017-runs\{before,after,after2,after3}\godot.log`. `after` and `after2` are intermediate runs (after the Reverse fix; after the
field fix) and are shown only to show the chain of failures.

| Line in the log | before | after (Reverse, Concat, All) | after2 (+ field) | after3 (+ constructor), final |
|---|---|---|---|---|
| `Burst package not found: Method not found ... UniLinq.Enumerable.Reverse` | 1 | 0 | 0 | 0 |
| `Burst compiler had errors` | 1 | 0 | 0 | 0 |
| `Burst compiler terminated with an exception` | 0 | 0 | 1 | 1 (`UriFormatException`, see below) |
| `Method not found` / `Field not found` (any) | 1 | 2 | 2 | 0 |
| `Failed to initialize DebugUIManager` | 1 | 1 | 1 | 1 (unchanged, item 4) |
| `already exists` (B9TankSettings) | 3 | 3 | 3 | 3 (one each: LiquidFuel, LFO, Xenon) |
| `WARNING` lines in the log | 71 | 71 | 71 | 71 |
| `Exception` lines in the log | 29 | 32 | 32 | 32 |

The `Exception` lines rise by three after the fix because the Burst pipeline now runs further and reports a different exception (below).
The `Method not found` count of 2 in the intermediate runs is the constructor and the field.

Census (`ModLoadCensusTests`, `PERIAPSIS_CENSUS_OUT`, the whole corpus, denominators from the census table):

| | before | after |
|---|---|---|
| members the corpus binds that the stand-ins lack (`MISSING` rows) | 1972 | 1967 |
| `UniLinq.` members missing | 3 | 0 |
| `KSPAssemblyDependency` members missing (rows) | 2 | 0 |
| methods the JIT could not compile (`UNCOMPILED` rows) | 1143 | 1140 |
| KSPBurst methods not compiled | 4 | 1 |

## Open: KSPBurst still does not finish its compile

After the fix, KSPBurst's Burst package is found and its compile starts. It then stops with `Burst compiler terminated with an exception`
(`UriFormatException: Invalid URI`, `KSPBurst.PathUtil.GetRelativePath` from `BurstOptions.LoadArgs`): `PathUtil.Initialize` builds its
paths from `UnityEngine.Application.dataPath`, which the host returns as `""` by design (`Stubs/UnityEngine.CoreModule/Camera.cs`, plan 1789
makes the working folder the install root), and `new Uri` of a relative path throws. Fixing that is a choice, not a stand-in gap: KSPBurst
would write its generated library somewhere (the install is read-only; the mod write overlay is the candidate), and the compile needs the
native Burst toolchain, which the host does not run (Burst is disabled there, the managed path). Recorded in `docs/plans/known-bugs.md`;
the owner decides.

## Tests

- `modhost/Tests/UniLinqStandInTests.cs`: `Reverse`, `Concat`, `All` have the bound generic signatures and work; `KSPAssemblyDependency.name`
  is a field and the four-argument constructor exists; `Every_UniLinq_member_the_corpus_binds_is_on_the_stand_in` (install tier) reads the
  census and fails on any `Assembly-CSharp!UniLinq.` member missing.
- Run: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-build --filter "UniLinqStandInTests|ModLoadCensusTests|ModAssemblyTypesTests|B9PartSwitchFromDllTests"`
  with `PERIAPSIS_MOD_CORPUS` set: 13 passed, 0 failed.
- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1377 passed, 0 failed; ModHost.Native 441 passed, 0 failed,
  8 skipped (install-tier); Sim 6210 passed, 0 failed, 1 skipped.
- Warnings: 0 `warning CS` in the modhost test project (`--no-incremental`) and in `godot/Periapsis.Godot.csproj`.

## Not done

- The KSPBurst compile (above).
- Kopernicus and KSPCommunityFixes census rows that the constructor overload touches are only checked by the census, not by a Kopernicus run
  (plan 2016 owns that path).
