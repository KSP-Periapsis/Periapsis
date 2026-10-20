# 413 task - ascent drag check, fine manoeuvre node control

Branch `413-ascent-node`. Read `AGENTS.md`, plans 387, 168, 215, 355, 396, 266, 270, 385, `sim/Aero/DragCubeSampler.cs`, `sim/Aero/VesselAeroSampler.cs`, `sim/Presentation/ManoeuvreEditing.cs`, `godot/Scripts/Ui/ManoeuvrePanel.cs`.

1. Munsplorer ascent at full throttle and throttled: loss table per altitude band (drag, gravity, steering, sea-level Isp), drag by hand against the cubes and the atmosphere at 2, 5, 10, 20, 30 km, thrust and flow against throttle. Fix a real error; else report.
2. Cubic drag law for the Δv handles, wheel steps, typed values, two-decimal readout; tests of the curve.
3. Targeted tests; build `sim/` for both targets and `godot/`; one full `dotnet test` at the end.
