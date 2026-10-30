# Plan 762: typing in a text box does not drive the craft or the crew member

Owner report 2026-10-30: typing a flag name on EVA walked the person (W/A/S/D/space also reached the EVA controls).

Cause: flight, EVA and map keys are polled (`KeyBindings.IsHeld` -> `Input.IsPhysicalKeyPressed`), not delivered as events, so a LineEdit consuming the key event did not stop the poll. Only the debug window and manoeuvre panel had a private guard in `Boot.cs`.

Fix: one guard in `KeyBindings.IsHeld` (`TextInputHasFocus`: the root viewport's focus owner is a LineEdit or TextEdit). Every polled binding (including `Edge`) goes through it, so every text field in every dialog is covered. Enter/Escape are events handled by the dialogs and are unchanged.

Check: `-harness eva -site pad -craft "Ships/SPH/Crater Crawler.craft"` step `typingBlocksKeys`: W/A/S/D/space with the flag dialog's name box focused read as no held key and the box holds "wasd ".
