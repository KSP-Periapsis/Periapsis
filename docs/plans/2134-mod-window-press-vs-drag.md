# 2134: a press on a mod window's control goes to the control, not the window drag

**Status:** implemented on branch `kis-slot-press-vs-drag`; see Outcome for what was and was not run.

## Problem (owner playtest, KIS container window on EVA, real mouse)

Pressing and dragging an item in a slot moved the whole window; a plain click on the slot did nothing (the item did not attach to the cursor).

## Cause

Two faults in the head's path, both missing from every earlier check because those injected `ExternalGuiInputKind.Press` straight into the provider:

1. `ExternalGuiLayer.Press` found no keyed control under the pointer (a KIS slot is an unkeyed box that reads the mouse event) and so started the window drag on any such press, in any window that had called `GUI.DragWindow`. Nothing was ever sent to the mod, so KIS never saw the mouse down: the click did nothing.
2. The stand-in's `GUI.DragWindow` only marked the window draggable. In the engine it takes only a mouse down that no control drawn before it has used (`Event.Use()`), inside the rectangle it was given.

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`, `GuiRecorder.cs`: `GUI.DragWindow(rect)` (and the no-argument form: the whole window) starts a drag for a mouse down inside its rectangle that is still unused, and uses the event. `GuiRecorder.LastPressStartsDrag` holds the answer for the last queued press (true until the window's pass runs, so a window not drawn by IMGUI, for example the canvas UI stand-in's, keeps dragging on any press).
- `sim/World/ExternalModules.cs`: `IExternalModuleProvider.GuiPressStartsDrag` (default true); `modhost/Runtime/NativeModuleProvider.cs` answers it from the recorder.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: a press on a window's own area first goes to the mod as a `Press` (window-local); the window drag starts only if the provider says the press was left to the drag area. The release is sent as a `Press` "up" to the window under the pointer (or to the screen, for a drop in the world), as the engine delivers a mouse up. Keyed controls (buttons, toggles, sliders, text) are unchanged.
- Tests: `modhost/Tests/GuiPressTests.cs` (a slot that uses the event does not start the drag and empty area does; negative control: a slot that leaves the event unused lets the drag area take it; a title-strip drag area drags only on the strip).
- Harness: `-harness editor-part-mods ... -mods-kis-gui` pushes a real mouse press, a move and a release into the viewport on the container's slot 0 and checks the window did not move and KIS has the item in hand (`EditorCheck.ModParts.cs`).

## Outcome

- Quick tier: three `Passed!` lines (Data 1395, Sim 6341, ModHost 648); `GuiPressTests`, `GuiPlayerMoveTests`, `GuiEventPassTests`, `ModGuiWindowTests` pass. `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings.
- Harness `-harness editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench -mods-kis-gui 1 -mods-kis-drop 0 -mods-skip-presses 1` (modded install read only, native host, temp saves): "real-input press and drag on slot 0: window stayed (397,50 to 397,50); item in hand KIS_wrench", and the rest of the drag/drop flow still passes. Not run: the harness without the fix (the negative control is at test level) and a real mouse by hand.
- A KAS/KIS slot that reads the press but does not call `Event.Use()` would still be dragged, as in the engine; the KIS slot here does use it (the window stayed).
