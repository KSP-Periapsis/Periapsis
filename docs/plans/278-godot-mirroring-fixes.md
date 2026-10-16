# 278-godot-mirroring-fixes.md — Mirrored and inverted geometry, textures and controls in the Godot head

**Status:** DONE in the Godot head and the sim; **not checked against the Unity head** (the Unity MCP was unreachable, see Outcome). **Fixes:** nothing in `known-bugs.md` (one entry added).

**Reported by the owner, 2026-10-16, testing the Godot head by hand.** Gameplay first:

1. **Aeris 4A turns opposite to the controls, and opposite to its nose wheel.** (Gameplay.)
2. **Ailerons deflect the wrong way; wings look like a strip of geometry** (as if loaded the wrong way, like the ailerons).
3. **VAB: the flag is upside down and mirrored; many textures look mirrored.**
4. **Runway lights point down at the runway instead of up.**
5. **Some pad-centre geometry is missing or inverted.**

The harness passed every one of these, because no check compared against an independent picture of how the thing should
look or act. That is the defect class to close, not just the five instances.

## Hypotheses to test (in this order, with evidence)

- **H1 — mirrored nodes.** Unity transforms with a negative scale (determinant < 0) mirror their meshes. Plan 271 made triangle order
  "kept" for the import reflection. Under a node whose own scale is mirrored, the composed transform is proper again, and whether
  Godot flips its front face for a negative-determinant instance transform must be measured, not assumed. Wings, ailerons
  (mirror pairs), pad pieces and runway lights are typical mirrored instances. Census: count `.mu` nodes and facility nodes with
  negative scale determinant, and list which of the reported objects are among them.
- **H2 — texture orientation.** Parts use `flipV: false`, facilities `flipV: true` (plan 262). The VAB interior, flag decals and lights
  may come through a third path (interiors, plan 276; flag textures) with the wrong choice. Determine per source which row order the
  texture is stored in (from the data, not by eye), and make one rule.
- **H3 — control and steering signs.** Yaw input → control-surface deflection → aero torque, and nose-wheel steer → turn direction,
  each checked against physics: a plane on the runway with right yaw/right steer held must turn right (heading increases) — in the
  sim alone (headless test, independent of rendering) and in both heads. If the sim itself is wrong, Unity is wrong too: say so.
  Plan 264's posing rule (steer about local Y) and the Godot reflection helper are the presentation candidates; aileron deflection
  sign (plan 265 deploy/control surface posing) likewise.
- **H4 — light direction.** Runway lights: the light's forward axis through the reflection (a direction, so `ModelNormal`-style, not a point).

## Approach

Fix each confirmed cause at its root (one place in `GodotFrames`/`ModelBuilder`/`FacilityTreeBuild`/pose rules), never per object.
Add the missing independent checks:
- **Godot vs Unity pixel parity** for fixed views: the Unity harness captures (MCP; temp saves root) and Godot shots from the same
  camera pose for: VAB flag close-up, Aeris 4A top-down with ailerons deflected (roll right held), runway lights at dusk, pad centre.
  Compare by a coarse metric (downsampled per-cell luminance correlation, and mirrored correlation as the negative control — a
  mirrored image must score better mirrored than straight if it is wrong). Report the numbers; screenshots side by side, viewed.
- **Turn-direction test** (sim + both heads): runway taxi with right yaw held → heading rate > 0; roll right in the air → bank right.
- **Census numbers** for mirrored nodes and texture sources, before and after.

## Done when

The five reported symptoms are gone in screenshots compared with Unity's; the turn test passes in the sim and both heads; the
parity metric shows no mirrored views; each fix has a test that fails before it. Known-bugs updated for anything that turns out to
be Unity-side too.


## Outcome

Every one of the five reported symptoms was reproduced and has a cause; four causes, each fixed at its root with a test that failed before it. None needed a per-object
special case. The hypotheses, in the order they were tested (numbers are from this branch; screenshots are named at the end):

### Hypotheses

