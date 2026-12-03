# 1688: modhost part mods: body numbering, the star's spin, the servo window's folder, B9 subtype names, throttled plume, fuel switch

Branch `1688-modhost-part-mods-fixes` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1688-modhost-part-mods-fixes-task.md`. Follows plan 1687's Not done. Plan 1686 (the autopilot) ran in parallel; no autopilot code touched.

## Goal
Close plan 1687's open items: the magnetometer's overflow every frame, Kerbal Actuators' `DirectoryNotFoundException`, B9PartSwitch's "no subtype
named '0.625m'", no SmokeScreen particles (engine not throttled) and the fuel-switch fuselage not switched in the editor; rerun `-mods-part-sweep`.

## Sources
The reference install's saves (`ORBIT { REF = n }` beside each vessel), `docs/15` section 11 (the stored rotation periods), mods' published source
(DMagic `DMMagBoomModule`, Kerbal Actuators `ServoGUI.getSaveFolder`, B9PartSwitch `ModuleB9PartSwitch.CurrentSubtypeName`). No decompiled source.

## Findings and design
- **Body numbering [C for 9 of 17, P for 8].** Mods index `FlightGlobals.Bodies` by the original's `flightGlobalsIndex`, which saves record as
  `ORBIT REF`. Every `REF` in the install's saves beside its vessel: 0 heliocentric asteroids only (304), 1 the home body's satellites and pad debris,
  2 "Mun Orbit 1"/"MunLander", 3 "Minmus - Flats", 5 "Eve relay 5", 6 the "EVA on Duna" scenario, 8 the "Jool Aerobrake" scenario, 13 "Exploring
  Gilly", 16 "Prospecting Eeloo". The other eight indices (4, 7, 9 to 12, 14, 15) occur in no save with a telling name and are the public body order
  `[P]`. `modhost/Runtime/BodyNumbering.cs` holds the 17 names (loader literals); `NativeWorld.Body` gives each stock body its index, a body outside
  the stock system the next index after 16 in the order the host names it (an added pack appends after the stock bodies `[P]`), keeps
  `FlightGlobals.Bodies` sorted by index and keeps `PeriapsisIndexByName` (our id to the index). The session again gives the whole system at the first
  step (plan 1687 had cut it to the star and the home body because the given order was the numbering).
  Cross-check: the stand-in's per-index spins after the fix equal `docs/15` 11.2b's table body for body (Ike = Duna's moon at 65,517.86 s, etc.).
- **The star's spin [C position, P meaning].** `docs/15` 11.1: the star's object stores 432,000 s; the generator wrote no rotation for a body
  without an orbit, so the star's spin was 0 and DMagic's `UT / solarDay` overflowed `Convert.ToInt32`. `StockBodyConfigGenerator.ResolveRotationPeriod`
  now gives the orbitless root its stored period (`Install_GeneratedBodyConfig_GivesEveryOrbitingBodyAPeriod`: 17 of 17, the star 432,000 s).
- **Kerbal Actuators' sequence folder [C].** Published source: `getSaveFolder` is `<root above the DLL's GameData>/saves/<HighLogic.SaveFolder>/`,
  read with `Directory.GetFiles` and never created; in the original that folder is the loaded game's own save folder, which always exists. The
  provider makes it (`EnsureModSaveFolder`, whenever the save folder is told) under the mods' root: the copy in tests and the harness, the install
  the mods run from in the head (where the original makes the same folder for every game). Not PluginData: the mod does not look there.
- **B9 '0.625m' [C].** Our part-switch rule keeps a subtype as its displayed text (`B9PartSwitch.SavedText`: the reactor's `Inline` subtype's title
  `#LOC_NFElectrical_reactor_switcher_mount_0625` is "0.625m") and reads name or text back; the DLL's setter matches the config name only
  (`subtypes.FindIndex(subtype => subtype.Name == value)`). `NativeModuleProvider.SavedForDll` rewrites a part switch's kept `currentSubtype` to the
  matching subtype's config name before the nodes reach a DLL part (flight request, editor part, editor ship); text that matches none is left alone.
- **Sweep.** Every part with a part switch is switched (two subtypes of each of its first two modules), then a fuel switch with an `LFO` subtype is
  left on it; after the presses the craft is throttled to full with a stage press and particles, thrust and a picture are recorded after 3 s.

## Outcome (2026-11-15)
See the task doc for the run. Plan 1687's run had 704 mod exceptions (703 magnetometer); this one 0. The magnetometer reads Bt, inclination and
declination. Kerbal Actuators' window throws nothing. No '0.625m' error in the log. The fuselage's fuel switch changes mass and resources
(Structural 0.08 t, none; LiquidFuel 0.1918 t, 208 LiquidFuel).

## Not done
- **SmokeScreen particles: still none.** Throttled to full with a stage press and the fuselage on `LFO`: the VS1 reads "0 / 100 kN [active]", not
  thrusting, 0 particles. The engine gets no thrust on this test craft (every part is surface-attached to the probe core on a ring, so the fuselage's
  propellant has no feed path to the engine [H]); the plume was not reached. A stack-mounted tank under the engine is the next try.
- Kerbal Actuators' rotate buttons still show nothing (the servo's angle is not a part-window readout; no pose change measured).
- Near Future Solar's blanket panel and the RTG offer no enabled DLL button.
- The eight `[P]` body indices stay `[P]` until a save names a vessel at each of them.
