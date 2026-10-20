# 399-sound-part-b.md — Sound, part B: Vorbis decoding, other vessels, RCS, parachutes, a crash, music (Godot head)

**Status:** DONE (2026-10-19), see Outcome. From the backlog stub `sound-part-b` (what plan 315 left out); the rest of that stub stays in the backlog. Unity is frozen (ADR-017): shared rules and `data/` only, no `unity/` edits.

**Fixes:** the known-bugs entry "Most engine sounds are silent: embedded Vorbis clips cannot be decoded" (removed 2026-10-21; plan 399 had already decoded 71 of 71 embedded clips and loose `.ogg` through `FsbVorbis`/NVorbis, the entry was left behind).

## Goal

Plan 315 played only PCM16 and loose WAVE clips. The 73 embedded Vorbis banks were silent: every engine ignition, shutdown and flameout voice, the jet loops, the ion engine, the vents and explosions, the parachutes and all the music but one. Decode them, and use what that opens: other vessels' engines heard by distance, RCS, parachute openings, a crash, the hub and editor music.

## Problem

- **Vorbis.** `docs/08` section 2.2.7: the banks carry Vorbis audio packets without the identification, comment and setup headers, so no standard decoder opens them.
- **What the data says.** The bank names its setup header by a CRC-32 (extra chunk type 11). The install has no loose copy of the headers and no FMOD library file of its own; `UnityPlayer.dll` carries them.
- **What the head lacked.** The director stepped the controlled vessel only; RCS thrusters, chutes and a crash had no voice; there was no music player or music volume.

## Solution

