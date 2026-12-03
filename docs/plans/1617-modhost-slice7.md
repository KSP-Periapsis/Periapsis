# 1617: modhost native DLL layer, slice 7 (mod IMGUI windows, part-window pictures in front, a third mod from its DLL)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1617-modhost-slice7`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1617-modhost-slice7-task.md`. **Builds on:** plan 1616 ("Not done").

## Goal
1. Mod IMGUI windows: stand-ins for the engine's immediate-mode GUI (`GUI`, `GUILayout`, `GUILayoutUtility`, `GUIStyle`, `GUISkin`, `GUIContent`, `Event`) that
   record each OnGUI call into an engine-neutral model, and a Godot renderer that routes input back (buttons, toggles, sliders, text, scroll views, window drag).
   Proven on Near Future Electrical's reactor control window; general, not reactor-specific.
2. The harness pictures of a DLL part's window show that part's window in front (`science-dmagic-capacitor-window.png`/`-reactor-window.png` showed the boom's).
3. A third mod running from its own DLL, compared numerically with our port.

## Provenance (unchanged from 1610)
Mod DLL metadata (`docs/analysis-tools/modsigs`), the mods' published source read as text (Near Future Electrical's `ReactorUI.cs`, `ReactorUIEntry.cs`,
`UIResources.cs`, `FissionReactor.cs`; Near Future Solar's `ModuleCurvedSolarPanel.cs`), the engine vendor's public script reference for the GUI API's names and
enum orders, our own sim. No original or engine-vendor assembly was opened, loaded or reflected over; nothing under `../unity-merged`, `../decompiled` or
`RECONSTRUCTION-NOTES.md` was read.

## Design
- **Stand-in assemblies `UnityEngine.IMGUIModule` and `UnityEngine.TextRenderingModule`** (modsigs: Near Future Electrical binds both at 0.0.0.0). The GUI API
  (`modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`) records into `Periapsis.ModHost.Native.Gui.GuiRecorder`: one element per call (label, box, button, toggle,
  slider, text field/area, texture with its UV rectangle, scroll view, toolbar/selection grid) in window coordinates, with its style's size, weight and alignment and
  `GUI.color`. `GUILayout` lays out in one pass: groups take the next rectangle of their parent; a label is 0.6 x font size wide per character, a line 1.6 x font
  size high [H]; spacing 4 px [H]; `FlexibleSpace` takes nothing [H]; a layout scroll view's viewport is its options' size, its content size is known at its end [H].
  `GUI.BeginGroup` and scroll views shift the origin; elements keep the index of the scroll view that clips them. `HighLogic.Skin` is a stand-in skin with named
  styles. `ScriptableObject` and `ScaleMode` are in the core stand-in.
- **Controls by draw order.** A control's key is its window id, the drawing type and its index among the window's controls in the pass (the engine's own control ids
  come from call order) [P]. An input queued for a key is returned by that control in the next pass: a click makes `Button` true and flips `Toggle`; a value is a
  slider's (clamped) or a toolbar's selection; text replaces a field's text (cut to its maximum); a scroll sets a scroll view's position; a move shifts the rect the
  mod passes to `GUI.Window` (the mod keeps the returned rect, as when the engine drags it).
- **Passes.** `EngineRuntime.SendToAll("OnGUI")` runs every started behaviour's OnGUI as a repaint event [H] (the engine runs layout, input and repaint passes); the
  provider runs one pass after each step, and two at once for an input (the first answers it, the second records the result).
- **Sim model** (`sim/World/ExternalGui.cs`): `ExternalGuiWindow`, `ExternalGuiElement`, `ExternalGuiInput`; `IExternalModuleProvider.GuiWindows()` and
  `GuiInput(...)` (defaults: none, ignored).
- **Godot** (`godot/Scripts/Ui/ExternalGuiLayer.cs`, in the flight HUD over the part windows): drawn by hand (`_Draw`, no node per element), redrawn when the
  provider's list changes; takes the mouse only over a window. Textures load from `GameData/<name>.png|.dds` through `AgencyLogos.Texture` (the install's picture
  reader). Mod pixels are drawn 1:1 [H].
- **Pictures (goal 2).** `ScienceCheck.OpenWindow` moves the part's window to the front, and the dmagic script takes each window's picture one step after bringing it
  forward (a picture is of the last drawn frame, so a window raised in the same step was not yet in it).
