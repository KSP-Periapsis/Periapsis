# cargo-bay-shielding.md — Parts inside a closed cargo or service bay are shielded

**Status:** STUB (2026-10-12, from plan 193).

## Goal

A part inside a closed bay (`ModuleCargoBay`, 8 stock parts) makes no drag and is protected from heating, as the fairing
shell does for its payload (plan 131). Opening the bay exposes it.

## Known so far (plan 193 census)

`ModuleCargoBay` keys: `DeployModuleIndex`, `closedPosition` (0 for the service bays, 1 for Mk2/Mk3 bays and the ramp),
`lookupRadius` (0.9–5.25 m), `partTypeName`, and on the Mk2/Mk3 bays `nodeOuterForeID/AftID`, `nodeInnerForeID/AftID`.
The bay's open/closed fraction exists since plan 193. Which parts count as inside (radius around the bay centre? the
inner nodes?) needs a reading or a data argument.
