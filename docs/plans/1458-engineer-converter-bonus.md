# 1458: the crew factor of drills and converters from the module's keys, and the lab speed checked

**Status:** done on branch `1458-engineer-converter-bonus` (2026-11-03). Owner: "fetch relevant information we are missing" from the public wiki.

## Sources (public, `[P]`)

- Engineer page, https://wiki.kerbalspaceprogram.com/wiki/Engineer: the rate by the best engineer aboard is 25, 45, 65, 85, 105 and 125 % for levels 0 to 5, 5 % with none.
- Scientist page, https://wiki.kerbalspaceprogram.com/wiki/Scientist (last edited 2019, a stub): "Research at 5x, 9x, 13x, 17x, 21x speed in lab" for levels 1 to 5.
- Mobile Processing Lab MPL-LG-2 page, https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2 (plan 791's source): the data-used-per-day table by scientist level, and two scientists add.

## 1. The crew factor, now data-driven

Plans 1383 and 1386 had the table hardcoded (`DrillEngineer`: 0.25 + 0.2 x level, 0.05 with none), applied by the **presence of a thermal curve** and by `Role == Engineer`. The install states it: every converter and harvester module that uses it has `UseSpecialistBonus = true`, `SpecialistBonusBase = 0.05`, `SpecialistEfficiencyFactor = 0.2` and `ExperienceEffect = ConverterSkill | DrillSkill` (14 modules; the two fuel cells say `UseSpecialistBonus = false`; the asteroid and comet drill modules carry their own copy). The wiki's table is `Base + Factor x (level + 1)`, `Base` with nobody aboard.

- New `Periapsis.Data.Parts.SpecialistBonus` (`Effect`, `Base`, `Factor`, `Multiplier(int? level)`), read once per module definition with the module (`ResourceConverterEntry`, `ResourceHarvesterEntry`, `AsteroidDrillEntry` gain a trailing `Specialist`, null when `UseSpecialistBonus` is not true or no `ExperienceEffect` is named: no crew factor). `DrillEngineer` is deleted.
- The session's `CrewFactor(entry, bonus)` (`DemoFreePlaySession.Converters.cs`) takes the highest level of a person aboard **whose trait has the module's effect in `Traits.cfg`** (`CrewTraitCatalogue`: Engineer has `ConverterSkill` and `DrillSkill`; a mod trait that adds the effect counts). Without a trait file (a session with no install) the engineer is taken to have it. The fuel cells keep factor 1 (not the thermal-curve test any more).
- Crew experience off: `ExperienceOf` already gives everybody top level, so the factor is the level 5 value (125 %). Nothing new was needed; recorded here.
- The part window already shows the rates at T x m (plan 1386). Whether the original also prints the bonus as a line is not given by a source in hand, so no line was added.
- Heat (`SpecialistHeatFactor`) is unchanged, as in plans 1385 and 1386.

## 2. The lab speed: checked, not changed

`ScienceLabRules.DailyFraction(level) = 0.108 % + 0.027 % x level` is the MPL page's table exactly (level 0 works), and it equals the level-0 rate times `1 + 0.25 x level`, which is the install's own `scientistBonus = 0.25` per star in `largeCrewedLab.cfg`. The Scientist page's "5x ... 21x" would be steps of 4 per level (`scientistBonus = 4`), contradicts the install and the MPL table, and is a 2019 stub; it is **not** used. Two scientists add their shares (the lab holds two): already implemented and tested. A test now pins the ratio to the install key.

## Tests

`DrillEngineerTests` (the factor from the keys and the effect, base/factor read from the module, no factor for `UseSpecialistBonus = false` or no effect), the existing drill, converter, heat, harvesting and asteroid tests with the keys in their fixtures, `Science405LabTests` (ratio `1 + 0.25 x level`, two scientists add).
