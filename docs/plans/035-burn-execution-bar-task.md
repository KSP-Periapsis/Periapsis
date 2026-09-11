# 035-burn-execution-bar-task.md — Implementation task

Read `docs/plans/035-burn-execution-bar.md` for full context. **Implement 033 first** — this task
consumes its chained plan and its node-removal path.

Two sections of the plan matter most:

- **"Remaining Δv, tracked for real"** — the frame discipline. Convert the node's local-frame Δv to
  inertial **once at burn start**; do not re-derive it per tick against the moving orbital frame. That
  defect yields a bar that looks correct and stalls before reaching zero.
- **"The multi-stage limit, stated plainly"** — the estimate is scoped to the **active stage**. Do not
  attempt to walk future stages; the flight model has no per-stage structure to walk. Flag
  staging-required instead.

## Context files to read first

| File | Why |
|---|---|
| `sim/Resources/SimpleThruster.cs` | `SpecificImpulseSeconds`, `PropellantMassFlowKgPerSec`, `ThrustForceNewtons` (= `Isp·g₀·ṁ`), `StandardGravity` |
| `sim/Resources/ResourceInventory.cs` | `TotalMass`, `DryMass`, `Tanks`, `DrainablePropellantMass` |
| `sim/Resources/Staging.cs` | `ActivateStage(inventory, droppedDryMass)` — note the dropped mass is caller-supplied; the inventory does **not** know stage masses |
| `sim/Presentation/FlightStagingOverview.cs` | All the per-stage insight that exists: `RemainingStageBlockCount`, `CurrentStageFuelFraction` |
| `sim/Presentation/DemoFreePlaySession.cs:925-975` | Where `ManoeuvreNodeRemainingDeltaV` is computed — it is the planned magnitude, constant. **Fix it, don't work around it** |
| `sim/Presentation/DemoFreePlaySession.cs:2250-2265` | `ClampWarpRate`'s existing 10 s node approach stop |
| `sim/Physics/PoweredPhysics.cs` | Where thrust is applied — the per-tick applied Δv comes from here |
| `sim/Vessel/ManoeuvreNode.cs` | Components are in the orbital local frame **at burn epoch** |
| `sim/Orbit/OrbitalBasis.cs` | The conversion basis |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs:701-1010` | The manoeuvre readout the bar joins |

## Conventions

- **Unity scripts are C# 9.** No file-scoped namespaces, no `global using`, no raw strings, no `with`
  on structs. `sim/` and `data/` may use modern C#.
- `sim/` must contain **zero** `UnityEngine` references.
- XML docs on public members; `// ── Section ──` dividers in the large Unity scripts.

## Blocks

### Block 1 — `sim/Vessel/BurnEstimate.cs` (new)

A pure static helper, no state. Given a thruster, an inventory and a Δv magnitude:

- exhaust velocity `vₑ = Isp · g₀`
- burn duration `t = (m₀ / ṁ) · (1 − e^(−Δv / vₑ))`
- active-stage capacity `Δv_max = vₑ · ln(m₀ / (m₀ − m_propellant))`
- staging-required when `Δv > Δv_max`, in which case the duration is reported as a **lower bound**
  with the flag set — not extrapolated past the stage

Burn start is **centred on the node**: `t_start = t_node − t/2`. Countdown is `t_start − now`.

Guard degenerate inputs (zero flow, zero mass, non-finite Δv) without throwing into the HUD path.

### Block 2 — `sim/Vessel/BurnExecution.cs` (new)

Live remaining-Δv tracking.

- At burn start, convert the node's local-frame components to a single **inertial** vector, once.
- Each physics tick, subtract the **actually applied** thrust Δv (acceleration × dt) from it — not the
  commanded throttle, so flameout, throttle-down and staging stay honest.
- Expose the remaining magnitude and the original for the bar's fill ratio.
- Threshold test at **1 m/s on the vector magnitude**, not on any single component.

Do not re-derive the inertial target per tick. See the plan's frame section.

### Block 3 — Session wiring (`DemoFreePlaySession.cs`, `FlightHudSnapshot.cs`)

