# Career 10: Mission Control UI and contract tracking

**Size:** L. **Depends on:** 09. **Ships:** the Mission Control screen and the in-flight contract tracker.

## Goal

From the hub the player opens Mission Control, sees Available, Active and Archive tabs, reads a contract's synopsis, parameters, deadline and rewards, and accepts, declines or cancels it. During flight a compact tracker shows active contracts' parameters with live progress, and completion shows a message and a payout.

## What exists to build on

The UI kit (`Ui/UiKit`, `UiTheme`, plan 266), the hub building focus and info panels (plans 252, 262, 273), flight messages, the tracking station list/detail layout (plan 334) as a layout pattern, the `Contract` model from 09.

## Data to decode

Text templates and strings from the dictionary (09 lists them). Icons: contract-type and agency icons from the install's UI atlas if found, else labelled tiles. The agency (issuer) names and their flags are in the dictionary and the flag atlas (`docs/31`).

## New shared sim rules

A view model `MissionControlModel` (lists, sorting, filters, selected contract detail text with parameters rendered with progress), kept in `sim/Presentation` like `TrackingStationModel`, so the Godot view stays presentational. Rules for what is declinable and cancellable and the penalty preview text come from 09.

## UI

Hub: Mission Control building opens the screen (the screen is blocked when the building is at a level with no contracts: level text). Layout: left list with type icons and deadline chips, centre detail with the parameters tree (done, pending, failed marks), right the reward panel (advance, completion, failure) in funds, science and reputation, Accept and Decline buttons, an Active tab with Cancel. Flight: a collapsible contracts panel, a toast on parameter progress and on completion, and the contract's target shown on the map when it has an orbit or place (the target marker in map view). Both window sizes.

## Save format

None new; the model reads 09's state. UI state (the last selected tab) is a setting, not a save.

## Verification

Unit on the model: sorting, filtering, text with the placeholder substitution, penalty preview. Harness: open the screen from the hub, accept the first available contract by a real click, verify it moves to Active, cancel and confirm the penalty appears, accept again, fly the cheat to completion and see the toast; check clipping at both sizes.

## Risks

Text length and layout of long synopses; rendering of orbit-based parameters in the tracker. Keep the first version text-only.

## Owner observations needed

Screenshots of the original's Mission Control and the in-flight tracker for layout reference (optional; the plan can proceed from the described structure).
