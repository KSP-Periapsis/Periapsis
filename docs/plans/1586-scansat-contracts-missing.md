# Plan 1586: a contract text that cannot be filled in no longer removes the contract; the offer layer says why it refused

**Fixes:** owner report 2026-11-08, "I seem to get no scansat missions now" (after plan 1579).

## Diagnosis
Plan 1579 made `ConfigContractMaker.ResolveText` throw when a text still held `@/name` after substitution, so the contract was skipped. A skipped type left no trace: the offer pool dropped the
skip reason (`out _`), and nothing was logged, so a whole contract family could vanish without a word.

Reproduced through the path the game uses (`FlightSessionBootstrap` on the mods install, Career, `BindContracts`, every part unlocked, home orbit and both moons landed on, `RefreshContractOffers`): with the
install's own localizer every SCANsat title, synopsis and completed message resolves ("Conduct a Multispectral SCANsat survey of Mun."), and `SCAN_Trivial` is offered in 21 of 40 refreshes (20 of 40 with no
localizer, i.e. the pre-1579 behaviour); `SCAN_Exceptional` is offered, `SCAN_Significant` correctly needs an orbit of another planet. So on that install the throw is not what removes them; the cause on the
owner's machine could not be seen from here (no skip log existed), which is why the log is added.

## Change
- `ResolveText` never throws for a placeholder: an unfillable value is reported through `ConfigWorld.Warn` and the text is shown with the `@/` marks taken off. The contract stays offered.
- `ContractEngine.ConfigLog` (each distinct message once; `ConfigLogged`): the pool's and `OfferConfigured`'s skip reasons (`contract type X not offered: requirement ...`) and the unfilled-text reports. The Godot head
  writes it to the log (`CrewCareerLink`).

## Tests
`ConfigContractSessionOfferTests` (install tier): the session path offers SCANsat with filled texts, and a refused type says why in the log. `ConfigContractTextTests`: the unfillable text is offered and reported.
