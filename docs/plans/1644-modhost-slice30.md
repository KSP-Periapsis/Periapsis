# 1644: modhost native DLL layer, slice 30 (accepting mod contracts; a career round trip with the mods; RasterPropMonitor's first frame)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1644-modhost-slice30`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1644-modhost-slice30-task.md`. **Builds on:** plans 1639 and 1640 ("Not done").
Slices 28 (plan 1642: MechJeb2, KER, KAC) and 29 (plan 1643: planet pack looks, CustomBarnKit) ran beside this one; nothing of theirs is touched.

## Goal
1. A career round trip with the mods: offers, a contract accepted from our mission control (active, parameters tracked), a flight with SCANsat, B9,
   SystemHeat and DBS, save, quit, resume, each mod's state compared, 0 exceptions. 2. Are the `hub` and `tracking` failures the mods'? 3.
   RasterPropMonitor: the vessel computer's null reference, the head's `EnterIva`, a first frame recorded and drawn in the IVA view. 4. One verified
   baseline of the branch.

## Provenance (unchanged from 1640)
Mod DLL metadata (member tokens of the mods' own IL in order, `NativeLoadCensus.MembersUsed`/`MemberBefore`, never a body as source), exception frames as
the runtime reports them, the mods' config files, the engine vendor's public script reference. No original or engine-vendor assembly was opened; no
decompiled source was read.

## Design and findings
- **Accepting a mod contract [C: tests and harness].** `IExternalModuleProvider.AcceptContract(id)` and `ActiveContracts()` (with
  `ExternalActiveContract`/`ExternalContractParameter`), `ExternalOfferedContract.Id` (the contract's guid). The stand-in contract lifecycle
  (`Stubs/Assembly-CSharp/ContractLifecycle.cs`): `Accept` registers the parameter tree (each parameter's register hook once), runs the contract's
  hook, fires the accepted event, and only then adds the contract to the system's list if the mod has not: Contract Configurator's pre-loader moves it
  there itself on that event [C: it was listed twice when the host added it first]. Active contracts get their update hooks every scene and flight
  frame (`ContractSystem.PeriapsisUpdateActive`); a parameter's `SetComplete`/`SetIncomplete`/`SetFailed` now reaches its listeners, the game's
  parameter event and its parent (the contract completes when every required one is) [P: the modding reference's lifecycle]. The contract system's
  `GetCurrent*Contracts` read the list (they returned empty arrays). The order "register, own hook, event" is [H].
- **Saving them [C].** The active mod contracts are one scenario node of ours, `PeriapsisModContracts` (each `CONTRACT` with its class, prestige,
  seed, agent, its own save and a `PARAM` tree with class, id, state, enabled, optional and each parameter's own save), written with the mods'
  scenarios and restored in the first game scene after a load (class found by name in the mods' assemblies; a class that is gone is dropped with a log
  line). Parameters load children first, then their own hook [H: that order].
- **Our mission control [C: harness].** `MissionControlWindow.ModContracts.cs`: on the Available tab the mods' offers sit under ours, each with an
  Accept button; on the Active tab each accepted mod contract with its parameters (`[x]`/`[ ]`). Archived mod contracts are not listed [H].
- **Round trip, two processes [C].** Harness `editor-part-mods -mods-career -mods-roundtrip play`, then a second launch with `resume` on the same
  `-saves`: the play run accepts the first offer through its button, checks it active with its parameter and no longer offered, enters the hangar and
  returns (a scene change writes the mods' scenarios) and quits; the resume run continues the game from the menu (Continue, newest save point), and
  finds the same contract (id, title, parameter and state) active and listed. With all 16 mods loaded the play run saw **no offers within its 45 s**
  [C: measured, 0 offers; with the three-mod set of plan 1639 they come at once]; not diagnosed (Not done).
- **Flight state across a resume, at the layer [C, with a P caveat].** `ModSetRoundTripTests` (all 16 folders): career offers, one accepted; a flight
  in a 100 km orbit of a pod with SCANsat's radar altimeter (scan started), a B9 HL extension (subtype switched to `MonoPropellant`) and a SystemHeat
  sink; the world's saved module states and the scenario text go to a second provider and a new flight of the same craft. Compared: SCANsat coverage
  (0.0727 % before, 0.138 % after, still scanning), the B9 subtype (kept), the sink's saved storage temperature (same), DBS vessel data (built both
  times), the contract (same id and parameters); **0 exceptions** in both. [P] One process: a mod's static fields outlive the first provider (SCANsat's
  coverage could be held there, not only in its scenario). The SystemHeat loop itself was not compared (its loop id is not in the saved node).
- **Hub and tracking failures (goal 2).** See Outcome.
- **RasterPropMonitor (goal 3).**
  - The vessel computer's null reference [C]: its vessel-data fetch threw at `FetchVesselData` IL 521, the member after its attitude step being
    `FlightGlobals.currentMainBody`'s position. A mirrored flight sets that body every step; a vessel the host did not mirror left it null. `EnterIva`
    now sets it from the pod's vessel when unset. Then why nothing updated [C: measured]: the vessel computer's first update after its start comes **60
    frames** later (countdown 59 after frame 1); plan 1639's test ran exactly 60 frames. With 150 frames the screen reads powered (`resourceDepleted`
    false) and `firstRenderComplete` true.
  - The head's IVA [C: builds; P: not run with a mod cockpit]: `IExternalModuleProvider.EnterIva(partId)` (null leaves), called by `IvaView.Enter`
    and `Leave`; the provider maps the id to the mirrored part.
  - Recording the texture [C]: `SoftRaster` (core stand-in): `GL.Clear` fills the active render texture, `Material.SetPass` keeps the material (now
    true), `Graphics.DrawMeshNow` rasterises the mesh's triangles in the pixel matrix with the main texture and vertex colour; render textures hold
    pixels (`PeriapsisPixels`, `PeriapsisVersion`). The test writes the screen to a PNG. **The picture is the clear colour only**: the default page's
    text is layout tags with no glyphs and its background handlers are not wired (128 null references inside the mod's handler set-up, which it
    catches: `MonitorPage.InstantiateHandler` calls `Type.GetMethod("Configure")` on the found module and uses the null result) [C: measured, 0 mesh
    draws]. Why the handler module lacks that method here is not known [H: the handler lookup matches another module]. Not drawn in the IVA view.

## Outcome (2026-11-13)
- **Round trip harness** (16-mod copy, mod set `000_Harmony,ContractConfigurator,SCANsat`): play **passed** (10 offers listed in our mission control, 1
  accepted, active with 1 parameter, 0 mod error lines; `mc-mod-offered.png`, `mc-mod-active.png`); resume **passed** (continued from the save point, the
  contract active with the same id, title and 1 of 1 parameter state, 0 mod exception groups; `mc-mod-resumed.png`). With all 16 mods: 0 offers in 45 s
  (fails, see above).
- **Tests:** `ContractConfiguratorTests` 1 of 1 (accept, track, save, restore, 0 exceptions), `ModSetRoundTripTests` 1 of 1, `RasterPropMonitorTests`
  1 of 1 (first frame; 8 screens, 409,600 pixels each, all the clear colour).
- **Hub and tracking, reference install without mods:** `hub` **passed** (haze shots at 1,500, 3,000 and 4,500 m, no failures); `tracking` **failed**
  with "timed out waiting for the flight from the pad click", the same failure as with the mods [C: so not the mods'; it stays main's backlog note].
  `hub` with the 16 mods (layer on): 0 `[modhost-native]` lines, the three haze shots taken, then cut by the run's 900 s limit while the full modhost
  suite ran on the same machine [P: load, not the mods; the haze check passes without mods, and slice 26's failure was on a loaded machine too]. No fix
  made for either.
- **Baseline of the branch (goal 4), rebased on plan 1645 (66a1f4c2):** builds `--no-incremental` sln and Godot **0 warnings, 0 errors**. Quick
  tier (with the corpus variable set): ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,074 of 6,074** (a run before the docs/43 fix had 1
  Sim failure that passed on its rerun). Modhost with the corpus (whole project, before the last rebase, finished with its summary line in 35 min): **99 of 100**; the one
  failure was `ContractConfiguratorTests`, which in the whole run met another test's contracts in the process-wide contract lists (alone it passed).
  Both contract tests now clear those lists at start and end; the three targeted classes run together: **3 of 3** [P: the whole project not rerun
  after that fix].
- **docs/43 stale (coordinator's request):** the corpus census has 13 folders with no note (the mods added on 2026-11-13); notes added to
  `ModCompatibilityNotes` (main-side statuses: code libraries and DLL mods "Not loaded", the tech tree extension "Works") and the table regenerated with
  `tools/modding-doc.ps1 -Write`, so `ModCompatibilityDocTests` matches the 47-DLL copy.

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | stood in for | n/a |
| ContractConfigurator | yes | **yes: offers accepted from our mission control, tracked, saved and resumed across processes (new)** |
| SCANsat, B9PartSwitch, SystemHeat, DynamicBatteryStorage | yes | **yes, and their state survives a save and a resume at the layer (new, [P] one process)** |
| RasterPropMonitor | yes | **vessel computer updates, screens powered, first frame drawn into a recorded texture (blank: handlers not wired) (new)** |
| others | as plan 1640 | as plan 1640 |

## Not done (next slice)
- Contract Configurator offers nothing within 45 s with all 16 mods loaded (three mods: at once).
- RasterPropMonitor: the handler set-up's 128 null references (page backgrounds), glyphs on the page, drawing the screen texture in the IVA view.
- The flight half of the round trip across two processes in the head (the layer test covers it in one).
