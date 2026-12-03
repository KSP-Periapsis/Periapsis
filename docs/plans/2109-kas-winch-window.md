# 2109: KAS "Open winches GUI" and the winch's cable controls do nothing

**Status:** on branch `2109-kas-winch-window` (from `experimental-native-modssupport`, tip 3aa32e89). Committed locally, not pushed, not merged.

## Problem

Owner, 2026-11-30, in game on the modded install: "'Open winches GUI' in KAS does nothing." And a second report the same day: "cable controls are also
not doing anything." The test case the owner named: a W-50 winch (`KAS_W1`) with a stock Cubic-Family Medium Strut on it (Near Future Construction's
`truss-micro-02`), in flight.

## Cause

Three separate faults of the native host, found one after the other with a flight test on the owner's craft (`Kas_winch_menu_*` in
`modhost/Tests/KasFromDllTests.cs`). The KAS side was read with `docs/analysis-tools/modil` (method bodies of the DLL, names and operands only; nothing is
kept in the repo).

1. **The window opened but was never drawn.** The part event `OpenGuiEvent` (`KASLinkWinch`) calls `ControllerWinchRemote.ToggleGui`, which sets the
   window open. The controller's `OnGUI` then drew the window with `GUILayout.Window`, and failed on every frame (20 logged exceptions in five frames,
   muted after ten) on four members the stand-ins lacked:
   - `Event.modifiers` (and the `EventModifiers` enum): the window's title formats the open-window key, KSPDev's keyboard formatter reads the modifiers.
     (`Event.KeyboardEvent("&p")` also made an event with no modifiers and no key, so the title read "Alt+None" before the key code existed; it now
     reads the `^ % & #` prefixes and the key, and `KeyCode` has the letters, digits and backslash by name.)
   - `GUILayout.VerticalScope` and `HorizontalScope` with a `GUIContent` (and a string) plus a style.
   - `GUILayout.RepeatButton(GUIContent, GUIStyle, ...)`, which KSPDev's push-button helper calls for the motor's buttons.
