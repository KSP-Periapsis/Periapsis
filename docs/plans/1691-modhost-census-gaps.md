# 1691: modhost census gaps: every installed mod through the part and window sweeps, status per mod

Branch `1691-modhost-census-gaps` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1691-modhost-census-gaps-task.md`. Follows plan 1687/1688 (part sweep) and 1684 (window sweep). Skips MechJeb (MechJeb2, MechJebForAll,
SCANmechjeb) and SmokeScreen, which other agents own.

## Goal
Run the part and window sweeps on the current head, list every installed mod that still throws, shows nothing, or is unsupported, and fix as
many as possible, biggest and most used first.

## Sources
The census test (`ModLoadCensusTests`, plan 1620) and the per-folder census (`tools/ModdingDoc --mods-census`, plan 1477) over a copy of the
owner's `KSP-modtest` install; the sweeps' JSON (`partSweep`, `windowSweep`); the sweep logs. Mod DLL metadata only. No decompiled source.

## Findings
- **No mod that runs throws.** Part sweep: 10 part mods, 61 presses, 0 threw, `modExceptions` 0, `exceptionsAtLaunch` 0. Window sweep: 12 mod
  folders, every toolbar button and window control, `modExceptions` 0, no window threw.
- **The part-mod DLLs that run compile whole.** Census rows with 0 uncompiled methods and 0 missing game members: DMagic, Near Future Electrical,
  Near Future Solar, Near Future Propulsion, Near Future Utils, Restock, Firespitter, SystemHeat, B9PartSwitch, B9AnimationModules, SmokeScreen,
  DynamicBatteryStorage, Kerbal Actuators, Deployable Engines, SCANsat (both DLLs), KerbalEngineer (both), Kerbal Alarm Clock, Contract
  Configurator, Stock Alarm Clock Disabler, ModularFlightIntegrator, ModuleManager, Custom Barn Kit.
- **Not run, and broken if they were:** KSPCommunityFixes (548 of 1,860 methods do not compile; 328 distinct stand-in members missing, e.g.
  `PQSLandControl`, `KSPAssemblyDependency`, `ConfigNode._values`; its Harmony patches cannot apply, see 0Harmony). Kopernicus.dll (130 of 615
  types fail to load, 1,182 methods do not compile; its planet packs are read natively instead, plan 1641). KSPTextureLoader (117 methods; our
  install texture reader replaces it). The Environmental Visual Enhancements DLLs (Atmosphere, Terrain, Utils, EVEManager, PQSManager: 2 to 35
  methods each; its clouds and night lights are read natively, plan 1650). KSPSteamCtrlr (21 of 22 methods, a Steam controller helper).
- **Optional dependencies not installed (correct):** CC_RemoteTech needs RemoteTech, KerKonConConExt needs KerbalKonstructs; both stay inert.
- **Harmony (0Harmony):** IL-emit APIs of the core runtime are missing (6 methods). Any mod that patches with Harmony gets no patches here.
- **Nothing visible (not a throw):** Kerbal Actuators' sample arm (14 rotate buttons: the servo's angle is not a part-window readout and no pose
  change is read; the arm is left out by the owner's dependency rule, by decision); DMagic's telescope refused in atmosphere (correct) and its
  laser deploy/toggle (animation, not a readout); Firespitter and B9 fuselage resource transfer (nothing to move); SystemHeat exchanger outlet slider.
- **Log noise, not fixed:** B9PartSwitch's `B9TankSettings` logs "The tank type LiquidFuel / LFO / Xenon already exists" three times at boot
  (its own duplicate-add message, no exception; the cause is which load adds the default tank types twice, not located).
- **Corpus notes:** the copy has no `PartDatabase.cfg` (the harness warns "most parts will have no drag data"); 3 config files fail to parse
  (`Part catalogue errors: 3 files failed to parse`).

## Table: each installed mod folder
Status: **works** = runs as its player uses it; **partly** = runs, with a gap the player can see; **broken** = its behaviour is absent or throws;
**not run** = the native layer does not start the DLL and the port (or nothing) covers the mod's job; **skipped** = another agent owns it.
P = part sweep of this run, W = window sweep of this run; census = DLL compile status (`ModLoadCensusTests`).

| Mod (folder) | Status | Reason |
|---|---|---|
| 000_ClickThroughBlocker | works | library; its window guard runs under W (census 152/152) |
| 000_Harmony | not run | runtime patching: IL-emit members missing (6 methods); other mods' patches never apply |
| 001_ToolbarControl | works | toolbar buttons of four mods show in the rail (W) |
| B9AnimationModules | partly | census 27/27; no part of it on the sweep craft, not exercised |
| B9PartSwitch | works | P: editor switch changes model, mass, resources; 3 log lines "already exists" at boot (noise) |
| B9_Aerospace | partly | port: 148 parts with FAR and geometry modules; FAR is the aero mod (not run here) |
| B9_Aerospace_HX | partly | port: as B9_Aerospace; one engine mode clip does nothing |
| BoulderCo | works | port (clouds on five bodies; home-body seam, plan 1650) |
| CTTP | works | port: patches and tech tree |
| CommunityResourcePack | works | port: resource and harvest definitions |
| CommunityTechTree | works | port: 82 nodes added |
| ContractConfigurator | partly | census 737/737 types, 4665/4665 methods; RemoteTech contracts inert (RemoteTech not installed) |
| CustomBarnKit | works | port (plan 1663, 69/69 agreement); DLL 60/60 compile |
| DMagicOrbitalScience | partly | P: 6 presses, 0 threw; telescope refused in atmosphere (correct); 4 presses show nothing (animation) |
| DeployableEngines | works | census 18/18; engine hold and clip work (plans 1403, 1447) |
| DynamicBatteryStorage | works | W: battery window opens and clicks, 0 threw |
| EnvironmentalVisualEnhancements | partly | clouds and night lights drawn from its config (plan 1650); its 11 DLLs not run, 2 to 35 methods each do not compile |
| FerramAerospaceResearch | partly | our aerodynamics flies (plan 1673 offers the hosted model); census 1590/1590 methods, Base 638/640 |
| Firespitter | works | P: 10 presses, 0 threw; resource transfer nothing visible (no resources to move) |
| FuelTanksPlus | partly | port: fuel switch and texture switch on 3 parts |
| JSI (RasterPropMonitor) | not run | IVA monitors (by design); census 1747/1747 compile, nothing visible outside IVA |
| KSPCommunityFixes | broken if run; not run | 548 uncompiled methods, 328 missing members; patches need Harmony |
| KSPTextureLoader | not run | our install texture reader replaces it; 117 methods do not compile (not needed) |
| KerbalEngineer | works | W: flight display stack, 8 clicks, 0 threw; census 2109/2109 |
| Kopernicus | works (port); DLL broken if run | planet packs read natively (plan 1641); the DLL: 130 types fail to load |
| MechJeb2 / MechJebForAll | skipped | another agent (autopilot) |
| Mk2Expansion | partly | port: 91 parts; 2 fission engines and RasterPropMonitor computers show no behaviour |
| ModularFlightIntegrator | works | native when named; census 136/136 |
| ModuleManager.4.2.3.dll | works | our patch pass (census 423/423) |
| NearFutureAeronautics | partly | port: hover and rotor work; intake door stays open (no intake switch) |
| NearFutureConstruction | works | port: every module has a behaviour |
| NearFutureElectrical | works | P: 7 presses, 0 threw; reactor window and sliders respond; RTG has no buttons |
| NearFutureLaunchVehicles | partly | port: fairing material and mask modules partly read |
| NearFutureProps | not run | IVA props only (by design) |
| NearFuturePropulsion | works | census 66/66; port (variable engines, RCS glow) |
| NearFutureSolar | works | census 26/26; P: blanket panel has no enabled DLL button (not exercised) |
| NearFutureSpacecraft | works | port; W: not exercised (no part on the window craft) |
| OPM (OuterPlanetsMod) | works | planets read through the system reader (plan 1641) |
| ReStock | partly | port: replacement models and textures; its plugin modules inert (see ReStockPlus) |
| ReStockPlus | partly | port: constraint and depth-mask modules partly read |
| SCANsat | works | W: 0 threw; canvas controls respond, some drop-downs skipped by the sweep |
| SmokeScreen | skipped | another agent; last seen (plan 1688): no particles, engine not thrusting |
| StockAlarmClockDisabler | works | census 32/32; the stock alarm clock is off in the native layer |
| SystemHeat | works | P: 4 presses, 0 threw; exchanger outlet slider nothing visible |
| TriggerTech (Kerbal Alarm Clock) | works | W: 0 threw; 7 settings toggles change nothing visible, 12 skipped |
| WildBlueIndustries (Kerbal Actuators) | partly (sample arm by decision) | P: 15 presses, 0 threw; 14 sample-arm rotate buttons show nothing (no angle readout; arm left out by rule) |
| XenonHallThrusters | works | patch-only: Hall thrusters switch to xenon |
| CC_RemoteTech, KerKonConConExt (inside ContractConfigurator) | not run | optional dependencies (RemoteTech, KerbalKonstructs) not installed |

## Outcome (2026-11-15)
Result: the sweeps are clean on the current head (0 mod exceptions in both). The gaps that remain are the census items above, not
throws in running code. **No code changed**: the sweep found no throwing or silently dead part or window that a small change would fix, and the
large items (KSPCommunityFixes' 328 members, Kopernicus.dll's type loads, the EVE DLLs, Harmony's IL-emit API) are each a multi-slice port,
not a fix in this plan. Quick tier and the 0-warning check: see the task doc.

## Not done
- KSPCommunityFixes: 328 missing stand-in members and no Harmony; a native run of it is broken. Next: a census-ranked slice of its fields.
- Kopernicus.dll and the EVE DLLs are not run (the port reads their config); their DLL gaps stay open.
- Kerbal Actuators' sample arm: buttons accepted, no visible pose change read (arm left out by owner rule).
- B9TankSettings duplicate-add lines at boot: harmless, cause not located.
- MechJeb and SmokeScreen: other agents.
- The window sweep did not open the Near Future part windows (no part of them on the window craft); the part sweep covers their buttons.
