# 023b — Task: Stability assist hold targets

Read `docs/plans/023b-stability-hold-modes.md` (revised 2026-09-03 — the version in your working
tree is the current one; earlier premises it lists as superseded are *not* to be implemented) and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** After any `sim/` change run `unity/sync-plugins.ps1` — the new enum is
invisible to every Unity script until you do, and the failure mode is a confusing `CS0103`.

## Context files to read first

| File | Why |
|------|-----|
| `sim/Physics/FlightControls.cs` | The `holdAttitude` parameter of `ControlTorque` and the attitude-hold block that consumes it; `LookRotation`. **Do not call `Integrate` on the live path** |
| `sim/Presentation/NavReference.cs` | `Compute` returns every marker vector you need; `IsDegenerate` is the predicate to expose |
| `sim/Presentation/DemoFreePlaySession.cs` | `StepPowered`'s "Maintain what assist is holding" block; `TryGetPrimaryRelativeState`; `BuildFlightHudSnapshot` |
| `sim/Presentation/FlightHudSnapshot.cs` | Init-only properties — additive, unlike `NavReferenceFrame` |
| `tests/Periapsis.Sim.Tests/ControlAuthorityTests.cs` | 026's properties and the fixture style. Read the comment block at "control authority saturation (plan 026)" before writing any test |
| `unity/Assets/Periapsis/Scripts/VesselEditor/SymmetryToolbar.cs` | The button-strip pattern to copy: code-built, `IdleTint`/`OnTint`, `SetHighlight`, refresh on change |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | `EnsureBuilt` panel layout; canvas already has a `GraphicRaycaster` |
| `unity/Assets/Periapsis/Scripts/Navball.cs` | The `viewportRect` size note only — it fixes where the ball actually sits, which is what the panel is placed against. Markers and the ball's orientation are 023f's; do not touch them here |
| `docs/09-simulation-core.md` §1.4 | The attitude-hold narrative your doc change extends |

## Block 1 — Enum, resolver, degeneracy predicate

**Files:** `sim/Physics/StabilityHoldMode.cs` (new), `sim/Physics/StabilityHold.cs` (new),
`sim/Presentation/NavReference.cs` (modify)

- Enum values, in this order: `Current`, `Prograde`, `Retrograde`, `Normal`, `AntiNormal`,
  `RadialOut`, `RadialIn`, `Target`, `AntiTarget`, `Manoeuvre`. The last three are reserved for
  023c/023d — document them as such on the enum.
- `StabilityHold` is **one pure function** and no state: mode + `NavReferenceFrame` + "is the
  orbital basis defined" + the vessel's current orientation → a hold quaternion, or a decline. Use
  the try-pattern already idiomatic in this codebase (`NavReference`'s neighbours,
  `DemoFreePlaySession.TryGetPrimaryRelativeState`).
- It must decline for `Current`, for all three reserved modes, for the four orbital modes when the
  orbital basis is undefined, and for prograde/retrograde when speed-frame velocity is near zero.
  Do not make it return "hold the current attitude" — declining is what lets the session keep
  today's bookkeeping bit-identical on the default mode.
- Build the quaternion with `FlightControls.LookRotation`, using the forward/up-hint table in the
  plan verbatim. Do not invent a different hint; the table records which pairs are exactly
  orthogonal and which rely on `LookRotation` orthonormalising.
- **Degenerate up hint** (plan, "Two degenerate cases"): when the hint is within a small angle of
  the desired forward — vertical ascent, where surface prograde is parallel to radial out — the
  cross product collapses and `LookRotation`'s internal fallback would command an arbitrary roll.
  Substitute the vessel's **current up** in that case, so the hold commands pitch and yaw only.
  This is why the function needs the current orientation. Do not rely on `LookRotation`'s own
  fallback hint; it is not the right answer here.
