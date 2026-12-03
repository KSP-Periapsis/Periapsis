# 1642: modhost slice 28 (the autopilot mod, the flight engineer and the alarm clock from their own DLLs; corpus-robust tests)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1642-modhost-mj-ker-kac`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1642-modhost-mj-ker-kac-task.md`. **Builds on:** plans 1638, 1639, 1640 (slice 26, rebased onto).
Ran beside plans 1640 (every scene, absent models, persistence) and 1641 (planet packs); their areas were not touched.

## Goal
1. Corpus-robust tests: expectations per named mod, untriaged DLLs reported, and the full modhost-with-corpus run finishing.
2. Census of the DLLs the owner added (`MechJeb2` and its libraries, `KerbalEngineer`, `TriggerTech/KerbalAlarmClock`, `001_ToolbarControl`,
   `000_ClickThroughBlocker`, `StockAlarmClockDisabler`); close the gaps that stop them loading and binding.
3. The autopilot mod and the flight engineer running on stock command pods (through the corpus's "for all" patch), their windows and toolbar buttons.
4. The alarm clock in flight and the space centre, an alarm firing on time under warp and kept in the save; the stock alarm-clock disabler.

## Provenance (unchanged from 1639)
Mod DLL metadata (member, type and string tokens of the mods' own IL through `NativeLoadCensus.MembersUsed`, never a method body as source), the
mods' own config files and readme, the patching library's and engine vendor's public documentation, and exception traces as the runtime reports
them. No original or engine-vendor assembly was opened; no decompiled source was read.

## Findings and design
- **The full corpus run did not hang [C].** Run whole before any change: 99 tests in **34.6 minutes**, 98 passed, the 1 failure the pinned 27-DLL
  count (fixed by slice 26 while this ran; its fix was kept on the rebase, this slice's duplicate dropped). The earlier "did not finish in 25 minutes"
  was the cut-off, not a hang: corpus tests take 20 s to 2 min each and three slices shared the machine. The census adds per-mod assertions for the
  new DLLs only when the corpus has them.
- **The corpus was being written to [C].** A provider pointed at the corpus runs mods that write beside themselves: this slice's first runs left
  `001_ToolbarControl/PluginData/ToolbarControl.cfg`, `KerbalEngineer/Settings/*.xml`, `KerbalEngineer/KerbalEngineer.log` and an empty
  `MechJeb2/Plugins/PluginData/MechJeb2` (removed again). `NativeModuleProvider` takes a **plugin root** (`pluginRoot`): the mods' DLLs load from
  there and `KSPUtil.ApplicationRootPath` points there, while parts, models and configs stay the install's; the new tests give it a throwaway copy of
  the mod folders (`Tests/CorpusCopy`). After that, 0 files written under the corpus by this slice's runs [C: file times]. Older test classes still
  run on the corpus root (Contract Configurator's logs and SCANsat's settings change on every run; see Not done).
- **Rewritten DLLs load from a file [C].** A DLL the rewriter changes (the application-domain redirect: the autopilot mod is one) was loaded from
  memory with an empty location; the autopilot reads its version from its file and "the path is empty" stopped its core loading. It is now written
  once per content hash under the temp folder and loaded from there (version resource kept, the rewrite is in place) [H: a mod finding its folder
  from its location gets the temp one].
- **Census and stand-ins (goal 2).** ~460 member references closed in `Stubs/Assembly-CSharp/FlightComputers.cs` (engines, RCS, gimbals,
  decouplers, drag cubes and the physics curves, orbits, vessels, parts, the staging list, the crew dialog, the patched-conics statics, the game's
  pooled-query library `Smooth.cs`, colours), `AlarmsAndToolbars.cs` (the alarm clock's and toolbar wrapper's members, the stock alarm clock's
  scenario and app), the formatter's printing members, `GuiTexturesAndScopes.cs` (texture-titled windows, modal windows, layout scopes, the GUI
  matrix, control ids, the text editor), Unity values (`FlightComputerValues.cs`: lights, signed angle, ortho-normalise, `Rect.min`/`max`), ray casts
  with a trigger setting, and the first-pass rotation helper. Members the mods bind as fields became fields (`Vessel.rootPart`, `Orbit.trueAnomaly`/
  `radius`, `Mouse.screenPos`/`HoveredPart`, `GUIContent.none`), a struct where they bind a value type (`SurfaceCurvesList`), and
  `JetBrains.Annotations` resolves to the core stand-in (the autopilot was held back as "needs JetBrains.Annotations"). Numbers the sim does not
  mirror are config values or zero, labelled `[H]` in the source.
- **Running the autopilot (goal 3) [C: measured].** What it waited for, each found by its own token walk: a part's rigid body (`Part.rb`; its vessel
  state is not ready without the root's), the flight globals' ready flag only in a flight (its flight recorder threw in the editor), the toolbar
  buttons destroyed with their toolbar (it kept its editor button and never made a flight one), the editor's ship removed when the editor ends, and the
  scene before ending **before** the flight's parts are built (`EndSceneBeforeFlightParts`): its shared name cache is made on a core's wake only when
  none is alive, and the editor's cache, destroyed after the flight's cores woke, left the menu throwing on every draw. A mesh filter's mesh is made
  on first read (its debug sphere). A mod that catches an exception and logs it with a trace is now grouped like an exception (`ModLogDigest`), so the
  tests and the harness count the autopilot's caught module errors as failures.
- **A mod's application domain is its own mod set [C].** The framework shim's `AppDomain.GetAssemblies` listed every load context in the process;
  the autopilot scans it for its modules, so another provider's mods (another test's, the census) threw inside its scan (10 caught errors after the
  rebase, when the corpus had grown to 52 DLLs). It now lists the default context and the caller's [P: one domain per game].
- **The census stays green as the corpus grows [C].** The corpus grew again during the slice (47 to 52 DLLs: an aerodynamics mod and a community
  fixes mod). Slice 26's assembly-level check (no missing canvas, UI or bundle member) failed on them; it is now per DLL the layer has triaged
  (`ModLoadCensusTests.Triaged`), and the untriaged DLLs' misses are printed.
- **Addon-only mods are stepped [C].** The alarm clock is a flight addon and a scenario; no craft part names it, so the session never stepped the
  layer in flight. A new `IExternalModuleProvider.WantsFlightSteps` (true for a mod set with scenarios or flight addons) makes the session step
  the provider with at least the controlled vessel. A first try made such sets want whole vessels instead; that put a second stand-in part and
  vessel into 4 older tests' flights (caught by the full corpus run), so whole vessels stay plan 1625's rule.
- **Toolbar pictures.** A button whose texture the mod made itself (the toolbar wrapper loads its icons from files) publishes its pixels
  (`ExternalTextures`), and the head's rail draws them (`ExternalGuiLayer.ToolbarTexture`); the toolbar wrapper's `onLeftClick`/`onRightClick`,
  `Enable`/`Disable` and `IsHovering` exist.
- **Stock alarm clock and the disabler (goal 4).** Periapsis has its own stock-style alarm clock (`sim/Alarms`, plan 1566). The disabler's four
  prefixes target the stock clock's `AlarmClockScenario.OnAwake/OnLoad/OnSave` and `AlarmClockApp.OnAppInitialized` and destroy them [C: its
  recorded patches]. The stand-ins exist with those methods as patch points; every game scene starts them (`PeriapsisStartScene`), and
  `IExternalModuleProvider.StockAlarmClockDisabled` reads whether a mod destroyed either. While it is true, `DemoFreePlaySession.AlarmClockDisabled`
  stops our clock firing and limiting warp (alarms are kept) and the heads hide its button (the tool rail, the space centre's) [P: the disabler's
  purpose, handing the slot to the alarm-clock mod]. Without the disabler ours stays on.

