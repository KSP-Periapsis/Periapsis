# 208-drills-and-isru.md — Drills mine ore, ore processors turn it into fuel

**Status:** DONE (2026-10-13). Drills deploy, mine ore and draw charge; ore processors run their four conversions.
**Branch:** `208-drills-and-isru`
**From backlog:** `electric-charge-part-two` (the "drills/ISRU" item). Also removes the finished `hull-ground-contact`
stub (done by plans 105, 106 and 108).

## Goal

A landed craft with a surface drill can deploy it, start it and fill its ore tanks while it has electric charge. A craft
with an ore processor can run its conversions (ore to liquid fuel, oxidizer, both, monopropellant) and refuel itself.
State survives save and load, and the part window shows what each drill and conversion is doing.

## Problem

Nothing reads `ModuleResourceHarvester` or `ModuleAnimationGroup`, and `ResourceConverterData` deliberately keeps only
converters with no charge input and charge-only output (the fuel cells, plan 195). The two drills sit stowed forever,
the two ore processors are dead weight, and ore tanks can only be filled in the editor.

## M1 — census (decides every rule below)

A corpus-gated Data test (prints; asserts only that data loaded), as in plan 193 M1, over every part folder:

- Every part with `ModuleResourceHarvester`: all keys with values (`HarvesterType`, `Efficiency`, `ResourceName`,
  `ImpactRange`, `ImpactTransform`, `GeneratesHeat`, thermal keys, `INPUT_RESOURCE`/`OUTPUT_RESOURCE`).
- Every part with `ModuleAnimationGroup`: all keys, its cube labels and per-label face area from `PartDatabase.cfg`.
- Every part with `ModuleResourceConverter` that the fuel-cell filter rejects: `ConverterName`, inputs/outputs with
  ratio, flow mode and `DumpExcess`, `FillAmount`, `AutoShutdown`, heat and efficiency keys.
- Every config node that describes where a resource is found (`PLANETARY_RESOURCE`, `BIOME_RESOURCE`, or whatever the
  install uses; list the node names under `GameData/Squad/Resources`), for `Ore`: per body (and biome), every key.
- The `Ore` resource definition and every part that stores `Ore`.
- Saved keys these modules write in stock `.craft` files, with value counts.

Results go in a new `docs/25-resource-harvesting.md` with confidence labels, as the specs do.

## Rules (fixed after M1; [H] until a reference reading agrees)

- **Abundance (M1: `docs/25`).** The install has one `GLOBAL_RESOURCE` distribution for `Ore` (min 1, max 15, in
  percent) and two `PLANETARY_RESOURCE` entries, both zero; there are no biome entries. The original draws from the
  distribution with a seeded field we do not have. Rule: a body's own entry if it has one, else the global one;
  abundance = midpoint of min and max, as a fraction (0.08 everywhere except the two zeroed bodies) [H]. Recorded as a
  simplification and a researcher request (a few drill readings with their shown concentration).
- **Drill.** Works only while the vessel is landed (planetary type 0; not splashed), its animation group is deployed
  (`DEPLOY_A`/`DEPLOY_B` have equal face area, so the label choice does not change drag; follow plan 193: `A` = deployed)
  and it is switched on. Ore output = `Efficiency` x abundance units/s [H] (no output ratio exists in the config); charge
  input at its `Ratio` (3 and 15). Both scale by one fraction `f`, limited by charge available and by ore room, as the
  fuel cells' `f` is. `HarvestThreshold`: below it the drill makes nothing [H].
- **Converters.** `ResourceConverterSystem` generalises from charge-only output: every input (charge included) limits
  `f` by what is available, every output by its room up to `FillAmount` × capacity unless `DumpExcess` (then excess is
  thrown away and the output does not limit). Fuel-cell behaviour is unchanged (its tests stay green).
