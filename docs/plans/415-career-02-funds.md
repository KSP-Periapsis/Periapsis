# 415-career-02-funds.md - Funds: part and craft costs, launch charge, recovery value and summary (career step 02)

**Status:** IMPLEMENTED (2026-10-20), branch `415-career-02`. Shared `sim/` and `data/` plus the Godot head (Unity frozen, ADR-017). Step doc: [`career/02-funds.md`](career/02-funds.md); roadmap [`career/README.md`](career/README.md). Builds on plans 402 (career state, difficulty), 405 and 406 (science recovery and the ledger), 407 (tech, `EntryGate`), 408 (crew experience, `ICrewFunds`), 412 (the hub's resource pill) and 334, 363 and 411 (the Recover rules).

## Goal

A career game has a funds balance. The editor shows what each part and the whole craft cost (dry, and with the fuel in it) and the funds in hand; Launch charges the craft's cost and refuses with a message when the funds are short; recovering a vessel pays back a share of what it is worth, falling with the distance from the space centre; and every recovery ends in a summary window that lists the funds, the science each result brought and the crew's experience. Sandbox shows no money at all; science shows no funds but still gets the summary's science and crew parts.

## Sources (each number below carries one of these)

1. **The install `[C]`.** Part `cost` and `entryCost` (`PartDefinition`, plan 407), `RESOURCE_DEFINITION.unitCost` (`GameData/Squad/Resources/ResourcesGeneric.cfg`: LiquidFuel 0.8, Oxidizer 0.18, SolidFuel 0.6, MonoPropellant 1.2, XenonGas 4, Ablator 0.5, Ore 0.02, ElectricCharge 0), variant `cost` (`PartVariantsData`, a delta, `[P]` from plan 380), the difficulty labels ("Funds Rewards", "Funds Penalties", plan 402), and the summary's words in the dictionary (`#autoLOC_419077` "Mission Summary for ...", `#autoLOC_419438` "... Funds from recovered Parts", `#autoLOC_5700000` parts and resources recovered, `#autoLOC_419751` "Recovery: +N Science", `#autoLOC_5700003` crew recovered). The strategy file names two recovery values (`RecoveryMinimumDelta`, and the dictionary's "Minimum Vessel Recovery" / "Maximum Vessel Recovery"), so a recovery fraction with a floor and a ceiling exists in the original `[C]`; their numbers are not in any file.
2. **Project rules `[P]`.** Whether the cfg `cost` includes the resources: the data cannot say directly, but `cost` is never below the value of the part's full resources over the whole install (a unit test counts it), which is what "cost includes the full tank" predicts and "cost excludes the tank" does not. So dry cost = `cost` - value of the full resources, and a part holding less than full is cheaper. One tank in the editor against the owner's readout would make it `[C]`.
3. **Hypotheses `[H]`, all in one tuning table (`FundsTuning`, with a Source column).** The recovery fraction against distance (ceiling at the space centre, floor far away, linear between, over half the home body's circumference), the launch clamps being free of the launch charge and not recoverable, the gain multiplier applying to recovery, and the summary's layout. Each says "owner observation needed" in the table.

## Findings

- No module in any part cfg changes a part's cost (searched `ModuleCostModifier` and the like): module costs are not a thing in this install `[C]`.
- A launch clamp has `cost = 200`; in play it is not part of the charge `[H]`.
- Plan 407 left `PartAvailability.EntryGate` and `TechState.PurchasedParts` unwired; the difficulty option "bypass entry purchase after research" defaults to on, so by default no entry cost is ever asked.
- `ScienceLedger.Gained` carries the points of each recorded result, so the summary reads plan 406's own amounts rather than recomputing them.

## Solution

**Data (`sim/Config/ResourceDefinitionConfig`).** `UnitCostsFromDirectory`, the same walk as the densities, giving name to unit cost.

**Rules (`sim/Career`).**
- `PartCostRules`: `FullResourceValue(part)`, `Dry(part, variant)` (cost - full resources + variant delta, never below zero), `ResourceValue(amounts)`, `Value(part, amounts, variant)`, `IsLaunchClamp`. `CraftCostRules.Compute` over a list of parts (name, variant, amounts or null for full) gives dry, resources, the clamps' share and the unpriced count; adapters for an editor draft, a craft file's text and a flying vessel (its assembly parts, selected variants and tanks).
- `FundsAccount` over `CareerState.Funds`: `Balance`, `CanAfford`, `TrySpend(amount, reason)`, `Earn(amount, reason)` (the funds-gain multiplier applies to a recovery), a `Changed` event carrying the reason (launch, refund, recovery, hire, entry purchase, cheat), it is the session's `ICrewFunds` so hiring spends from it, and `MarkLaunch` / `RestoreLaunch` / `RefundLaunch` for revert.
- `RecoveryRules`: the fraction from the distance (the tuning table), the value of a recovered vessel split into parts and resources, and the `RecoverySummary` record the window draws (funds lines only when the mode has funds).
- `FundsTuning`: the table, one row per hypothesis.
- Entry purchase (the hook plan 407 left): `PartAvailability.EntryGate` is set by the session in career when the difficulty does not bypass it; `TryPurchaseEntry(part)` spends the part's `entryCost` and marks it in `TechState`. The tech tree window shows a Buy button on a researched part that needs it.

**Save.** `career.json` has `funds` already; it gains `launchFundsAfter` and `launchCharge` (null outside a flight), so a revert to launch puts back the balance after the charge and a revert to the building refunds the charge. A revert never re-charges.

**Session (`DemoFreePlaySession.Funds.cs`).** `Funds` (null outside career), `ResourceUnitCosts`, `CostOfCraftText`, `LaunchFundsRefusal`, `ChargeLaunch`, `RecoveryPreview(index)`, `LastRecovery`; `RemoveVessel(Recover)` computes the value before the vessel leaves, pays it, collects the science gains (subscribing to the ledger for the duration of the recovery) and the crew's level changes (`CreditRecoveredCrew` now reports each person's points and levels before and after), posts the message, and sets `LastRecovery`.

