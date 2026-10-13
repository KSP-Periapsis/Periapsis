# engine-flames — engines show their own plume

**Goal.** A running engine shows a plume shaped and coloured like that engine's, scaled by throttle and changing with
air pressure.

**Diagnosis so far (owner request, 2026-10-13).**
- Today `EngineExhaustEffect` draws one additive quad at the thrust transform, coloured by engine type and scaled by
  throttle: a placeholder, not the part's own effect.
- Part configs declare their engine effects in their `EFFECTS` nodes (model and particle prefabs, throttle and pressure
  curves). That node family is not yet specified; census it across the corpus and specify it (`18-engine-part-data.md`
  or a new spec).
- The plume models and textures the effects reference need locating in the install (`GameData` models, or the player's
  SerializedFiles). Effect shaders are the later plan `27` leaves open; plan 216's shader bundle already contains the
  install's particle shaders.
- Related: `smoke-effects` (the same `EFFECTS` nodes carry the smoke trails).
