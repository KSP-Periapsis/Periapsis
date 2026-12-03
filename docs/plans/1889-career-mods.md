# 1889: career with the mods that change it (CTT, Custom Barn Kit, Contract Configurator)

Branch `1889-career-mods`, from `1880-mechjeb-sim-links` (5c432402). Not pushed, not merged. This plan records what the career
harness scenarios show with the full mod set. It changes no code; the causes it names are for the next plans.

## Goal

With the full mod set (the 62-entry `-mods` list of the brief, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, install `KSP-modtest`,
read only), check the career against three mods:

1. R&D shows Community Tech Tree's extra nodes, with parts assigned to them.
2. Facility upgrade levels and costs follow Custom Barn Kit's `default.cfg`.
3. Mission Control offers Contract Configurator contracts, and accepting one works; no exceptions in these.

## Runs

Each run: `godot.windows.editor.double.x86_64.llvm.mono.console.exe --path <worktree>/godot --resolution 1600x900 --max-fps 30
--audio-driver Dummy --log-file <out>/godot.log -- -harness <scenario> -install <KSP-modtest> -saves <fresh> -content-settings <temp file>
-game-settings <out>/game-settings.json -out <out> -mods <62 entries> -mod-log info`, env `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_QUALITY=0`,
TEMP/TMP under `C:/tmp/p1889-*`. Each run starts a new career game in its own temp saves folder.

| Scenario | Exit | Result |
|---|---|---|
| `tech` | 1 | Checks failed (listed below). 144 tech nodes (stock 61), 176 edges, 127 of 127 icons found |
| `facilities` | 1 | Failed: the limits are the harness's invented fixture, not Custom Barn Kit's |
| `mission-control` | 1 | Failed: the tracker counts 0 active contracts where 1 was expected |
| `config-contracts` | 0 | Report `passed: false`: GrandTours contract `inner_planets` is not installed; step 13 threw a null reference |

## Results per mod

### 1. Community Tech Tree (CommunityTechTree, CTTP)

- **Node count: works.** The R&D window reads `1 of 144 technologies researched` (stock harness: 61 nodes, 79 links). CTT's
  `CommunityTechTree.cfg` adds 82 `RDNode` blocks (`ct_` names) and patches 43 existing ones. The fit view paints all 144 tiles with
  0 missing icons (`tech-tree-fit.png`). CTT nodes show labels and icons (Precision Propulsion, Adv. Fuel Systems, Specialized
  Construction, Actuators, Supersonic Flight, Advanced Aerodynamics, Efficient Flight Systems, Advanced Landing, Advanced Flight Control,
  Simple Command Modules, Command Modules, Space Exploration, Advanced Exploration).
- **Parts assigned to nodes: not verified.** The selection click on Basic Rocketry failed (next point), so the 7-part list and the
  research purchase were not reached.
- **Failed checks: a click blocker, not the tree.** The `FAILED` list covers the border ink (NaN at every zoom step), the pan-limit
  check, and the selection chain after the Basic Rocketry click (selection, panel title and cost, research with and without science,
  child unlock, `tech.cfg`, wheel zoom). The screenshots show the cause: two modal windows sit over the R&D window for the whole run.
  Kerbal Changelog's "3 mods updated" window (the first run after the mods' versions changed) covers the top of the tree and the
  Basic Rocketry tile. Kopernicus's `KopernicusFail` warning ("not able to load the custom planetary system") covers the lower left.
  Clicks land on the popup, so the selection never happens.
- Kopernicus fails to load the Sun body: `Failed to load Body: Squad/Sun: Object reference not set to an instance of an object.`,
  raised from `Kopernicus.ConfigParser.Parser.LoadObjectFromConfigurationNode` via `Kopernicus.Injector.Awake`. This is the cause of
  the warning window. Not fixed here.

### 2. Custom Barn Kit (CustomBarnKit)