- **H1, mirrored nodes: refuted.** Census of the install: 702 `.mu` files, 3,841 mesh-bearing nodes, **16 with a negative composed determinant** (12 files): interior props
  (2), the fuel line's pivots (3), the strut cubes (2) and one collider, the mk3 ramp's colliders (2, collision only), the fan and propeller `bladeFlipped` (6). **None is a wing,
  aileron, winglet or elevon.** Facilities (tier 3): 163 mesh objects, **1** negative (`Administration` `polySurface846`, scale -0.55); all six editor interiors 0 (unbatched). The
  renderer was measured, not assumed (`mirror-parity` `cull`): one front-facing triangle under an identity parent and under a negative-X-scale parent, back-face culling on, both
  shown. **Godot flips its cull mode for a negative determinant, as Unity does.** The wing and aileron symptoms were not this.
- **H2, texture orientation: confirmed.** Facilities flipped v (plan 262), parts did not, and neither matched the Unity head's row order. Sampling is by index in both engines (v = 0 is the first
  stored row), so a texture needs to arrive in the order the Unity head holds it: its loader reads a DDS and an MBM raw (file order) and sends a PNG or TGA through `ImageConversion.LoadImage`,
  which flips them bottom-first; the install's asset textures are already in that order. So facilities must not flip v (the flag hung upside down and, with it, every lens map and alpha
  cut-out: the runway light's louvres, the pad's pieces), and PNG and TGA part textures (**24 of 933 textured part materials**; 907 are DDS, 2 MBM) must be flipped, which the old code did
  not. One rule now, in `TextureCache`; `ModelBuilder.AppendSurfaces` no longer has a flip option. Independent oracle: the flag's texture pixels sampled with the data's coordinates over
  the flag's front-facing triangles, high-passed (the lighting is symmetric), against the screenshot: **straight 0.063 / v flipped 0.998 before, straight 0.998 / v flipped 0.063 after**
  (u flipped 0.152, both -0.048). The oracle's control (a known quad) reads 0.8775 straight against at most 0.036 flipped.
- **H3, control and steering signs: confirmed, in the sim, so in both heads.** The sim runs in a right-handed frame, so the pilot's right is `forward x up`; the craft file's numbers are left-handed
  and body +X, which the code called "right", is the pilot's left. Before: **yaw right turned the craft left** (runway taxi, Aeris 4A, D held 8 s: heading 089.98 to 009.68, -80.3 degrees; in orbit the
  nose moved -0.0628 toward the right), **wheel steering turned left too** while the hinge was posed to the right (the owner's "opposite to its nose wheel": in the Godot head the drawn nose turned
  -78.48 degrees clockwise while the drawn hinge turned +23.56), and **translate right pushed left** (-0.106 m/s toward the right in 2 s). Roll right, pitch nose-down, translate up and forward were
  already right (they pass the same tests before and after: +0.0628, +0.0628, +0.106, +0.110). Fix: `FlightControls.BodyRate` negates yaw into the body-rate command, `GroundContactDynamics.Heading` turns about
  -normal, `TranslationForce` pushes along -X. After: heading 089.98 to 170.33 in 8 s, nose +0.0628 toward the right, translate right +0.106, Godot nose +78.38 degrees clockwise with the hinge +23.56 and
  the wheels spinning about the craft's left. The old reasoning (plan 227) took the display's axis swap for a mirror that reverses turns; it is a relabelling, and the two heads draw the same picture, so
  **the Unity head turned left on D too** (`docs/23` §1.4). The Godot ascent script had pressed the opposite yaw key to work around it (its note said "the positive yaw key swings the nose to the left"); it
  presses the named key now and flies the same orbit to the digit (73,050.4 x 113,353.4 m).
- **Not in the list, found by measuring: the Godot part poses were not mirrored once in X.** The craft as built is the body frame mirrored in X (the Unity root does it, `docs/23` §1.2); plan 258 posed the
  parts straight, so a part at authored +X hung on the craft's left and every part with a turn about Y or Z turned the wrong way round. This is symptom 2: the Aeris wings were edge-on strips and the elevons hung
  at odd angles. Oracle: the craft file's numbers composed by hand (assembly position less the CoM plus the part rotation times the model's root rotation and scale, relabelled once, to the root's frame),
  against the drawn nodes: **worst vertex 13.649 m and 26 of 40 parts on the wrong side before, 0.000001 m and none after.** Plan 260's asymmetric check had agreed with the wrong chain because it derived its
  expectation from the same sim numbers; it now expects the craft's own right.