- Drive `BurnExecution` from the powered-flight tick.
- Remove the node when the threshold is crossed, using the **same removal path 033's context menu
  uses** so the chain re-anchors identically.
- A burn abandoned above the threshold keeps its reduced remaining Δv and stays in the plan. Removal
  happens only on crossing.
- **Correct `ManoeuvreNodeRemainingDeltaV`.** It currently means "planned magnitude" and never
  changes. Either make it the live value or rename it and add the live one — but do not leave a
  misleading field that a later HUD reads by mistake.
- Add to the snapshot: burn duration, countdown to burn start, live remaining Δv, staging-required.

### Block 4 — Sim tests

Per the plan's unit table. Three carry the weight:

- **Duration against a hand-computed figure.** Pick Isp, ṁ, m₀, Δv so the rocket equation yields a
  round number and assert *that number*. Do **not** write `Assert.Equal((m0/mdot)*(1-Math.Exp(...)), result)`
  — that restates the implementation and tests nothing. This project has shipped exactly that defect
  (see `how-to-implement-a-plan.md`).
- **Depletion reaches ~0.** Applying the full planned Δv as actual impulse must drive remaining to
  zero, not to a residue.
- **Frame fixed at burn start.** Over a burn spanning significant true anomaly, depletion is
  monotonic. Re-deriving the frame per tick makes it plateau — this is the test that catches it.

Also: small-Δv impulsive limit, stage capacity, staging flag, partial burn, threshold on the vector,
and the 033 integration check that removal re-anchors a following node.

Report the suite number. It was **1006 passing** before 033.

### Block 5 — Resync plugins

Run `unity/sync-plugins.ps1`. Blocks 1–4 touch `sim/`; Unity compiles against the plugin DLLs. Do it
before block 6 or block 6 fails with an unexplained `CS0103`.

### Block 6 — The bar (`FlightHud.cs`)

A compact horizontal bar with the existing manoeuvre readout. Visible only when a node is selected,
matching 033's Δv panel.

- **Before the burn** — countdown to burn start plus estimated duration.
- **During** — remaining Δv as a depleting fill against the original width.
- **Staging required** — a marker, with the duration shown as a lower bound.

### Block 7 — Project plan

Record 035 in `docs/00-project-plan.md` against §4.3. Include the denominator for any number quoted.

## Acceptance criteria

- [ ] Duration test asserts a hand-computed figure, not a restatement of the formula
- [ ] `ThrustForceNewtons == vₑ · ṁ` cross-check passes
- [ ] Small-Δv limit approaches `m₀·Δv/F`
- [ ] Stage capacity matches `vₑ·ln(m₀/m_dry)` on a hand-computed case
- [ ] Staging-required set exactly when Δv exceeds capacity; duration flagged a lower bound
- [ ] No attempt to walk future stages
- [ ] Burn start is centred (`t_node − t/2`), not at the node
- [ ] Inertial target converted once at burn start, never re-derived per tick
- [ ] Depletion driven by **actual** applied impulse, not commanded throttle
- [ ] Full planned Δv drives remaining to ~0; depletion monotonic across true anomaly
- [ ] Partial burn leaves the node in the plan with reduced Δv
- [ ] Threshold is 1 m/s on the vector magnitude
- [ ] Crossing the threshold removes the node via 033's removal path
- [ ] Removal re-anchors a following node; its stored UT and Δv unchanged
- [ ] `ManoeuvreNodeRemainingDeltaV` no longer misleading
- [ ] Full sim suite green, 0 failures — **report the number**
- [ ] `sim/` has zero `UnityEngine` references
- [ ] `unity/sync-plugins.ps1` run after the `sim/` changes
- [ ] Unity scripts compile as C# 9
- [ ] Bar shows countdown, duration, depleting fill, staging flag; hidden with no selection

## Stop before committing

Do not commit. Report what you did, what you verified and **how**.

**Do not report a test as passing unless you ran it.** Claimed verifications in this project have
turned out not to exist; a claim is something to check, not a result.

In-Editor and visual checks you cannot verify at all — list them as outstanding for a human.
