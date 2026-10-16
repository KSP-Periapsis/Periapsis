# 323-eva-boarding-keys-task.md — task list

- [x] Reproduce the EVA collision with numbers (four walks, install pod); cause: held craft's rails record one step old (175 m/s of ground speed) plus a person with no shape
- [x] `HeldPieceAt` for the held collision and `PositionOf`; `TrySphereAgainstBoxes` for a person; no push while a ladder is held
- [x] `EvaVesselCollision323Tests`: four directions at 50 and 60 Hz, hand values, Board from the part window and the prompt rule
- [x] `Board` refactor (`BoardPart`, `WhyCannotBoard`, `PartBoxesOf`), `ActionBoard` in the part window
- [x] `ControlState`, `AreSimultaneous`, `ControlsRules.FindConflict` across the flight scene; `FlightKeyConflicts286Tests` context-aware
- [x] Default keys from the install's `Qwerty.cfg` (`OriginalDefaultKeys323Tests`), Nordic table test
- [x] Godot: physical-key reads (`KeyBindings.IsHeld/Matches/Label`, `KeyMap.NeutralNameOf`), board prompt, `PartPicker` other vessels, window closes after Board
- [x] Harness: `eva -eva-script collide`, `input` (warp by position, B brake, B board)
- [x] README rows; plan 286's note about Semicolon superseded by this plan
- [ ] Not done: the original's EVA ground controls (A/D strafe, Q/E turn, Space jump), an EVA lights action
