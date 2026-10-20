# 424-career-12-strategies.md - Strategies in the Administration building (career step 12)

**Status:** IMPLEMENTED (2026-10-20), branch `424-career-12`. **Roadmap:** `docs/plans/career/12-strategies.md`. Depends on plans 402 (`CareerState`), 415 (funds), 421 (reputation and the shared reward function), 417 and 423 (the Administration's strategy count and commitment limits: 1, 3, 5 strategies and 25, 60, 100 percent). Shared `sim/` and `data/` plus the Godot head; Unity is frozen. Data findings and readings are in `docs/37-strategies.md`.

## Goal

In a career game the player opens the Administration building, sees the install's four departments and eleven strategies, picks one, chooses a commitment with a slider (up to what the building's level allows), and activates it for its cost. While it is in force it changes what flows through the game's income and costs: it moves a share of contract rewards, milestone gains or field science into another currency, scales milestone and contract gains, discounts launches, part purchases and building upgrades (at a reputation price), or changes how much a recovery pays. It can be cancelled after its minimum duration and ends by itself after its longest. The strategies in force are saved and applied by one code path. Sandbox and Science mode have none of it.

## What the install gives

`GameData/Squad/Strategies/Strategies.cfg` (11 strategies, 21 effects) and `Departments.cfg` (4 departments) are real data, as are the dictionary strings for titles, descriptions, head names and effect phrases. The roadmap guessed at the field names; the real ones are in `docs/37-strategies.md` (a strategy has a Min and a Max for cost, duration, reputation and for each effect's share, rate and value; the commitment slider has 20 steps; effects are converters, exchangers, operations and value modifiers; each names the `AffectReasons` it touches). What the file does not say (how a Min/Max pair is traversed, units of the durations, whether a strategy ends by itself, the order effects meet a reward, what an emergency exchange draws on) is a labelled reading in `StrategyTuning.Rows`, `[P]` or `[H]`.

## Solution

**Data (`data/Strategies`).** `StrategyCatalogue` reads the two cfgs into typed rows (`StrategyDef` with `StrategyRange` pairs and `StrategyEffectDef` children, `StrategyDepartmentDef`). A key written `x`, or `xMin` and `xMax`, becomes one range; trailing `//` comments (the dictionary key's text) are cut; anything unreadable is a `Problems` entry and the corpus test pins zero problems and the counts.

**State.** `CareerState.Strategies` is a list of `StrategyEntry` (name, commitment, activated UT) in activation order; a strategy not in force has no entry. This replaces the unused `activeStrategies` string list the skeleton had (old files read with none in force). `career.json` stays version 1. Strategies do not revert with a flight; the balances they moved do (a conversion made during a reverted flight reverts with the funds, science and reputation).

**The engine (`sim/Career/StrategyEngine`).** One class owns the rules and the one transaction function `Evaluate(reason, amounts)`: first every `CurrencyOperation` that names the reason (multiply, or add when the transaction is not empty), then every `CurrencyConverter`, each in activation order; a converter takes `share` of a positive amount of the input and adds `taken x rate` to the output, so total in the input currency is conserved and the output is exactly the stated rate. It is also the reward pipeline's `IRewardModifier`: `CareerRewards.Modifiers` gets the engine and a reward's reason is mapped to the strategy reason (milestone to Progression, contract advance and reward, failure, cancel and decline to ContractPenalty). A reward carries what happened as `CareerReward.Notes`, posted as a message. Plan 421's signatures are unchanged; the only additions to `CareerRewards.cs` are the `Notes` property.

Costs and other money paths read the engine too: the launch charge (VesselRollout), a part's entry cost (RnDPartPurchase) and a building's upgrade price (StructureConstruction) are multiplied, and the discount's reputation price is taken when the charge is made; field science (ScienceTransmission, VesselRecovery) goes through a filter on the science ledger's banking, so what a strategy converts away is not banked and what it converts into funds or reputation is paid; the recovery payout's two bounds are scaled by the Recovery Transponder strategy's value modifiers. StructureRepair has no event (buildings are not damaged).

**Rules.** Activation checks, in this order: the strategy exists and is not in force; reputation at least the file's `requiredReputationMin`; no strategy of the same group tag in force; the building's strategy count (an instant exchange does not take a slot); the commitment is a slider step between one step and the building's largest; the cost (funds, science, reputation) is in hand. It then pays and puts the strategy in force. Cancel is refused until the least duration (days, read at the commitment) has passed; a strategy past its longest duration is removed at the next look and announced. The emergency strategies (exchangers) act once: the share of the input stock above its floor becomes the output at the rate, and nothing is held. The commitment is fixed while in force (cancel and activate again).

**Session (`DemoFreePlaySession.Strategies`).** Binds the engine in a career game after the reward pipeline (`BindStrategies`, from `CrewCareerLink`), supplies the Administration level's limits, the science balance, spend and add, and the clock, posts the engine's notes, and exposes `LaunchChargeOf` and `EntryCostOf`. The catalogue and texts are loaded by `FlightSessionBootstrap` like the contract catalogue. `FacilityLevels` raises `Upgraded` so the building discount's reputation price is settled; `Boot.CreateFacilityLevels` composes the price multiplier.

**UI (`Ui/AdministrationWindow`, `sim/Presentation/AdministrationModel`).** A click on the Administration opens a movable window (`HubClickKind.OpenAdministration`; a game mode without strategies shows a notice). On top the header (count and limit, the largest commitment, funds, science and reputation in hand) and the strip of strategies in force; left the strategies by department (head name; a marker for those in force; locked ones dim with the reason in the tooltip); right the chosen strategy's words (from the dictionary), a commitment slider (steps of one slider step up to the level's largest; fixed and read-only while in force), the effect lines at that commitment (`StrategyDescriber`), the cost and terms, and Activate or Cancel with the reason it is off. All text and every refusal are `AdministrationModel` and the engine's; the window only draws. The hub's top bar marker for a converting strategy is career step 13 (the final UI pass); `StrategyEngine.IsConverting` is the hook.

## File changes

| File | Change |
|---|---|
| `data/Strategies/StrategyCatalogue.cs` | New: the cfg reader and typed rows |
| `data/Scene/FacilitySelection.cs` | `FacilityAction.Administration`, the Administration node's action |
| `sim/Career/StrategyEngine.cs`, `StrategyTexts.cs` | New: state entry, engine, reasons, tuning table, texts, effect lines |
| `sim/Career/CareerState.cs`, `FundsAccount.cs`, `ReputationAccount.cs`, `CareerRewards.cs` | `Strategies`; `Strategy` reasons; `CareerReward.Notes` |
| `sim/Career/FundsTuning.cs`, `RecoveryRules.cs`, `FacilityLevels.cs` | Recovery bound factors; the `Upgraded` event |
| `sim/Science/ScienceArchive.cs` | `PointsFilter` on banking |
| `sim/Presentation/DemoFreePlaySession.Strategies.cs`, `AdministrationModel.cs`, `HubFacilityRules.cs`, `DemoFreePlaySession.Funds.cs`, `DemoFreePlaySession.cs`, `FlightSessionBootstrap.cs` | Binding, model, click kind, charge and entry cost, recovery factors, clock, loading |
| `godot/Scripts/Ui/AdministrationWindow.cs`, `Hub/HubView.cs`, `Hub/Boot.Hub.cs`, `Hub/HubController.cs`, `Ui/CrewCareerLink.cs`, `Boot.cs` | The window and its wiring |
| `godot/Scripts/Boot/StrategiesCheck.cs`, `BootFlow.cs` | The `strategies` harness scenario |
| tests, `docs/37-strategies.md`, roadmap, project plan, godot README | Evidence and records |

## Verification

| Check | How |
|---|---|
| Catalogue counts | `Strategies424Tests` (install): 4 departments, 11 strategies, 21 effects (8, 2, 9, 2 by kind), 0 problems, group pairing, numbers unchanged, every dictionary key resolves |
| An active conversion changes a reward by the expected factor | Fixture hand sums (half commitment moves half of 10,000 funds at 0.002: 5,000 funds and 10 reputation); the property test holds funds in plus out and rate over many commitments and amounts; the same for every converter of the install |
| Operations, discount, value modifier, field science, the ledger | Hand sums on the fixture and on the install's Aggressive Negotiations (0.85 at half, -3.5 reputation) and Leadership Initiative (milestones x2.5, contract penalties x0.25) |
| Activation limits | Group exclusion, the building's count, the commitment cap and snapping (25 %, 60 %, 100 %), the reputation gate, cost taken and a short balance takes nothing, duration lock, expiry, instant exchange |
| Save round trip | `career.json` holds name, commitment and activated UT in order; an engine over the loaded state applies the same effect; an old file reads with none in force |
| Session | Bound in career only; the reward function applies the strategy; the launch charge and its refusal quote the discount; the model lists departments, locks and the header |
| Harness | `-harness strategies` at 1600x900 and 1280x720: a real click on the building, 11 rows, slider 5 to 25 %, the effect line and cost at 25 % (213,750 funds), Activate takes exactly that and saves, a second strategy refused with the limit, a 100,000 reward pays 75,000 funds and 4.24 reputation (the install's rate at a quarter), Cancel off with 70 days then on, a reward whole again; pictures `strategies-window|slider|active|cancelled-<size>.png` |

## Risks

| Concern | Impact | Mitigation |
|---|---|---|
| The readings of section 4 of `docs/37` are not observed | Medium | One tuning table, labelled; each is an owner observation item |
| A converted amount is scaled by the difficulty multipliers | Low | Labelled `[H]`; one place |
| Strategy preview in other windows (the editor's launch summary shows the undiscounted charge, the science dialog the unconverted points) | Low | The charge and refusal are discounted; screens that show a previewed value are step 13's pass |
| The merge with plan 422 (Mission Control) touches the same hub enums and rule tables | Low | Additions only; rebased before the merge |

## Not built (follow-ups)

The converting marker in the top bar and in flight, and strategy effects in the editor's cost readout (both built by plan 427, step 13); department head portraits and strategy icons (the install has the files, the window uses text); StructureRepair (no building damage in this game).