- **Heat.** Ignored: thermal efficiency is taken at its best point (the curve's maximum, 1.0 on every drill and processor) [H].
  Processors name no `FillAmount`; the existing default (0.95) applies to every output [H].
  Core heat is a known simplification; a backlog line records it.
- **Deploy.** `ModuleAnimationGroup` joins the deploy machinery of plans 111 and 193 (`DeployState`, saves, the cube
  blend, `DeployAnimationPresenter`), with the label mapping M1 decides.
- **Actions.** Part window: drill "Deploy"/"Retract" and "Start"/"Stop"; each processor conversion "Start <name>"/
  "Stop <name>" by its `ConverterName`. A conversion's state is per module, keyed by part id and module index.

## Implementation order (one commit per milestone)

1. M1 census + `docs/25` (Data test, spec).
2. Data readers: harvester entries, `ModuleAnimationGroup` deploy entries, converter scope widened (with module index and
   name), abundance table.
3. Sim: deploy state for the animation group; harvester step and generalised converter step on all three electrical
   paths (powered, rails, catch-up), before `ElectricalSystem.StepPool`; per-module converter state on `WorldVessel`,
   saved and partitioned like `ConverterStates`; part actions and readouts.
4. Unity: part window lines and buttons (existing part-window action pipeline), drill animation through
   `DeployAnimationPresenter`; harness methods `DrillReport()` / `SetDrill(...)` / `SetConversion(...)` /
   `ResourceAmounts(...)`.
5. Live check, then `00-project-plan.md`, backlog stub update, Outcome.

## Verification

- Unit: converter `f` limits for each new case (charge input short, output full, `DumpExcess`), fuel-cell tests
  unchanged; harvester produces nothing unlanded, retracted, off, or at abundance 0; deploy/save round-trip.
- Data: census counts in `docs/25` match the test; every stock drill and processor module is read (denominator stated).
- Live (harness): a craft with a drill, an ore tank, a processor, tanks and batteries, landed on the pad. Deploy and
  start the drill; ore rises at the predicted rate within 1 %, charge falls at the input ratio. Start "Lf+Ox": ore falls
  and fuel rises at the config ratios. Save, load, check states and amounts. Independent check: rates against the config
  numbers printed by M1, not against the code.
- Regression: `dotnet test Periapsis.sln` prints two `Passed!` lines; fuel cells live as in plan 195.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Abundance rule is a guess | Medium (rates wrong, not broken) | [H] label, researcher request, single place to change |
| No heat model | Low | Documented; backlog line |
| Per-module converter state changes the fuel-cell save key | Medium | Keep fuel-cell saves loading (test with a pre-208 save string) |
| No stock craft has a drill | Low | Harness builds the test craft file in the save folder, named in the Outcome |

## Future enhancements

1. Core heat and radiators for drills and processors.
2. A resource scanner and the overlay; a seeded abundance field.
3. Asteroid and comet drills.

## Outcome

- Suite: Data 758, Sim 2222 (two `Passed!` lines). Fuel-cell tests unchanged and green. Corpus: 2 of 2 drills and
  8 of 8 processor modules read (10 converter modules on 4 parts; the 2 fuel cells read as before).
- Live, harness craft `DrillTest208` (`WriteDrillTestCraft`, written to `Saves/sandbox-63/Ships/VAB`), landed on the pad:
  - `RadialDrill` deployed and on: abundance 0.08, ore 0.12000/s (config 1.5 × 0.08), charge 15.0/s (config `Ratio` 15).
    Over the first 2.02 s of mining ore rose 0.2424 and charge fell 28.84 (draw 15.02 minus generation 0.75 = 28.8).
  - `MiniISRU` "Lf+Ox" on: ore 2.5/s, charge 30/s, LiquidFuel 0.225/s, Oxidizer 0.275/s (config). 0.7841 ore became
    0.0706 LiquidFuel and 0.0862 Oxidizer (config 0.09 and 0.11 per ore), and the conversion stopped at ore 0.
- Save/load of drill and per-module converter states is covered by unit tests (including a pre-208 fuel-cell save);
  not checked live. The drill animation and the part window were not checked by eye.
- Decided during implementation: a drill is an animation group with a deploy clip on a part with a harvester (stock
  `moduleType` is a localisation tag); drills fill ore to full capacity, processor outputs to 0.95; `HarvestThreshold`
  compares with the abundance fraction; landed is the whole test (the sim has no splashed state); deploy takes 3 s [H].
  `AutoShutdown` is read but not acted on (no heat model).
- Known simplifications (backlog `electric-charge-part-two`): no core heat, abundance is the distribution midpoint.
