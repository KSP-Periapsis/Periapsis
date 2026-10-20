# CommNet 08: difficulty options and the career interplay

**Status:** DONE (2026-10-20), plan 429 (with steps 05 to 07). Eight rows in the difficulty page's "CommNet Options" group (the install's own labels), `game.json` `difficulty.commNet`, defaults the modal values of the 16 shipped blocks `[P]` and the network off in every mode; plasma blackout is stored only. The DSN powers per level are still not recorded (the limits table's empty rows). Sandbox has no difficulty page, so it cannot switch the network on (owner item 18). The record is `docs/38` section 8, items 13 and 18.

**Size:** M. **Depends on:** 03, 05; career 01 and 03 for the career parts. **Ships:** the game options that switch the network and its effects, and the tracking station level limits.

## Goal

A game chooses whether the network is on and how strict it is. In career, the Tracking Station level sets the DSN power (the range the home stations reach), and the other buildings' limits already in `docs/plans/career` stay as they are.

## What exists to build on

Career 01 `GameDifficulty` and the new-game difficulty page, career 03 `FacilityLimits` (the Tracking Station level), step 02's DSN levels, step 05's control states and step 06's transmission; `game.json` (`mode` and `difficulty`).

## Data to decode

None new. Option list (from the original's difficulty page; the labels may be in the dictionary): **enable the network**; **require signal for control** (off = the control rules of 05 do not apply; on = they do); **range modifier** (a multiplier on all antenna powers), **DSN modifier** (a multiplier on ground station power), **occlusion modifier** for a vacuum or atmosphere **[VERIFY: whether the original has these]**; **plasma blackout** (stretch, tied to the heating work). Default values per preset are [VERIFY] and live in the career 01 preset table.

## New shared sim rules

- `CommNetOptions` record on `GameDifficulty`: `Enabled`, `RequireSignalForControl`, `RangeMultiplier`, `DsnMultiplier`; sandbox default Enabled false; career and science defaults [VERIFY]; existing games read as disabled.
- The solve (03) takes `RangeMultiplier` and `DsnMultiplier`; step 05 reads `RequireSignalForControl`; step 06 reads `Enabled` (disabled means instant transmit as today).
- DSN power by level: sandbox and science use a fixed level (the top, or a game option); career reads the Tracking Station level from `FacilityLimits` (career 03) **[VERIFY mapping: level to power]**. Upgrading the Tracking Station takes effect at once.
- Without the career steps, the option stands alone: a sandbox player can enable the network with the top DSN level.

## UI

New game and in-game settings: a "Communication network" block of toggles and sliders in the difficulty page (career 01's page gets the block when this step lands); the Tracking Station upgrade tooltip in the hub shows the DSN range; the map overlay (07) toggle is available only when enabled.

## Save format

`game.json` `difficulty.commNet` object (`enabled`, `requireSignal`, `rangeMultiplier`, `dsnMultiplier`); absent reads as disabled. Facility level lives in `career.json` (career 03). Revert: unchanged.

## Verification

Unit: option defaults per mode, the multipliers scale the solve (range x2 doubles each link's range), disabled means every vessel counts as connected with full strength, the level-to-DSN mapping. Harness: the same probe flight with the network off (never locked), on with the control option off (no lock, overlay works), and on with the option on (locks); upgrade the Tracking Station and see a far link appear.

## Risks

Existing saves must not change behaviour: the default off is the guard, with a test that loads a stock save with and without the field. Difficulty page growth: keep the block collapsible.

## Owner observations needed

[VERIFY] The three DSN powers per Tracking Station level; which options exist and their presets; whether science mode has the network on by default; what the original does on upgrade of the Tracking Station to the existing links.
