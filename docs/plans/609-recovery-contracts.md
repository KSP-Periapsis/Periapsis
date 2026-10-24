# 609 - Part and compound recovery contracts; the explore chain past a body with no surface

**Follows:** plan 588 (its "not built" notes). **Not decided here:** whether 3-star contracts unlock at the first home orbit (open owner decision, behaviour unchanged).

## Change

- `Recovery` offers now have three variants, chosen by the install's flags: kerbal rescue (`AllowKerbalRescue`), part recovery (`AllowPartRecovery`) and compound recovery (`AllowCompoundRecovery`). With only the rescue possible (no parts to strand) nothing is drawn, so such a game offers what it did.
- Part recovery (`ParameterKind.RecoverPart`): a one-part craft of a catalogue part between 50 kg and 2.5 t `[H]` is stranded when the contract is accepted (`IContractHost.SpawnStrandedPart`): in a circular orbit of a body the player has orbited (the rescue's altitude), or resting on the ground at a stored latitude and longitude (home body, or a body landed on; `AllowLandedVacuum` / `AllowLandedAtmosphere` by the body's air; a dry-land spot within 30 degrees of the equator `[H]`). It is a probe, not debris, so it can be recovered, docked with or grabbed.
- Completion: a vessel recovered holds the part's instance id (it may have been docked or grabbed on the way) or is the stranded craft itself by name. A terminated vessel holding it fails the contract. Cancel, expiry and failure remove the craft if it is still alone. The contract keeps `spawnedPart` and `spawnedPartVessel` in `career.json`, so a save and resume carries on.
- Compound recovery: the part plus a stranded person (the existing rescue), both to come home; orbit only `[H]` (the install's text asks for the person's own vessel, which a part beside the person stands in for). Pays 1.5 times the rescue's funds and reputation `[H]`.
- Texts are the install's (`autoLOC_6100056/57/64/65/68`, `274236`, `274401`).
- Explore chain: `ContractBodyInfo.HasSurface` (false for a body with neither a height map nor procedural terrain: the star and the gas giant in the install, checked by `ProceduralTerrainTests.Plan609_Install_OnlyTheStarAndTheGasGiantHaveNoTerrain`). `NextProgressStep` skips the landing step of such a body, so the chain goes on to the next body after its fly-by and orbit. The install names no flag for it `[H]`.

## Tests

`Contracts609Tests` (offer, spawn, completion, loss, cancel, save/resume of each variant; the chain past a gas giant), `ContractsSession609Tests` (the session's orbit and ground spawn, recovery and loss through `RemoveVessel`, cancel).

## Not done

- A compound recovery on the ground (a person standing on a body's surface); a stranded part that is damaged on recovery ("without damaging it too much") has no condition check.
- No harness run: the contract window's layout is unchanged (one extra line for the stranded part's place).
