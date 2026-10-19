# 364 - Message system in the space centre and the flight, and what happens to a craft left flying after a bail-out

**Status:** DONE (2026-10-19). Godot only for the window (Unity is frozen, ADR-017); the log, its file and every post are shared in `sim/`.

## Goal

Owner request: a message system. A message icon in the space centre and on the flight tool rail with an unread count opens a movable message window (plan 363's base): newest first, each with a
category/severity icon, title, game date and body; read and unread, delete one, clear all. The log is shared, kept per game, and has an API to post to. Posts for a vessel destroyed or removed
while unattended (with the reason), a vessel recovered (crew returned), crew lost, missing or back in the roster (by game mode, plan 344) and a vessel terminated, with hooks for contracts and science.
Also: find out exactly what happened to a craft left flying after the crew bailed out, make that removal say why, and make sure landed or splashed craft are kept.

## What happened to the craft left flying (the investigation)

Reproduced in a test and in the harness (Kerbal X at 800 to 3000 m and 60 to 150 m/s, the first crew member goes outside). Nothing in the space centre or the tracking station touches it: the hub
and the station freeze the session (`Frozen`), and a station warp is refused while a craft is in the air (`ClampWarpRate`); the harness lists the craft in the station right after returning to the
space centre. The removal is **the flight's ground check, once the player has left the craft**:

- A non-controlled vessel that is not held on the ground is either in the loaded area (within 200 m of the controlled one, unpacked, stepped with aero and gravity) or on rails.
- In the loaded area it reaches the ground through `LandDebris` (impact cascade: a total loss is removed with `RemoveDebrisVessel`, a survivor is held on the surface, `HoldPieceOnSurface`).
- On rails, `CaptureRailsDebrisRadii` and `DestroyRailsDebrisBelowSurface` destroy any vessel whose path ends below the surface (`RemoveDebrisVessel`, the toast "Stage debris destroyed").
  A craft falling on its own (no chute, nobody aboard flying it) is on that path from the first step: **25 s after the bail-out from 3000 m the craft is removed**, and the crew still aboard are lost with
  it (`World.LoseAllCrew`; in sandbox they are back in the roster at once). Its toast, "Stage debris destroyed", read like a dropped stage and was gone in 2 s; the vessel was just missing from the station.
- **Landed and splashed craft are kept.** A craft at rest is `LandedBodyFixed` (held) and both checks skip it; a craft that settles on the sea comes to rest at the sea-level contact radius
  (`SurfaceQuery.ContactRadius`) and is held the same way. Tests: Kerbal X left on the pad (still listed and landed after 120 s of flight time and an hour of rails) and a pod left floating in the open sea
  (still listed after 120 s), neither with a vessel message.

No behaviour of the removal changed (the owner is fine with the cleanup); it now says why.

## Solution

1. **Shared log** (`sim/Messages`): `MessageLog` (post, newest first, unread count, set read, mark all read, delete, clear, 200 kept, `Changed`, a line file `messages.cfg` that survives bars, backslashes and
   line breaks and skips bad lines), `GameMessage(Id, UniversalTime, Category, Severity, Title, Body, Read)`, `MessageCategory` (General, Vessel, Crew, Contract, Science) and `MessageSeverity`
   (Info, Good, Warning, Critical). `MessageTexts` holds every sentence the session posts. `GameFolder.ReadMessages/WriteMessages` keep the file in the game's folder next to `windows.cfg`: per game, not per save
   point, so a quickload does not take a message back and a crash loses none.
2. **Posting API**: `DemoFreePlaySession.Messages` (the log) and `PostMessage(category, severity, title, body)`, stamped with the session's UT. Hooks: a contract or science system calls `PostMessage(MessageCategory.Contract | Science, ...)`;
   the categories, icons and tints already exist. `UseMessageLog` lets a head give the session its shared, persisted log.
3. **Posts** (all in the sim, so every head gets them): `RemoveVessel` Recover ("Recovered: X", good, the crew back in the roster) and Terminate ("Terminated: X", warning, crew by mode); `RemoveDebrisVessel`
   ("Lost: X" with the reason: "hit the ground at N m/s while unattended" inside the loaded area, "came down through the atmosphere while unattended and was destroyed at the ground" on rails; dropped stages
   (effective type Debris) stay silent); `RecordCrewLoss` ("Crew lost: A and B (X)", critical; "Back in the roster at once" in sandbox, "Missing until <date>" in career and science); the respawn
   release in `Step` ("Back in the roster: A", good); the crash of the controlled craft ("Destroyed: X", critical). A person outside who dies posts the crew message only.
4. **Window** (`Ui/MessagesWindow`, a `DraggablePanel`, key `messages`, kit style): header with unread count, Read all, Clear all, X; one row per message: icon of the category (vessel, crew, contract, science, info) tinted by severity,
   an asterisk and the full text colour while unread, the game date (`TrackingStationModel.FormatUniversalTime`), the body, Read (only while unread) and Delete. It rebuilds only when the log changes.
5. **Icons**: the flight rail's seventh button "Messages" and a pill at the top right of the space centre, both with a red count badge (`UiKit.AttachBadge`, hidden at 0, "9+" above nine). `Ui/MessageStore` holds the one log in force,
   loads it from the game's folder when the flight node starts (`Boot` calls `Use` and `UseMessageLog`) and writes it on every change.

## Not done / differences

- No toast per new message (the existing flight toasts stay as they were); the badge is the signal.
- Messages are per game: a revert or a quickload does not remove the messages posted after the save point.
- Nothing posts for contracts or science yet; the API and the icons are there.
- The tracking station has no message icon (the request was the space centre and the flight).

## Outcome (2026-10-19)

Harness `inbox`, `-saves`/settings in temp folders (no real save touched), 1600 x 900, exit 0, about 35 s: a new game's space centre shows no badge; three posted messages give "3" and a real click on the icon opens the
window with three rows newest first, the game date and the body; real clicks on Read (3 -> 2 unread), Delete, Read all and Clear all each change the rows, the badge and `messages.cfg`; Kerbal X launched, the rail
button carries the same count and opens the same window; the bail-out at 800 m with the chute open, back to the space centre at once (the station still lists the craft), resume, the craft removed by the ground: the log
holds "Lost: Launch Vehicle" (came down through the atmosphere while unattended) and the crew lost with it, the rail and hub badges count them, the hub window lists them and the station no longer lists the craft; a new
flight from the game reads the same titles and read flags back; Kerbal X launched again and recovered from the pause menu posts "Recovered: ..." with the three crew back in the roster. `windows -windows-phase drag` and `hub`
still pass with the longer rail. Shots `inbox-hub.png`, `inbox-flight.png`, `inbox-lost.png`, `inbox-reloaded.png`, `inbox-recovered.png`.

Tests (`Messages364Tests`, values by hand): post order, ids, unread, read, delete, clear and the cap; file round trip with bars, backslashes and line breaks; bad lines; the per-game file; every text; recover and terminate (sandbox and
career); crew lost in both modes and the career return message; a dropped stage silent; the hooks; the bail-out removal with its reason and the crew message; landed craft kept; floating craft kept. `dotnet test Periapsis.sln` once, install-backed (result in the merge report).
