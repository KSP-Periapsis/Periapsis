# Plan 2128: KIS inventory window: slot grid, title, info box and the Remove Helmet button

**Status:** implemented on branch `kis-window-slots` (from `experimental-native-modssupport`), committed, not pushed. Owner pre-approved the fix.

## Problem (owner playtest, full mod set, EVA, Tab)

The person's KIS window showed only its left column (portrait, "Remove Helmet", info box, Close), the title read "| Engineer", the info box's Cost line was on the
box's edge, and "Remove Helmet" did nothing.

## Causes (read from what KIS calls through the stand-ins; `-harness editor-part-mods ... -mods-kis-gui -mods-kis-fps 1` dumps each KIS window's elements)

1. **Slot grid:** the stand-in recorded the grid correctly (eight 50 x 50 boxes at x 172 and 226, inside the 284 px window). The head did not draw them: plan 2086
   made an empty Box with no style background draw no frame (Kerbal Engineer's transparent spacer), and a KIS slot is an empty Box of the skin's own `box` style.
   Fix: `ExternalGuiPaint.DrawsNoFrame` takes the style name, and an empty Box of style `box` draws its frame (Kerbal Engineer's spacer has a style with no name,
   still no frame, checked with `ker-flight-drag`).
2. **Cost line:** KIS appends three lines with `AppendLine` into a 45 px box at font size 11. The head counted the trailing line break as a fourth line and spaced
   lines by the font's height (15.5 px at 11, the original's about 13). `ExternalGuiLayer.Text` ignores trailing empty lines and steps by at most 1.25 x the size.
3. **Title:** KIS heads a person's window `"<part title> | <trait>"`; the kerbal part's config has no title. `ApplyEvaState` gives the person's part its own copy of the
   loader entry with the person's name as title ([H], the original's text is not in the install's data).
4. **Remove Helmet:** the click reached KIS, which calls `KerbalEVA.ToggleHelmetAndNeckRing` and reads the helmet model's `activeSelf` back for the label. The
   stand-in method was empty. It now shows or hides the helmet model, raises `GameEvents.OnHelmetChanged` and tells the host; the host sends
   `ExternalHelmetChanged` to the flight, which takes the controlled person's helmet off or on by the same rule as the part window's action (`ToggleEvaHelmet`: no air
   or too hot/cold refuses, and the refusal puts the model back). The head draws the figure's helmet from the roster, so the figure follows. The sim's value is written
   to the model every step unless a toggle waits for its answer.
5. **Portrait:** not fixed, see `known-bugs.md` (the stand-in kerbal part has no mesh).

## Files

`sim/World/ExternalGui.cs`, `sim/World/ExternalModules.cs`, `sim/Presentation/DemoFreePlaySession.ExternalWorldChanges.cs`, `godot/Scripts/Ui/ExternalGuiLayer.cs`,
`modhost/Stubs/Assembly-CSharp/StockParts.cs`, `modhost/Stubs/Assembly-CSharp/World.cs`, `modhost/Runtime/NativeModuleProvider.{KisFlight,WorldChanges,Decouple}.cs`,
`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (`-mods-kis-fps`: layout dump, slot frames, elements inside the window, title, helmet click both ways).
Tests: `ExternalGuiPaintTests` (negative control: style "" draws no frame), `WorldChangeTests` (helmet off in air, refused in vacuum), `KerbalHelmetStandInTests`.

## Outcome

The harness run (KIS cut list, `PERIAPSIS_MODHOST_NATIVE=1`) passes: slot grid drawn in both windows, title "Tamon Glenton | Pilot", helmet button reads
"Remove Helmet" then "Put On Helmet" with the sim's helmet True, False, True. The figure's helmet was not photographed (the harness camera does not frame the person).
