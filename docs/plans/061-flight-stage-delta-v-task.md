# 061 task — flight stage Δv and a staged burn gauge

Plan: `061-flight-stage-delta-v.md`. Read it first. Stop before committing. C# 9 in `unity/Assets/**`. After any
`sim/` change run `powershell -File unity/sync-plugins.ps1`. Verify in the Editor with `PeriapsisHarness`.

Read before starting: `sim/Craft/EditorStageAnalysis.cs`, `sim/Craft/StageStack.cs`,
`sim/Vessel/BurnEstimate.cs`, `sim/Presentation/DemoFreePlaySession.cs` (`BuildFlightHudSnapshot`,
`RecomputeThrusterFromActivated`), `unity/.../Scripts/FlightHud.cs` (`PositionStageFuelBar`, `UpdateBurnBar`).

### Block 1 — shared stage walk
- [ ] Extract the walk from `EditorStageAnalysis.Analyse` behind a mass/propellant source; editor tests unchanged, green.

### Block 2 — `FlightStageAnalysis`
- [ ] Live-inventory analysis: skip fired stages, active stage = activated engines, decouple-then-burn, drain.
- [ ] Tests from the plan's Verification (full = editor; half-burned; after decouple; = `StageDeltaVCapacity`; total = sum).

### Block 3 — session and snapshot
- [ ] Cache on the session, recompute on staging/decouple/resource change (throttled).
- [ ] `StageStackRow.DeltaVMetresPerSecond`; snapshot `BurnActiveStageDeltaV`, `CraftTotalDeltaV`.

### Block 4 — HUD
- [ ] Stage fuel bar label: `NNN m/s`; craft total shown.
- [ ] Burn gauge: active-stage band, later-stages band (amber), beyond-total band (red); "SHORT n m/s" line.

### Block 5 — harness
- [ ] Pad: stage-stack Δv = VAB Δv for the same craft.
- [ ] Orbit with a transfer node: amber band when node > active stage, red + SHORT when node > total; bands update
      during the burn and after staging. Record numbers here.