- **`data/Audio/FsbVorbis`**: `SetupHeaderTable.Scan` reads the player file at run time and finds the table of setup records by its shape (`docs/08` section 2.2.9: 191 records, 31 whole headers and 160 stripped ones rebuilt from a codebook part plus the bytes after it plus a k-byte patch), each verified by its CRC-32; the bank's packets and the headers become an in-memory Ogg stream that NVorbis (MIT) reads. `Fsb5Bank` exposes the setup id and the packets. `InstallAudioLoader` decodes embedded Vorbis and loose `.ogg`; the plan 315 stand-ins are removed (the embedded `sound_rocket_hard` and `sound_rocket_spurts` play as themselves). No header byte is stored in the repository and nothing is written to disk.
- **Rules (`sim/Presentation`)**: `SoundRules.DistanceGain` (full inside 40 m, 40 / d beyond, none past 5 km: project choice), `EngineSoundInput.DistanceMetres` and `Remote` (the director applies the distance, the head's player only pans), `RcsSoundSource` (a `ModuleRCS`/`ModuleRCSFX` part's `running` group, driven by the busiest thruster's duty), `ChuteSoundInput` (legacy `deploy` on `SemiDeploying`, `activate` on `Deploying`; roles `Deploy` and `Activate`), a crash one-shot (`sound_explosion_high`, project choice), the `Music` category and two track names (`KSP_MissionControlMusic` at the hub, `editorLoop01` in the editor, project choices).
- **Settings**: `SoundSettings.Music` (default 0.5), stored and carried like the other volumes; a Music slider on the General page.
- **Godot**: `FlightSound` adds other vessels' engines and chutes (the drawn ones from `OtherVesselNodes`, keyed by vessel and part, placed at the part), RCS and chutes of the controlled vessel; `MusicPlayer` (worker-thread decode, looped, 1.5 s fades) called at hub entry and exit and at editor open and close.
- **Harness**: `sound` extended (remote engines forced to burn for 6 s, the music tracks).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Audio/FsbVorbis.cs`, `Fsb5Bank.cs`, `InstallAudioLoader.cs`, `data/Periapsis.Data.csproj` | New / modify | Vorbis decoding, NVorbis |
| `data/Parts/PartSoundData.cs`, `data/Settings/SoundSettings.cs`, `GameSettingsStore.cs` | Modify | Deploy/Activate roles, the music volume |
| `sim/Presentation/SoundRules.cs`, `FlightSoundDirector.cs` | Modify | Distance, RCS, chutes, crash, music category |
| `godot/Scripts/Audio/FlightSound.cs`, `MusicPlayer.cs`, `SoundCheck.cs` | Modify / new | Players, music, scenario |
| `godot/Scripts/Boot.cs`, `Hub/Boot.Hub.cs`, `Settings/SettingsService.cs`, `Ui/SettingsGeneralPage.cs` | Modify | Wiring, music slider |
| `tests/Periapsis.Data.Tests/AudioTests.cs`, `tests/Periapsis.Sim.Tests/SoundRulesTests.cs` | Modify | Census and rule tests |
| `docs/08`, `docs/29`, `godot/README.md`, the backlog | Modify | Format, readings, scenario, stub |

## Verification

The census over every embedded Vorbis clip (decoded length against the bank's frame count), unit tests with hand values, the `sound` scenario, the regression list, `dotnet test`. Numbers below.

## Outcome

Numbers (2026-10-19/20; every harness run used temp saves, content settings, game settings, cache and output folders; the owner's were not touched; nothing from the install was written to disk).

- **Clip coverage.** Embedded Vorbis: **71 of 71 clips by name decode** (73 banks; two names occur in two files), each to its bank's declared length (within 2 %), all audible, every one at blocksizes 256 and 2048 (`EveryEmbeddedVorbisClipDecodesToItsDeclaredLength`). With the 114 embedded PCM16 banks and the loose clips (plan 315), every embedded bank of the install now decodes (187 of 187), and the loose `editorLoop01.ogg` decodes through the same reader (58.3 s, 44.1 kHz stereo). The census over the engine roles of the 489 stock, Making History and Serenity parts: no voice is undecodable, none missing, none failed (plan 315 had 130 undecodable of 193).
- **Setup headers (`docs/08` section 2.2.9).** 191 records in the player file's table (31 whole headers, 160 stripped ones rebuilt), **191 of 191 verify by CRC-32**; the table holds 161 distinct ids and all 22 that the banks name are found.
- **What plays now.** Engines: the real `sound_rocket_hard`, `sound_rocket_spurts`, `sound_jet_low`, `sound_IonEngine` loops (the plan 315 stand-ins are gone), the engage (`sound_vent_medium`), disengage (`sound_vent_soft`) and flameout (`sound_explosion_low`) voices, in the `sound` run 14 engage, 5 disengage and 4 flameout voices actually playing, none unplayable. The jet deep loop, vents and explosions the parts name are decodable. RCS: the `running` group of `ModuleRCS`/`ModuleRCSFX` parts (ten stock parts) as one loop at the busiest thruster's duty (unit-tested; Kerbal X has no RCS part, so the run holds 0 RCS loops). Parachutes: `deploy` and `activate` on the opening phases (unit-tested; the `sound` run lists the chute, no opening). A crash plays `sound_explosion_high` once (unit-tested). Other vessels: their engines are heard by distance. Music: the hub plays `KSP_MissionControlMusic` and the editor `editorLoop01`, looped, faded, under the new Music volume (default 50 %, a slider on the General page). Ambience: the space-centre, space and tracking-station ambience clips decode now but no context plays them (backlog).
- **Tests.** `dotnet test` with `PERIAPSIS_KSP_INSTALL` set: Data 1279 passed, Sim 3518 passed (the Sim suite took 28 min on the loaded machine), 0 failed. New: the Vorbis census (71 of 71, blocksize tally), the setup table and the loose `.ogg` in `InstallClipsDecodeToTheirDeclaredShape`, `SoundRulesTests` (distance gain, a remote engine by distance and beyond range, the RCS duty loop, chute and crash one-shots with the first frame only recording, the music gain), the music setting round trip. sim and data built for net8.0 and netstandard2.1, godot built.
- **`sound` scenario (Godot, Kerbal X, 41 s, 2,460 frames checked, no audio device).** 0 loop-set mismatches, volume error 1.0e-4, pitch error 5.8e-8, no clip unplayable. Remote engines (the fallen stage and its twin, forced to burn from 33 to 39 s because the frame does not say whether another vessel burns): 300 frames, 600 remote loops checked, each node volume within 1.5e-8 of the rule at 98.6 to 643 m. Music: the hub track playing at 25 s and the editor track at the end, both at -7.9588 dB (the rule: 0.8 master times 0.5 music), fade complete.
- **Regression (Godot):** `settings` (rebind phase; the Music slider is on the page, Unity-read values [0.5, 1, 0.8] unchanged), `hub`, `launch` and `staging` exit 0.
- **Found on the way.** The setup headers are not stored in the bank, and a stripped record's rebuilt header was first thought to be a contiguous slice of the player file; the CRC-32 showed it differs from the slice in exactly one byte (`docs/08` section 2.2.9). A background `dotnet test` started from a shell that then returned was killed silently; the Sim suite was rerun as a background task.
- **Decisions the owner may want to change.** (1) The distance rule (full inside 40 m, inverse beyond, silent past 5 km), the crash clip, the two music tracks and the music volume default are project choices. (2) Another vessel's engines are silent in normal play: the frame carries no burn state for them (backlog). (3) RCS is one loop at the busiest thruster's duty, not one per thruster. (4) `EFFECTS` groups no module names are still not played.
- **Not run:** the Unity Editor (frozen), a listening test (a harness window has no audio device, so what the clips sound like is unheard), Linux and macOS, `boot` and the other scenarios outside the list above.