2. **The cable controls were dead after the first press.** The winch connector's state machine (`KASLinkSourcePhysical.connectorStateMachine`, a KSPDev
   `SimpleStateMachine`) is started in `OnPartUnpack`. The original sends the message `OnPartUnpack` to a part when its vessel is put into physics; the
   host never did, so the machine had no state. The first "Extend cable" or "Release cable" then took the machine's initial-entry path: the enter handler
   of the deployed state ran, but the leave handler of the locked state (which saves the connector's position) did not, so the connector physics
   dereferenced a position that was never saved and threw. The machine was left half-switched (state set, connector not made), and every later event
   found it in a state it could not leave.
3. **Once the connector could be made, its physics threw.** The loose connector's `FixedUpdate` calls `FlightGlobals.getCoriolisAcc` (and
   `getCentrifugalAcc`), reads `PhysicsGlobals.GraviticForceMultiplier`, `ApplyDrag` and `DragUsesAcceleration`, none of which the stand-ins had (muted
   after ten frames), and taking the connector back (Instant stretch, Lock) loaded `Highlighting.Highlighter`, a type the stand-ins did not have
   (`TypeLoadException` in the state machine's leave handler).

## Change

- `modhost/Runtime/NativeWorld.cs`: after a flight part's modules have started, the part gets the message `OnPartUnpack` (`part.SendMessage`).
- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`: `EventModifiers`, `Event.modifiers`, `KeyboardEvent` reading the key string.
- `modhost/Stubs/UnityEngine.IMGUIModule/GuiTexturesAndScopes.cs`: the content and string overloads of the two layout scopes.
- `Gui.cs` (`GUILayout`): `RepeatButton` with a `GUIContent`.
- `modhost/Stubs/UnityEngine.CoreModule/Values.cs`: `KeyCode` letters, digits, backslash.
- `modhost/Stubs/Assembly-CSharp`: `FlightGlobals.getCoriolisAcc` and `getCentrifugalAcc` (`IvaAndFlightInfo.cs`), `PhysicsGlobals.GraviticForceMultiplier`,
  `ApplyDrag`, `DragUsesAcceleration` (`Aerodynamics.cs`), `Highlighting.Highlighter` (new `Highlighting.cs`: it keeps the glow state, draws nothing).
- Harness: `kas-cable` with `PERIAPSIS_KAS_WINDOW=1` presses the winch's "Open winches GUI" at 3 s, reads the window and clicks its "Release" button at
  5 s, and takes `kas-winch-window.png` (`godot/Scripts/Harness/Flight/KasCableCheck.cs`).
- Docs: `known-bugs.md` (the KAS entry: the winch parts removed, struts and pipes kept), `sim/Docs/ModCompatibilityNotes.cs` (KAS is "works with
  gaps" now) and `docs/43-mod-compatibility.md`.

Not changed: the winch's cable is the session's rope (plans 1762 and 1877), not a PhysX joint, and it already pulled. The question "is building the
winch's cable joint in reach" has the answer "it is built": a winch reels a connected craft out and in through the part menu (test below). What is
still unbuilt is the rigid joints (struts, the tow bar) and the telescopic pipe's joint models (known-bugs).

## Tests (`modhost/Tests/KasFromDllTests.cs`, install tier, `PERIAPSIS_MOD_CORPUS`)

- `Kas_winch_menu_opens_the_remote_window_and_its_buttons_reach_the_winch`: the owner's craft (probe core, `KAS_W1`, `truss-micro-02`, no attachments
  as the other KAS craft tests); "Open winches GUI" is active; before the press no winch window; after it, "Winch Remote Control" with the Release,
  Stretch, Detach and Close buttons and the motor buttons; a click on Release (through `GuiInput`, as the head sends it) takes the cable to 50 m; Close
  removes the window; no exception logged.
- `Kas_winch_menu_cable_events_run_without_exceptions_on_the_owners_craft`: Release cable (0 to 50 m), Instant stretch (back to 0.03 m), Extend cable
  (1.85 m in 3 s: the motor accelerates), Retract cable (back to 0 in 6 s), Instant lock; no exception.
- `Kas_winch_menu_events_reel_a_linked_craft_out_and_in`: the winch linked to a port on a second craft 4 m away; Release cable takes the session
  link's rest length from 4.21 to 50 m, Retract cable (the motor) brings it to 43.0 m in 6 s (2 m/s), Extend cable lengthens it again (43.8 m in 2 s);
  no exception. The craft carries a battery: the winch motor drains electric charge each step and stops without it, as in the original (with only the
  probe core's charge the motor stopped after about 1.4 s).

## Outcome

- Before: the part menu's "Open winches GUI" drew no window; "Extend cable" or "Release cable" threw (`SimpleStateMachine` "Unexpected exception when
  entering state: Deployed") and the connector stayed half-switched. After: 0 logged exceptions in all three tests.
- Harness, `-harness kas-cable -mods KAS -site pad -sun-elevation 80 -craft <owner's craft + a battery>` with `PERIAPSIS_MODHOST_NATIVE=1
  PERIAPSIS_MODHOST_NATIVE_MODS=KAS PERIAPSIS_SITE_CLOSE=cable PERIAPSIS_QUALITY=0 PERIAPSIS_KAS_WINDOW=1 PERIAPSIS_KAS_SHOT_SECONDS=9`, `--max-fps 30
  --audio-driver Dummy`, the modded copy as `-install` (the run's writes go to the harness overlay): the log shows `OpenGuiEvent pressed (found)`,
  `window drawn: 'Winch Remote Control (Alt+P)', 12 elements`, `Release clicked in the window`; the picture shows the window with
  "50.0m / 8.109m" (cable length / real length), the motor readout "0m/s / 2.00m/s" and the buttons Release (greyed, the cable is out), Stretch,
  Detach, Close. Sun 80 degrees. Picture: `C:\tmp\w2109-out\run1\kas-winch-window.png`. No exception in the log.
- The harness run used temporary `-saves C:\tmp\w2109-out\saves1`, `-content-settings` and `-game-settings` under `C:\tmp\w2109-out`; no real saves.

## Open

- The title reads "Alt+P" for the window's key; the original game's own default key (the controller's config field) is not checked against it.
- `OnPartPack` and a second `OnPartUnpack` (a vessel going on and off rails) are not sent: the host does not track packing for a part's own message. KAS
  uses them to re-check the coupling when a vessel unpacks; not measured.
- The head draws the window like any mod window (the "Close" button sits on its own row below the winch row, the layout of the original is not
  checked).
- Struts, pipes and the tow bar (known-bugs).
