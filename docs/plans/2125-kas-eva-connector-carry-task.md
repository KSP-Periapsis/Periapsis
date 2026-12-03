# 2125 task: a person on EVA takes a KAS winch's cable connector, carries it and plugs it in

Plan: [`2125-kas-eva-connector-carry.md`](2125-kas-eva-connector-carry.md). Branch `2125-kas-eva-connector-carry`.

- [x] Find how the original offers the grab (language file, settings file, the DLL's events run through the host).
- [x] Trigger messages for the person (`Collider.isTrigger` registry, `PumpTriggers`).
- [x] The key as the game's key event (`Event.Equals`, `GuiRecorder.PassKey`, the claim's KAS keys, `InputKeys`).
- [x] Part-window create and dismiss events, `Part.Events`, part-level buttons listed and pressed.
- [x] A mod's on-screen messages shown in the HUD (`ScreenMessages`, `ExternalScreenMessages`, `Hud.ModHint`).
- [x] Install-tier tests for the grab, the carry, the plug, the key, the drop and the return; quick-tier tests for the stand-in members.
- [x] Harness check written (`KasCableCheck.Eva.cs`) and the godot head builds with 0 warnings.
- [x] Harness run and its negative control (pictures taken; the connector head on the carried end not seen in them).
- [x] KAS row of `sim/Docs/ModCompatibilityNotes.cs` and the regenerated table of `docs/43-mod-compatibility.md`, `modhost/README.md`, `docs/00-project-plan.md`.