- **H4, light direction: no separate cause.** The runway light's pole stands 0.174 degrees from the radial up (the facility chain keeps up up), so the head is not turned; the lights' look (the lamp's louvre
  and lens maps hung the wrong way up: plain dark face before, louvres after) and the pad centre's dark and missing pieces (four dark boxes beside the grate before, none after; alpha cut-outs reversed) are H2 by what changed
  between the before and after pictures (below), not by a cause traced piece by piece. **No Unity picture of either was taken**, so that these two now look as in Unity is argued, not compared.

### The five symptoms

| # | Reported | Cause | Fix and test |
|---|---|---|---|
| 1 | Aeris turns opposite to the controls and to its nose wheel | the sim's yaw and wheel steering turned left; the hinge pose turned right (H3) | `FlightControls`, `GroundContactDynamics`; `TurnDirection278Tests` (4 + 3 cases, fail before), `wheels` `turnSense` (exit 1 before), `turns` (yaw -0.698 before, +0.698 after) |
| 2 | Ailerons deflect the wrong way, wings a strip | Godot part poses not mirrored once in X (not H1) | `GodotFrames.VesselPartTransform`; selftest check 15 (fails before), `mirror-parity` `aeris-top`. There is no control-surface deflection in either head (backlog `control-surface-deflection`) |
| 3 | VAB flag upside down and mirrored, textures mirrored | facility v flipped, PNG part textures not (H2) | `TextureCache` rule; selftest checks 51 to 53 (the PNG one fails with the flip off), `mirror-parity` `flag` (0.063 before) |
| 4 | Runway lights point down | H2 (pole and head are upright) | as 3; screenshots; no oracle of its own beyond the pole axis |
| 5 | Pad-centre geometry missing or inverted | H2 (alpha cut-outs and atlas rows) | as 3; screenshots; the `site` pad numbers are unchanged |

Also fixed because the same chirality: **translate right**; the RCS puff positions and thruster pushes and the sun-facing panel pose are drawn through `GodotFrames.BodyPosition`/`BodyDirection` (the body frame mirrored),
and the editor, which already mirrored its parts, is untouched.

### Tests and numbers

- `dotnet test Periapsis.sln`: **Data 965 passed, Sim 2,686 passed** (both `Passed!` lines; the Sim count includes 7 new: `TurnDirection278Tests`). 16 assertions of older tests were adapted to the corrected convention
  (yaw about -Y in `ControlFrame089Tests` x3, `RoverDrivingTests`, `GearControl091Tests`; the steer tests' heading read as counterclockwise in `GroundContactDynamicsTests` x2; `RcsRotationResidual142Tests` yaw x2;
  translate right pushing along -X in `RcsTranslationTests` x6 and `LateralRcsSpin144Tests`). Each one asserted the old sign.
- Godot `selftest`: **53 passed** (41 before: +9 for the part pose, +3 for the texture row order). Failing before, run: the pose check (`part pose must place the vertex where the authored craft puts it, relabelled once`), the PNG
  check with the flip off (`a PNG must arrive bottom row first`).
- `mirror-parity` (Aeris 4A, `-site runway`, exit 0): `cull` both shown; `quad` 0.8775; `flag` 0.9978 (flipped readings 0.063, 0.152, -0.048); `aeris-top` 40 parts, worst vertex 1e-6 m, 0 parts on the wrong side; `lights` pole 0.174 degrees.
  Before the fixes it exits 1: `aeris-top` 13.649 m and 26 parts, `flag` straight 0.063. **Parity with the Unity head: not measured** (see below); `-parity-ref <dir>` scores each view against the other head's `<view>.png`, straight against
  mirrored and flipped, and the poses to capture are in `godot/README.md`.
- Turn tests in the Godot head: `wheels` (`turnSense`: nose +78.38 degrees clockwise, hinge +23.56, spin about the left, exit 0; before -78.48 / +23.56, exit 1) and `turns` (Aeris, `-site orbit`: yaw +0.698, roll +3.86 m, pitch +0.689, exit 0;
  before yaw -0.698, exit 1). With Kerbal X in `turns` the signs are right and the sizes (0.023, 0.046, 0.023) are under its 0.04 floor, so it exits 1 for lack of control authority, not sense.
