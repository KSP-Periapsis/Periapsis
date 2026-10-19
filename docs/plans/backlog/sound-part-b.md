# sound-part-b — what sound still lacks after plan 399

**Status:** part of it done. Plan 399 decoded the embedded Vorbis clips (`docs/08` section 2.2.9, 71 of 71), played other vessels' engines by distance, RCS, parachute openings, a crash and the hub and editor music (Godot head). What is left:

- **Whether another vessel burns.** The frame's `EngineRunning` is the burning set of the vessel it belongs to; another vessel's engines are not in it (plan 399 listens to them only when a harness forces it), so a burning stage left behind is silent in normal play. Needs the session to say which engines of other vessels burn and at what throttle.
- **Crew and EVA** (jetpack, footsteps, the EVA parts' `EFFECTS`), **docking** and collisions (`sound_explosion_*` beyond the single crash one-shot, debris, impact), landing gear and the other part modules with `EFFECTS`/`sound_` keys (`docs/29` section 4.2 groups `weldingLaser` and `placementNotAllowed` in the editor).
- **The `EFFECTS` groups no module names** (104 of 211, `docs/29` section 8 question 2: what triggers them is not in the data).
- **Menu, tracking-station, space-centre and map ambience.** The install's own tracks for them (`KSP_SpaceCenterAmbienceDay` and the like) decode now; which plays where is a design choice (plan 399 plays `KSP_MissionControlMusic` at the hub and `editorLoop01` in the editor, project choices).
- **Doppler**, listener effects (cockpit versus outside, vacuum low-pass), occlusion, per-sound distance rolloff from `maxVolumeDistance` (plan 399 uses one rule for all: full inside 40 m, inverse distance to 5 km).

**Done when.** The items above that are chosen are heard in the Godot head and held by a harness scenario like `sound`.
