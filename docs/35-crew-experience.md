# 35 - Crew experience, levels, traits and what a level opens

Plan 408 (career step 11). What the install says about crew experience, what an owner-approved secondary source adds, and what the owner observed in play. Confidence labels as in `04-specification-standard.md`: `[C]` is a measured fact of the install, `[P]` a reading from a source that is not the install's bytes (the source is named on every value), `[H]` our own choice, `[OBS]` an owner observation still to be made. No value is typed from memory.

## 1. What the install holds

Searched: every `.cfg`, `.sfs`, `.craft` and the dictionary of the reference install for an experience, level or flight-log table.

| Source | Holds | Label |
|---|---|---|
| `GameData/Squad/Experience/Traits.cfg` | four `EXPERIENCE_TRAIT` nodes (Pilot, Engineer, Scientist, Tourist) with their `EFFECT` lists | `[C]` |
| the saves in the install (`saves/*/persistent.sfs`) | the log format: `KERBAL` nodes with `extraXP`, a `CAREER_LOG` and a `FLIGHT_LOG` child node | `[C]` |
| `GameData/Squad/Localization/dictionary.cfg` | the words: "Enable Kerbal Experience" (`#autoLOC_140970`), "Kerbals Level Up Immediately" (`#autoLOC_140984`), "With this setting off, all astronauts start with maximum experience" (`#autoLoc_6002209`), "Level Up Crew", applicant and status words | `[C]` |
| part cfgs (`ModuleSAS`) | `SASServiceLevel` on the parts that provide stability assist | `[C]` |
| anywhere | **no table of points per event, no level thresholds, no per-level ability table** | none exists |

### 1.1 The trait effects (`Traits.cfg`)

| Trait | Effects (file order) |
|---|---|
| Pilot | `AutopilotSkill`, `FullVesselControlSkill`, `GeeForceTolerance` (modifiers 1.3, 1.45, 1.6, 1.85, 2.0), `EVAChuteSkill` (level 0) |
| Engineer | `RepairSkill`, `ConverterSkill`, `DrillSkill`, `FailureRepairSkill`, `GeeForceTolerance` (1.1, 1.2, 1.3, 1.4, 1.5), `EVAChuteSkill` (level 1) |
| Scientist | `VesselScienceReturn` (1.05, 1.1, 1.15, 1.2, 1.25), `PartScienceReturn` (same), `ScienceSkill`, `ScienceResetSkill`, `SpecialExperimentSkill`, `ExternalExperimentSkill`, `GeeForceTolerance` (1.1 to 1.5), `EVAChuteSkill` (level 1) |
| Tourist | `GeeForceTolerance` (0.75 five times) |

4 traits, 0 read problems (`Crew408Tests`). An effect with no `level` and no `modifiers` says nothing about the level it starts at. Five modifiers for six levels: how they map is not in the file, so a modifier is read at index `level - 1` with level 0 giving none `[H]`.

### 1.2 The log format `[C]`

Per `KERBAL` node of a save: `extraXP`, a `CAREER_LOG { flight = N, <n> = <Event>,<Body> ... }` and a `FLIGHT_LOG { flight = N ... }` (the flight in progress). Census over the three `persistent.sfs` files of the install's saves: events seen `Orbit` 230, `Suborbit` 172, `Flight` 148, `Flyby` 122, `Escape` 103, `Land` 99, `Recover` 71, `ExitVessel` 41, `BoardVessel` 41, `PlantFlag` 19, `Die` 3. `Recover` has no body. A recovery writes the flight's entries and a `Recover` into the career log and the flight log restarts with `flight` one higher. The saves hold no level: it is derived.

### 1.3 Stability assist parts `[C]`

`ModuleSAS` is on 16 of the catalogue's 516 parts (probe cores and an avionics cone); `SASServiceLevel` is 1 on 2, 2 on 3, 3 on 6, and absent on 5 (read as 0). `Crew408Tests` prints the census.

## 2. Experience rules `[P]`