## Outcome (2026-11-14)
- **Census, 47 DLLs (rebased on slice 26) [C]:** game references present **18,342 of 21,019 -> 19,125 of 21,086** (the denominator grows: new
  stand-in types make kind references countable); methods compiled 61,232 of 63,134 -> 61,789 of 63,182; distinct missing 2,489 -> 1,905.

| DLL | types | methods compiled, before -> after | game refs, before -> after | runs, 0 exceptions |
|---|---|---|---|---|
| MechJeb2 | 348/348 | 2,212/2,466 -> **2,466/2,466** | 1,303/1,669 -> **1,705/1,705** | **yes: core on the pod, main menu, Orbit Info, toolbar button, flight from the editor** |
| MechJebLibBindings | 11/11 | 55/78 -> **78/78** | 147/205 -> **209/209** | loads with the autopilot |
| MechJebLib, alglib | 120/120, 580/580 | whole | no game refs | loads |
| KerbalEngineer | 294/295 -> **295/295** | 1,964/2,081 -> **2,109/2,109** | 866/995 -> **1,007/1,007** | **yes: flight readouts, editor build engineer and overlays** |
| KerbalEngineer.Unity | 14/14 | whole | 130/130 | its asset bundles are serialized-file version 15 (not read) |
| KerbalAlarmClock | 132/132 | 990/1,045 -> **1,045/1,045** | 629/696 -> **702/702** | **yes: flight and space centre windows, alarm fires under warp, saved and loaded** |
| ToolbarControl | 33/33 | 204/214 -> **214/214** | 237/248 -> **249/249** | yes: its buttons and options window, icons with pixels |
| ClickThroughBlocker | 25/25 | 139/152 -> **152/152** | 222/245 -> **246/246** | yes (its first-run notice shows) |
| StockAlarmClockDisabler | 10/10 | 28/32 -> **32/32** | 96/108 -> **110/110** | **yes: turns our alarm clock off** |
| MechJebRPM | 20/20 | 662/662 | 146/146 | binds (not run: needs a screen, plan 1639) |
| SCANmechjeb | 7/7 | 39/40 | 84/84 | 1 method names a member this autopilot version lacks (`MechJebCore.target`): a mod version mismatch, not a layer gap |
| others | as plan 1640 / 1641 | | | |

