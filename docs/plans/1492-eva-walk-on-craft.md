# 1492-eva-walk-on-craft.md - a person outside stands and walks on the parts of a craft

**Status:** DONE (2026-11-05). Branch `1492-eva-walk-on-craft`. Owner pre-approved.

## Problem

Owner: a horizontal science rover with the pod at the front and the hatch on top. EVA put the crew member on the roof; they slid and wedged between the tanks and could not walk. In the original a person can stand and walk on any part.

Cause: `StepEva` takes the ground from one downward ray against the terrain (or the site's collision world). The parts of other craft were only walls (sphere against boxes in the collision pass), so a person over a roof was in the free step: no walking, the box pushed them about, and a gap narrower than they are held them on the two edges with no ground under the ray. Earlier EVA ground work (plans 442, 454, 482) concerns terrain, decks and being hit by vessels; none gave a part a standing contact.

## Behaviour

- `sim/Physics/PartSurfaceProbe.cs` (pure): wraps the existing ground probe and adds the part boxes of nearby craft (`StandPlatform`: boxes in the craft's own frame, its body-fixed position, attitude, velocity). The nearest hit along the ray is the ground. A face counts only if no higher than `StepUpMetres` (0.4) over the person's feet, so they are not snapped onto a wing they walk under. The face normal goes to `EvaMotion.StepGround`, whose 45 degree limit slides them off a steeper one. If no face stands them, resting the sphere on an edge or corner (contact within 60 degrees of up, 3 cm) counts, with a flat normal: a gap narrower than they are no longer wedges them.
- `DemoFreePlaySession.EvaPartGround.cs`: builds the platforms for the controlled person: vessels held on the ground (`LandedBodyFixed`, stored attitude, no velocity) and craft rolling on the ground (`_rolling`, velocity in the body-fixed frame), within the craft's reach plus 3 m. A falling or drifting craft is not a floor (the chute tests: a person at 1,500 m stood on the pod beside them). Part boxes in the craft's own frame are cached per part list.
- `StepEva`: the person's velocity relative to the platform decides ground contact, landing and the slide; the ground step adds the platform velocity times the step (carried), and the session velocity includes it. The jump key while touching a part with no ground (and the jetpack off) gives the jump speed, a climb-out.
- Not done: a platform's turning carries nobody round (linear velocity only); a person left standing on a craft that then drives off stays where it was (held persons are static); flag planting on a roof; standing on a limp or standing person.

## Cost

No craft near: a scan of the vessel list. A craft near: one ray against its (cached) boxes per frame, no allocation but the probe object. `eva.ground-probe` scope (terrain cast and parts together): mean 0.09 ms (roll) to 0.17 ms (static) per frame, worst 0.58 to 0.88 ms, on the Crater Crawler (`PERIAPSIS_FRAME_PROF=1`, low quality). The scope did not exist before; the terrain cast is most of it.

## Tests

`EvaPartGround1492Tests` (11): stands on a roof and stays put; walks the roof's length, off the end to the ground, boards again; carried by a craft rolling at 3 m/s (drift under 0.15 m); gap narrower than the person: jump key honoured and they end standing; slope 0, 30, 44 hold and 60, 80 slide; step-up limit; nearest of ground and part. Harness `-harness eva -site pad -eva-script roof -craft "Ships/SPH/Crater Crawler.craft"` (`PERIAPSIS_EVA_ROOF_ROLL=1` sets the craft rolling at 1.5 m/s): hatch exit onto the truss, stand, drift 0.002 m while rolling, walk 1.6 m, board from the roof, out again and step down; `eva-roof-*.png`.

## Outcome

Quick tier: Data 1,224, Sim 5,537 passed (1 skipped); all `Eva` tests with the install: 239 passed. Godot head and sim build with 0 warnings. The owner's own rover craft was not available; the Crater Crawler's hatch is on a truss and exercises the same path.
