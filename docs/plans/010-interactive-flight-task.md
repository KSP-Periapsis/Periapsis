# 010 — Interactive Flight — Task

Read [`docs/plans/010-interactive-flight.md`](010-interactive-flight.md) first. This is the
manifest: what to build, in which section, what each section depends on.

**Standing rules.** Zero `UnityEngine` in `sim/`. New Input System only. No `Flight/` folder,
no second globe, no `Rigidbody`. Stop before commit. `dotnet test Periapsis.sln` after every
sim section; `unity/sync-plugins.ps1` before Play mode.

Flight keys match the original game’s **default** bindings (functional layout only — not a
mark, not a copied UI). `W` = pitch down, `S` = pitch up. `G` stays Surface. Do not assume
`timeScale = 15120`. Do not assume the craft is 1:1 metres — that was a test load.

---

## S1 — Sim burn

**Depends on:** nothing. **Independent of:** all Unity sections.

### Build

- `sim/Physics/FlightControls.cs` — throttle `[0,1]`, `Quat` attitude, rates, stage pulse;
  integrate with existing `Quat`.
- `AdvancePowered`: throttle fraction; keep `bool firing` as `firing ? 1 : 0`.
- Optional per-step thrust direction on `SimpleThruster` / `PoweredPhysics`.
- `World`: replace inventory on a vessel.
- `DemoFreePlaySession`: parse `demo.engine` (fallback `CreateFallbackThruster`); default
  `Step` = rails only; `SetControls` + powered path writes rails snapshot + inventory back.
- `CaptureFrame`: optional attitude axes.

### Tests

`FlightControlsTests`, `DemoFreePlaySessionFlightTests`. 90° pitch; default `Step` rails-only;
throttle 1 raises SMA and drains; 0.5 drains less than 1.

### Accept

`dotnet test` green. Headless still builds. No Unity types in `sim/`.

---

## S2 — Time = 1, physics warp ≤ 5

**Depends on:** nothing for the default. Warp-while-burning wants S1. **Independent of:** S4–S6.

### Build

- `SceneBuilder.BuildFreePlayScene`: `timeScale = 1` (remove 15120).
- Host: warp in `{1,2,3,4,5}` only. Rest state is 1.

### Accept

Play mode idles at 1×. Cannot select a physics warp above 5. 15120 not in scene setup.

---

## S3 — Tab cycles bodies and crafts; no burn without focus

**Depends on:** S1 only for the burn gate. Cycle itself is independent. **Independent of:** S4–S6.

### Build

- One focus list: all bodies, then all crafts. `Tab` / `Shift+Tab` walk the full list
  (original map-focus keys). `[` / `]` walk crafts only (original vessel-switch keys).
  `Backspace` clears focus.
- Camera origin = focused body or focused craft. On **none**, keep the last *body* origin
  (not the vessel).
- Host: ignore throttle / stage / attitude unless focus is a craft.

### Accept

Tab walks bodies then crafts. Clear focus. Shift does nothing until a craft is focused.

---

## S4 — Craft on DisplayScale

**Depends on:** nothing. **Independent of:** S1–S3.

### Build

- `PartVesselRenderer`, `PlaceholderRenderer`: pose and scale via `DisplayScale.SimToDisplay`
  (Factor + Y↔Z). Delete the unscaled-metre leftover.

### Accept

No house-next-to-marble. Craft at `2 × Factor` display metres.

---

## S5 — Craft exaggeration

**Depends on:** S4. **Independent of:** S1–S3, S6.

### Build

- Vessel screen-size floor, same *shape* as `ComputeExaggeratedRadius` (plan 003). Focused
  craft larger floor than passives. Cull all crafts at System / full-system zoom.
- Prefer a small pure function so it can be tested without Unity.

### Accept

Focused craft findable next to a planet at mid zoom. Passives smaller. Full-system view:
crafts gone, bodies remain.

---

## S6 — Close-up Factor

**Depends on:** S4. **Recommended after:** S5. **Independent of:** S1–S3.

### Build

