# 315 task — Sound, part A: engines, air, staging, clicks, volumes, both heads

Read `AGENTS.md` (harness runs use temp roots: `-saves`, `-content-settings`, `-game-settings`, `-cache`, `-out`; never redistribute game content, so audio is decoded from the install at run time and nothing is written to disk; targeted runs while working, the full `dotnet test Periapsis.sln` and the regression scenarios once at the end), `docs/plans/how-to-implement-a-plan.md`, `docs/08-archives-and-audio.md` section 2, `docs/29-part-effects.md` sections 2, 3.2 and 4, `docs/plans/godot/parity-audit.md` section 3. Branch `315-sound-part-a`.

## Blocks

1. **Decode in `data/Audio`**: `WavDecoder` (16/24/32-bit integer and 32/64-bit float), `Fsb5Bank` (PCM16 decoded, Vorbis reported), `AudioClipIndex` (every embedded `AudioClip` by name), `InstallAudioLoader` (path form to the loose file, bare name to the embedded clip, a short stand-in table for Vorbis clips it cannot decode).
2. **What a part declares, `data/Parts/PartSoundData`**: the `EFFECTS` audio nodes of the groups a module names, the legacy `sound_<clip> = <group>` keys, roles from the module keys and group names, curves as keyed points.
3. **Shared rules in `sim/Presentation`**: `SoundRules` (curve value, engine power, air gain, engine loop level, wind, volume gain), `FlightSoundDirector` (per frame: loops with final volume and pitch, one-shots at engine start, shutdown, flameout and staging, first frame records state), `EngineSoundSource`. The session counts stagings (`StagingSerial`, `LastStagingDecouplers`).
4. **Settings**: a `sound` category (master, effects, interface volume) in the shared settings file (`SoundSettings`, `GameSettingsFile.Sound`, `WithSound`).
5. **Godot head**: `Audio/FlightSound` (players from the director), sliders on the General page, `UiKit.Clicked` click hook, harness `sound`, and the `settings` scenario extended to the master volume.
6. **Unity head**: `FlightSoundPlayer` (sources from the director, fed by `PartVesselRenderer`), an Audio tab in `SettingsPaneUI`, `UiKit.Clicked`. Compile-checked offline at C# 9 against plugins built from this worktree; not run in the Editor.
7. **Tests**: hand values for the decoders, the part parse, the rules and the director; a census test over the install's parts and clips; `sound` and the regression scenarios.
8. **Part B** goes to the backlog stub `sound-part-b`.

## Acceptance

- [ ] Decoders and the part parse tested with hand values; the loader decodes the install's loose and embedded PCM clips to their declared shape
- [ ] Rules and director tested with hand values taken from the config curves
- [ ] Census test over the install's parts and clips (denominators in the Outcome)
- [ ] `sound` passes: every frame the nodes' volume and pitch equal the rules worked out independently
- [ ] Unity offline compile: no errors
- [ ] Settings round trip keeps the other categories; the volumes show after a restart
- [ ] `dotnet test Periapsis.sln` prints two `Passed!` lines; regression scenarios pass with temp files only
- [ ] Owner's real saves and settings untouched