Source: the public wiki page `https://wiki.kerbalspaceprogram.com/wiki/Experience`, read by the owner and summarised to this project, approved by the owner as secondary documentation. It is **not decoded data**; each value is `[P]`, summarised in our own words, and lives in one place (`sim/Crew/CrewExperience.cs`, `CrewExperienceRules`, with a source per row).

- **Enabled by a difficulty option**, on by default in career, off in sandbox and science; off means no restriction and everyone at the top level. The install's own option text says the off state gives maximum experience `[C]` (`#autoLoc_6002209`); the defaults per mode are `[P]`. Built as `GameDifficulty.EnableKerbalExperience`, listed in career only.
- **Achievements and base points** away from the home body: fly-by 1, orbit 1.5, flight in an atmosphere 2, landing 2.3, planting a flag 2.5.
- **Per body:** points = base times the body's recovery multiplier.
- **Home body (fixed):** fly-by 1, orbit 2, flight 1, landing 0, flag 0.
- **Only the most valuable achievement per body counts, once per person ever** (not cumulative across achievements or missions).
- **Credited on recovery** (or by the lab's "Level Up Crew"; the second option, "levels up immediately", counts the flight in progress).
- **A flag** credits every landed or splashed crew member within physics range (since game version 1.2).
- **Levels 0 to 5 at 0, 2, 8, 16, 32 and 64 points.**
- **The personal parachute** is usable from level 1, except for pilots, who use it at level 0: consistent with `Traits.cfg`'s `EVAChuteSkill` levels `[C]`.

### 2.1 The body multiplier (check of plan 404's slot ambiguity)

The wiki's per-body multipliers match the body block's **seventh multiplier** (`BodyScienceValues.Recovery`, plan 404 / `docs/33` section 3): the sun reads 4 there and 4 on the page; the inner hot planet reads 7 and 7. Slots 6 and 7 are equal on 15 of 17 bodies, so only the two where they differ settle it: the sun (slot 6 = 2, slot 7 = 4) and the home body (slot 6 = 1.5, slot 7 = 1). The sun matches slot 7, so **slot 7 is the recovery multiplier `[P]`** (the home body has fixed points and does not use it). Measured by `Science404Tests.Install_every_body_has_thresholds_and_multipliers`; the other values of the page were not compared one by one.

### 2.2 How the game maps a flight to log events `[H]`

The wiki lists achievements, not log events. Per vessel with people aboard, once a second of universal time, the situation at the dominant body (the tracking station's classification) adds: landed or splashed `Land`; below the atmosphere line on a path that comes back `Flight`; above it `Suborbit`; a bound orbit that clears the atmosphere `Suborbit` and `Orbit`; an unbound path `Escape` and `Flyby`. A person going outside or boarding adds `ExitVessel` or `BoardVessel`; a planted flag adds `PlantFlag` for the planter and each landed person within 2,500 m on the same body. Each event is recorded once per flight and body. Not recorded: `Die` (a person lost gains nothing in any case).

## 3. Owner observations (recorded 2026-10-20) `[P]`

From play, by the owner:

1. **Stability assist needs a pilot or a part that provides it.** No pilot (of any level, level 0 included) and no `ModuleSAS` part: no assist at all, and reaction wheels alone do not give it. Crew who are not pilots do not help. In sandbox and science, with experience off, everyone counts as top level, **but a pilot or an SAS part is still needed.** The SAS buttons are greyed with the reason.
2. **Advanced assist modes depend on the pilot's level or the part's `SASServiceLevel`.** Which level opens which mode is **open** (`[OBS]`): the cfg gives the parts' levels (section 1.3), not the table. The level in force is exposed (`SasServiceLevel`) and nothing is gated by it yet.
3. **All crew of level 1 and up can repack a used parachute** (an action on a cut chute, outside, within reach).
4. **Engineers of level 2 can repair landing legs, of level 3 wheels.** No further engineer abilities beyond these and what `Traits.cfg` applies to existing systems.
5. **Owner design choices (not the original's), plan 433:** engineers of **level 4** repair broken deployable **antennas** and deployable **radiators** (cooling panels), and engineers of **level 5** repair broken **solar panels** (level 4 under plan 430). These parts break like solar panels do: they stay on the craft, retracted and broken, and stop working (no antenna power, no radiator draw); the original tears them off whole.

## 4. What is built, what is not

| Item | State |
|---|---|
| Flight log, career log, level, recovery crediting, difficulty options, mode rules | built |
| Level shown: crew panel, part window, editor seats, tracking station, Astronaut Complex | built |
| Hiring and dismissal in the Astronaut Complex with a funds hook | built; **cost sequence and applicant count are `[H]`** |
| Parachute level gate (`EVAChuteSkill`), repack action | built |
| Scientist return on recovered science (`VesselScienceReturn`) | built, **`[H]` level mapping** |
| Stability assist rule (pilot or SAS part) and greyed buttons | built; advanced-mode level gate **open** |
| Leg, wheel, antenna, radiator and solar-panel repair gates | built (plans 430 and 433): legs and wheels break from overload or a hard landing, a panel, antenna or radiator broken by the air stays on the craft, and a person outside gets a Repair action in range at the gated level (legs 2, wheels 3, antennas 4, radiators 4, panels 5; the last three are owner design choices), a repaired part returns retracted; heat and motor burnout have no key in the data and are not built |
| `GeeForceTolerance` | built (plan 668, section 6): the person's endurance in the g blackout |
| `RepairSkill`, `FailureRepairSkill`, `ConverterSkill`, `DrillSkill`, `ScienceSkill` ... | listed by the data, not consumed: no failures, no level-gated drill or converter yet |
| Experience line in the crew window | built (plan 668): "Experience: 20 points (next level at 32)" beside the level |

## 5. Open owner observations

Hire costs of the first hires and the applicant count and renewal rule; whether starting crews are free; the level at which each advanced assist mode opens; what `ConverterSkill`, `DrillSkill` and `RepairSkill` change by level; the mapping of five modifiers to six levels; whether the astronaut complex's capacity comes from the facility tier (step 03).

## 6. G blackout (plan 668)

What the install holds `[C]`: `Physics.cfg` keys `kerbalGOffset` 900, `kerbalGPower` 4, `kerbalGDecayPower` 2, `kerbalGClamp` 20, `kerbalGBraveMult` 1.5, `kerbalGBadMult` 1.5, `kerbalGThresholdWarn` 30000,
`kerbalGThresholdLOC` 60000, `kerbalGLOCBaseTime` 3, `kerbalGLOCTimeMult` 0.0001, `kerbalGLOCMaxTimeIncrement` 1.5, `kerbalGClampGExperienced` True (each with its own comment); the save fields `gExperienced` and
`outDueToG` on a person (the second census row of `docs/01` section 12.4); the difficulty's `GKerbalLimits` (true in 5 of the 8 reference saves with a block) and `KerbalGToleranceMult` (1 in 8 of 8); the dictionary's
"Kerbal G-Force Limits", "Kerbal G-Force Tolerance", "lost consciousness" and "regained consciousness" lines and "Endurance <x>x, Max Sustainable G <y> G"; `Traits.cfg`'s `GeeForceTolerance` modifiers.

What is ours `[H]`: the equation, `sim/Crew/CrewGLoadRules.cs`. Load change per second = `min(g, clamp)^power - offset` with g divided by endurance (break-even `offset^(1/power)` = 5.48 g); a negative change is
`-offset * (|change|/offset)^decayPower`; the load is clamped to the loss threshold; at the threshold the person is out for the base time plus `change * timeMult` a second (at most `maxIncrement`) while the change is positive;
they wake when the time has run out and the load is below the threshold. Endurance = trait modifier at the level (a tourist: the first value) x difficulty multiplier x `1 + (braveMult - 1) * courage` x `badMult` for a badass.
Result at endurance 1: out after 7 s at 10 g, 0.4 s at 20 g, 2.5 minutes at 6 g. The preset (g limits on from Hard) is `[H]`. A measurement in the original (time to pass out at a held g) would replace any of it.

Effects: a person out cannot go outside; while all aboard are out a craft flies only on a probe core with charge, else control is lost ("Crew unconscious - no control"); the HUD veil follows the load.