- In `NavReference`: **speed-frame prograde.** Add an *optional* body-rotation-period parameter to
  `Compute`. In the surface branch, subtract `BodyFixedFrame.SurfaceVelocity` from the relative
  velocity before deriving prograde/retrograde — the same call `BuildFlightHudSnapshot` already
  makes for its surface-speed readout. The orbit/docking branch is unchanged, and so is every
  behaviour when the parameter is omitted, which is what keeps the existing `NavReferenceTests`
  compiling and asserting what they assert today. Normal and radial stay on the orbital basis in
  both branches. This is a correction to 023a's marker — record it in place in the method's own
  doc comment, with the reason (see the plan's "Prograde follows the speed frame").
- In `NavReference`: promote the existing private `IsDegenerate` to a public predicate (name it for
  what a caller wants to know, e.g. whether the orbital basis is defined, and keep the sense
  obvious at the call site). Reuse it internally rather than duplicating the epsilon check. **Do
  not add a member to `NavReferenceFrame`** — it is a positional record and the plan explains why.
- No Unity types anywhere in this block.

**Acceptance:** covered by Block 3. Compiles with no new warnings.

## Block 2 — Session and snapshot

**Files:** `sim/Presentation/DemoFreePlaySession.cs`, `sim/Presentation/FlightHudSnapshot.cs`

- A `StabilityHoldMode` property, default `Current`. **Its setter clears the stored hold
  attitude** (`_holdAttitude`) — that one rule gives both "switching to Current stores the attitude
  right now" and "switching away leaves nothing stale".
- In `StepPowered`, replace the "Maintain what assist is holding" block with the three rules from
  the plan's "Session wiring": assist off → no hold; resolver declines → today's behaviour
  unchanged, including follow-while-steering; resolver produces a quaternion → recompute it from
  *this step's* frame and do **not** apply follow-while-steering.
- Build the frame for the resolver from the same relative state the snapshot uses
  (`TryGetPrimaryRelativeState`), through `NavReference.Compute` with the **same view mode and the
  same rotation period** the snapshot passes, so the hold and the navball cannot disagree about the
  frame. Pass the dynamics attitude, not the kinematic one. Do not build a second prograde anywhere.
- Add nothing to the per-axis stick handling: `ControlTorque` already gives a commanded axis to the
  player. Do not drop the mode on stick input.
- Snapshot gains the active mode and a bool for whether a directional hold is available this frame
  (so the UI can grey the six directional buttons on the pad). Populate both in
  `BuildFlightHudSnapshot`.
- Do not call `FlightControls.Integrate`. Do not change `AttitudeHoldTimeConstantSeconds`,
  `DefaultResponseTimeSeconds`, or `AttitudeHoldCivilityCeilingRadPerSec` — the feel pass is a
  separate plan and touching a constant here corrupts its before/after.

**Acceptance:** `DemoFreePlayRotationTests`, `DemoFreePlaySessionFlightTests`,
`FlightHudSnapshotTests` and `ControlAuthorityTests` all still green with no edits to their
assertions.

## Block 3 — Tests

**Files:** `tests/Periapsis.Sim.Tests/StabilityHoldTests.cs` (new),
`tests/Periapsis.Sim.Tests/ControlAuthorityTests.cs` (modify)

Both Verification tables in the plan are the checklist — write every row. Two rules on *how*,
which are the reason 026's defect survived review once already:

- **Assert against something known independently of the code under test.** A test that recomputes
  the controller's own expression and compares it to itself tests nothing. Use the fixture's
  declared per-axis capacity, a `NavReference` vector, a ratio between two runs, or a sign.
- **Do not weaken an assertion to make it pass.** If a property fails, the finding is the failure;
  report it rather than retuning the threshold.

New-file tests: every mode/resolver row, including the four speed-frame rows and the vertical-ascent
no-roll row. Reach the marker vectors through `NavReference.Compute` rather than hand-writing
expected directions — except the surface-prograde rows, which must build the surface-relative
velocity from the body's rotation period themselves, since `Compute` is the thing under test there.

`NavReferenceTests` keeps every assertion it has. If one of them fails, the speed-frame change has
leaked into the orbit branch or into the no-rotation-period default — that is a defect in Block 1,
not a test to update.

`ControlAuthorityTests` additions: the four capacity-resolution rows, appended in the existing 026
region beside the properties they extend, with a fixture that has **deliberately unequal**
pitch/yaw/roll capacity. The leak test is the important one — a craft with strong roll and weak
pitch must command the same torque on a pure-pitch error as a craft with the same weak pitch and
*zero* roll.

Run `dotnet test Periapsis.sln` and report the full pass/fail count with its denominator, not just
"green".

## Block 4 — Selector panel

**File:** `unity/Assets/Periapsis/Scripts/FlightHud.cs`

**023f must be merged before this block.** It fixes the ball's orientation and the markers; if the
markers still ignore the craft's rotation, stop and say so rather than working around it.

- A button column left of the navball, built in `FlightHud`'s existing canvas in the same code-built
  style as the rest of `EnsureBuilt`. Copy `SymmetryToolbar`'s tint/highlight pattern; do not add a
  new canvas, `GraphicRaycaster`, or `EventSystem`, and do not build a click-arbitration layer.
- Seven live buttons (current + the six directional) and three visibly inert ones for the reserved
  modes. Clicking sets `Session.StabilityHoldMode`; clicking must **not** toggle `T`.
- Highlight the active mode. With assist off, dim the column but keep the armed mode highlighted.
  Grey the six directional buttons when the snapshot says no directional hold is available.
- Placement: derive it from `Navball.viewportRect` and its size note (ball diameter is
  `0.74 × viewportRect.height` of screen height) and from `FlightHud`'s 80 px stage stack — the
  column goes between them. Check it at 16:9 and 4:3; both edges are aspect-dependent.
- UI strings: "assist", "hold prograde", "hold retrograde", "hold normal", "hold anti-normal",
  "hold radial out", "hold radial in". No original-game mode names (`docs/06`).
- Do not touch `Navball.cs`. Markers, symbols, the ball's orientation and the
  `showDirectionMarkers` flag all belong to 023f.
- Do not hand-edit `.unity` files. If the panel needs anything from `SceneBuilder`, note it in your
  report instead of editing scenes.

**Acceptance:** the in-Editor table in the plan. You cannot run it — leave those rows unchecked and
say so; the user runs them. Do not report a visual check as verified.

## Block 5 — Docs

**Files:** `docs/09-simulation-core.md`, `docs/plans/023-flight-hud-and-orbital-ops.md`

- `09` §1.4, beside the attitude-hold block: the mode list, the forward/up-hint table, the
  speed-frame rule for prograde/retrograde *with* the liftoff reasoning for why orbital prograde is
  the wrong answer there, and both degenerate declines. Match the section's existing voice — it
  records decisions and the reasons earlier reasoning failed; it is not a changelog. The
  023a marker correction belongs here too, wherever `09` describes the navball frame.
- 023 umbrella: update the 023b row in the Parts table and the 2026-09-03 update paragraph to say
  what actually shipped. Leave `docs/00-project-plan.md` alone — the umbrella says not until the
  family ships.

## Implementation notes

- `T`'s binding stays in `DemoFreePlayHost`. Do not add a second toggle or a key for any mode.
- Wheels → gimbal → RCS blending is unchanged, and RCS still only helps when `R` is on.
- Frames are where this project's defects live. The hold quaternion is world-frame; the navball
  markers the panel points at are drawn frame-local. Keep the conversion in the one place that
  already does it and do not add a second.
- Report numbers with denominators. If a delegated figure disagrees with what you measure, the
  measurement wins and the disagreement goes in the report.

## Done when

- [ ] Blocks 1–5 complete
- [ ] `dotnet test Periapsis.sln` green, count and denominator reported
- [ ] The four capacity-resolution tests exist and pass against unequal per-axis capacity
- [ ] Surface prograde differs from orbital prograde at liftoff speed and converges in orbit, tested
- [ ] Vertical-ascent hold commands no roll change, tested
- [ ] `NavReferenceTests` passes with **no assertion edited**
- [ ] `unity/sync-plugins.ps1` run after the `sim/` changes
- [ ] `AttitudeHoldTimeConstantSeconds` and the two response-time constants untouched
- [ ] Assist-off tumble still possible; 023 umbrella unchanged-flight check listed as user-run
- [ ] In-Editor rows reported as not-run, not as verified
- [ ] Stop before commit
