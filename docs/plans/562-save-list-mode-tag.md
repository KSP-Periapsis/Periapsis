# 562 - Save list shows every game's mode

Owner request 2026-10-23: the Load list tagged only non-sandbox games ("[Career]"); a sandbox game showed nothing.

Change: `StartMenu.ModeTag` (godot/Scripts/Boot/StartMenu.cs) is one rule over the mode, `"   [" + GameModeRules.DisplayName(mode) + "]"`, so a game reads "[Sandbox]", "[Science]" or "[Career]" (a missing mode is sandbox; an unknown stored mode shows its own text).
Second part (owner): no raw "UT <seconds>" for the player. The existing shared formatter `TrackingStationModel.FormatUniversalTime` ("Year Y, Day D, HH:MM:SS", 6 h day, 426-day year, from year 1 day 1; covered by `TrackingStation334Tests`) now also drives the Load list rows, the flight status panel's UT row (renamed "Date") and a new live date line under the hub's local time (top-left box). The tracking station and the message texts already used it. Remaining "UT" text is log output only.
`ModesCheck` still asserts "[Career]" for a career game; no other test reads the list text.
