# 1915: TweakScale's prefab reads at load, round 2 (investigated, not fixed)

**Status:** investigated on branch `1915-tweakscale-prefabs-round2` (from `origin/experimental-native-modssupport`, `c73af24e`). **No code committed**: no variant met the goal (TweakScale 0, no new sites, total digest at most base minus 4, prefab stage under about 15 s). This commit is the findings only. Not pushed.

## 1. Which member SetupPrefab reads (IL, not source)

Read with a scratch IL lister over `Scale.dll` (method bodies, member operands resolved; no decompiler), and `modsigs` for signatures.

- `TweakScale.SetupPrefab(Part prefab)`: `GameDatabase.Instance.GetConfigs("PART").FirstOrDefault(c => c.name.Replace('_','.') == this.part.name).config`, then `.GetNodes("MODULE").FirstOrDefault(n => n.GetValue("name") == this.moduleName)`, then `new ScaleType(node)`, `SetupFromConfig`, and `this.scaler = Scaler.Create(prefab, this.part, this.ScaleType, null)`.
- `Scaler.Create` reads `prefab.Modules.Contains("ModulePartVariants")`; `FindAndCreate` builds the scaler by reflection.
- `OnLoad` branches on `this.part.partInfo`: null goes to `SetupPrefab`; non-null goes to `ExecuteMyUpgradePipeline`.

Experiment a8d (the plan 1913 a8 patch, plus a diagnostic counting prefab names with no PART config under TweakScale's rule): **0 mismatches** out of 1,435 parts. So the FirstOrDefault-matches-nothing explanation is refuted. The `Part.Modules` read is also not null: the stand-in `Part` creates its module list in its constructor.

The fault site the harness reports is `near (own) SetupPrefab` for 20 `OnLoad` NREs, but the own-body dereference that could be null (`.config` / `GetNodes` on the lookup result, or the `MODULE` lookup) is not pinned. Next step: a diagnostic that logs, per light prefab, whether the matched PART config is non-null and whether a `MODULE` node named `TweakScale` exists, before the scale modules load.

## 2. Warnings and load cost

- The 3,651 `NULL ConfigNode for {0} (unholy characters on the name?)` warnings are `TweakScale.PrefabDryCostWriter.GetMeThatConfigNode`, the coroutine that walks `PartLoader.LoadedPartsList`. They appear only when the coroutine gets through the whole list (plan 1913 a1, a5 to a7). Base has none: its coroutine throws on the first part.
- In a8d the warning count is 0 and the coroutine never reaches the warning branch. The load-cost correlation (warnings present, slow prefab stage) is therefore consistent with the cost being the warnings, but not measured separately. Not tested here (would need the warning output muted, outside the repository).

## 3. Harness, a8d and base (same machine, run side by side)

Mod list: plan 1891's full list. `-harness launch`, `-install` the read-only KSP-modtest copy, `--max-fps 30 --audio-driver Dummy --headless`, fresh saves and settings per run.

| run | prefab stage | digest total | TweakScale sites | other sites |
|---|---|---|---|---|
| base | none (prefabs built at spawn) | **5** | 4 (NRE: `PrefabDryCostWriter.WriteDryCost`, Waterfall, FS, KIAS sanity coroutines) | Kopernicus IOException 1 |
| a8d (plan 1913 a8 patch + diagnostic) | **12.4 s** (1,435 parts; catalogue 0.5 s, inputs 4.5 s, the rest is building) | **92** | `OnLoad` → `SetupPrefab` NRE 20, `UpdateFirst` NRE 31, `IsPartMatchesPrefab` NRE 20, KSPe `TimedMessageBox.Update` MissingMethod 10 | ReStock `System.Exception` 8 (no stack); Firespitter `FSfuelSwitch.setupTankList` ArgumentOutOfRange 3 |

## 4. Item 3: Firespitter and ReStock sites

- Firespitter `FSfuelSwitch.setupTankList` is string parsing of the part's `resourceAmounts`/`initialResourceAmounts` into `List<double>` and arrays, with an `ArgumentOutOfRange` from an index. It comes from the part's own config values, which are the stand-in's `ConfigNode` values, so the cause is not identified yet. Not changed.
- ReStock's 8 `System.Exception` ("Cannot get texture") are logged with no stack. Not changed.

## 5. Decision

The target is not reached: a8d's digest is 92 (goal at most 1), with 20 new `OnLoad`/`UpdateFirst`/`IsPartMatchesPrefab` NREs and the Firespitter and ReStock sites. The prefab stage (12.4 s) is inside the target, but the digest is not. No code is committed. The experiment patch and its diagnostic are not on this branch.

## 6. Open (next plan)

1. Pin the `SetupPrefab` own-body null: log the matched PART config's `config` and the `TweakScale` `MODULE` node per light prefab (diagnostic, not committed).
2. Firespitter `setupTankList`: find which config value the index reads, and whether the stand-in gives a different string than the loader.
3. ReStock texture exception: needs a stack; capture it with the fault-site logging.
4. Test the warning cost by muting `PrefabDryCostWriter` output (outside the repository) with the same build.
