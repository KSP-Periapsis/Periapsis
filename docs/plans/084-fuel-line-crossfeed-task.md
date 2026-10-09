# 084 task — fuel lines feed fuel; boosters drain before the core

Read `docs/plans/084-fuel-line-crossfeed.md` first: the census numbers and the rules are there. Follow `AGENTS.md`:

- stay inside the repo; the install only through `KspCorpus` in tests;
- C# 9 under `unity/Assets`;
- no `==` on floats;
- the mass-unit table;
- no trademarks: write "fuel line", "booster"; quote `fuelLine`, `PARTDATA`, `tgt` only as data literals.

Branch `084-fuel-line-crossfeed` is checked out. **Do not commit.** Leave `unity/clamp-test.craft` alone.

## Context to read

- `data/Craft/CraftPart.cs`, `data/Craft/CraftDocument.cs`, `data/Config/ConfigElement.cs` (`ConfigNode.GetValues`)
- `sim/Craft/CraftAssembly.cs`: `CraftAssemblyPart`, `Build`; and how `ParentInstanceId` / `AttachLinks` are
  filled. Mirror that for the new field.
- `sim/Craft/EditorAssemblyDraft.cs` (entry type), `EditorAssemblyDraftCraftLoader.cs` (look at how `link`/`srfN`
  parents are resolved to entries), `EditorAssemblyDraftCraftWriter.cs` (how part values/ids are written, and
  `BuildPartChildNodes`)
- `sim/Save/FlightSave.cs`: the assembly-part write/read (~250-320, `parent`, `attachLink`)
- `sim/Craft/ActiveEngines.cs`: `BuildThrusterGroups` (~278), `BuildFeedSections` (~522); every caller of
  `FeedTankIndices` (grep)
- `sim/Resources/ResourceInventory.cs`: `Drain(string, double, HashSet<int>)` (~190), `DrainablePropellantMass`
- `sim/World/World.cs`: `DecouplerSplit`, `RemoveParts`, dock merge (`DockingMagnet.MergeTargetIntoHost`). Check that
  the new field is carried through. It is a record field, so `with`/copy normally keeps it; confirm, don't assume.
- Tests to model on: `StockCraftEditorLoadTests.cs` (corpus loop), `ActiveEnginesTests.cs`, `GimbalEndToEndTests.cs`
  (fixture notes), and plan 083's `StagingKeepsAttachedTanksTests.cs`
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `DescribeEngineFeed`, `DescribeStageLayout`,
  `StageSequenceReport`, `SetControls`, `StepSim`, `LaunchClampTest`

## Block A — carry the target (data, assembly, editor, save)

- [x] Read the fuel-line target from a craft part: the `tgt` value of its `PARTDATA` child node; null when absent.
- [x] `CraftAssemblyPart` gets an optional fuel-line target instance id. `CraftAssembly.Build` resolves `tgt` to the
      part whose part value ends in `_<tgt>`, and stores that part's instance id. Unresolved → null.
- [x] The editor draft entry carries an optional target, as an entry reference. The loader resolves it, and the
      writer emits a `PARTDATA` node with `tgt = <target's written numeric id>`. Match however the writer forms part
      values, so the re-parse resolves.
- [x] `FlightSave` writes and reads the field. Pick a key in the existing style, e.g. `fuelLineTarget`.
- [x] Tests:
      - synthetic craft text: `Build` gives the target id;
      - corpus: every stock craft with a fuel line, through load → write → parse → `Build`, keeps every target.
        Expect **30 of 30 lines in 13 files**; print the denominator;
      - `FlightSave` round trip keeps it.

## Block B — cross-feed

- [x] In the feed-set construction, after the decoupler cut, add directed edges source section → target section for
      every fuel line with both ends aboard, in different sections. Source = the line's parent; target = its field.
- [x] An engine's feed set = its own section plus every section that reaches it (transitive, cycle-safe).
- [x] Engines are grouped by identical feed set. The thrust shares / invariants in the existing tests must still hold.
- [x] Tests: A → B reachability is one-directional; the chain A → B → C; no lines gives the same result as before;
      the sum-to-total thrust invariant.

## Block C — drain order

- [x] The feed-restricted `Drain`: allowed tanks are ordered by tank `Stage` descending, then list index. Update the
      XML doc (it says "list order").
- [x] Test: one feed set with a stage-6 and a stage-3 tank of the same resource. Draining less than the stage-6
      contents leaves the stage-3 tank untouched.
- [x] Check `DrainablePropellantMass` / `HasDrainablePropellant` need no change (they sum, so order does not matter).

## Block D — harness + docs

- [x] `PeriapsisHarness.FuelLineReport()`: each line on the primary (source → target, both aboard?); each thruster
      group's engine count and the distinct tank stages in its feed set; LF remaining per tank stage.
- [x] `PeriapsisHarness.BurnReport(double seconds, double dt = 0.02)`: `SetControls(1, 0)`, `StepSim`, then
      `SetControls(0, 0)`; returns LF/Ox per tank stage before and after, and total consumed.
- [x] Fix `LaunchClampTest`'s hold step: it calls `HoldThrottle` then `StepSim`, which burns nothing. Use
      `SetControls` there.
- [x] `docs/01` §12.6: a short new subsection `12.6.5` on `PARTDATA tgt` for fuel lines. Cover: the census (30 lines,
      13/59 files, 30/30 suffix resolution `[C]`, 30/30 source = `link` parent `[C]`), and that the flow direction
      is `[H]`. Keep the house style of neighbouring subsections.
- [x] `docs/09` §2.9 item 4: one or two sentences on what is now implemented (directed fuel-line cross-feed,
      drop-soonest drain), with the rest still `[H]`.

## Acceptance

- [x] `dotnet test Periapsis.sln` green; report counts.
- [x] `powershell -File unity/sync-plugins.ps1` was run.
- [x] `unity/Assets` compiles as C# 9 (the offline compile project per `AGENTS.md`); grep your harness edits for
      broken string literals.
- [x] No commit. Report files changed, test counts, the corpus denominator, and anything surprising (especially if
      the stock craft round trip loses targets).
