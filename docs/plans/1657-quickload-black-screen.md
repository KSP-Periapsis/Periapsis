# Plan 1657: F9 gave a black screen with Esc dead

## Problem

Owner, 2026-11-14, career game with a mod list (mid-mission to the innermost planet): "F9 gave me a black screen, esc gave me nothing, 800 fps so nothing bogged down." The game loop was alive but no scene came back. The session's log had rotated out.

## Reproduction (not reproduced)

A new flow scenario, `-harness quickload`, loads a save point of an existing game as the pause menu's Load does, waits for the scene, presses F9 (`QuickSave.Load`), waits for the rebuilt scene, then checks Escape opens the pause menu. Run against a temp copy of the owner's game (never the original, never the player's saves root), with the staged loading screen on (`PERIAPSIS_LOADING=on`, as the player has it) and the reference install (the game's 28 listed mods are not installed there, nor in the install the owner plays with: 34 parts are left out with the usual message):

| run | first load | F9 | result |
|---|---|---|---|
| `-load-point quicksave` | flight, 32 vessels | flight, 32 vessels | passed, no error |
| `-load-point persistent` | space centre | flight | passed, no error |
| `-load-point quicksave -before-f9 map` | flight, map open | flight | passed, no error |

So the exception the owner hit depends on state of the long session that a fresh start does not have. It was not found.

## Cause of the black screen (whatever threw)

A load runs as an iterator (`Boot.LoadSteps`) driven one step a frame by `LoadingScreen.Drive` (or all at once in `Boot._Ready`). Only the save-reading step had a try/catch. An exception anywhere else escaped `LoadingScreen._Process`; the iterator then ended, `MoveNext` returned false, and the done callback marked the half-built scene complete. The loading screen went away after its ready timeout, `Boot._Process` returned early on the missing input and screens (so Escape did nothing), and nothing was drawn: a black screen at a high frame rate, exactly what the owner saw. The old flight is torn down before the new load starts, so there was nothing to fall back to.

## Fix (the fail-safe)

- `LoadingScreen.Drive` takes a failure handler; an exception in a step stops the load and goes to it instead of escaping. `Boot._Ready`'s unstaged path catches the same way.
- `Boot.FailLoad`: logs the exception with its stack (`load failed (<game>/<point>): ...`), sets `LoadError`, and tells the boot flow (`LoadFailed`); with no flow it goes to the menu or quits as `Leave` does.
- `BootFlow.RecoverFromFailedLoad`: a game's failed load goes on to that game's persistent save (`BootRequest.Fallback`, career rewound with it), which enters the space centre (plan 1511); the reason is posted there as a toast (`#PERI_boot_load_failed_title`, seven languages, with the exception text). A failure of that fallback, or of a load with no game, goes to the start menu with the reason. `LoadFailures` counts them.
- `PERIAPSIS_LOAD_FAULT=1` (harness only) throws in the middle of a quickload's build ("building the flight screens").

## Verification

`-harness quickload -load-game modded-career` against the temp copy, with `PERIAPSIS_LOAD_FAULT=1`: the F9 load fails, the game's space centre comes up with the message, `loadFailures` 1, Escape opens the pause menu: passed. Without the fault (three runs above): passed, `loadFailures` 0. The save is not copied into the test fixtures: it is the owner's game with install part names and its own vessel names; the check stays a harness run against a temp copy:

```
PERIAPSIS_LOADING=on godot ... -- -harness quickload -install <install> -saves <temp saves root> -content-settings <temp> -game-settings <temp> -load-game <slug> [-load-point quicksave] [-before-f9 map] -out <dir>
```

## Not done

- The exception the owner hit is unknown. With this plan it now shows as a toast in the space centre and as `load failed` with the full stack in `godot.log`; that line is what to send next time.
- A scene that finishes loading but throws every frame afterwards (plan 1599's kind) is not covered here.
