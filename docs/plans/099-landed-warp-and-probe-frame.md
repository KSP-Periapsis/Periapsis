# 099-landed-warp-and-probe-frame.md — Landed craft stay put through time warp; facility spheres sit on the craft

**Status:** DONE (2026-10-09). The rails surface hold carries landed craft with the body; the facility probe places
spheres in its own frame; deck-height contacts keep the pad latch.
**Branch:** `099-warp-close-camera-drift`
**Fixes:** known-bugs "A landed craft warped with the camera close is left behind by the planet".

## Goal

Time warp with a craft standing anywhere on the ground (pad, terrain, a roof) leaves it exactly where it stands. The
facility collision spheres that the presentation sweeps against buildings sit on the craft at any time of day, so a
standing craft never "touches down" on the pad deck it is already standing on.

## Problem

Three defects, found in one chain (harness `WarpTrace`, `SunProbe`, `VesselCollisionProbe.LastSweepHitRecord`; all
plan 098/099 instruments):

1. **The rails surface hold does not carry the position (sim).** At warp rates that do not allow physics, a landed
   craft goes through `HoldOnSurface`: it re-stamps the physics state to the new UT keeping the **inertial**
   position, then `ApplySurfaceHold` → `PinToRadius` pins it along that stale direction. `CarryAttitude` turns the
   attitude; nothing turns the position. `PinToPad` recomputes the pad's own position, so only a craft on the pad
   latch survived. Measured: `ComSat Lx` dropped 200 m off the pad onto terrain, warp 50×: 69,673 m from the pad
   after 400 s (174.7 m/s, the equator's surface speed). At 1× it stays.
2. **The probe rotates sphere offsets with the inertial attitude (Unity).** `VesselCollisionProbe`'s sweep and support
   cast place each sphere at `referencePos + SimToUnity(attitude.Rotate(offset))` with `attitude =
   EffectiveAttitude` (inertial), while `referencePos` comes from `BodyFixedToWorld`. In surface/rover view the scene
   is body-fixed, so every sphere offset is swung about the spin axis by the body's rotation angle θ. In inertial view
   the offset also skips the parent transform that `BodyFixedDirectionToWorld` applies. `QueryContactSurfaces`
   (plan 069) already does it right (`Rz(-θ) * EffectiveAttitude`). The error grows with θ (time of day) and shows as
   a phantom sweep whenever θ jumps (warp). Live, after warping UT 19,147 → 21,753 (Δθ = 0.760 rad), the probe swept
   an engine sphere 2.011 m into `col_box_PadFXReceiver` (normal = the site's up) on a craft that had not moved; a
   2.7 m lever arm through 0.760 rad is a 2.0 m chord. A single warp of almost exactly one rotation period did not
   hit, which is why the trigger looked random.
3. **A deck-height facility touchdown clears the pad latch (sim).** That contact went through the facility-touchdown
   branch of `ConsumePendingFacilityContacts`, which sets `_standingOnPadDeck = false`. The receiver box's top is the
   deck plane itself, which the sim already holds the craft on. With the latch gone the craft was held by
   `PinToRadius`, and defect 1 left it behind: 488,748 m from the pad after a 2,800 s warp, tipped over on sea-level
   terrain.

## Solution

1. **Carry the parked state through the rails hold.** In `HoldOnSurface`, turn the parked position and velocity by the
   body's rotation from the physics state's own UT to the world UT (body-fixed position unchanged), before the surface
   hold runs. Every landed path (pad, terrain, roof, wheels) then starts from the right place.
2. **Probe frame.** In `VesselCollisionProbe`, every sphere offset is the body-fixed attitude
   (`Rz(-θ) · EffectiveAttitude`, as `QueryContactSurfaces` does) applied to the body-frame offset, then mapped with
   `BodyFixedDirectionToWorld`. The last-clear pose stores the body-fixed attitude, so a θ jump is no sweep. The same
   in `QuerySupportSurface`.
3. **Deck contacts do not unlatch.** A facility touchdown whose surface radius is within
   `PadDeckFacilityToleranceMetres` (0.5 m) of the deck radius, while the craft is latched on the pad deck and over its
   footprint, keeps the latch and is not recorded as a facility surface.
4. **Diagnostics stay:** `PadLatchClearReason` (with a short named reason per site instead of a line number),
   `VesselCollisionProbe.LastSweepHitRecord`, `PeriapsisHarness.WarpTrace`.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Rails hold carries position; deck-contact rule; latch reason names |
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | Modify | Sphere offsets in the probe's frame |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `WarpTrace` (added during investigation) |
| `tests/Periapsis.Sim.Tests/LandedWarp099Tests.cs` | New | Rails hold and deck-contact tests |

## Verification

- Unit: a craft landed on terrain (not the pad) on a spinning body, warp 50× for 2,000 s: body-fixed position change
  < 0.01 m (fails before fix 1). On the pad latch, a reported facility touchdown at deck height keeps
  `IsRestingOnPad`; one 3 m above the deck clears it (a roof).
- Live: the recipe that failed (`WarpTrace(19100, 50)`, `SunProbe(15)`, `WarpTrace(2600, 50)`, then live frames):
  latch never cleared, no sweep hit. `DropTest` 200 m off the pad then `WarpTrace(400, 50)`: distance moved < 0.1 m.
  A roof landing at θ far from 0 still lands on the roof (`PlaceOverFacility`).

## Outcome

- Tests (`LandedWarp099Tests`, spinning body): terrain-landed craft at 50x, body-fixed drift 344,164 m unfixed →
  0.0000 m; pad latch unchanged (0.0000 m); deck-height facility touchdown cleared the latch unfixed, keeps it now;
  touchdown 3 m above the deck still clears it. `dotnet test`: Data 698/698, Sim 1800/1800.
- Live (`ComSat Lx`):
  - the failing recipe (`WarpTrace(19100)`, `SunProbe(15)`, `WarpTrace(2600)`, live frames): no sweep hit, latch never
    cleared (before: `col_box_PadFXReceiver` swept 2.011 m, latch cleared, craft left 488,748 m behind);
  - dropped 200 m off the pad, `WarpTrace(400, 50)`: 200.00 m from the pad throughout (before: 69,673 m);
  - at UT 30,187 (θ ≈ 2.5 rad) `PlaceOverFacility("VehicleAssemblyBuilding", 20)`: resting on the roof
    (`col_model_vab_exterior_main_v30`), 3.59 m above it, which is the box clearance.
- Defect 2 means facility collisions were wrong by the body's rotation angle at most times of day since the probe was
  written (plan 042b); its earlier verifications ran near UT 0. Entries that involve facility or hull contacts are worth
  re-testing (known-bugs "Craft resting on its hull plus one wheel explodes", noted there).
