# Plan 544: the gear keeps carrying the craft when its body brushes a building

Owner report, 2026-10-23: a small rover (three simple legs or gear, a tiny jet engine) driving around the space centre brushed a building with the side of its fuselage, very gently. The gear then went through the ground and the craft tipped over. After tipping it rested on the side of its fuselage, and that contact looked right, so the hull's ground contact (plan 541) works and it was the gear's support that was lost.

## Diagnosis

The probe's support cast (`FacilityContactProbe.QuerySupportSurface`, plan 044) goes straight down from the lowest collision sphere, which is a body sphere (wheels and legs are not spheres, plan 068). Near a building it can find a facility surface that is not ground and that no wheel ray saw: a footing, a ledge, a step beside or under the fuselage. The session records its radius as the resting surface (`_restingSurfaceRadiusMetres`). `TryApplyGroundContact` then reads any resting surface more than `RoofAboveGroundMetres` (0.5 m) above the terrain as "the craft rests on a roof" and returns to the legacy rigid hold ("on a roof", plan 068 Risk 7) unless a wheel stands on a reported roof plane or a hull point stands on a roof hit. The wheels were standing on the terrain, so neither exception held: the wheel and leg solve was skipped for as long as the report lasted, the rigid hold took the craft down to its hull, and the legs, which are not in the hull, ended up under the ground. Tipping onto the fuselage followed.

Reproduced in `GearBuildingContact544Tests.A_support_report_of_a_surface_the_wheels_do_not_stand_on_does_not_take_the_wheels_off_the_ground`: a wheeled rover rests on the bare terrain, the probe reports a support surface 0.8 m above it, and the decision is `legacy hold: on a roof`, the craft 0.157 m off its rest height (before the fix). A gentle drive into a tall wall, a skewed wall, a pillar, a plinth and a footing under the body, with the real probe attached, all hold their height with and without the fix; the wall contact itself (sphere sweep, `tangentialOnly` correction for a drivable craft) is not the cause. Plan 541's hull points do not change this: the early-out reads the support report, not the hull.

## Change

`DemoFreePlaySession.WheelsCarryTheCraft`: the last step's decision was the contact path and it had a loaded element. While it holds, the "on a roof" early-out does not apply. A craft that lands on a roof by its body alone (no loaded wheel) is unchanged: the rigid rest still takes it, and a wheel that stands on a roof is still the plan 115 path.

## Outcome

Seven new tests in `GearBuildingContact544Tests` (the direct report case, five gentle drives into building shapes with the real probe, and a roof-by-body-alone check that the rigid rest still takes a craft no wheel carries); the report case failed before the change (`legacy hold: on a roof`, 0.157 m off) and passes after. Full `dotnet test Periapsis.sln`: Data 1406 of 1406, Sim 4816 of 4816, install found (no NOTE line). `godot/` builds.

Plan 541 shifted no launch: `-harness launch` with the stock Kerbal X (`Ships/VAB/Kerbal X.craft`) reads altitude 3896.5029 m at 30 s, vertical speed 265.0219 m/s, the figures of plans 391 to 468 and 0.0003 % from the 3896.5 m reference (limit 10 %).

Not reproduced: the owner's exact geometry (which building surface the support cast found). The test builds the mechanism from the report; if the owner still sees a rover sink after a brush, the next measurement is `LastFacilityProbeResult.Support` and `RestingFacilitySurfaceRadiusMetres` on that frame.