- Regression, all with temp saves and settings: `launch` 3,895.4942 m and 264.8431 m/s (unchanged), `wheels`, `contacts` (pad and runway), `asymmetric`, `deploy` (Aeris 4A on the gear and a sun-tracking satellite, with the panel facing now through `BodyDirection`),
  `editor` (against the plan 276 Unity file), `editor-staging`, `editor-gizmo` (against the plan 276 Unity probe), `hub`, `pad-idle`, `gimbal`, `chute`, `linked`, `variants`, `heat`, `rcs` (Kerbal 2, `-site orbit`), `smoke`, `plumes`, `partwindow`, `terrain`,
  `staging`, `navball` (pad), `ascent` (identical to the digit): all exit 0. `site` on the pad exits 1 with **only its known pad-deck gap, 0.1208 m, identical to the baseline** (plan 262); on the runway it passes.
- `unity/sync-plugins.ps1` ran; the Unity offline compile (C# 9, real Unity DLLs, `Scripts` and `Editor`) 0 errors.

### Not checked (never claimed)

- **The Unity head was not run.** The Unity MCP was unreachable (`vs-mcp`: ECONNREFUSED; no `unity` tools came up), so there are no Unity captures, no reference picture for `mirror-parity`, no
  `TaxiTurnReport` and no play-mode check of the turn. The sim is the same code, so D now turns the Unity craft right; the Unity harness's heading is the mirrored sense (a right turn reads as falling), and its note was corrected.
  The owner should fly the Aeris on the runway in Unity once and run `mirror-parity` with `-parity-ref` against four Unity captures from the poses in `godot/README.md`.
- The runway-light and pad-centre pictures were looked at, not compared with Unity; the flare glow card of the lights (a vertical 16 x 32 m additive card in this head) was not judged against Unity.
- EVA free flight (EVA ground turning already turned right), time of day, Linux and macOS.
- **Open and recorded:** the sim still flies the mirror image of an asymmetric craft (`known-bugs.md`, with the fix direction); there is no control-surface deflection in either head (backlog stub). Neither is new.

### Screenshots (viewed)

All under `<scratchpad>/`: `s278/parity/out/mirror-aeris-top.png` (delta wings, elevons at the trailing edge, canards: the Aeris 4A seen from above) and `pre/` for the before pictures of the same views (`pre/mirror-pad.png`: dark boxes beside the grate, flipped
cut-outs; the before top view of the wings is `mp0/mirror-aeris-top.png`: two thin strips); `s278/parity/out/mirror-flag.png` (the flag reading upright; `pre/mirror-flag.png` is the upside-down one before); `s278/parity/out/mirror-lights.png` and `pre/mirror-light-back.png`; `s278/parity/out/mirror-pad.png`; `s278/r09/out/mirror-runway-09.png` and `s278/r09pre/out/mirror-runway-09.png` (the "09" marking reads the same with and without the fix);
`s278/parity/out/flag-expected-*.png` (the four readings the oracle compares). The Aeris top view was looked at for the wing shape only; the lamp and pad pictures were looked at for orientation and texture, not against Unity.

### Review detour and the Unity measurement (2026-10-16)

A reviewer asked for the sim sign change to be reverted: the Unity harness note (plan 068) said steer +1 reads as heading falling and "is a clockwise, right turn on screen", so the sim would be
right and Godot would lack the mirror Unity applies. That was **refuted by measurement in the running Unity editor** (temp saves root, original unflipped sim, Aeris 4A on the runway,
`TaxiTurnReport(0.12, 1, 6)`): the harness heading rose +3.14 (the mirrored sense) while the nose of `Vessel_0` turned **-2.93 degrees** by `Vector3.SignedAngle` about the roof axis (Unity's positive is clockwise
from above), a **counterclockwise, left turn**. So the sim bug (yaw-right, wheel steering and translate-right toward the pilot's left) affected **both heads**; Unity's `(x, z, y)` display is a relabelling of axes between a
right-handed and a left-handed system, not a visual mirror, and Godot's `(x, z, -y)` differs from it only by the Z negation that the camera convention absorbs, so the two draw the same picture. The first sim flip stands. The Unity harness
note was the wrong reading and is corrected; `TaxiTurnReport` and `Drive` now report the turn clockwise-positive. The measurement was small (3 degrees: the engines were not staged), but its sign agrees with the sim's own heading change.
