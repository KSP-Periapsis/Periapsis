# 811 - Burn text readout restored

**Problem (owner, 2026-10-31):** plan 791 was asked to remove the second burn bar (the strip) only. It deleted `BurnBar.cs`
and with it the countdown to the burn, the burn time and the delta-v remaining beside the navball.

**Fix:** `godot/Scripts/Ui/BurnReadout.cs` is the text of `BurnBar` as it was before 7fd8ffaf, without the strip; it shows the
lines of the HUD's `BurnBarModel` and sits in the readout column under target and landing as before. The navball arc stays the
one bar. `UiTheme.BurnLater` and `BurnBarHeight` are back; the strip constants stay gone.

**Outcome (numbers):** `-harness burnbands`: text `[> STAGE; T-13.7s; (22.3s)]` with the node, `[> STAGE; BURN 13.3s; 300 / 500 m/s]`
in the burn; the readout has one child (the line box, no strip). `-harness manoeuvre`: pass; countdown 903.7 s against 903.67 s
expected, duration line `(22.3s)` equals the HUD's burn time. 0 build warnings.
