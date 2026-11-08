# Plan 1579: contract texts show their DATA values

**Fixes:** owner report 2026-11-08, SCANsat's title "Conduct @/scanReadString1 SCANsat survey of @/targetBodyValid1." and the same in the briefing.

## Cause
A Contract Configurator contract's `title`, `synopsis` and `completedMessage` are `#autoLOC` keys whose localized text holds `@/name` values
(`@/scanReadString1`, `@/targetBodyValid1`, also `@name` and `@/name.Method()`). `ConfigContractMaker.Build` kept the key (`Mark("#...")`), and the
screens looked the key up in the dictionary and showed it as written: nothing ever read the contract's DATA / DATA_EXPAND values into it.
A parameter's text goes through `ConfigRows.TitleOf`, which evaluates the node's own `title` entry, so objectives read right.

## Change
- `ConfigWorld.Localize` (key to raw text; the session sets it from `ContractTexts.Template`).
- `ConfigContractMaker.ResolveText`: localizes a `#` key, fills the `@` chains with `ExprEvaluator.EvalTemplate` (the evaluator every other value uses,
  so a body shows its display name and a DATA string its value), and throws when an `@` placeholder is left: the offer is skipped with that reason
  (it shows in the offer's `skip`), never shown raw. Used for title, synopsis, completedMessage and the parameter titles (the one substitution path).
- A key the world cannot look up (no dictionary) stays a key, as before.

## Notes
`notes` and `description` are not fields of our `Contract` (the briefing is the synopsis), so nothing shows them.