**Godot.** The editor's status line adds the craft's cost and the funds (career only); a part's grid tooltip and its part window show its cost, dry and with fuel; Launch refuses when short (the hub's launch does too, and that is the authority). `RecoverySummaryWindow` (movable, after the pause menu's Recover and the tracking station's Recover). The hub pill already shows funds (plan 412); it is refreshed after a recovery and a launch. `CrewCareerLink` binds `session.Funds` (replacing its own purse).

## Decisions

- **The launch charge is the craft's full cost without the launch clamps `[H]`; the editor shows the cost with them and says what the charge is when they differ.**
- **Revert to launch keeps the charge paid; revert to the building refunds it `[H]`** (what the saved funds of the original do is an owner observation to confirm).
- **No impact damage on the refund yet.** The sim has no per-part damage record for a landed vessel (a part that breaks leaves the craft), so what stays on the vessel is worth its full value `[H]`; the summary has no damage line until part damage exists.
- **The summary window shows in every mode** (sandbox: the vessel and crew lines only), so recovery always ends the same way.

## Not done on purpose

Contract, strategy and facility funds (steps 09, 12, 03); the recovery transponder strategy that moves the table's floor and ceiling (step 12 reads `FundsTuning`); part damage in the refund; cost sorting in the part catalogue.

## File Changes Summary

| File | Change |
|---|---|
| `sim/Config/ResourceDefinitionConfig.cs` | Modify: unit costs |
| `sim/Career/PartCostRules.cs`, `CraftCostRules.cs`, `FundsAccount.cs`, `RecoveryRules.cs`, `FundsTuning.cs` | New |
| `sim/Career/CareerState.cs`, `TechRules.cs` | Modify: launch mark; entry gate stays a hook |
| `sim/Presentation/DemoFreePlaySession.Funds.cs` | New |
| `sim/Presentation/DemoFreePlaySession.Remove.cs`, `.CrewExperience.cs`, `.ScienceTransmit.cs`, `.Revert.cs`, `.Tech.cs`, `FlightSessionBootstrap.cs`, `PartWindowModel.Editor.cs` | Modify |
| `godot/Scripts/Ui/RecoverySummaryWindow.cs`, `CrewCareerLink.cs`, `TechTreeWindow.cs`, `EditorPartWindows.cs`, `CataloguePanel.cs` | New / modify |
| `godot/Scripts/Editor/VesselEditor.cs`, `Hub/Boot.Hub.cs`, `Tracking/TrackingStationController.cs`, `Hub/HubController.cs` | Modify |
| `godot/Scripts/Hub/RecoveryCheck.cs` and the harness table | New / modify: recover a craft and screenshot the summary |
| tests | `Funds415Tests` (Sim) |
| `docs/plans/career/README.md`, `docs/00-project-plan.md` | Modify: step 02 done |

## Verification

| Test | Expectation |
|---|---|
| Craft cost from the cfgs | a stock tank and a two-part craft: dry, resources and total equal the hand sums of `cost`, `maxAmount` and `unitCost` |
| Every part | `cost` is never below the full resource value (the `[P]` rule's evidence), with the count and denominator |
| Variant delta, part half full | the delta is added; half the fuel is half the resource value |
| Launch | charge equals the cost; a short balance is refused with the amounts and nothing is taken; sandbox and science charge nothing |
| Revert | to launch: the balance after the charge; to the building: refunded |
| Recovery by distance | at the centre, at half the table's range and beyond it: the fraction and the payout match the table by hand; the gain multiplier scales it |
| Summary | funds lines in career only; science lines equal the ledger's gains; the crew lines show points and new levels; science mode has no funds lines |
| Entry purchase | spends the entry cost, marks the part, refuses when short; bypass on needs none |
| Save | `career.json` round trip with the launch mark |
| Harness | `-harness recovery`: recover a craft, the summary's text and a screenshot at 1600x900 and 1280x720 |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The recovery fractions are hypotheses | Medium | One table, `[H]` in the UI-free rules, owner observation needed (pad and far site for a known craft) |
| Dry cost convention could be the other way | Medium | `[P]`; one function; the readout of one tank settles it |
| Two launch paths (editor, hub picker) | Low | Both end in the hub's launch, which charges once; the editor only warns early |
