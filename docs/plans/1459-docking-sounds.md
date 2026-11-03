# Plan 1459: docking sounds

**Fixes:** the docking part of the known-bugs entry "Sound that is still missing" (removed there).

## Finding (OBS-2026-11-03 embedded audio clip bindings, from the format workshop)
A shipped-data study (owner-relayed, 2026-11-03) found:
- **Docking latch:** the clips `couple1` to `couple8`, loose files of the game's `Resources/sounds/` folder, loaded through the game database only, with no other referencer `[P]`. One is played at random each time a docking port latches.
- **Undock:** `sound_release_quick` `[H]`, a stand-in until an observation settles it. `sound_click_engage` is the other candidate `[H]`.
- The EVA jetpack and footsteps have no clip in the data; they stay silent (see known-bugs, observations Q-29-clips and Q-29-unnamed-groups).

## Change
- `sim/Presentation/DockingSoundRules.cs`: the clip names, `PickCouple(Random)` (1 to 8), `UndockClip`, `DockingSoundEvent`.
- `DemoFreePlaySession.DockingSounds.cs`: `NoteDockingSound` queues an event (`DockLatchCount`, `UndockCount`, `TakeDockingSounds()`); raised in `TryDockWithTarget` (every port capture, manual or magnet) and in `UndockAtPart`. A grapple's latch is not a port and stays silent. `World.TryDock`'s `DockResult` now carries the host port's id.
- `FlightSoundDirector.DockingShot`: the shot at the effects slider's level (effects bus, like the staging clip); `FlightSound.PlayDockingSounds` plays it at the port's node when the port is in the flown vessel's list, plain otherwise; the clips are preloaded with the booms.
- Tests: `DockingSoundTests` (seeded pick within 1..8, every clip reachable, shot clip and category, silent at zero, the session raises Latch on dock and Undock on undock).

## Left
The undock clip is a stand-in until an observation settles it. A dock or undock of a vessel that is not the flown one is silent (no other-vessel docking exists).
