# Task 1398: engine behaviours through the module registry

Done by the plan's author in one pass (no delegation). See `1398-mod-engine-behaviours.md` for the design and the numbers.

Acceptance (all met): `VariableISPEngine` and `VariablePowerEngine` leave the unsupported report; each of the 6 NF engine parts gives the published thrust, Isp and electric charge draw at settings 0, 25, 50, 75, 100 through the stock engine path; the setting is in the part window and saved in the part's kept module node; stock engines unchanged (quick tier, targeted tests, Kerbal X launch distance); `sim/` and `godot/` build with 0 warnings.
