# Plan 1546 task

Move the remaining servo, rotor, KAL, grapple, science and misc action labels, `ActionGroups.Label(s)`, and the hard-coded English of the hub, tracking station, map menus, contracts window, craft picker, crew windows, Transfer and Vessels panels, updater and boot messages into `data/Strings` in all seven languages; check Chinese and Russian rendering; bundle a licensed CJK fallback font; extend the missing-key scan to every harness report.

Verify: `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), `OwnTextTests`, quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`), install-backed Kal, Rotor, Servo, Grapple, Science, CrewTransfer, PartAction, PartWindow, ActionGroup and Revert tests, `-harness settings-menu -language zh-cn` with and without `PERIAPSIS_NO_FALLBACK_FONT=1`.

## Outcome

Keys 981 to 1183 in each of the seven languages. Quick tier: Data 1302 passed (4 skipped), Sim 5795 passed (3 skipped). Install-backed targeted run: 520 passed. `OwnTextTests`: 12 passed. Godot build 0 warnings.

Font: `-harness settings-menu -language zh-cn` reports no `missingGlyphsOnScreen` with the bundled fallback; with `PERIAPSIS_NO_FALLBACK_FONT=1` it lists the CJK characters (the Chinese UI would then rely on a system font). Russian has no missing glyphs in either run (Open Sans holds Cyrillic). The machine used has system CJK fonts, so the "no system font" case is shown by the glyph check, not by a picture.
