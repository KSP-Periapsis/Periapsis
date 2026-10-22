# 504 task — ambience beds and Doppler

Done in one pass; see `504-sound-ambience-doppler.md`.

1. `SoundRules`: `AmbienceContext`, `AmbienceClip`, `FlightAmbience`, `AmbienceLevel`, `DopplerPitch` (+ tests).
2. `MusicPlayer`: `PlayAmbience` layer on the music bus.
3. Wire the hub, the editor, leaving the hub and a flight in vacuum.
4. `FlightSound`: Doppler for other vessels' loops only.
5. `sound` scenario: ambience and Doppler checks; run with `--audio-driver Dummy`, temp roots.
6. Delete the backlog stub and its README row; record what stays undone in `known-bugs.md`.
