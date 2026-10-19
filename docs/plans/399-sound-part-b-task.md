# 399 task — Sound, part B: Vorbis decoding, other vessels, RCS, parachutes, a crash, music (Godot head)

Read `AGENTS.md` (Unity is frozen: no `unity/` edits; harness runs use temp roots `-saves`, `-content-settings`, `-game-settings`, `-out`; never redistribute game content, audio and the setup headers are read from the install at run time and nothing is written to disk), `docs/plans/how-to-implement-a-plan.md`, `docs/plans/315-sound-part-a.md`, `docs/08-archives-and-audio.md` section 2.2, `docs/29-part-effects.md`. Branch `399-sound-b`.

## Blocks

1. **Vorbis in `data/Audio`**: `FsbVorbis` (the bank's packets wrapped into an in-memory Ogg stream with an identification header, a comment header and the setup header, read by NVorbis, MIT), `SetupHeaderTable` (the setup headers found in the install's `UnityPlayer.dll` by the table shape, each checked by its CRC-32), `Fsb5Bank` (the setup id and the packets), `InstallAudioLoader` (embedded Vorbis and a loose `.ogg` decode; the part A stand-ins go).
2. **Rules in `sim/Presentation`**: other vessels' engines through `SoundRules.DistanceGain`, RCS as an engine source (`RcsSoundSource`), parachute openings (`ChuteSoundInput`, roles `Deploy` and `Activate`), a crash one-shot, the music category and the two track names.
3. **Settings**: `SoundSettings.Music` (default 0.5), stored with the other volumes; a Music slider on the General page.
4. **Godot head**: `FlightSound` for other vessels (placed at the part, the player does not attenuate again), RCS and chutes; `MusicPlayer` (hub and editor tracks, decoded on a worker thread, fading); `sound` extended.
5. **Tests**: every embedded Vorbis clip decodes to its declared length; the table is found; hand values for the new rules and director; `sound` and the regression list.
6. **Docs**: `docs/08` section 2.2.9, `docs/29`, the backlog stub trimmed.

## Acceptance

- [ ] All embedded Vorbis clips decode (denominator in the Outcome), each to its bank's frame count within 2 %
- [ ] Stripped setup records rebuilt and verified by CRC, whole and stripped counts reported
- [ ] Rules and director tested with hand values
- [ ] `sound` passes: engine, one-shot and remote loops equal the rules; the hub and editor tracks play at the music volume
- [ ] `dotnet test Periapsis.sln` (or the named classes if the machine is too slow); sim built for all targets, godot built
- [ ] Owner's real saves and settings untouched; nothing from the install written to disk
