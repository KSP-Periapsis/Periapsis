# 358-eva-controls-task.md - task list

- [x] Read `Qwerty.cfg` EVA_* and the person part's module values (jump force, jetpack power, consumption)
- [x] `EvaMotion`: `Jump`, jump speed, strafe, cfg jetpack numbers, right input and turn sense
- [x] Session: jump, jetpack = RCS switch (`RcsEnabled`) with the craft's state restored on boarding, pack gating, pack nozzle duty
- [x] Menu: `EvaPlantFlag`, `Board`, `EvaToggleJetpack`, `EvaLadder`, `EvaChute`; person's window titled by name
- [x] Keys: `crew.eva_*`, `crew.toggle_jetpack`, flight axes Craft-only; `CrewKeyFrame`, `CrewInputRules`; Godot `FlightKeyState`/`FlightInput`
- [x] Clips: jump pair, `jp_` variants, open/close jetpack
- [x] Pack puffs through `RcsPuffNodes` (`Boot`)
- [x] Tests (`EvaControls358Tests`, animation, input, keys, catalogue count)
- [x] Harness `-eva-script controls` and the orbit pack stages; shots `eva-menu.png`, `eva-pack-ground.png`, `eva-pack-flight.png`
- [x] README rows, plan 323 note, project plan
