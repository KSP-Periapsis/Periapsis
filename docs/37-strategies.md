# 37 - Strategies and departments

Derived from the bytes of the install's `GameData/Squad/Strategies/Strategies.cfg` and `Departments.cfg` (the two live files; `StrategiesCustom._cfg` and `DepartmentsCustom._cfg` carry the `_cfg` extension, are not read by any loader and hold no node we use) and `GameData/Squad/Localization/dictionary.cfg`, read through `data/Strategies/StrategyCatalogue.cs`. Plan 424 (career step 12). Confidence labels as in `04-specification-standard.md`: `[C]` a measured fact of the install, `[P]` a reading the data supports, `[H]` a stand-in, `[OBS]` known only from play and awaiting an owner observation. No game code was consulted. `Strategies424Tests` asserts the counts with denominators.

## 1. What is where

| Datum | Where | State |
|---|---|---|
| Strategies: title, description, department, group tag, duration, reputation, cost, commitment slider, effects | `Strategies.cfg` | `[C]` |
| Departments: name, colour, head, portrait and avatar names, words | `Departments.cfg` | `[C]` |
| Words (titles, descriptions, head names, effect phrases) | `dictionary.cfg`, by key, written beside the key in the cfg as a comment | `[C]` (every key resolves) |
| Department head portraits and strategy icons | the install's atlas and `Strategies/Icons/*.png` (11 files, one per strategy) | named here, not used yet (the window has no images) |
| What each field *means* when applied | nowhere | `[P]` or `[H]` or `[OBS]`, section 4 |

## 2. `Departments.cfg`

**4** `STRATEGY_DEPARTMENT` nodes `[C]`: Finances (head Mortimer), Science (Linus), Public Relations (Walt), Operations (Gus). Each: `name`, `title`, `desc`, `color` (three integers), `avatar`, `headName`, `headImage` (the title, description and head name are dictionary keys). Every strategy names exactly one of them.

## 3. `Strategies.cfg`

**11** `STRATEGY` nodes, **21** `EFFECT` children, 0 unknown nodes, 0 non-numbers `[C]`.

| Strategy (title) | Department | Group tag | Effects |
|---|---|---|---|
| Appreciation Campaign | Public Relations | `Basic,A` | converter funds to reputation, 1 |
| Fundraising Campaign | Finances | `Basic,A` | converter reputation to funds, 1 |
| Open-Source Tech Program | Public Relations | `Basic,B` | converter science to reputation, 2 (contracts; field work) |
| Unpaid Research Program | Science | `Basic,B` | converter reputation to science, 1 |
| Outsourced R&D | Science | `Basic,C` | converter funds to science, 1 |
| Patents Licensing | Finances | `Basic,C` | converter science to funds, 2 (contracts; field work) |
| Aggressive Negotiations | Operations | `Misc,D` | operation: launches and part purchases x, buildings x, reputation add; 3 |
| Recovery Transponder Fitting | Operations | `Misc,Recovery` | value modifiers: minimum and maximum recovery; 2 |
| Leadership Initiative | Operations | `Misc,D` | operations: milestone gains, field science, contract gains; 6 |
| Bail-Out Grant | Public Relations | `Emergency,A` | exchanger reputation to funds, 1 |
| Research Rights Sell-Out | Science | `Emergency,A` | exchanger science to funds, 1 |

Effect kinds `[C]`: **8** `CurrencyConverter`, **2** `CurrencyExchanger`, **9** `CurrencyOperation`, **2** `ValueModifier`. Fields a strategy carries: `minLeastDuration`/`maxLeastDuration` (60 to 100, or 0), `minLongestDuration`/`maxLongestDuration` (1200 to 1600, or 0), `requiredReputationMin`/`requiredReputationMax` (-500 to 750, -10 to 950, -1000 to -1000, -1000 to 0), `initialCostFunds`, `initialCostScience` and `initialCostReputation` each as one value or a Min and a Max (a missing end equals the other), `hasFactorSlider` (all True), `factorSliderDefault` (0.05) and `factorSliderSteps` (20). A converter has `input`, `output`, `minShare`/`maxShare` (0 to 1), `minRate`/`maxRate`, `AffectReasons` and `effectDescription`; an exchanger the same without reasons (its shares are 0.1 to 1); an operation `currency`, `operation` (`Multiply` or `Add`), `minValue`, `maxValue`, `AffectReasons`; a value modifier `valueId` (`RecoveryMinimumDelta`, `RecoveryMaximumDelta`), `minValue`, `maxValue`. The reasons named are ContractReward, ContractAdvance, ContractPenalty, Progression, ScienceTransmission, VesselRecovery, VesselRollout, RnDPartPurchase, StructureRepair, StructureConstruction.

The group tags pair the strategies the way the department split suggests `[P]`: five tags carry two strategies (`Basic,A`, `Basic,B`, `Basic,C`, `Misc,D`, `Emergency,A`) and one carries one (`Misc,Recovery`): 11 in 6 groups.

## 4. Readings (what the data leaves open)

Every row is also in `StrategyTuning.Rows` so an owner observation corrects a row and not the rule.

| Reading | State |
|---|---|
| A Min/Max pair is read linearly at the commitment: 0 is the Min and 1 the Max, for cost, share, rate, multiplier and duration | `[P]` (the file writes both ends of each; a linear curve is the plainest reading) |
| The commitment is a slider of 20 steps, a step minimum, at most the Administration level's maximum (25, 60, 100 percent, plan 423) | `[P]` steps from the file; the level cap is plan 423's `[P]` wiki figure |
| A converter takes `share` of a positive income in `input` and adds `taken x rate` to `output` (rates: 1 output per input unit; for example funds to reputation 0.00016 to 0.0002 reputation per fund, reputation to funds 1,003 to 1,253 funds per point) | `[P]` (the rates have the magnitudes that make each strategy worth a contract's size) |
| Operations apply before converters, each in activation order; an `Add` operation applies only to a transaction that is not empty (the discount's reputation price) | `[H]` |
| A strategy cannot be cancelled for its least duration; it ends by itself at its longest; durations are in days of six hours; 0 means no limit | `[H]` for the unit and the expiry, `[P]` for the lock |
| Two strategies with the same group tag (both words) are not in force together | `[P]` (the data pairs them) |
| A strategy is offered when reputation is at least `requiredReputationMin` (the Max is not used) | `[H]` |
| Activation needs the funds, science and reputation cost in hand; the commitment is fixed while it is in force | `[H]` |
| An exchanger acts once, on activation, and is not held; the stock it draws on is the input above its floor (reputation from -1000) | `[H]` |
| A converted amount is added before the difficulty's multipliers | `[H]` |

`AffectReasons` names are matched to the game's events: a milestone is Progression, a contract advance and reward and a failure or cancellation (ContractPenalty), a transmitted result (ScienceTransmission), a recovered vessel's science (VesselRecovery), a launch (VesselRollout), a part's entry cost (RnDPartPurchase), a building upgrade (StructureConstruction). StructureRepair has no event: buildings are not damaged in this game.

## 5. Owner observations needed

For each strategy at the lowest and the highest commitment: the cost, the effect, the minimum duration and whether it ends by itself; the reputation at which each unlocks; whether the commitment can be changed while in force; what the emergency exchanges convert (the amount at 10 and 100 percent) and whether they stay in force; the order in which several strategies meet one reward; whether the difficulty's multipliers apply to a converted amount.
