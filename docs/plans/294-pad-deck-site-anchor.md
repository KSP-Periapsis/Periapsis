# 294 - Pad deck gap and the Unity site anchor
**Status:** DONE (2026-10-16). The Unity anchor change awaits a Unity run of `PeriapsisHarness.SiteFrameAgreement()` (orchestrator follow-up).

Two loose ends from plans 262, 263 and 287: (a) a craft on the pad rests 0.12 m above the drawn deck in both heads, so the Godot `site`
scenario exited 1; (b) Unity's space-centre anchor is 0.029 degrees off true east (0.51 m at the far buildings), so the plan 262
agreement check failed. Branch `294-pad-deck-site-anchor`.

## (a) The pad deck gap

**What the data says.** All numbers are tier 3, the tier the site builds, measured in the Godot harness and in the collision world
(`tests/Periapsis.Sim.Tests/PadDeck294Tests.cs`), heights relative to the pad's spawn marker:

| Surface under the craft's axis | Height | Solid for a craft? |
|---|---|---|
| `PadFXReceiver` box | -0.0244 m | no: a trigger volume (docs/14 §7.19.8) |
| drawn deck `obj_pad` | -0.1208 m | no collider of its own |
| `model_launchpad_ground_collider` | -4.9000 m (the apron) | yes, ground |

The install authors the marker as the place a craft is put, and the deck plate under it is 0.1208 m lower. The craft does not stand on
the plate. Its engines hang through the grate (lowest rendered vertex 2.09 m under the deck) and it is held by its launch clamps, whose
trusses are stretched (plan 264) until the feet reach the trench floor: with the craft at the marker the three feet read 0.0055 m,
0.0056 m and 0.0056 m above the first drawn surface under them (`pad-idle`). So the marker height is the
height the craft really stands at, to 6 mm, and the 0.12 m is the install's own deck-to-marker distance, not a sim or head error.

**Cause.** Two things were wrong, neither in the rest height:

1. The `site` check compared the rest point to the deck plate directly under the craft's axis and demanded under 0.1 m. That plate is
   not what carries the craft.
2. A real latent defect found while tracing it: `FacilityCollisionWorldBuilder` built the trigger box `PadFXReceiver` as a solid
   plane 0.024 m under the marker. Unity's builder sets `isTrigger` on the same box, so Unity's craft passes through it and the shared
   world did not. Nothing stood on it only because the pad hold is a sim plane, but any cast or probe near the pad saw a phantom floor.

**Fix.** The shared builder gives trigger boxes and capsules no shape (still counted as authored, so the per-facility counts that
match Unity's log are unchanged: LaunchPad 77). The sim names the install fact (`DemoFreePlaySession.PadMarkerAboveDeckMetres`,
0.1208) and the Godot `site` pad check holds the rest point to that distance over the deck within 5 mm; the runway check is the lowest
vertex against the surface, 0.1 m, as before. The clamp-foot check in `pad-idle` is the check that the craft stands where it should.

Not changed: the rest rule (`PadRestClearanceMetres`, lowest part box, clamps left out). No data places the craft anywhere else.

## (b) Unity's anchor

`DemoFreePlayHost.PlaceKscAnchor` took the site heading from an arbitrary mesh axis (cross of up and mesh right) and a +90 degree yaw
(`SiteHeadingCorrectionDegrees`, plan 059). At the pad latitude that is 0.0288 degrees off east. It now builds the anchor rotation
from `SpaceCentreSiteFrame` (geodetic east, up, north at the pad): `LookRotation(forward = swapped north, up = swapped up)`. The
Z-up to Y-up swap mirrors, so the cross product Unity takes for the right axis is exactly the swapped east
(`SpaceCentreSiteFrameTests.SwappedAxes_GiveTheUnityAnchorBasis_WithoutAYawCorrection`, 1e-12). The yaw constant is gone. The
frame's east is the same vector Godot uses, so the two heads agree by construction.

## Acceptance

- Godot `site` pad exits 0 (gap 0.1208 m against 0.1208 +- 0.005); runway 0.0287 m under the surface (limit 0.1) exits 0.
- `pad-idle`, `launch`, `hub` unchanged or explained (Outcome).
- Unity compiles offline (C# 9) with 0 errors; Unity `SiteFrameAgreement()` is the check to run in the Editor (below).
- Known-bugs entries for both items removed.

## Outcome

Built and measured 2026-10-16.

- **Pad deck:** gap 0.1208 m = the expected 0.1208 m (limit +-0.005): `site` pad exits 0. Clamp feet 0.0055, 0.0056 and 0.0056 m above the
  surface (`pad-idle`, limit 0.1). Collision column under the marker: ground only, at -4.9000 m, at 7 sample points within 5 m; the
  trigger no longer appears.
- **Runway:** lowest vertex 0.0287 m under the End09 surface (limit 0.1), exit 0, unchanged by this plan.
- **Unchanged:** `pad-idle` altitude 13.7079 m start and end; `launch` 30 s altitude 3895.4963 m, 264.8435 m/s. That is 2 mm and 0.0004
  m/s from plan 263's 3895.4942, and the same without this plan's collision change (run with the builder reverted: 3895.4963), so
  it is earlier drift, not this change. `hub` passes (19 of 19 facilities).
- **Unity agreement, not re-measured:** the Unity Editor on this machine is open on the main checkout, not this worktree, so the
  anchor change could not be run live. The earlier numbers (axes 0.0288 and 0.0280 degrees, origin up to 0.51 m at Administration)
  were from the old build. With the shared frame the axes agree analytically; run `PeriapsisHarness.SiteFrameAgreement()` with the
  Kerbal X on the pad after merging (expect origin <= 0.05 m, axes <= 0.1 degrees; the remaining origin error is float32 position
  quantisation at the site's 600 km radius).
