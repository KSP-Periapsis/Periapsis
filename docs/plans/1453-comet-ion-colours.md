# Plan 1453: comet ion tail colours (and what is left of the asteroid/comet backlog)

**Fixes:** the "weighted ion tail colours" item of `docs/plans/backlog/asteroid-comet-vessels.md`.

## Finding
The stub's grab, drill, sampling, science, contracts and first comet slice were already in (plans 688, 697, 790, 799, 1090 to 1093, 1120). The only item that is data-backed and buildable now was the weighted `ionTailColors` list; the rest are visual `[H]` effects or wait on observed readings (below).

## Change
`sim/SpaceObjects/CometIonColors.cs`: the six weighted colours of `CometDefs.cfg` `[C]`, one drawn per comet from its seed by weight `[H]`. `CometNodes` tints the ion tail with it instead of one fixed blue. Test: `CometIonColorTests` (stable per seed, frequencies follow the weights).

## Left (stays in the backlog stub)
Geysers and near dust; pack/unpack range overrides (no effect); drill heat and rate `[H]`; Sentinel's "near a body" filter; a comet sample contract naming the comet; `SpaceObjectRules` readings (`Q-ast-spawn`).
