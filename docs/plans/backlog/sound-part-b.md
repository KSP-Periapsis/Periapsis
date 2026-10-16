# sound-part-b — sound for other vessels, crew, docking and music

**Goal.** Plan 315 (part A) put the controlled vessel's engine loops, the air, staging and button clicks in both heads on shared rules (`sim/Presentation/SoundRules`, `FlightSoundDirector`). Part B is everything it left out:

- **Other vessels** in the flight (their engines, at a distance): the director is stepped for the controlled vessel only.
- **RCS** thrusters (`ModuleRCSFX.runningEffectName`, ten parts; the groups parse in `PartSoundData`, nothing drives them) and the `EFFECTS` groups no module names (104 of 211, `docs/29` section 8 question 2: what triggers them is not in the data).
- **Crew and EVA** (jetpack, footsteps, the EVA parts' `EFFECTS`), **docking** and collisions (`sound_explosion_*`, debris, impact), the **parachute** (`sound_parachute_*`), landing gear and the other part modules with `EFFECTS`/`sound_` keys (`docs/29` section 4.2 groups `deploy`, `activate`, `weldingLaser`, `placementNotAllowed`).
- **Music and ambience**: the music clips are embedded Vorbis (the editor loop `editorLoop01.ogg` is the one loose file), and menu/hub/editor sound.
- **Vorbis**: 73 of the 187 embedded clips are FSB5 Vorbis with the setup headers stripped (`docs/08` section 2.2.7), so a standard decoder cannot open them. Plan 315 plays only PCM16 and loose WAVE clips; every engine ignition, shutdown and flameout voice, the jet loops, the ion engine and most of the vents and explosions are Vorbis and silent. Decoding them is its own piece of format work (`docs/08` section 2.2.8 item 4) and is the biggest gap in what a player hears.
- **Doppler**, listener effects (cockpit versus outside, vacuum low-pass), occlusion, per-sound distance rolloff from `maxVolumeDistance`.

**Done when.** Another vessel in the flight is heard by distance, and the clips of this list that can be decoded play in both heads, checked by a harness scenario like plan 315's `sound`.