- Zoom stored as float64 **sim metres** from the focused object.
- When focus is a craft and zoom is in the near-vessel band: `Factor = clamp(budget/span,
  1e-6, 1)`, cull bodies outside the local span, sun = existing directional light.
- Otherwise Factor = `1e-6` and today’s body set.
- Same camera. If near craft and far planet z-fight: two passes on that camera, not a
  second scene. Do not mention or require “reversed-Z” as a user-facing step.

### Accept

Zoom in on a focused craft: readable mesh, planet in proportion, no other planets. Zoom
out: Factor back to `1e-6`, system returns.

---

## S7 — Keys and overlay

**Depends on:** S1, S3; overlay uses S2. **Independent of:** S4–S6 for a first burn
(orbit line still moves). Readable flying wants S6.

### Build

Bind the S7 table in the plan (original default flight keys). Pitch: `W` down, `S` up.
`Z` full throttle, `X` cut, Shift/Ctrl ramp, Space stage, `.` `,` `/` warp, Tab and
`[` `]` focus, Backspace clear. Strip old debug camera binds (WASD-look, Q/E-zoom).
Leave `G` as Surface. Overlay: UT, throttle, warp, altitude, speed, rails/physics,
stage, fuel.

### Accept

Focused burn changes the orbit. Unfocused: no burn. Overlay live.

---

## S9 — Craft orbit line

**Depends on:** nothing for thickness (S9a). Live burns / hyperbola / SOI snap want S1
(S9b). **Independent of:** S4–S8 for S9a.

### Build

- `OrbitLineRenderer`: stop scaling world width with `cameraDistance / 100`. Pick a
  world width from camera distance so the line is ~1–2 *pixels* (Inspector), capped
  so zoom-out cannot fatten it. Body lines the same treatment if they share the
  formula.
- `SampleOrbit`: do **not** walk a full `Period` (throws on `a ≤ 0`, and is wasted
  work past SOI). Sample **forward from the current anomaly** only, ellipses and
  hyperbolas. `loop` only if the walk never hits SOI and the orbit is bound.
- Each sample: still in the current dominant SOI? If not, that is crossing #1.
  You may start **one** new-body Keplerian from the crossing state. If a later
  sample would leave *that* SOI (crossing #2), **break** — do not compute the
  next patch. Hard cap on sample count; abort the loop on stop. This is every
  frame; keep it one pass.
- Cache parent-relative sample points for planets (once) **and** crafts.
  Each frame only `DisplayScale` the cached polyline. **Rebuild a craft
  line only when it burns** (throttle > 0 or Δv — elements changing) **or
  its `DominantBodyId` changes**. Coasting: do not call `StateFromElements`
  again. If the visible stroke is “from the craft to SOI,” slide the start
  index along the cached points; do not re-Kepler. Drop leftover lines when
  the body changes.

### Accept

System view: thin stroke, not a ribbon. Bound burn → new ellipse next frame.
Escape → open hyperbola, no exception. Path that leaves SOI → line ends at
that boundary (at most one change drawn). A fly-by that would exit the next
SOI too is cut there, not chained. No full-period sample when the clip hits
early.

---

## S8 — Lift off (optional last)

**Depends on:** S1, S3, S7. **Wants:** S4–S6 to see it.

### Build

Session spawn path for standstill / pad (`CraftSpawn.ToSurface` already exists). Radial-out
while firing (Headless already does this). No landing, no collider.

### Accept

From v ≈ 0, burn up, altitude climbs.

---

## Order to implement

S1 ∥ S2(default) ∥ S4 ∥ S9a → S3, S5 → S6 → S7 → S9b → S8.

Do not mix S6 and S7 in one unreviewed dump.

## Context files

`DemoFreePlaySession.cs`, `FlightSession.cs`, `SimpleThruster.cs`, `DemoEngineModule.cs`,
`World.cs`, `DisplayScale.cs`, `SolarSystemCamera.cs`, `BodyRenderer.cs` (`ComputeExaggeratedRadius`),
`PartVesselRenderer.cs`, `SceneBuilder.cs`, `PresentationAdapterTests.cs`,
`docs/plans/001-linear-compression.md`, `003-zoom-lod-size-exaggeration.md`.
