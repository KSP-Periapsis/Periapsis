# 012 — Surface Landing — Task

Read [`docs/plans/012-surface-landing.md`](012-surface-landing.md) first.

**Standing rules.** Zero `UnityEngine` in `sim/`. Stop before commit. `dotnet test Periapsis.sln`
after `sim/`; `unity/sync-plugins.ps1` before Play. Do not implement S6 Factor, landed-camera
up, wrecks, or the 16-bit KSC decal.

**Already on this branch (do not redo):** `SurfaceQuery.ContactRadius`, `BodyFixedFrame.FromInertial`,
`DemoFreePlaySession.TryGetPrimaryAltitudes`, overlay radar `alt` + `asl`, and their tests.
Build on those.

---

## Block 1 — Contact hold anywhere, not just the pad

**File:** `sim/Presentation/DemoFreePlaySession.cs`

### Build

- After each physics step, if `|r|` is below `ContactRadius` at the current body-fixed lat/lon
  (inertial position → `FromInertial` → `ToSpherical`), clamp onto that radius.
- Parked state is the pad's: `v = SurfaceVelocity`, attitude carried with spin, no Kepler
  handoff, `IsRestingOnPad` generalised to "landed on contact" (pad spawn remains a spawn flag).
- Do **not** clamp while throttle is open and the craft is still above contact (same lesson as
  the pad launch snap-back).

### Tests

- Drop from a few kilometres with near-surface-relative speed → parks at contact, `v = ω × r`.
- Same drop over negative elevation → parks at `R` (water), not the seabed.

### Accept

`dotnet test` green. A hop off the pad settles on the plateau; an ocean-bound drop stops at sea
level.

---

## Block 2 — Land vs crash

**File:** `sim/Presentation/DemoFreePlaySession.cs`

### Build

- Named surface-relative speed threshold. Below → Block 1 park. Above → crash: stop flying
  (no underground integrate, throttle ignored), expose a crashed flag for the overlay.
- Rails warp: if the Kepler step would go below contact, stop at contact and run the same test.
  Never `DropPhysicsToRails` a landed or crashed vessel.

### Tests

- Fast radial impact → crashed, position at contact, not on the far side of the body.
- Rails warp of a suborbital ellipse → intercepts contact.

### Accept

`dotnet test` green. Overlay can distinguish landed vs crashed.

---

## Block 3 — Overlay and mesh attach

**Files:** `unity/Assets/Periapsis/Scripts/DebugOverlay.cs`,
`unity/Assets/Periapsis/Scripts/PlaceholderRenderer.cs` (and `PartVesselRenderer` if it still
special-cases only pad-rest)

### Build

- Radar/`asl` already present. Add landed / crashed labels.
- Attach any landed primary vessel to the body mesh the way pad-rest already does, not only
  `IsRestingOnPad`.

### Accept

On the pad: `alt` ~ 25 m, `asl` ~ 140 m. After a hop: "landed". After a slam: "crashed". Craft
stays on the dirt as the planet turns.

---

## Order

Block 1 → Block 2 → Block 3.

## Manual (Editor)

1. Pad readout: `alt` is deck height, `asl` is above water.
2. Hop and land on the plateau.
3. Deorbit gently; park on land or water.
4. Deorbit steep; crash; no pass-through.
5. Launch to orbit still works.

## Context files

`sim/Presentation/DemoFreePlaySession.cs` (`StickToPad`, `TryGetPrimaryAltitudes`),
`sim/Bodies/SurfaceQuery.cs`, `sim/Frames/BodyFixedFrame.cs`,
`unity/Assets/Periapsis/Scripts/DebugOverlay.cs`,
`docs/plans/011-launch-pad-liftoff.md` (pad hold to reuse),
`docs/plans/007-surface-character-and-gravity.md` (walking collider is **not** the flight floor).
