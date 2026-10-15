# Periapsis — Godot presentation head (experimental)

A second presentation head next to `unity/`, running the same `sim/` and `data/` (ADR-016, plan 258).
Unity stays the primary head. This one currently renders a flight scene: bodies as textured spheres,
height-mapped terrain near the home body (plan 261), the vessel from its `.mu` parts, the space-centre facilities from the install (plan 262), an orbit camera, flight keys
and the flight HUD (navball, readouts, hold buttons; plan 266; stage stack, time-warp bar, tool rail and resources panel; plan 267; part windows, flight messages and the heat indicator; plan 268). A launch to orbit can be flown from the keyboard and screen alone (the `ascent` harness scenario flies it).

## Engine: double-precision Godot 4.7.2 .NET, built from source

Official Godot binaries are single-precision, so the head runs on a build made with `precision=double`
and the .NET module. Build it once per machine (about 25 minutes on 16 cores):

```powershell
# Windows. Needs Python + SCons (python -m pip install --user scons), git, .NET 8 SDK and a C++ toolchain:
# MSVC, or llvm-mingw (https://github.com/mstorsjo/llvm-mingw, unzip anywhere, no admin needed).
powershell -File godot/build-engine.ps1 -WorkDir <folder outside the repo> -MingwPrefix <llvm-mingw folder>
```

```bash
# Linux / macOS (needs Godot's usual build dependencies; untested so far)
bash godot/build-engine.sh <folder outside the repo>
```

The script builds the editor, generates the C# glue, builds the `Godot.NET.Sdk`/`GodotSharp` packages and
copies them to `godot/.nuget-local/`. Set `GODOT_BIN` to the editor binary it prints.

`godot/nuget.config` takes `Godot.*` and `GodotSharp*` **only** from `.nuget-local/`, and restores into
`godot/.nuget-packages/`. nuget.org carries single-precision packages with the same version number, and
mixing the two fails at runtime, not at build time. After rebuilding the engine, the script deletes
`.nuget-packages/` so the next restore picks up the new packages.

## Build and run

```bash
dotnet build godot/Periapsis.Godot.csproj
```

```bash
"$GODOT_BIN" --path godot -- -install "<install root>" -craft "<install root>/Ships/VAB/Kerbal X.craft"
```

## Boot flow and saves (plan 272)

