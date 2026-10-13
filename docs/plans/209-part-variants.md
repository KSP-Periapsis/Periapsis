# 209-part-variants.md — Parts fly as the variant the craft chose

**Status:** DONE (2026-10-13). Parts fly, save and draw their selected variant (drag label, mass delta, child objects); textures and attach-node moves deferred.
**Branch:** `209-part-variants`
**From backlog:** `deployed-drag-cubes` (the "part variants" item).

## Goal

A part built in a non-default variant (colour schemes, structural shapes, engine shrouds) has that variant's drag and
mass in flight, and the variant survives craft load, flight save and load. Drawing the variant's own meshes and textures
is in scope only where M1 shows it is a plain switch of named child objects.

## Problem

Nothing reads `ModulePartVariants`. Every variant part flies its first (or fixed) drag-cube label and its base mass, and
the craft's chosen variant is dropped on load.

## M1 — census (decides the rules)

Corpus-gated Data test `PartVariantsCensus209Tests`: every part with `ModulePartVariants` — its `VARIANT` nodes (name,
`mass`, `cost`, `GAMEOBJECTS` / `TEXTURE` / `NODES` / `EXTRA_INFO` children and their keys), `baseVariant`, whether the
part's cube labels match variant names (from `PartDatabase.cfg`), and the saved keys in stock `.craft` files
(`selectedVariant`, ...) with value counts. Results in `docs/26-part-variants.md`.

## Rules (fixed from M1, `docs/26`)

- **Selection.** The craft's saved `selectedVariant` (`ModulePartVariants` block; 44 of 81 saved values are non-default
  in stock craft), else `baseVariant` when it names a `VARIANT`, else the first `VARIANT` (2 parts name a missing
  `baseVariant`). Saved back on craft save and in flight saves; partitioned with parts like the deploy states.
- **Drag.** No cube label equals a variant name (0 of 77). 14 parts carry numeric labels `0..n-1` with n = variant
  count: fly label = index of the selected variant in `VARIANT` order [P]. The five of them that also carry
  `Fairing`/`Clean` keep the existing fairing rule when a part hangs off the fairing node. 57 `Default`-only and 6
  unrelated-label parts unchanged.
- **Mass and cost.** Variant `mass`/`cost` are deltas added to the part (10 of 200 variants, two RCS blocks) [P], when
  the saved `useVariantMass` is not false.
- **Visual.** `GAMEOBJECTS` `<child> = true|false` shows or hides that named child object (56 variants). `TEXTURE`
  (150 nodes) and `NODES` (7, attach-node moves; craft positions are saved anyway) are out of scope; backlog line.

## Verification

- Unit: selection fallback, drag label, mass delta, save round-trip.
- Live: a stock craft with a non-default variant part; harness reports the part's variant, cube label and mass, checked
  against the config numbers M1 prints.
- Regression: two `Passed!` lines.

## Outcome

- Suite: Data 766, Sim 2233. Corpus: 78 variant parts, 200 variants read; 14 numeric-label parts.
- Live, stock `Ariane 5` on the pad (`PartVariantReport`): 24 variant parts; the three `Rockomax32_BW` at `ESA` fly
  label `2` (third `VARIANT`), the 2-2 engine at `SingleBell` keeps `Fairing` (a part hangs off its fairing node, existing
  rule), the large engine at `Full` flies `0`. No stock craft uses a mass-carrying variant; the RCS mass deltas are unit
  tested (2Horn 20 kg, 5Horn 50 kg from 40 kg). Child-object switching was not checked by eye.
- Not done: editor draft mass ignores the delta (flight mass is right); spawn paths outside the two session load sites
  fly default variants; `TEXTURE` (150 nodes) and `NODES` (7) not applied.
