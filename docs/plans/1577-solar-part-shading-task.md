# Task 1577: solar panels shaded by the craft's own parts

Done in one branch; see `1577-solar-part-shading.md` for the design and the cost numbers.

Acceptance: `SolarPanelShadeTests`, `PanelEclipseTests`, `ElectricalSystem076Tests` and `PartWindowModelTests` pass; the quick tier passes; `-harness physics-rate -rate-script idle` on the Kerbal X and on the 601-part craft writes `solarPanels`, `shadedPanels`, `panelsBlockedFacingSun` and the `ec.panel-shade` scope; `dotnet build sim/Periapsis.Sim.csproj` and `godot/Periapsis.Godot.csproj` have 0 warnings.
