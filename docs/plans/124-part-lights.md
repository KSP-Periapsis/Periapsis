# 124-part-lights.md — Part lights shine

**Status:** DONE (2026-10-10). Model tag 23 decoded as a light (`docs/02` §8.8.3); light parts carry Unity lights that
follow the plan 121 switch; terrain and pad ground receive spot and point lights.
**Branch:** `124-part-lights`
**Follows:** plan 121 (lights have on/off state and draw power; nothing renders them).

## Goal

A part light that is switched on shines. A spotlight throws a cone on the ground in front of a rover at night; a
navigation or strip light glows. The light's colour, intensity, range and cone come from the part's model, and it
turns off when the light is switched off or the pool runs dry.

## Problem

Plan 121 gave the 14 `ModuleLight` parts on/off state and power draw. There is no light presenter.

Each light module names a transform: `lightName = spotlight` (13 of 14 parts; `Spotlight` on the large gear).

The model container's **tag 23** is undecoded in `docs/02` §8.8:
- 40 bytes: `uint32`, six floats, `0xFFFFFFFF`, float;
- 72 of 83 instances at that size.

That layout reads as a light component [H, to be tested]:
- a type;
- colour (RGBA) and two scalars, or intensity, range and colour RGB plus one more;
- a culling mask of "everything" (`0xFFFFFFFF`);
- a spot angle.

## Solution

### M1 — decode tag 23 (format work, in this repo's `docs/02`)

1. **Census** (corpus-guarded data test or the scratch census tool):
   - every tag-23 chunk, by file and owning object name;
   - per-field distributions with denominators;
   - the 11 instances that are not 40 bytes, and what differs.
2. **Falsification tests.** The hypothesis "tag 23 is a light" predicts:
   - (a) the owning objects of `ModuleLight` parts' models are the transforms their `lightName` names;
   - (b) the type field takes only small integers, plausibly spot / directional / point;
   - (c) the colour floats lie in [0, 1];
   - (d) the range and angle fields are positive and plausible (angle ≤ 180).

   Record which fields map to what, with [C]/[P]/[H] as the evidence earns. Write it into `docs/02` §8.8 (the tag
   table) with the denominators. Record a negative result if the hypothesis fails.
3. **Extractor.** `MuMeshExtractor` reads tag 23 into `ObjectNode.Light` (the existing `LightData` type) instead of
   skipping it. Corpus: still 702/702 files extract.

### M2 — presenter (unity)

4. When a part is built, any node with `Light` gets a Unity `Light` component, configured from the data (type, colour,
   intensity, range, spot angle), disabled.
5. Each frame (or on change), enable a part's lights when the session says that light is on (plan 121
   `LightStates`).
6. Shadows from part lights: off [H] (cost).

## Verification

- M1: the census tables and falsification results in `docs/02`; the extractor test is still 702/702.
- M2, live: a rover (stock `Bug-E Buggy`, 2 spotlights) on the runway at night, lights off then on: captures show
  the cone on the ground. Also check the draw readout from plan 121 still follows.

## Outcome

- **M1.** Tag 23 is a light component **[C]**: 93 chunks in 47 of 702 files, all 40 bytes.
  - The "11 off-size" instances were two close markers counted into the span.
  - Field meanings [P]: type (0 spot, 2 point), RGBA, intensity, range, culling mask (variable, not a constant
    `0xFFFFFFFF`), spot angle.
  - Every `ModuleLight` part's `lightName` names a tag-23 object: 14 of 14.
  - The extractor reads it into `ObjectNode.Light`; still 702/702. Census test `LightTag23CensusTests`.
- **M2.**
  - `PartLoader` adds a disabled Unity `Light` per light node (culling: everything; shadows off [H]).
  - `PartLightPresenter` follows `Session.IsLightOn`.
  - Lit intensity: the final key of the light animation's `m_Intensity` curve when there is one (10 parts, all 1),
    else the stored value (4 gear parts, 0.65–0.80) [H].
  - 7 parts have model lights but no light module (cockpit, jet engines, ladder bay, scanner arms). Those stay off.
  - Harness: `DescribeLights`.
- **Found and fixed.** The terrain and pad ground shaders had no working additive light pass. BodyLOD's ForwardAdd
  set `Blend One One` as a tag (so no blending), treated a light position as a direction, and returned grey.
  GroundSplat had none. Both now add albedo × light colour × N·L × attenuation; planet spheres add nothing.
- `dotnet test`: Data 713, Sim 1957.
- **Live, stock Bug-E Buggy at night** (sun −15.7°, directional intensity 0):
  - `SetLights(true)` turns 2 spots (58°, range 400 m) on, with `enabled` matching the session;
  - captures `124b-off` / `124b-on` show a lit patch on the grass ahead only with the lights on;
  - the patch is faint: the night scene keeps a bright skybox ambient (0.21–0.26), and the stored intensity is 1.
    Night ambient is a separate question, not tuned here.
