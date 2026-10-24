# 617-missing-sounds.md: the ambience beds plan 504 left out (Godot head)

**Status:** DONE (2026-10-24). Owner pre-approved. Unity is frozen (ADR-017).

## Goal

The install's embedded ambience clips that plan 504 did not hook up: `KSP_SpaceCenterAmbienceNight`, `KSP_MenuAmbience`, `KSP_SpaceAmbience02..04`. The others in the known-bugs entry stay undone: no install file names a clip for crew/EVA, docking or the 104 unnamed `EFFECTS` groups, and no other vessel burns in the sim.

## Solution (where each plays is a project choice; the original's mapping is not in the data)

- `SoundRules`: `AmbienceContext.Menu` (`KSP_MenuAmbience`), `SpaceAmbienceClip(variant)` (the four space tracks, wrapping), `IsNightAtHub(sunElevationDegrees)` (below the horizon).
- Hub (`Boot.Hub.cs`): `HubAmbienceClip()` reads the sun elevation at the pad (`Sun.DirectionToSun` against the camera's up) and picks day or night; asked on entry, on closing an editor and every hub frame (not while an editor is open), so the bed changes at dusk and dawn over the 1.5 s fade.
- Flight (`Boot.cs`): each entry into vacuum takes the next of the four space tracks.
- Menu (`BootFlow.cs`): a `MusicPlayer` of its own plays the menu bed under the music volume while the start menu is up and fades it out as a game loads.
- `sound` scenario: six extra beds (night, menu, space 1 to 4) asked in turn from 41 s, each read 4 s later: clip, playing, fade, volume against the rule.

## Outcome

- `SoundRulesTests` gained the menu, night and variant-wrap rule test.
- `sound` scenario (Kerbal X, 66 s, `--audio-driver Dummy`, temp saves and settings): all six extra beds held the asked clip, playing, fade 1, volume -12.3958 dB (the rule: -12.39577); `problems` empty, `failed` false.
- Not run: a listening test; the live hub sun-elevation switch (the rule and the clips are measured, the hook reads the sun's direction the way the sky does); Linux, macOS.
