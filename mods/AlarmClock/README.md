# Writing a Periapsis mod: the alarm clock as the example

This folder is the alarm clock, written as a bundled Periapsis mod (plan 1808). It is also the reference example: copy it to start a mod, and read it in the order below. Each file
says in its own doc comments what the core does with it. The rules behind the layout are in `docs/07-architecture-decisions.md`, ADR-019 (mod support under `mods/`), and the
table of what a mod can touch is generated into `docs/42-modding-surface.md`.

## 1. What a mod is here

A mod is a folder under `mods/`:

```
mods/<ModName>/
  Sim/   Periapsis.Mod.<ModName>.csproj   the engine-free part: parts, saves, the session hooks (references data/ and sim/, no engine)
  Head/  (optional)                       what the presentation head draws or checks
```

The Sim project's assembly is named `Periapsis.Mod.<ModName>`. Two list files pull the projects in: `mods/Mods.props` (every Sim project) and `mods/Heads.props` (every Head
project). The game's head and the test and tool projects import them, so the mod's DLL is copied beside the program. Adding a mod is one line in `Mods.props`.

The alarm clock's Sim project is `Sim/Periapsis.Mod.AlarmClock.csproj`. Its line is in `mods/Mods.props`. Its Head project is `Head/Periapsis.Mod.AlarmClock.Head.csproj`, whose line is in `mods/Heads.props` (see section 8).

## 2. How the core finds the mod

The core never names a mod. At run time `ModPlugins` (`data/Mods/ModPlugins.cs`) looks at every loaded assembly whose name starts with `Periapsis.Mod.`, and at the DLLs of that
name beside the program. In each it creates one instance of every public, non-abstract class that implements `IPeriapsisMod` and has a parameterless constructor. The instances
are created once, in assembly-name order.

`AlarmClockMod` (`Sim/AlarmClockMod.cs`) is that class. It also implements `IPeriapsisModSession`, so `ModSessions` (`sim/Presentation/Mods/IPeriapsisModSession.cs`) finds it
among the installed mods and calls its session hooks (section 5).

## 3. Identity

`IPeriapsisMod` has three members that describe the mod (`data/Mods/IPeriapsisMod.cs`):

- `Name`: the name for reports. Required.
- `Id`: a stable id. It defaults to `Name`. The alarm clock sets `AlarmClock`, which names the owner of its requests (section 6) and its save file. Changing an id strands the
  saves and requests that already use it, so choose it once.
- `DisplayName`: the name in menus. Defaults to `Name`.

## 4. Save files: data that lives with each game

A mod that keeps data per game declares the file names in `SaveFiles`. The alarm clock keeps `alarms.cfg` (the original game's `AlarmClockScenario` node; the name is part of
the save format, so an older save still holds its alarms).

The core does three things with those files, without reading them:

- **Save points.** Each declared file is copied beside each save point as `<save>.<stem>.snap` (`alarms.cfg` gives `<save>.alarms.snap`, the name the clock always used).
  `GameFolder.ModSnapshotExtension` makes the name.
- **Revert.** Loading a save point copies the snapshot back over the game's file.
- **Moving and deleting.** A save point's snapshots move and go with it.

The copy is made whether or not the mod's state is in use, because a file copy never reads the contents.

