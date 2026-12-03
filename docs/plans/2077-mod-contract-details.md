# 2077: mod contracts in Mission Control show their rewards, a readable category, a decline step, and the Archived list

**Status:** done on the experimental branch `experimental-native-modssupport` (branch `2077-mod-contract-details`, changes uncommitted until the owner asks).
**Follows:** plan 2071 (mod contracts as rows of Mission Control's lists). Its open items 1 to 4 are this plan.

## Goal
Four open items from 2071:
1. The detail pane's REWARDS section was empty for a mod contract. Show advance, completion and failure rewards, read from the contract stand-in.
2. The type label showed the class name (`ConfiguredContract`). Show a readable category instead, never the class name.
3. Decline was wired but never run. Add a decline step to the harness.
4. Archived mod contracts (completed, failed, cancelled, declined) were not listed. List them under Archived Contracts.

## Change
- `modhost/Stubs/Assembly-CSharp/Contracts.cs`: the stand-in's `SetFunds`, `SetReputation` and `SetScience` (contract and parameter) were empty. They now keep their values
  (`FundsAdvance`, `FundsCompletion`, `FundsFailure`, `ReputationCompletion`, `ReputationFailure`, `ScienceCompletion`).
- `sim/World/ExternalModules.cs`: `ExternalContractRewards` record; `ExternalOfferedContract.Rewards`; `ExternalActiveContract` gains `Agent`, `Rewards`, `State`;
  `IExternalModuleProvider.FinishedContracts()` (default none).
- `modhost/Runtime/NativeModuleProvider.cs`:
  - `OfferedContracts` and `ActiveContracts` take the readable category (`CategoryOf`: the agent's name, else the contract type's title, else the contract-pack group's
    name, read by reflection; "" when none), the agent and the rewards (`RewardsOf`). Reads are under the game's guard, one guard per read (`ContractDetails`).
  - `FinishedContracts`: contracts in the contract system, in the mods' own lists, and this session's declines, in a finished state (not generated, offered, active or
    offer-expired). `DeclineContract` keeps the declined contract in `_declinedContracts`, so the weak list of made contracts cannot lose it.
- `sim/Presentation/MissionControlModel.cs`: `ModRewardRow` formats a mod contract's figures the way our own contracts' rows are formatted.
- `godot/Scripts/Ui/MissionControlWindow.cs`: the reward drawing moves to `AddRewardRows` (one method for our contracts and the mods' contracts).
- `godot/Scripts/Ui/MissionControlWindow.ModContracts.cs`: rows carry a state (`Offered`, `Active`, or a finished state). The Archived tab lists the finished ones
  after our own, with their state word as the chip. The detail shows the mod's rewards (advance when it pays, completion, failure) and, once it is not an offer, its
  parameters. Accept and Decline show only for an offer.
- `godot/Scripts/Harness/Editor/EditorCheck.ModCareer.cs`: the play run declines the first of two or more offers before it accepts the next one. It checks that the
  declined offer leaves Available, that the Archived list lists it as Declined, that the offer's detail shows its rewards, and that the decline logs no mod error
  (`ErrorLines` and the digest groups unchanged). Pictures: `mc-mod-selected.png`, `mc-mod-archived.png`, `mc-mod-archived-selected.png`.
- `modhost/Tests/ContractConfiguratorTests.cs`: the offered type is a readable category (not `ConfiguredContract`, not empty), not the class name.

## Verification
- Harness `editor-part-mods -mods-career -mods-roundtrip play -harness-stall 400 -install KSP-modtest`, with `PERIAPSIS_MODHOST_NATIVE=1` and
  `PERIAPSIS_MODHOST_NATIVE_MODS` set to the 65 mod folders of the modded copy (everything in its GameData except files, `Squad*` and `ModuleManager*`).
  Temp `-saves`, `-content-settings`, `-game-settings`. Exit 0, `failures: []`. Final run (run 3, the code as committed): decline of "Conduct a High Resolution
  Altimetry SCANsat survey of Mun." leaves Available, 0 new mod error lines, 0 new digest groups; Archived lists it as `Declined`; the offers' rewards read
  "Advance +5,529 funds / Completion +50,086 funds, +1 reputation / Failure -7,293 funds, -1 reputation" (a sample offer). The accept of the next offer
  still works ("Conduct a High Resolution Resource SCANsat survey of Minmus.", 75 % parameter).
- Screenshots looked at: `mc-mod-selected.png` (an offer's rewards and Accept/Decline), `mc-mod-archived.png` (Archived list with the declined row), and
  `mc-mod-archived-selected.png` (the declined mod contract's rewards in its detail).
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`, final code): Data 1391 of 1391, Sim 6235 of 6236 (1 skipped), ModHost native 539 of 547 (8 skipped), all passed.
- `ContractConfiguratorTests.Contract_types_load_and_contracts_are_offered_in_the_space_centre` is install-backed and was **Skipped** in the run here (no install
  found by the test host), so the changed assertion did not run. The harness run above is the evidence for the readable category.

## Observed and not fixed here
- The offer's category reads "SCAN" from the agent (the chip shows the same). The row prefix is dropped when it equals the agent.
- Declined contracts are not saved across a restart (`SaveContracts` saves only active ones), so the Archived list after a resume is empty for mods [H: not needed yet].
- The parameters' rewards are added to the contract's own when the rewards are read [H: the stock game's totals, not yet checked against a run with a parameter-level reward].
- The resume leg of the round trip (`-mods-roundtrip resume`) was not run in this plan.
- `MissionControlModel.StateWord` maps `OfferExpired` to the Available text (an existing quirk in our own archive). Mod contracts exclude that state, so it does not show here.