- **Third mod (goal 3): Near Future Solar's `ModuleCurvedSolarPanel`** (NearFutureSolar.dll; binds only the core, animation and physics stand-ins). What it needed:
  - The stand-in world's axes are now the **active vessel's assembly frame** (the part poses sit in it unturned); bodies and other vessels are placed through the
    vessel's attitude (`ExternalVesselState.Attitude`, `InertialToAssembly`/`AssemblyToInertial`; the reflection between the assembly and body frames is inside,
    docs/23), and other vessels are turned by their own attitude. Before, the world was the inertial frame with Y and Z swapped and the vessel unturned: distances
    were right, a direction from a part to a body was not (the panel read a sun cosine of -0.70 with the sun 60 degrees up).
  - `FlightGlobals.GetHomeBody` is the body marked home (`ExternalBody.Home`, the session's pad body); it was `bodies[0]`, the star. Added
    `CelestialBody.isHomeWorld`/`bodyTransform`, `FlightGlobals.getAltitudeAtPos`, `ModuleDeployablePart.DeployState` (the archived reference's order [P]),
    `GameSettings.KERBIN_TIME`.
  - The port's stock solar equivalent of a module the provider supplies is dropped from the session's solar map (`ExternalModules.WithoutSuppliedSolar`): both the
    DLL and the port made charge.

## Acceptance
- `ModGuiWindowTests` (corpus): the reactor's own control window opens from its part-window event and is drawn from the DLL; its power slider, ON toggle,
  advanced-controls button, safety slider and a window drag all reach the reactor or the window.
- `NearFutureSolarFromDllTests` (corpus): the DLL panel's charge equals the port's within 10 % (owner's rule) at two sun elevations.
- Godot `-harness science -science-script dmagic` with Near Future Electrical and DMagic: the reactor's IMGUI window is drawn and a click on its power slider sets 25 %.
- Quick tier three `Passed!` lines; `Periapsis.sln` and `godot/` no new warnings.

## Outcome (2026-11-11)
- **IMGUI (goal 1):** the reactor control window draws 26 elements from NearFutureElectrical.dll (title, close button, reactor icon from the mod's atlas, name, ON
  toggle, settings button, heat/power/life readouts, temperature bar with its two notches, power slider 0..100, advanced-controls button); with advanced controls 34
  (auto-shutdown toggle and slider 700..2000 K, warp-limit toggle and slider 0..7). Test: slider to 40 gives `CurrentPowerPercent` 40; ON flips `IsActivated`;
  safety slider to 1200 gives `CurrentSafetyOverride` 1200; a drag of (30, -20) moves the window by exactly that. 0 mod exceptions.
- **Harness:** both mods, every check passed (counts in the task doc): the reactor window opened from the part window, drawn, and a click a quarter along its power
  slider set 25 % (the part window's `Power Setting` reads 25). `science-dmagic-reactor-imgui.png` shows the window; `science-dmagic-capacitor-window.png` now has
  the capacitor's window in front.
- **Third mod (goal 3):** Near Future Solar's curved panel from its DLL, 1 s of charge on the pad: sun 60 degrees up, port 9.9179 and DLL 9.9165 (-0.01 %); sun 20
  degrees, port 18.8969 and DLL 18.8963 (-0.003 %). 0 mod exceptions.

## Guesses left in
- One GUI pass a frame, as a repaint [H]; laid-out text sizes and spacing [H]; `FlexibleSpace` takes no room [H]; mod pixels drawn 1:1 [H].
- A control is the same control across passes while it keeps its draw index in its window [P].
- `EventType`, `FontStyle`, `TextAnchor`, `ScaleMode`, `DeployState` values in the public references' order [P].
- `GetHomeBody` without a marked body falls back to the first body that orbits something [H].

## Not done (next slice)
- Localisation tags show raw in the reactor window (`#LOC_NFElectrical_reactor-0625_title`): the stand-in `Localizer` does not read the mods' dictionaries.
- No toolbar: `ApplicationLauncher.Ready` stays false, so a window opened only from a toolbar button cannot be opened (the reactor's part-window event opens it).
- Text fields are basic (typed characters and backspace, no cursor) and no test types into one (the reactor's rename popup has one).
- Scroll views clip whole elements only (an element partly inside is drawn whole).
- No Godot harness check drives the editor slider (from 1616).
