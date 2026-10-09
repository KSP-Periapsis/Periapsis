# 097-stock-craft-names.md — Stock craft fly under their real names

**Status:** DONE (2026-10-09). Craft names resolve through the install dictionary (file name as fallback) on every
spawn path, and keyed names in old saves are renamed on resume.
**Branch:** `097-stock-craft-names`
**Fixes:** known-bugs "Stock craft vessel names show as `#autoLOC_…` keys", and records that plan 095 fixed
"Rigid-part graze recorded as an impact on every frame for an SPH rover".

## Goal

A stock craft launched from the install's `Ships/` folder shows its display name ("Kerbal X" style, from the
install's dictionary) everywhere a vessel name appears: the staging readout, vessel lists, map labels, the tracking
tool, quicksaves and `<name>-debris` pieces.

## Problem

- Stock `.craft` files name the ship with a localisation key (`ship = #autoLOC_501232` for stock `Kerbal X`). Every
  spawn path names the vessel with the raw header: `CraftSpawn.ToSurface`/`ToCircularOrbit`/`CircularBookkeepingAt`
  take `craft.Ship` directly (`sim/Vessel/CraftSpawn.cs` lines ~135, 264, 278).
- The session does have the dictionary (`DemoFreePlaySession.Localization`, plan 062), but the host sets it after
  `Create` returns (`DemoFreePlayHost` ~line 447), so the first spawn could not use it even if it tried.
- Resumed flight saves written before this plan store the key as the vessel name.

## Solution

- **One resolver in the session**: a vessel name from a craft is the dictionary value of an `#autoLOC` key in
  `en-us` (the language every other lookup uses; `PartNameResolver` is the pattern to copy). If the key is missing
  from the dictionary, or there is no dictionary, use the craft file's name without extension. If even that is unknown,
  keep the key. A name that is not a key is unchanged.
- **The dictionary arrives before the first spawn**: `Create` takes the dictionary as an optional parameter and stores
  it on `Localization` before spawning; the host passes it there. The property setter stays for tests and the hub
  round trip.
- **Every spawn path names through the resolver**: `CraftSpawn`'s entry points gain an optional vessel name that
  overrides `craft.Ship`; the session passes the resolved name at each call.
- **Old saves**: setting `Localization` renames any existing vessel whose name is still a key (resolved key, keeping
  any `-debris` suffix). Add a `World` rename method if none exists.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Vessel/CraftSpawn.cs` | Modify | Optional vessel name |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Resolver; `Create` parameter; spawn call sites; setter renames |
| `sim/World/World.cs` | Modify (if needed) | Rename a vessel |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Pass the dictionary into `Create` |
| `tests/Periapsis.Sim.Tests/CraftNames097Tests.cs` | New | Resolver and spawn tests |

## Verification

- Unit: resolver cases (key present, key missing with file name, key missing without file name, plain name, null
  dictionary). Spawn on the pad with a toy craft whose `ship` is a key and a small dictionary text: the vessel is
  named by the dictionary value. Setter on a world holding `#autoLOC_x` and `#autoLOC_x-debris` renames both.
- Corpus (guarded): stock `Kerbal X` with the install's dictionary: vessel name is not a key and is not empty.
- Live: `LaunchStock("Kerbal X", "pad")`, `DescribeVessels()` and `DescribeStaging()` header show the name; stage the
  boosters off: pieces read `<name>-debris`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The resolved display name is a trademark-bearing string from the install | None | It is install data shown at runtime, never written into project text or tests' expected literals |

## Outcome

- `dotnet test`: Data 698/698, Sim 1796/1796 (13 new in `CraftNames097Tests`; the corpus test ran against the
  install and resolved a stock VAB craft's key to a 9-character name).
- Live: `LaunchStock("Kerbal X", "pad")`, release and booster staging. `DescribeVessels` lists the primary by its
  display name and the three clamp fixtures and two booster pieces as `<name>-debris`.
- Beyond the task: `FlightSession.WithName` (several paths rebuild the world vessel from the flight's name and would
  undo a rename), and the key rename also runs in `ApplyLoadedVesselState`, because a resume replaces the world's
  vessels after `Create`. The resolver is public (the sim project has no `InternalsVisibleTo`).