The mod reads and writes its own file through `ModGameFiles` (`sim/Presentation/Mods/IPeriapsisModSession.cs`), handed to it by `Attach` (section 5). The clock's code is in
`Sim/AlarmClockMod.cs` (`Attach`) and `Sim/AlarmClockModel.cs` (`Parse` and `ToCfg`, the file's text). A run that belongs to no game gets a handle with no folder: reads
give null and writes do nothing, so the clock lives in memory only.

## 5. Session hooks: the mod inside a running session

`IPeriapsisModSession` (`sim/Presentation/Mods/IPeriapsisModSession.cs`) has five hooks. Each has a default that does nothing, so a mod takes only the ones it needs:

| Hook | When the core calls it | What the alarm clock does |
|---|---|---|
| `Attach(session, files)` | When a game starts or a save loads, before the first step | Reads `alarms.cfg` and subscribes the write-back |
| `OnStep(session)` | At the end of every step, in every scene (flight, map, space centre, tracking station) | Re-predicts the apsis and SOI alarms (throttled), fires the due ones |
| `LimitWarpRate(session, rate)` | Whenever the warp rate is set | Lowers the rate as an alarm nears, to 1x at it |
| `LimitStepSeconds(session, seconds)` | Whenever a skip to a time is made | Stops a step at the alarm |
| `NextStopUt(session)` | When the head plans a skip | Returns the next pending alarm's time |

The core takes the lowest warp rate and the shortest step that any mod allows. The earliest `NextStopUt` wins.

**Per-session state.** Keep state in a table keyed by the session, never in a static field. `AlarmClockMod.StateOf` uses a `ConditionalWeakTable`, so the clock of one game never
reaches another, and a test that runs two sessions in one process stays apart.

**Cost.** A hook runs on every step, so it must be cheap when there is nothing to do. `OnStep` returns at once with no alarms, and it does the path work only on the throttle
(`RepredictWallMilliseconds`, 500 ms of wall time).

## 6. Requests to the head

The session has no window and no sound. A mod that needs them posts a request, and the head acts on it:

- `session.PostModRequest(modId, kind, payload)` queues a request. The alarm clock posts `fired` with the alarm.
- `session.TakeModRequests(modId)` takes one mod's requests and leaves the others queued. The head drains its own kind each frame.
- `session.RequestWarpReset()` asks the head to put its warp back to 1x. The head reads it with `TakeWarpKillRequest()`. An alarm with the kill-warp action uses it.

The core does not know what `fired` means. The head of the alarm clock does (section 8).

## 7. Messages

An alarm posts its message through the session, as any part of the game does: `session.PostMessage(category, severity, title, body, toast: true)`. The toast shows in every
scene. The clock's words are the `#PERI_al_*` keys of `data/Strings/*.cfg` (section 9).

## 8. The head: window, rail entries and sound (`Head/`, plan 1808 pass A)

The clock's drawing is in `Head/` (`Periapsis.Mod.AlarmClock.Head`): `AlarmClockHead.cs` (the mod head), `AlarmClockWindow.cs` (the window). The head references
`godot-modapi/` (the UI kit and the contribution seams) and this mod's Sim project, never the Godot head (`godot/`), which imports `mods/Heads.props` and so
must not be referenced back (that would be a project cycle). ADR-019, amended in `docs/07`, records the rule.

The head side of a mod is an `IModUiHead` (in `godot-modapi/Mods/ModUiContributions.cs`, which extends `IPeriapsisModHead`):

- `Tools` is the contribution list. A tool names its label and tooltip keys, gives its icon (`ToolIcons.FromSvg`), the screens it appears on (flight rail, hub rail,
  station top bar) and a factory that makes its window for one screen (`ModToolSite`). The head draws the buttons and opens the windows (`ModToolWindows`).
- `HandleRequests` takes the requests the mod's session posted (section 6). The clock's `fired` requests play the sound through the sound hook (`IModSoundHost`,
  which the head implements), and open the clock's window on the screen the player is on (`IModUiHost.OpenTool`).
- The head is found through `ModHeads.Installed`; `ModUi.Dispatch` hands each mod's requests to its head. The Godot head names no mod.

The harness scenario `alarm-clock` is still in the Godot head (`godot/Scripts/Harness/Hub/AlarmClockCheck.cs`) and calls the clock through the same names.

## 9. Words and translations

The clock's text is the `#PERI_al_*` and `#PERI_tool_alarms*` keys in `data/Strings/*.cfg`, the core's string tables (seven languages). A mod does not yet have its own string
files; moving them is the open part of plan 1808 (Block 5). Until then a new mod's text goes in the core tables like any other core text, and its name is English.

## 10. Switching a mod on or off

There is no switch yet. The owner decided (2026-11-19) that on `main` the bundled mods load like any other and the Mods menu gets no row for them. A future enable gate would
read the saved enabled set (`data/Settings/EnabledModsSettings.cs`).

## 11. Checklist for a new mod

1. Copy `mods/AlarmClock/Sim/` to `mods/<NewMod>/Sim/`; rename the project, the assembly and the namespace to `Periapsis.Mod.<NewMod>`.
2. Implement `IPeriapsisMod` (and `IPeriapsisModSession` if the mod needs session hooks) in one public class with a parameterless constructor.
3. Give the mod an `Id` that is stable from the first release.
4. Add one `ProjectReference` line to `mods/Mods.props`.
5. Add the mod's tests to a test class in `tests/Periapsis.Sim.Tests` (the alarm clock's are in `AlarmClockTests.cs`), referencing the mod's namespace.
6. Build: `dotnet build` of the solution must show no new warnings. Run `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`.
7. If the mod has a head, add its project under `mods/<NewMod>/Head/` and one line to `mods/Heads.props` (see section 8 for the current state of heads).
8. Regenerate the modding-surface tables with `tools/modding-doc.ps1 -Write` (or the `.sh` script), so `docs/42-modding-surface.md` and `docs/43-mod-compatibility.md` list it.

## 12. Where the rest of the rules are

- `docs/07-architecture-decisions.md`, ADR-019: one folder per mod, one registry, `mods/Mods.props`.
- `docs/42-modding-surface.md`: generated: what the core lets a mod touch.
- `docs/43-mod-compatibility.md`: generated: the mods the game runs and their status.
- `docs/plans/1808-alarm-clock-as-mod.md`: why the clock is a mod, and what is still open.
