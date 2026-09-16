# 039a-terrain-contact-and-wheel-data — Task

Read `docs/plans/039-rover-driving.md` first — its "Problem" and "Where the physics lives, and why"
sections bind here. This milestone is `sim/`/`data/` only, headless: **nothing under `unity/Assets/`
changes, and `dotnet test` must not need the Editor.** No code in this doc is prescriptive — read the
actual files. **Stop before committing.**

## Context to read first

- `sim/Bodies/SurfaceQuery.cs:39` (`GroundRadius`) and `:59` (`ContactRadius`) — the existing scalar
  contact test this milestone sits beside. Do not change either signature; add the normal/slope query
  alongside them.
- `data/Scene/BodyElevationSampler.cs` — the only elevation source that exists. It returns elevation
  at a lat/lon, not a normal.
- `sim/Frames/BodyFixedFrame.cs:75` (`ToElevationSpherical`) — the longitude convention the elevation
  sampler and the quadsphere both use (`atan2(X,Y)`, distinct from `ToSpherical`'s `atan2(Y,X)` at
  `:35`). Use this one, not the other — using the wrong one is exactly the kind of two-convention trap
  `docs/plans/how-to-implement-a-plan.md`'s "Review the seams, not the style" section warns about.
- `data/Parts/EnginePartData.cs` (`TryParseGimbal`) — the pattern a wheel parser follows: a static
  method that takes a part's parsed `.cfg` config node(s) and returns a spec record, or fails cleanly
  for a part that isn't the kind this parser handles.
- `sim/Craft/DemoEngineModule.cs` — the fallback pattern (a first-party `MODULE { name = demo.engine }`)
  if the stock wheel module's `.cfg` shape turns out to be awkward to parse directly.
- `data/Parts/ReactionWheelData.cs`, `data/Parts/RcsData.cs` — two more parsers in the same family, for
  conventions around units, defaults, and how a "no such module on this part" result is represented.
- `tests/Periapsis.Data.Tests/` and `tests/Periapsis.Sim.Tests/` — existing conventions for corpus-wide
  measurement tests, including how they skip cleanly when no reference install is configured. Note
  `05-reverse-engineering-method.md`'s and `04-specification-standard.md`'s standards apply by analogy
  here even though this is implementation code, not a spec: report denominators, not single samples.

## Block 0 — Confirm the wheel module shape against the corpus, before writing a parser

**Do this first; do not assume.** Locate the stock wheel-bearing parts in the reference install
(`docs/01-config-container-format.md` documents the `.cfg` container format this project already
parses) and read their actual `MODULE` blocks. Record which module name(s) appear, what fields each
declares (spring rate, damper rate, suspension travel/distance, wheel radius, motor torque/top speed,
steering angle limit, brake torque — names will vary), and whether the shape is consistent across every
wheel part in the corpus or varies by part (small rover wheel vs. large rover wheel vs. any legged/wheel
hybrid). If the shape is awkward, inconsistent, or clearly tied to physics internals this project has no
reason to replicate, fall back to a first-party `demo.wheel` module (mirroring `DemoEngineModule`)
instead of fighting the stock shape — say so explicitly in the code and in the milestone's completion
note.

## Block 1 — Surface normal / slope query

Add a function alongside `SurfaceQuery.ContactRadius` — same file or a clearly-related new one under
`sim/Bodies/` — that returns a surface normal (and/or slope angle) at a given lat/lon. Derive it by
finite-differencing `BodyElevationSampler` at a small angular offset in each of two tangent directions
and taking the cross product, i.e. a first-order tangent-plane estimate. Document, in a comment and in
this milestone's completion note, the offset chosen and the error it introduces at a wheel-spacing
scale (a few metres) — this is an approximation, not a claim of exactness, and future readers need to
know how rough it is.

## Block 2 — `data/Parts/WheelPartData.cs`

Following `EnginePartData.TryParseGimbal`'s shape: parse the module identified in Block 0 into a spec
record carrying whatever Block 0 found (spring/damper rate, suspension travel, wheel radius, motor
capability, steering capability, brake capability). Keep it a plain data record — no physics logic here,
that is 039b.

## Block 3 — Measurement, reported with denominators

Add a headless mode or test (matching whichever convention `tools/Headless/Program.cs` or the existing
data tests use — check both before choosing) that:

- Validates the slope query against a handful of known locations: the launch pad deck should read
  approximately 0° slope; pick at least one visibly sloped location for contrast.
- Parses every wheel-bearing part in the corpus and reports `N of N` successfully parsed, zero
  exceptions. Any part that fails to parse is a finding to report, not something to silently skip.

## Done when

- [ ] Block 0's finding (stock module vs. `demo.wheel` fallback, and why) is recorded in
  `docs/plans/039-rover-driving.md` in place, the way `038a` recorded its own corpus findings.
- [ ] The slope query's finite-difference error is documented.
- [ ] `dotnet test` is green, including the new tests, with no `unity/Assets/` dependency.
- [ ] `039-rover-driving.md` has 039a ticked, with the wheel-part parse count (`N of N`) recorded.

Then **stop and report the numbers.** Do not commit.
