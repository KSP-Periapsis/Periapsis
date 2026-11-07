# 1544: Tracking station, remove the standing recovery text

Owner, 2026-11-07: "In tracking station, remove the text about recovery, we have the text when hovering button."

## Problem

The info panel showed a warning label ("Reasons") under the action buttons: "Recover: <why not>" and "Fly: <why not>". The same refusal is
already the tooltip of the disabled button (`SetAction`: tooltip = refusal, else the button's description).

## Change

- `TrackingStationView`: the `_infoReasons` label, its fill code and `ReasonsShown` are gone. The tooltip stays and carries the whole refusal.
- `#PERI_ts_recover_x` and `#PERI_ts_fly_x` removed from the seven `data/Strings` files (unused).
- `-harness tracking` `CheckActions` already compares every tooltip with the refusal; it now also fails if a node named `Reasons` exists.

## Outcome

Checked by the tracking harness numbers (no screenshot): no `Reasons` node, tooltips equal the rule refusals on every row.