With **no arguments** the main scene is `Scripts/Boot/BootFlow.cs`: no valid install remembered shows the install-folder picker (Browse opens the engine's
native directory dialog; the choice is validated by the shared `InstallValidator` and remembered in the content-root settings file the Unity head reads
too), a valid one shows the start menu (Continue = newest save point of the most recently played game, New Game, Load Game = games, then their save
points, Change install folder). New Game creates the game in the saves root and enters the **space-centre hub** (plan 273, below); a save with no vessel enters the hub too. In flight **F5**
quicksaves and **F9** quickloads (the save point `quicksave` of the active game, the same files the Unity head writes and reads; no active game: the
`Sandbox` game). **Any** of `-install`, `-craft`, `-harness`, `-site`, `-shot`, `-run` skips the menu and boots straight into flight as before.
`-saves <dir>` replaces the saves root (also `PERIAPSIS_SAVES_ROOT`, read by the Unity head too), `-content-settings <file>` the content-root settings file
(also `PERIAPSIS_CONTENT_ROOT_SETTINGS`), `-game-settings <file>` the player-preferences file (also `PERIAPSIS_GAME_SETTINGS`; a harness run with neither uses `game-settings.json` in its `-out` folder, never the player's own) and `-cache <dir>` the derived cache the settings window shows.
Tests and harness runs always pass them, so the player's own games, settings and cache are never touched. The camera
pose in a save is distance and pitch (same meaning in both heads) and yaw (each head's own zero).

## Space-centre hub, craft picker and settings (plan 273)

**Hub.** The hub is the flight scene with the session frozen: the site of plan 262 under the home body and a camera orbiting the pad (676 m, 30 degrees, drag turns, wheel zooms up to 4.5 km). The facility under the cursor glows and a label names it; a short click is handled by the shared `HubFacilityRules`: the pad opens the craft picker (assembly-building craft, launched on the pad), or goes on with a flight in progress; the runway opens the picker with the hangar's craft (launched on the runway); the tracking station opens the map over a kept vessel; the other buildings show the same "not implemented yet" notices as the Unity head. The pick is spawned with `TrySpawnCraftAtSite` and the session unfrozen. `Scripts/Hub/`: `HubController` (front, camera framing), `HubView` (overlay), `FacilityPicker` (ray against the drawn facility meshes), `Boot.Hub.cs` (the mode switch, launch and return, part of `Boot`).
**Craft picker** (`Ui/CraftPicker`): the game's craft newest first, then the install's by name, de-duplicated (shared `CraftList`).
**Return to the hub.** The flight menu's **Space Centre** button saves the game's `persistent` save point (the active game only; a flight started from the command line belongs to no game and saves nothing) and freezes the flight behind the hub with its vessels kept; Resume flight (or a click on the pad) goes on, a pick replaces the flight.
**Settings** (`Ui/SettingsWindow`, opened by the hub's and the flight menu's Settings button and by Escape): General (install folder and a way back to the folder picker, UI scale applied as the window's content scale), Controls (every flight and camera action, Remap, conflicts reported by the shared `ControlsRules`, Reset), Graphics (this head's own options: window mode, vertical sync, antialiasing, sun shadows) and Cache (folder, counts and sizes, Clear cache). They are stored in the shared settings file: `Controls` and `Ui.UiScale` are read by the Unity head too, the Godot options live under `Heads.godot`, keys a build does not know are kept across a save. Flight input, F5/F9 and the map keys read the bindings (`KeyBindings`, `KeyMap` for the engine-neutral key names).

Arguments after `--`:

| Argument | Meaning |
|---|---|
| `-install <path>` | Reference install root. Falls back to the path saved by the Unity head's settings |
| `-craft <path>` | Craft file. Without it the session uses the probe fallback |
| `-site pad\|runway\|orbit` | Launch site (default pad); `orbit` is a circular orbit 100 km up (the `deploy` scenario). For `-harness site` it is also the site measured |
| `-run <seconds>` | Quit after this much real time |
| `-ui-accent <hex>` / `-ui-scale <factor>` | UI theme check (plan 266): the accent colour (for example `ff8a1c`) and the UI scale, set in `UiTheme` before the UI is built |
| `-shot <file.png>` / `-shot-after <seconds>` | Save one screenshot |
| `-harness <scenario>` | Run a scripted scenario and quit (below) |
| `-saves <dir>` / `-content-settings <file>` | Plan 272: the saves root and the content-root settings file (see above) |
| `-out <dir>` | Where harness output goes (default: Godot user data dir) |
| `-settle <seconds>` | For `-harness contacts`: how long the craft idles before the readout and (on the runway) the roll starts (default 2) |

Open the project in the editor with `"$GODOT_BIN" --path godot --editor`.

A launched craft is held at its spawn point until the space centre's collision is built (up to 180 s; the Unity host waits 20 s), then the session runs the facility contact probe after every step (plan 263, below).

The HUD's right side (plan 267): the stage stack (one card per stage, Δv from the sim, the next stage to fire outlined; Space stages), the time-warp bar (click a rate, or step with the arrows; the line above it names the rate in force and a refused request) and the tool rail (Resources opens the resources panel, and since plan 270 Manoeuvre opens the manoeuvre panel; Transfer, Docking, Crew and Vessels are disabled with a tooltip naming the roadmap step that brings them). Stage icons come from the install's stage icon atlas at run time through the texture catalogue, never copied.

Part windows (plan 268): a short, still click of the left mouse button (or a right-click) on a part opens its window at the cursor, a click on it again closes it; the part under the cursor glows. A world click closes every window that is not pinned (the `Pin` button keeps one open, at most 4 windows at a time, drag the title bar to move one, `X` closes). The window shows the part's resources, the deploy toggle, the thrust-limit slider of an engine, the info lines (temperature, engine thrust, sun, converters), the crew and the action buttons (Activate, Decouple, Deploy parachute, Go EVA, ...), exactly the rows of the shared `sim/Presentation/PartWindowModel`; a click runs the session's `ExecuteAction`. Nothing is picked while the cursor is over a panel or a window. Flight messages (the gear key's refusal, impacts, overheated parts, crew events) show for 2 s at the top left; the heat indicator (hottest part's temperature over its limit, hidden below 50 %, amber from 50 %, red from 80 %) sits under the altitude readout.

Map view (plan 269): **M** shows the map (the vessel's orbit, the bodies' orbits, the bodies as spheres at scale), M again returns to flight. **Tab** / **Shift+Tab** walk the focus through the bodies, then the vessels, then none; a double click on a body or the vessel's dot focuses it; a left drag turns the camera, the wheel zooms (12 % a notch on a craft). Details below.

Keys are fixed for now (`Scripts/FlightInput.cs`, the Unity defaults; the rules behind them are the shared `sim/Presentation/FlightInputRules`): Shift/Ctrl throttle,
Z/X full/cut, Space stage, W/S pitch, A/D yaw, Q/E roll, T SAS, R RCS, G landing gear, IJKLHN translate, B brake,
`,`/`.` warp down/up, `/` warp reset. Mouse drag orbits the camera, wheel zooms.

## Harness

There is no MCP bridge for Godot. Verify changes with the harness, which writes `harness-<scenario>.json`
and `harness-<scenario>.png`:

| Scenario | What it does |
|---|---|
| `selftest` | Frame-conversion checks only (`GodotFrames.SelfTest`), no window needed (`--headless` is fine) |
| `pad-idle` | 10 s on the pad, no input; altitude must not drift |
| `launch` | Full throttle, stage at 1 s, run to 30 s |
| `asymmetric` | 2 s on the pad from a fixed heading (default 0, from the north), for a craft with an off-centre radial part (e.g. `Ships/VAB/Orbiter One.craft`); the JSON `asymmetric` object compares the part's rendered screen side with the side the sim body-frame position predicts |

| `terrain` | 3 s on the pad, then the terrain measurements (plan 261): `terrain-west.png` (pad, looking west), 180 steady frame times, `terrain-high.png` (20 km up and 20 km east), and a ray cast down through the drawn triangles at three sampler points (site centre, a hill off the flatten, sea floor) against `BodyElevationSampler`. The JSON `terrain` object has expected, measured, diff and tolerance per point; the exit code is 1 if one is outside its tolerance |

| `site` | 3 s idle at `-site pad` or `-site runway` (plan 262), then waits for the space centre to finish building and measures it. JSON `site` object: `deck` (the point that must stand on the surface under the craft against the drawn surface, by ray cast: on the pad the sim's rest point, on the runway the lowest vertex; held to 0.1 m) and `runway` (the drawn `End09` marker against `ResolveRunwayBodyFixedPosition`, east/north held to 5 m; the `End09` to `End27` heading held to 090 deg +- 0.5). Writes `site-pad.png` (pad, assembly building behind) or `site-runway.png` (the plane on the strip). Exit code 1 if a held value is outside. The pad deck check is still outside after plan 263 and 264: the pad point is 0.12 m above the deck (the install's own marker). The runway one is inside since plan 264: the Aeris 4A's gear mesh now stands 0.036 m under the runway surface (it hung 0.97 m under before the wheel collider pose rule and the wheel posing) |

| `contacts` | `-site pad` or `-site runway` (plan 263): waits for the facility collision, idles `-settle` seconds (default 2), then writes the contact and wheel-load readout (`SessionDiagnostics.DescribeContacts`, the same text the Unity harness's `DescribeContactParity` prints: contact radius, vessel radius, per-wheel load and the surface it stands on). On the runway the run then goes on for 20 s at full throttle with one stage request; the JSON `contacts` object has `settled`, `end` (the same readout, plus the offset from the End09-End27 centreline, the nose and velocity headings, the ground speed) and a one-second `trace` |

| `gimbal` | Kerbal X, 6 s (plan 264): full throttle, stage at 1 s, nose-up held through the shared input rules. For every burning engine's gimbal node the angle from its rest pose, read back into the model's own axes, against the snapshot's deflection clamped to that nozzle's range (built here with Godot quaternions, not through the rule): held to 0.1 deg in angle and in orientation. JSON `partState`; `harness-gimbal.png` is a close shot of the engines. Exit code 1 outside |
| `wheels` | Aeris 4A, run with `-site runway` (plan 264): 2 s settle, then full throttle, one stage request and yaw held for 8 s. JSON `partState`: `gearGap` (lowest rendered vertex of the vessel against the runway surface under it at the end of the settle, held to 0.1 m; the lowest vertex per part and the wheel parts are listed), steering (node angle against `WheelSteeringAngleRadians`, held to 0.1 deg, the largest angle seen must exceed 1 deg), spin (node against snapshot, and the snapshot's spin advance against the distance rolled in the frames where that wheel was in contact divided by its radius, held to 10 %). `harness-wheels.png` is a close shot of the gear. Exit code 1 outside |
| `deploy` | Plan 265, run with `-site orbit` (no load on the gear): at 1 s the gear is retracted (`ToggleGear`) and every other deployable is deployed, at 2 s the lights of `ModuleLight` parts go on, at 8 s the gear goes down and the lights off again, at 9 s each sun-tracking panel is turned 1 rad away from the sun and left to seek it, 14 s in all. JSON `partState`: for every settled end (deploy fraction exactly 0 or 1) every node the clip drives read back into the model's own axes against the pose the clip's raw end keys give (held to 1e-5 model units, 0.01 deg, and the two ends must differ), the light nodes against `IsLightOn`, and for a tracking panel the angle between the facing axis and the sun: with the session's facing driving the pivot, and after the turn-away with the sun alone (the error must come back to the floor of a one-axis pivot, the angle between the sun and the pivot axis's normal plane, plus 1 deg). `harness-deploy-retracted.png` (gear up) and `harness-deploy.png` (gear down, or the deployed panels). Use a craft with gear (`Aeris 4A`) and one with a sun-tracking panel (`Viewmatic Survey Satellite`) |
| `chute` | Plan 265, Kerbal X on the pad: the chute phases are forced after each step (a chute that is open on the pad is cut by the sim's own rule at the next step): packed, semi-deploying, semi-deployed, deploying, cut, deployed; the canopy then trails along a forced airflow. JSON `partState`: cap and canopy visibility against `ChuteCanopyPose`, canopy scale (model axes) against `ChuteCanopyPose.SampleScale` and, at the end of each clip, the clip's last key values, and the angle between the canopy's long axis and the airflow (held to 1 deg). It is not a real descent. `harness-chute.png` |
| `linked` | Plan 265, Kerbal X on the pad: each fuel line's far end against its target anchor, against the link position of the craft file (the clone's frame at `PARTDATA pos`), the line's origin against the part origin, and the line length against the hand value `|pos|` times the part's model scale; all held to 1 cm. `harness-linked.png` |
| `variants` | Plan 265, Kerbal X on the pad: for each part with variant objects, every `GAMEOBJECTS` entry of the part's selected variant read straight from the part's config against the node's visibility (a shown shroud follows the shroud rule, `HasStackChildBelow`). `harness-variants.png` |
| `heat` | Plan 265, Kerbal X on the pad: the tint is forced to temperature ratios 0, 0.5, 0.75 and 1.0 on every part; each part's tint and overlay colour against the hand ramp (nothing up to 0.5, then (0.55, 0.08, 0.02) to (1.0, 0.45, 0.10) with alpha 0.8 at 1) and the overlay on every mesh exactly when the tint is on. `harness-heat-cool.png` (ratio 0) and `harness-heat.png` (ratio 1.0). Plan 268 adds the overheat indicator: the HUD is fed a readout of the first part with a temperature limit at the forced ratio (through the same `HeatWarning` rule the session's readouts go through), and at each ratio the indicator's level (hidden, amber, red), line ("Heat N %  title K K", written out by hand), bar fraction and colour are held to the hand values; `harness-heat-warning.png` (ratio 0.75, amber) |

| `navball` | Plan 266, `-site orbit` or `-site pad` (Kerbal X). Orbit: stability assist holds prograde, then normal, each until the rendered marker node (read through the ball camera) is within 2 px of the ball centre for a second (150 s limit); JSON `partState.phases` has the marker offset in pixels, the heading tab against `NavReference.HeadingPitchRoll` over the snapshot's frame-local vessel axes (rounded, must be equal), the pose's heading under the reticle, and that the opposite marker is hidden. Pad: nose up, the radial-out marker (the zenith) within 2 px of the centre, and the mean of the 15 by 15 centre pixels of the bare ball (markers hidden for the sample) nearer to the colour map's band around the painted zenith pole than to the opposite pole (and within 0.2). Writes `navball-ball-<hold>.png` (the ball viewport) next to `harness-navball.png`. Exit code 1 outside. The painted heading ribbon is read from the images by eye, not numerically |
| `staging` | Plan 267, Kerbal X on the pad: full throttle, one stage request at 1 s and one at 3.5 s (as the Space key sends them), 6 s. Every frame the stage cards are compared with the snapshot's `StageStack` rows (count, stage numbers and order, the active card is the row that fires next, delta-v text is `HudText.FormatStageDeltaV` of the row's number, tile count is the icon group count); at each request the JSON `partState.events` records the cards before and after (the active card must move down the stack, the fired stage's tiles are listed). Writes `staging-before.png`, `staging-after-<n>.png`. Exit 1 on any mismatch |
| `warp` | Plan 267, `-site orbit` or `-site pad`: presses the warp bar's buttons (the `pressed` signal, so the real handlers run). Orbit: 10x, step-forward (20x), step-back (10x), 5x; pad (throttle 0.5): 100x (must be refused, shown on the bar) then 5x. For each: warp in force, bar rate and text, the lit button, and universal time per simulated second over 1.5 s (within 5 % of the rate). Writes `warp-10x.png` (orbit) or `warp-refused.png` (pad). Exit 1 outside |
| `resources` | Plan 267, Kerbal X on the pad: presses the tool rail's Resources button, full throttle, one stage request at 1 s, 10 s. Every frame the panel rows are compared with a fresh `ResourceSummary` (names and order, the amount text, the bar fraction); the liquid fuel amount must fall; the rail must show Resources and Manoeuvre enabled and the other four disabled with a roadmap-step tooltip. Writes `resources-open.png`. Exit 1 outside |

| `partwindow` | Plan 268, Kerbal X on the pad (run it with `--resolution 1600x900` before `--path` for a shot with room for the windows). Every click is a synthetic mouse event pushed into the viewport (motion, press, release), so the real hover, GUI routing and `PartPicker` run. Hovers a fuel tank (the picker names it, the highlight is on its meshes, `partwindow-hover.png`); clicks an engine (its window opens, the title is the part title, the buttons and info lines are those of `PartWindowModel`, the thrust slider reads 100 %); clicks Activate (the engine is active in the session, at full throttle it burns at 100 % of its thrust); sets the slider to 50 % (the session's thrust limit for that part is 0.5, the thrust follows to 0.5 +- 0.1); drags the window by its title bar (it moves by the drag, +-1.5 px); pins it with a click; then pod, decoupler and parachute each get a pinned window; a fifth part opens nothing and closes nothing (cap of 4); a click inside a window over the vessel opens nothing; unpinning one and clicking empty sky closes that one and keeps the pinned ones; the close button closes. A part with no clickable pixel from the camera would be opened through the API and say so in the report. `partwindow-open.png` shows the four windows laid side by side with a part highlighted. JSON `partState.steps` lists each check. Exit 1 on any failure |
| `messages` | Plan 268, run with a craft that has no landing legs or gear (`Ships/VAB/Ariane 5.craft`) on the pad: the gear key goes through `FlightInput.Apply` as a `FlightKeyState` (the keyboard's path), the session refuses it ("no landing legs") and the message "Gear: no landing legs" must appear in the frame after the press, be fully opaque for 2.0 s +- 0.05, be visible 2.5 s +- 0.05 in all (fade 0.5 s) and be gone after; no other message in between. `messages-gear.png`. Exit 1 outside |
| `ascent` | Plan 268, Kerbal X on the pad: flies to orbit with player inputs only. The script reads nothing but what the HUD shows (`FlightHudSnapshot`: altitude, speeds, heading, pitch, apoapsis, periapsis, the vessel axes the navball is drawn from, the stage stack's fuel bars) and writes one `FlightKeyState` per frame for `FlightInput.Apply` (the keyboard's code), plus presses of the HUD's Prograde hold button. T only if the HUD shows the assist off, Z, Space; straight up to 600 m; the nose steered east along a pitch programme of altitude with W/S/A/D (error predicted 1.2 s ahead, 0.7 deg dead band); Space when the fuel bar of the stage that burns is empty; X at 80 km apoapsis and the Prograde hold; warp keys (a step at a time) up the ladder while there is time to the apoapsis; Z at 8 s before it and X when the periapsis clears the atmosphere top (70 km) by 3 km; then 2000 s of coast under 100x warp, after which apoapsis and periapsis must still equal the cut-off values within 1 km and the situation read Orbiting. The report has the final apoapsis and periapsis, flight time, the input log length (frames on which the key state changed), the frames with a key down, stage presses and an event list; `ascent-climb.png`, `ascent-orbit.png`. Takes about 13,000 frames; exit 1 if any condition fails |

`pad-idle` also measures the launch clamps (plan 264): each clamp's foot (the lowest vertex of its truss) against the first drawn surface under it, held to 0.1 m, and `harness-pad-idle.png` is a close shot of a clamp tower.

| `manoeuvre` | Plan 270, Kerbal X with `-site orbit` (`--resolution 1600x900` before `--path`). Every click, drag and key is a synthetic event; the burn is flown with a `FlightKeyState` per frame through `FlightInput.Apply` and the HUD's buttons, reading the HUD and navball only. M; the pointer moved to where the orbit is T/4 ahead (the sim's own state, projected by the map camera): the preview dot must be within 3 px; a click there places a node at T/4 (3 s), the panel opens, the dot is on the point; a drag from the dot to T/2 retimes it (3 s); a drag to 3T/4 and a right press puts it back exactly. The plus-prograde handle is pulled 120 px for 50 frames (Δv must be 50 x 432 / 60 = 360 m/s) and Shift/plain/Ctrl clicks read off the panel bring it to +500 m/s. The drawn planned orbit read back from the mesh must have the apoapsis of the sim's own post-burn orbit (0.1 %) and the vis-viva hand value; a burn arrow is drawn. A second node on the planned orbit, Next/Previous, a right click on its dot (menu) and Delete. Then M back, assist, the Manoeuvre hold, Space, wait for the navball marker within 2 px for 1 s, warp up the ladder, Z at the burn start the bar shows (the bar's countdown against node time less half the burn), Ctrl below 60 m/s, X when the node is gone; final apoapsis/periapsis within 1 % of the plan. `manoeuvre-node.png`, `-ghost.png`, `-menu.png`, `-hold.png`, `-final.png`. Takes ~10,500 frames. Exit 1 outside |
| `quicksave` | Plan 272, Kerbal X on the pad with `-saves <temp dir>`: settle 2 s, **F5** (sent as a key event), 4 s at full throttle with one stage request, **F9**. The boot flow rebuilds the flight from the save point; before its first step UT (1 ms), vessel count and the primary's body-relative position (1 cm) are compared with what F5 saw, and the craft must have moved more than 1 m. JSON `harness-quicksave.json`, `harness-quicksave.png`. Exit 1 outside |
| `boot` | Plan 272, `-content-settings <file that does not exist> -saves <dir> -pick-install <install>`: refuses to run without them. Drives the picker (empty, a folder without GameData, the install), checks the install is remembered in the settings file, seeds two games (or, with `-boot-load <slug>/<save point>`, uses the saves as they are), reads the Continue text, the games and the save points, then presses New Game (or loads that save point) and reports UT, vessel count and position of the flight (and of the resumed state before its first step); since plan 273 a New Game ends in the hub (no vessel, `enteredHub` true). `boot-picker*.png`, `boot-menu.png`, `boot-load.png`, `boot-flight.png`, `harness-boot.json` |
| `hub` | Plan 273, `-install <dir> -saves <dir> -content-settings <file>` (required; the settings file is written with the install): a new game enters the hub (no vessel, frozen); hover and a real mouse click at the pad's projected point open the picker (Kerbal X listed), Kerbal X is picked and must stand landed on the pad (one vessel); the flight menu's Space Centre button must save `persistent` and freeze the flight behind the hub; a pad click resumes it; back in the hub the runway is found on screen and clicked, the hangar's picker lists Aeris 4A, and it must stand on the runway with its nose on 090 degrees within 1. `harness-hub.json`, `hub-*.png`. Exit 1 outside |
| `settings` | Plan 273, two phases over one `-game-settings` file (also `-install -saves -content-settings -cache`, all required). `-settings-phase rebind` (default): Kerbal X launched, settings window from the flight menu, throttle up rebound to Y through Remap and a key event (file, conflict note, Escape cancel), Graphics set to 4x and shadows, the Cache page read and cleared on the temp folder, the UI scale set to 150 % (HUD pixel size, visible area and file). `-settings-phase verify` (a restart over that file): window at 150 % and 4x, Shift must not throttle and Y must, Escape opens the window showing Y. `harness-settings.json` / `harness-settings-verify.json`, `settings-*.png`. Exit 1 outside |
| `map` | Plan 269, Kerbal X with `-site orbit` (run with `--resolution 1600x900` before `--path` for shots with room). Every key and mouse action is a synthetic event pushed into the viewport. At 0.5 s the vessel is put on an ellipse (periapsis 120 km, apoapsis 800 km up); M; then the drawn vessel line is read back out of the uploaded mesh (middle of each pair of ribbon vertices, divided by the map scale, relative to the attractor) and its largest and smallest radius held to 0.1 % of a(1 +- e) of the sim's elements; the Ap and Pe markers' positions held the same way and their label texts against the text written out by hand; the ribbon width in pixels against the theme's. Then one wheel notch (distance must become 0.88) and a drag (yaw and pitch by the pixels times the theme's radians per pixel). Then a transfer ellipse whose far side is where the moon will be: the patch line must be drawn about the moon, start within 100 m of the end of the vessel's own line, and lie on and inside the moon's sphere of influence about where the moon is at the crossing (from an independent `ForwardOrbitPath` walk). Then Tab until the focus is the moon (the intermediate focus names are known by hand from the body list order; the map origin must be the moon's position), double clicks on the vessel's dot and the moon, and M back (the flight camera is current again). `map-home.png`, `map-transfer.png`, `map-moon.png`, `map-patch.png`. Exit 1 outside |

`pad-idle`, `launch`, `asymmetric`, `terrain`, `site`, `contacts`, `gimbal`, `wheels`, `deploy`, `chute`, `linked`, `variants`, `heat`, `partwindow`, `messages`, `ascent`, `map` and `manoeuvre` need a window, because they take screenshots. Every report also carries `facilityProbeMeanMs` and `facilityProbeMaxMs`, the wall time of the session's probe per step.

## Map view (plan 269)

The rules are shared and engine-free: `sim/Presentation/OrbitLines` (the LOD tier from camera distance over the focus body's radius, which orbits are drawn at which tier, when the vessel's own path is hidden, the sampled body orbits and the vessel's patched-conic path from `ForwardOrbitPath`, the cache that decides when a path is rebuilt, the Ap/Pe markers and their label text through `HudText`) and `sim/Presentation/MapCameraRules` (zoom limits per mode and focus, the distance on entering and leaving the map, the wheel notch, the focus cycle order). The Unity `OrbitLineRenderer` and `SolarSystemCamera` call them and keep the `LineRenderer` upload, widths, colours and the camera rig.
The Godot views are `Map/MapView` (state, input, the body spheres, the light), `Map/MapCamera`, `Map/OrbitLineNodes` (one triangle-strip ribbon per line, rebuilt per frame a fixed number of pixels wide) and `Map/MapMarkers` (kit dots and labels). The map is a second scene layer: everything of it is on visual layer 2, the flight scene on layer 1, each camera and light sees its own layer, so the flight world is neither drawn nor lit under the map and nothing is hidden. Positions are the world's inertial doubles relative to the focus, mapped to Godot axes and scaled by `MapCameraRules.MapDisplayFactor` (1e-6, the Unity map scale) only at the last step, after the sampler: the engine is double precision, the scale is for the depth range (the farthest planet is ~1e5 units out). Bodies are spheres at scale (never under 0.6 % of the camera distance, so a far moon is a dot) with the flight scene's colour-map materials. While the map is shown the flight camera, part picker and part windows step aside; the rest of the HUD stays, as in the Unity map view. Colours, widths and sizes are in `UiTheme`.
Differences from the Unity map, on purpose: the patch (the segment about the next body) is anchored at the crossing, where the body will be, so it joins the line before it (the Unity head draws it about the body's present position); focusing a body keeps the camera distance between 2.5 and 40 of its radii (Unity keeps the distance, which leaves it inside the star); a hyperbolic orbit gets a periapsis marker (Unity's marker code throws on one). Manoeuvre nodes are in plan 270, below.

## Manoeuvre nodes (plan 270)

In the map (M): a **left click on an orbit line** (the vessel's own or a planned one, within 30 px) places a node at that time and opens the manoeuvre panel; a dot shows where a click would put it. A **left click on a node's dot** selects it, a **drag from the dot** retimes it along its own pre-burn path (right press or Escape puts it back), a **right click on the dot** opens Delete / Execute (Execute applies the burn at once, as in Unity). The panel (Manoeuvre on the rail, or opened by a placed node): the nodes as rows (select, delete), and for the selected one prograde/normal/radial with a handle each side: pulled outwards a handle winds the axis on at `2 * pull * (1 + pull/150)` m/s per second, a click steps 5 m/s (Shift x20, Ctrl x0.1), Escape or a right press abandons a drag; prev/next, total, delete. Planned orbits are cyan lines (patch and transfer arcs in their own tints), the node's burn is an orange arrow, and the burn bar left of the navball shows the countdown and burn time, the three bands (active stage, later stages, shortfall) and the SHORT / STAGE cues. The Manoeuvre hold button (SAS column) turns the nose to the burn.
The rules are shared and engine-free: `sim/Presentation/ManoeuvreEditing` (closest time on a sampled path to a ray, retime clamp, drag law, click steps, selection walk, texts), `BurnInfo` + `BurnBarModel` (burn timing, rocket-equation time, the bar's bands and lines) and the planned-orbit lines, node markers, burn directions and pick paths of `OrbitLines` (the plan-hash cache rule too); the Unity `ManoeuvreNodeInteraction`, `ManoeuvreDeltaVPanel`, `OrbitLineRenderer`, `FlightHud` and `ManoeuvreTool` call them. Differences from Unity, on purpose: the closest point on a path is chosen by the angle at the camera and the time interpolated along the edge (Unity projected the camera position onto the edge, which is not the point under the pointer), the planned patch is anchored where the next body will be, nodes are placed in the map only (the Godot flight view draws no orbit lines), and the planned orbit is rebuilt on the main thread (200 samples a segment, at most every 0.2 s while the plan changes; Unity does it on a task). No warp-to-node: Unity has none either (the session's own auto-stop before the burn start does the work).

## Flight UI (plan 266)

The look lives in one class, `Scripts/Ui/UiTheme.cs` (palette, sizes, radii, font sizes, outline and glow, the UI scale and the scroll step floor of 300). `Scripts/Ui/UiKit.cs` builds the Godot `Theme` from it and the
few builders every screen uses (panel, pill, caption and value readout, button, bar, scroll). No screen names a colour or a size; the font is Godot's default, nothing comes from the install. `Hud` owns the theme over two instruments:
`Ui/NavballView.cs` (the ball in a `SubViewport` with its own world, the install's `NavSphere` and 2:1 colour map from `Ui/NavballAssets.cs`, unlit; markers from `Ui/NavballSymbols.cs`, procedural; the nose reticle, the bezel with
ticks and throttle arc, one heading tab, the speed-mode chip, the flanking velocity readouts) and `Ui/FlightReadouts.cs` (altitude and situation, the hold buttons, stage/UT/warp). The rules are shared: the ball turns and the markers
sit by `sim/Presentation/NavballPose` (display frame in `docs/23`), the text and the hold-button states are `sim/Presentation/HudText`; the Unity `Navball` and `FlightHud` call the same code. Plan 267 added the staging stack, time warp, resources and tool rail; plan 268 added the part windows, flight messages and heat indicator below. Not built yet: the mode chip's icon.

### Part windows, messages, heat (plan 268)

The rules are shared: `sim/Presentation/PartWindowModel` (the rows of a window, their texts and order, which actions are buttons, the deploy toggle and the thrust slider; Unity's `PartActionWindows` renders it too), `HeatWarning` (thresholds, level, line text), the message texts in `HudText` and `FlightMessageFeed` (which session events become messages, each said once), `BodyRoleNames`. The Godot views are `Ui/PartWindow` (one window: title bar with pin and close, drag, sections, buttons, the thrust slider; it rewrites values in place while the row structure is unchanged, so a button is never rebuilt between press and release), `Ui/PartWindows` (the open windows, the 4 cap, the 5 Hz refresh, the world-click rule, execution through `ExecuteAction`), `Ui/FlightMessages` (one toast pill, held 2 s then faded), `Ui/HeatIndicatorView` and `PartPicker` (ray against the drawn triangles with `MeshRayCast`, mapped to a part through `VesselNodes.PartIndexOf`; the hover glow is `PartHeatNodes.SetHighlight`, the next pass of the part's heat overlay). `FlightInput` takes its keys as a `FlightKeyState`, so the harness flies through the keyboard's own code.

## Facility collision (plan 263)

The head has no physics engine for the facilities. `SpaceCentreNodes` hands each extracted facility tree to
`sim/Collision/FacilityCollisionWorldBuilder`, which builds the colliders the Unity head builds (the set and the ground tags come
from `data/Scene/FacilityCollisionClassification`, one call for both heads) into a body-fixed triangle world with a BVH
(`FacilityCollisionWorld`). When the whole roster is built `Boot` attaches it with `DemoFreePlaySession.AttachFacilityCollision`; from
then on `Step` runs `FacilityContactProbe` (the Unity probe's algorithm: wheel rays with a lead ray, hull-point rays, swept collision
spheres, the support cast) and reports to the session as the Unity probe does. Capsule colliders are tessellated; there are no sphere
colliders in the install.

## Part state (plan 264)

Gimbal nozzles, wheels (steer, spin, suspension) and launch clamp towers are posed from the snapshot. The rules are shared and engine-free:
`sim/Presentation/PartPoseRules` (deltas in the model's own Unity-authored axes: pitch about X, yaw about Y, clamped to the nozzle's range; wheel steer
about Y, spin about X, suspension travel along -Y clamped to the stroke) and `sim/Presentation/LaunchClampRule` (tower scale from head height, release time).
`Scripts/PartPoseNodes.cs` captures each node's rest transform at build and composes the delta onto it every frame through
`GodotFrames.ModelRotationDelta` (F·D·F⁻¹, the delta conjugated by the import map; self-tested, check 13 of `selftest`).
`Scripts/LaunchClampNodes.cs` unfolds a clamp as the Unity presenter does, against the drawn facility surfaces (`SpaceCentreNodes.TryRayCast`) along the
site's up. A released clamp is not spawned as a fixture.

## Part animation (plan 265)

The rest of a part's state is posed from the snapshot by one small class per concern: `Scripts/DeployNodes.cs` (deploy clips and sun tracking; the clip is sampled on `sim/Presentation/ClipPose`, the target
resolution, clip time and stroke are `sim/Presentation/ClipTargets`, the tracking angle and rate are `sim/Presentation/SunTracking`, both over the shared `IClipTree` that
`GodotClipTree` implements on the built nodes), `ChuteNodes.cs` (cap, canopy scale and trail, `ChuteCanopyPose`), `LinkedMeshNodes.cs` (fuel lines and struts, `LinkedMeshPose`),
`PartVisibility.cs` (the engine shroud rule, then the variant objects of `PartVariantsData.VisibleObjects`), `PartLightNodes.cs` (lights are built switched off by `ModelBuilder` and the ones of a
`ModuleLight` part follow `IsLightOn`) and `PartHeatNodes.cs` (an additive overlay material on every mesh of the part, colour `HeatTint.TintFor`). Results are model-space TRS and reach the nodes through
`GodotFrames.ModelNodeTransform` (`GodotFrames.ToModelTrs` reads a node back; self-test check 14). `ModelBuilder` records each object's name in node metadata (Godot renames siblings that share a name),
builds the objects the file marks inactive hidden for a part with variants, and builds a light node for every spot or point light of a model. The wheels compose onto the deploy pose
(`PartPoseNodes.DeployPosedRest`) and their strut compresses back along the clip's stroke. Not done: plumes, fairings and cargo bay occlusion, the shader-level look of the heat glow (the tint is an overlay, not `_TemperatureColor`). `data/Parts/WheelColliderPose` is the wheel collider rule both heads share (plan 236): without it every gear hangs 0.93 m too low.
`PadGround.UpNormal` points about 166 degrees off the site's up on the runway, so head code that needs the up of the site uses the site node (`Boot.SiteUp`); logged in `docs/plans/known-bugs.md`.

## Terrain

`Scripts/TerrainNodes.cs` draws the quadtree chunks of a body that has a height map while the camera is within 1.17 body
radii of its centre (`TerrainDisplayRule`, shared with Unity). The quadtree, build queue, what is drawn, the mesh LRU and the
skirt depth are the shared `data/Geometry/TerrainChunkScheduler`; the Godot head only builds an `ArrayMesh` per chunk. Chunk
geometry is in the quadtree's mesh space and reaches Godot through one map, (X, Y, Z) to (X, Y, −Z), documented in the class
header. Not done yet: a disk cache of elevation grids, sun shadow on terrain, slope or height colouring.

## Space centre

`Scripts/SpaceCentreNodes.cs` builds the facilities (pad first, a 6 ms frame budget, one roster node at a time) under a site node that
is a child of the home body's spin root, so the body's spin carries it. Which nodes, in what order, at which tier (3) and what
they do is `data/Scene/FacilitySelection`; where the site is and which way it faces is `data/Scene/SpaceCentreSiteFrame`
(body-fixed east, up, north at the pad marker: site +X east, +Y up, +Z north), the same for both heads. The facility data comes
through `data/Scene/FacilitySiteSource`, textures through `Scripts/FacilityTextures.cs` (DXT1/DXT5 and RGBA; one crunched texture per
facility has no Godot loader and shows its flat colour), and the object trees through `Scripts/FacilityTreeBuild.cs`, with the
same single reflection on import as a part model. Texture rows are bottom first, so facility meshes flip v. Materials are
approximate: main texture and colour, alpha scissor, additive glows, and the ground splat as its grass texture. `PadGround` is
hidden once the pad is built and stays as the fallback when the install has no facility data. No collision yet (plan 263).

## Axes

Sim → Godot is `(x, y, z) → (x, z, −y)`, a rotation, not a mirror. `.mu` meshes are Unity-authored and get
one reflection on import. The reflection keeps the triangle order: Unity and Godot both cull clockwise-front, so reversing it turns meshes inside-out (plan 271 — they looked transparent for 13 plans while the maths test passed). Verify winding with a screenshot, and if in doubt compare `CullMode.Back` against `Front`. Everything goes through `Scripts/GodotFrames.cs`; see `docs/23` §1 and the
header of `Scripts/VesselNodes.cs` before changing either.

## C#

Modern C# (`net8.0`, nullable on). The Unity head's C# 9 limit does not apply here. Node scripts are
`public partial class`, one class per file.
