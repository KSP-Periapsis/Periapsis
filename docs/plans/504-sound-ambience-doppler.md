# 504-sound-ambience-doppler.md — Sound, the rest of the backlog stub: ambience beds and Doppler (Godot head)

**Status:** DONE (2026-10-22), see Outcome. From the backlog stub `sound-part-b` (what plan 399 left); the stub is deleted, its undone items are in Outcome and in `known-bugs.md`. Unity is frozen (ADR-017): shared rules in `sim/` only.

## Goal

Do what the stub asked that the install's data and the sim can support: the install's own ambience tracks heard where they belong, and a Doppler shift on other vessels' sounds. For each other item say why it is not done.

## Findings (what the data and the sim allow)

- **Another vessel that burns.** `SimPresentationAdapter.Capture` gives `EngineRunning` only for the primary vessel (`primaryBurningPartIds`); and the session never thrusts a vessel it does not control (a stage left behind is unpowered, `docs/plans/449`-era debris). No other vessel burns in the sim, so there is nothing to hear; a burn state for them waits for powered secondary vessels (a feature, not a sound change).
- **Crew, EVA, docking.** `kerbalEVA.cfg` carries only the golf-swing and banana `EFFECTS` and the two editor keys (`sound_click_tick`, `sound_welding_attachment`); the docking-port configs name no sound at all. The jetpack, footsteps and the dock click of the original are not in any data file this repo may read, so no clip can be named for them without inventing a mapping.
- **Ambience.** The install's embedded clips `KSP_SpaceCenterAmbienceDay/Night`, `KSP_VABAmbience`, `KSP_SPHAmbience`, `KSP_SpaceAmbience01..04`, `KSP_MenuAmbience` decode (plan 399). Where each plays is not in the data (project choice).
- **Doppler.** Godot's own `DopplerTracking` follows node movement, so a floating-origin rebase would show as a speed. The shared rule works from the change of distance to the listener.

## Solution

- `sim/Presentation/SoundRules`: `AmbienceContext`, `AmbienceClip(context, night)`, `FlightAmbience(pressureAtm)`, `AmbienceLevel` (0.6 of the music level), `DopplerPitch(radialSpeed, pressureAtm)` (`c/(c+v)`, c = 340 m/s, speed limited to +-0.5 c, none below 1e-3 atm).
- `godot/Scripts/Audio/MusicPlayer`: a second looping layer (`PlayAmbience`, worker decode, 1.5 s fades, music bus, `music * 0.6`).
- Wiring: hub entry and editor close play the day space-centre bed, the editor plays the VAB or SPH bed, leaving the hub stops it, a flight in vacuum plays `KSP_SpaceAmbience01`.
- `FlightSound.DopplerFor`: other vessels' positional loops get the pitch factor from the smoothed (0.25) rate of change of their distance to the listener over the frame's universal-time step; the controlled vessel's own loops are never shifted (the camera is their frame; a pad-side or lagging camera would bend a launch).
- `SoundCheck`: ambience checks and the Doppler fields.

## File Changes Summary

| File | Change |
|------|--------|
| `sim/Presentation/SoundRules.cs` | Ambience and Doppler rules |
| `godot/Scripts/Audio/MusicPlayer.cs`, `FlightSound.cs`, `SoundCheck.cs` | Ambience layer, Doppler, scenario |
| `godot/Scripts/Boot.cs`, `Hub/Boot.Hub.cs` | Wiring |
| `tests/Periapsis.Sim.Tests/SoundRulesTests.cs` | Rule tests |
| `docs/plans/backlog/*`, `known-bugs.md` | Stub removed, rest recorded |

## Outcome

- `SoundRulesTests` 21 passed (new: Doppler +-100 m/s hand values 340/240 and 340/440, the +-0.5 c limit, vacuum and NaN give 1, ambience clip names).
- `sound` scenario (Godot, Kerbal X, 2,460 frames, no audio device, temp saves, content and game settings): 0 loop-set mismatches, volume error 1.0e-4, pitch error 5.8e-8 (the rule's pitch times the Doppler factor the head held), remote loops' volume error 5.8e-9, `problems` empty. Ambience: the space-centre day bed playing at 25 s and the VAB bed at the end, faded in, both at -12.3958 dB (the rule: 0.8 master x 0.5 music x 0.6 = -12.3958 dB). Doppler: the fallen stage's remote loops reached a shift of 0.318 (a 100 m/s-class radial speed); the controlled vessel's own loops stayed at exactly 1.
- **Found on the way:** the first run shifted the own engines by the full clamp (factor 2) because the harness camera stays at the pad while the rocket climbs; own sounds are now exempt.
- **Not done, and why:** other vessels burning (no vessel but the controlled one thrusts in the sim); crew, EVA and docking sounds (no clip is named by any data file); `EFFECTS` groups no module names (what triggers them is not in the data); the night space-centre bed, menu ambience and `SpaceAmbience02..04` (no time-of-day or menu hook chosen); listener effects (cockpit versus outside, low-pass) and occlusion.
- **Not run:** a listening test (no audio device), Linux and macOS, the full test suites beyond the targeted rule tests and the `sound` scenario.
