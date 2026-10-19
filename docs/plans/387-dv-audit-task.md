# 387 task - delta-v audit

Branch `387-dv-audit`. Read `AGENTS.md`, plans 291, 330, 365, 368, 369, 378, `sim/Resources/SimpleThruster.cs`, `sim/Craft/DemoEngineModule.cs`.

1. Headless mission of the Munsplorer, per-phase dV from thrust over mass, losses, Isp, mass.
2. Editor 6,820 against a hand rocket-equation sum per stage.
3. Look for stranded propellant, drains, pressure and Isp errors.
4. Tests `DvAudit387Tests`; targeted while working, full `dotnet test` once at the end.