- **Facility levels and costs: do not follow `default.cfg`.** The mod's `default.cfg` sets VAB upgrades 56000 / 225000 / 845000,
  launch pad and runway 19000 / 75000 / 282000, craft mass limits 18 / 140 / -1 t at levels 1 / 2 / 3, and tracking and
  administration 38000 / 150000 / 563000. The `facilities` report's `limitsSource` is `[harness fixture] facility-limits-fixture.txt
  (invented figures...)`: the Launch Pad limit read 32.61 t at level 1, the fixture value.
- **Root cause (host).** The career's facility levels come from the game's own tables (`sim/Career/FacilityLevelSources.cs`,
  `FacilityLimitsTable.cs`). Nothing reads the mod's config. `sim/Docs/ModCompatibilityNotes.cs` records CustomBarnKit as `NotLoaded`:
  "Facility upgrade levels and prices (a DLL with configs); main's facilities keep the stock levels." Plan 1643 named the hook as a core
  change; it was removed with plan 1728's mod ports and not restored. The CustomBarnKit DLL itself runs: its test
  (`modhost/Tests/CustomBarnKitFromDllTests.cs`) binds the space centre's career-variables subclass with no exception.
- Unrelated in the same run: `Config database: 3463 cfg files, 1 failed to parse`, and an asset bundle version the host does not read
  (`KerbalEngineer ... serialized file version 15 not handled`).

### 3. Contract Configurator (ContractConfigurator, packs)

- **Contracts load and are offered: yes.** The log shows `Successfully loaded CONTRACT_TYPE` for 74 types (the ScanSat pack's
  `SCAN_Exceptional.*` among them). The `config-contracts` run's offer list holds a configured contract, `#2 Test L2 Atlas Low-Profile
  Engine at the Launch Site` (Stratus Corporation, Test), with its objectives, deadline and rewards in the detail. The
  `mission-control` run's seven rows are stock (FieldResearch, Test, Survey, Flag, Exploration), with no CC contract in that career's offers.
- **Accepting a contract: not verified.** `config-contracts` never reached Accept. Its step looks for `inner_planets` (a GrandTours
  contract), and **no file in `KSP-modtest` defines `inner_planets`**, so the GrandTours pack is not in this install. The step then threw
  `NullReferenceException` at `ConfigContractsCheck.cs:224` (`set.Find(ContractName)!`). The harness should fail cleanly when the named
  contract is absent.
- **Mission Control accept: failing.** `mission-control`'s last check, `the tracker must count the active contract (read 'Active contracts:
  1')`, failed; the tracker reads 0. Accepting a stock flag contract completed and paid (`completionMessage`: +7,000 funds, +14 reputation).
  The active-count read is open; its cause is not known.

## Exceptions in the runs

| Run | Log `Exception` lines | Main sources |
|---|---|---|
| `tech` | 218 | `NativeModuleProvider.Emit` 82 (digest), `Object reference not set` 49, `EngineRuntime.cs:261` 20 |
| `mission-control` | 307 | `NativeModuleProvider.Emit` 119, `Object reference not set` 71, `Sequence contains no elements` 8, `Field not found: 'ScaledSpaceFader.r'` 8 |
| `facilities`, `config-contracts` | not counted | Kopernicus Sun NRE and FAR `CountPixels` asset missing (facilities); step 13 NRE (config-contracts) |

The `NativeModuleProvider.Emit` lines are the digest of mod exceptions (plan 1880's count). The `Object reference not set` lines come
from the Kopernicus Sun body and the unbound `ScaledSpaceFader.r` field, not from CTT or CBK. The digest's kinds were not read one by one.

## Open causes (ranked by career impact)

1. **Custom Barn Kit levels and prices are not read by the career.** The career keeps stock facility levels; no hook from the mod's
   config reaches `FacilityLevelSources`. Largest gap: check (2) fails at the source.
2. **Kopernicus does not load the Sun body** (`PostApply` NRE), and its warning window blocks R&D clicks in a harness run. The custom
   system does not load in the career.
3. **Mission Control's accepted-contract count reads 0** after a stock contract was accepted. Needs a trace of the tracker's active list.
4. **Harness: modal popups from mods** (Kerbal Changelog, Kopernicus warning) cover the R&D window in `tech`; the scenario does not
   dismiss them, so its selection checks fail after the first click.
5. **Harness: `config-contracts` assumes the GrandTours pack** and throws instead of failing cleanly when it is absent.
6. **Parts assigned to CTT nodes, research of a CTT node, and the CTT tree after a purchase**: not reached.

Not run: `career-ui` (layout) and the `funds`, `strategies`, `modes` scenarios.

## Fixes made in this plan

None. Code and harness are unchanged from `1880-mechjeb-sim-links`.

## Tests

- Build: `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Quick tier: see the Outcome line below.

## Outcome

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): three `Passed!` lines,
Data 1335 of 1335, ModHost.Native 292 of 292, Sim 6192 of 6193 (1 skipped). No code changed, so no new tests.
