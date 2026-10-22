# 510 - Hub buildings seated on the ground, contract buttons pinned, contracts icon in the hub

**Branch:** `510-hub-buildings-contract-buttons`. **Fixes:** the owner reports of 2026-10-22 (buildings float at low levels, R&D visibly; Mission Control's Accept/Decline move with the contract).

## Problem

1. **Buildings float.** Every building stands on one ground plane, site-local y = 24.8 (`docs/17` section 5.3), and the pad's deck stands only its marker's height above it, which differs by level (0.035 / 2.303 / 4.9 m). The session's pad point is the level-3 deck (`ground + StockPadHeightAbovePlateauMetres`), and `Boot.BuildSiteFrame` anchored the whole site on it at any pad level. At pad level 1 the plane was therefore 4.8 m above the terrain, at level 2 2.5 m, at level 3 0.05 m below it. The hypothesis in the report (each level's model carries its own height) is refuted by the numbers below: the models agree with each other.
2. **Accept and Decline move.** They were in the right column below the rewards (one label per currency per reward), so their place followed the contract.
3. **Hub contracts access.** A left-hand "Contracts" text button; the owner wants the flight's icon in the right-hand button rail, and the left button gone.

## Measurements (test `FacilitySeating510Tests`, install-backed)

Per building and level, the y of the ground surface of the model (the mode of the vertices of its `*ground*` meshes, root transform not applied as the head does) against the node origin (the plane): AstronautComplex, VAB, SPH, TrackingStation, R&D, MissionControl, LaunchPad, Administration all at 0.00 to +0.16 m at every level (R&D 0.08, 0.08, 0.00). Lowest non-ground part: -0.26 m (R&D level 1) to -1.6 m (tanks, buried foundations). Crawlerway and the runway level 1/3 have no ground-named mesh (their lowest vertex is the piece's own 5 m skirt, 25 m for the runway). So the seating error is the plane's offset, equal for all buildings: 4.8 / 2.5 / -0.05 m at pad level 1 / 2 / 3.

## Change

- `Boot.BuildSiteFrame`: the pad (deck, craft rest point, runway strip) is moved to the deck of the pad's own level (`RelocatePad`, repin when a craft is on the pad): `ground + 4.85 + (marker.Y - level-3 marker.Y)`. The site stays anchored on the pad marker, so its plane lands on the terrain at every level. Level 3 is unchanged to the bit.
- `MissionControlWindow`: the rewards scroll in the right column and take the spare height; the notes and the Accept / Decline / Cancel buttons are a footer pinned to the bottom, outside the scrolling text.
- `HubView`: a rail button with `ToolIcons.Contract` under the message icon in the same right-hand pill, opening the same `ContractsWindow` (career games only); the left text button is removed.

## Outcome

- `FacilitySeating510Tests` (2 tests, install-backed): every building's ground surface is within 0.2 m of the plane at every level (denominator: 8 buildings x 3 levels with a ground mesh and over 50 vertices); the numbers above are its output.
- **Harness, run afterwards** (editor at `godot-build/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe`): `-harness career-ui` 1280x720 passes; its Mission Control picture shows Accept / Decline at the foot of the details column, the hub pictures show the Contracts icon under Messages and no left-hand button. `-harness launch` with Kerbal X: altitude at 30 s 3896.5028 m (reference 3896.50, unchanged; sandbox is level 3 where the pad does not move). `-harness facilities` (new career game, every building level 1, normal quality) passes with two new checks (the Contracts icon visible, one Contracts button); `facilities-hub-L1-1280x720.png` shows every building flush with its apron. A close, well-framed R&D picture was not obtained (the hub camera ignored a harness distance change), so the seating is shown for the whole site, not R&D alone.
- `godot/` builds (0 errors). **Earlier note, superseded above:** no Godot editor binary exists on the machine this was done on (searched the user profile and the repo), so `-harness career-ui`, the R&D screenshot and the hub contracts-icon run were not made. The seating fix follows from the measured plane offset (4.8 / 2.5 / -0.05 m at pad level 1 / 2 / 3 become 0), but is unseen in a picture; the footer and the rail button are likewise unseen. These three checks are the first thing to do on a machine with the engine.
- Not changed: terrain slope under a building's own footprint (the site flatten covers the plateau); Crawlerway and the runway level 1/3 have no ground-named mesh, so their seating is the plane's only.
