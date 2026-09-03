# 023e — Task: Hohmann transfer to another body

Read `docs/plans/023e-body-hohmann-planner.md` and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Run `unity/sync-plugins.ps1` after `sim/` changes.

## Context files to read first

| File | Why |
|------|-----|
| `sim/Vessel/HohmannPlanner.cs` | Radius API to extend, not replace |
| `sim/Orbit/HohmannTransfer.cs` | Δv and transfer time |
| `sim/Orbit/HohmannPhase.cs` | Wait until intercept phase |
| `sim/Orbit/RelativePhase.cs` | Coplanar check |
| `sim/Bodies/BodyRecord.cs` | `ParentId`, `Ephemeris` |
| `sim/Vessel/ManoeuvrePlan.cs` | Where nodes go (023d) |
| `docs/06-terminology.md` §3 | Role names for HUD |

## Block 1 — PlanToBody

**File:** `sim/Vessel/HohmannPlanner.cs` (modify),
`sim/Orbit/HohmannPhase.cs` (modify — one optional parameter)

**Read the plan’s “Tolerances” section before writing a line of this.** The existing
`CircularEccentricityTolerance` / `HohmannCircularTolerance` /
`DefaultCoplanarToleranceRadians` are all **1e-6** and gating on them would make this
part’s own acceptance case refuse every time. Add two *piloting* constants on
`HohmannPlanner` — `PilotedEccentricityTolerance = 0.02` and
`PilotedCoplanarToleranceRadians` = 5° in radians — each with a comment saying why it is
separate from the 1e-6 one.

- `HohmannPhase.TimeToHohmannPhase`: add a trailing
  `double eccentricityTolerance = HohmannCircularTolerance` parameter to **both**
  overloads, used in place of the hardcoded constant in the guard. Nothing else in that
  file changes; every existing caller and test is unchanged by construction.
- New method: chaser + catalogue + target id → two nodes + transfer result + wait, or a
  structured failure reason (do not throw for “player picked a bad body”).
- **Pre-check every gate** — target exists, has an ephemeris, shares the chaser’s dominant
  body as parent, both `e` within `PilotedEccentricityTolerance`, mutual inclination within
  `PilotedCoplanarToleranceRadians` — *before* calling anything that can throw. An
  exception escaping `PlanToBody` on player input is a bug.
- Do **not** delegate to `Plan(radius)` (its 1e-6 guard throws). Call
  `HohmannTransfer.Plan(mu, r1, r2)` directly and build the two nodes here.
- Coplanar check: `RelativePhase.EnsureCoplanar` is `internal` in the same assembly — call
  it with the piloted tolerance, no visibility change.
- Keep `Plan(radius)` behaviour byte-for-byte.

**Acceptance:** `HohmannPlannerBodyTests` — success fixture; different-parent refuse;
`e` = 0.05 refuse; **`e` = 0.01 succeeds** (the regression test for the original defect);
over-inclined refuse; a test asserting
`PilotedEccentricityTolerance > HohmannCircularTolerance` so nobody collapses the two.

## Block 2 — Session

**File:** `DemoFreePlaySession.cs`

- List eligible target body ids (same parent as primary’s dominant body, has ephemeris,
  not the dominant body itself). Read twice, that rule is: **in a planet’s SOI → that
  planet’s moons; in the star’s SOI → the other planets.** Nothing else, ever — no other
  SOIs, no grandparents, not the body being orbited.
- `PlanHohmannTo` writes both nodes into the 023d plan, selects the first.

**Acceptance:** session test on a synthetic two-body catalogue.

`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 3 — HUD

**File:** `FlightHud.cs`

- **A dropdown** (`TMP_Dropdown`, built at runtime like the rest of the HUD), holding only
  the bodies from Block 2’s eligible list — moons of the body you orbit, or the other
  planets when in the star’s SOI. Empty list → disable the control with a short reason,
  never a stale list. There is no runtime-dropdown precedent in the project; if the
  template is fiddly to construct, a short vertical button list is an acceptable
  substitute — the scoping is the requirement, not the widget.
- Show eligible bodies by **role name** (`06` §3). If a body has no role mapping, show a
  generic “body {id}”, never a mark as prose. Data literals may appear only as quoted
  debug, not on the player HUD.
- Plan button; show wait, total Δv, or the refusal string.
- One honest caveat line next to the result: “coplanar approximation, circular at SMA —
  trim the node”. Do not present the plan as an exact intercept.
- Do not execute the burns here; 023d owns execute.

**Acceptance:** Play mode, circular parking orbit, plan to the major moon, ghost appears.

## Implementation notes

- Headless radius flag stays. An extra body-id flag is optional.
- Do not claim SOI capture.
- Coplanar approximation: document **both** piloted tolerances next to the method,
  including the ~2% Δv error that e = 0.02 admits and why editable nodes make it
  acceptable.
- Do not widen the piloted tolerances to make a test pass.

## Done when

- [ ] Tests green, plugins synced
- [ ] Radius Hohmann tests still pass, and existing `HohmannPhase` tests are untouched
- [ ] An `e` = 0.01 parking orbit plans successfully
- [ ] Dropdown lists only sibling moons / only other planets
- [ ] Umbrella unchanged-flight check
- [ ] Stop before commit
