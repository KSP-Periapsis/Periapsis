# Career 11: crew hiring, experience, levels and traits

**Size:** L. **Depends on:** 02, 03. **Ships:** the Astronaut Complex hiring, crew experience and levels, and trait effects.

## Goal

In career the roster starts small. The Astronaut Complex lists available applicants and lets the player hire for funds (cost rising with the number already hired), fire an idle member, and see each member's level. Crew gain experience from flights (reach orbit, land elsewhere, recover) and level up (0-5). Traits (Pilot, Engineer, Scientist) give abilities that scale with level: SAS modes, repair, drill and converter efficiency, lab and experiment boosts, EVA transfer.

## What exists to build on

`CrewRoster`, `CrewMember` (role, status, `SaveType`), `CrewNames`, `LaunchCrew`, plan 071 and 334, `CrewRosterConfig`, portraits (352), crew figures (348); the roster screen in the Astronaut Complex hub building; roles already modelled; step 03's crew-count limit.

## Data to decode

- **Trait definitions** (`EXPERIENCE_TRAIT` / `EXPERIENCE_EFFECT` nodes in `GameData/Squad/Resources` or a `Squad/Experience` folder: **locate**, `docs/25` lists nine `Resources` cfgs, none of them traits, so these may live elsewhere or be compiled). If found: per trait the effect names per level (`SAS`, `Repair`, `Science`, `Conversion`, `Harvest`, `Drill`, `Autopilot`, `Rover`...) with numeric parameters. If not: `[OBS]` and implement the visible ones first: pilot SAS-mode levels, engineer repair, scientist lab and experiment reset.
- Part cfgs' `experienceEffect`-like keys (`ModuleScienceConverter` `scientistBonus`, drill and harvester `Efficiency`/`ExperienceEffect` keys in `docs/25`/`docs/22`): census what keys reference crew skill.
- Experience flight-log points table: **[OBS]** (e.g. "orbit home body" counts a given amount). The original's level thresholds (0..5) and the per-event experience values; the hire cost sequence and its base; the courage/stupidity attributes (cosmetic, can skip).
- Name and appearance sets already in `CrewNames`; applicant generation seed.

## New shared sim rules

- `CrewExperience` (flight log entries: body and event, derived level) stored per member; `LevelFor(log)`, increments applied when the vessel is recovered (the original grants experience on recovery of the surviving crew, not during flight **[OBS confirm]**).
- `CrewTraits.Effect(member, effect)` returns a level-dependent value; consumers: SAS mode availability by pilot level (step flight rule), repair via a part (engineer), lab and converter bonus (05), drill efficiency (existing `208`), experiment reset by a scientist.
- Hiring: `Hire(applicant)` with cost = base x (1 + factor per already-hired) **[OBS]**, limited by crew cap from the Astronaut Complex level (03); applicants regenerate over time.
- Firing; the missing and dead handling stays as plan 344.
- Tourist role: stays.
- Science mode: hiring is free or disabled **[OBS]**; default: the full roster is available as in sandbox, traits still apply (decision recorded when decoded).

## UI

Astronaut Complex: two lists (Available and Assigned/Applicants), applicant card with name, trait, level, and the cost; Hire and Fire buttons; a detail with the flight log and level stars (the portrait from plan 352). Editor crew assignment shows level stars and trait icons. Flight: SAS buttons greyed with a tooltip by level when no capable pilot (rule decided after decoding).

## Save format

Crew roster entries (the save's `ROSTER`) gain `experience` and a flight log (the save format has per-member roster nodes with `trait`, `state`, `type`, `brave`, `dumb`, `badS`, `veteran` and a `CAREER_LOG` / `FLIGHT_LOG`: census a stock save in the install and keep the same keys so saves stay readable); `career.json` stores the applicants and hire count. Revert restores experience.

## Verification

Unit: level thresholds from hand logs, hire cost sequence and cap, trait effect lookups, recovery grants the right entries, a crew member lost gains nothing. Harness: hire, fly to orbit with a pilot, recover, level shows in the roster and editor; SAS gating where implemented.

## Risks

Trait effects touch many systems (autopilot, SAS modes, repair, drills): ship the data layer plus two consumers per plan and list the rest. If the trait data is compiled, much of this is `[OBS]`. Save format must tolerate the original's keys without claiming exact compatibility.

## Owner observations needed

Hire costs for the first five hires; the level thresholds and experience per event; the pilot SAS level table; the engineer and scientist effects at each level; applicant count and refresh rule.