- **Tests (corpus) [C]:** `FlightComputerModsTests` 3 of 3 (pod modules in flight with both toolbar buttons, the autopilot menu with 30 entries
  and its Orbit Info window, the flight engineer's display stack and sections; the editor's build engineer, vessel overlay `Mass 2,653 kg, Parts 3/3`
  and resources; a flight after the editor with the menu opening), `AlarmClockModTests` 4 of 4 (flight and space-centre windows "Alarm List"; an
  alarm made through the mod's own API 300 s ahead **fires at UT 11,974.4, its set time, with 10x warp in 2 s steps**, is in the scenario save and
  back after a reload; the disabler: off with it, on without, our 10 s alarm not fired over a minute), the census with the new per-mod asserts. 0 mod
  exceptions in each, caught-and-logged ones counted.
- **Harness `editor-part-mods -mods-flight-computers`** (copy `C:/tmp/modcorpus-copy-1642`: install data, `Squad`, the six mod folders and the patch;
  Kerbal X; 1152x648) **passed**, 0 mod exception lines: `editor-ker.png` (build engineer bar, vessel and resource overlays, the mods' rail buttons
  with their pictures), `flight-mechjeb-ker.png` (autopilot menu, Orbit Info, flight engineer readouts), `flight-kac.png` (alarm clock window).
  In 3 of the 8 runs after the button fix the autopilot's menu was already open when the flight started (its window state is the mod's own; why it
  opened is not known [H]), so the press closed it; the harness now reads the state first and presses twice then [C: state CLOSING at the press in
  the run that recorded it]. The last run after the rebase passed. The layer tests do the same: in a batch run the menu was up at the flight's start
  in 1 of 3 runs of `After_the_editor_the_flight_autopilot_menu_opens`.
- **Builds `--no-incremental` (after the rebase):** `Periapsis.sln` and `godot/Periapsis.Godot.csproj` **0 warnings, 0 errors**.
- **Quick tier (after the rebase onto plans 1643 to 1646):** ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,073 of 6,074** (1 skipped).
- **Targeted, corpus (after the rebase):** `FlightComputerModsTests`, `AlarmClockModTests`, `ModLoadCensusTests`, `RestrictedBinaryFormatTests` **14 of
  14**. Census on the 52-DLL corpus: 52 of 52 load, game refs 22,321 of 26,399, distinct missing 3,807 (the new DLLs of other slices' mods).

- **Full modhost run with the corpus (before the last rebase onto 1647):** **108 tests in 19.8 minutes, 107 passed**; the 1 failure was
  `After_the_editor_the_flight_autopilot_menu_opens` with a corrupted dictionary inside `PartResourceLibrary.GetDefinition` (a concurrent write to the
  stand-in's shared resource table [P: a race with the flight bootstrap's parallel load; it passes alone]).
- **After the rebase onto 1647:** sln and Godot `--no-incremental` 0 warnings, 0 errors; ModHost quick line **36 of 36**; targeted corpus classes
  **13 of 14** in one batch, the miss again `After_the_editor_the_flight_autopilot_menu_opens`, which passes alone (flaky in a batch, see above).

## Not done (next slice)
- The race on `PartResourceLibrary`'s table seen once in the full run (see Outcome).
- The autopilot's ascent autopilot driving our craft (stretch goal): not tried. Its attitude output (`OnFlyByWire`, `VesselSAS.SetTargetOrientation`)
  is kept, not flown by the sim.
- The flight engineer's delta-v reads 0 in the editor and in flight: its simulator does not see our engines' thrust and propellant [H: the stand-in
  engines' per-stage data]; its asset bundles (serialized-file version 15) are not read by `BundleFile` (17 to 21).
- The alarm clock's warp kill when an alarm fires reaches the stand-in time warp only; the head's warp is not stopped by it.
- Older corpus test classes still run providers on the corpus root and write into it (Contract Configurator's `log/`, SCANsat's
  `PluginData/Settings.cfg`); they should use `CorpusCopy` like the new ones.
- The helpers' first-run notices show on every new game (their "don't show again" writes go to the plugin root; the head has no copy of its own).
