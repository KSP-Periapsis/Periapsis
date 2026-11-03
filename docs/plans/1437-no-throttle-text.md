# 1437 No throttle text under the navball

Owner, 2026-11-03: the throttle percentage text at the bottom of the navball goes; the bar is enough (clean UI).

## Change

`NavballView` loses the `THROTTLE n%` label (field, creation, placement, per-snapshot update) and `UiTheme.ThrottleLabelGap`. The throttle bar is untouched. No harness check read the label (searched `godot/` and `tests/`).

## Verification

Godot build 0 warnings, quick tier, `-harness navball -site pad` screenshot.
