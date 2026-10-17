# 329 task

- Godot only (Unity frozen). Files: `godot/Scripts/SunLight.cs`, `LookCheck.cs`, `SiteCheck.cs`, `Hub/HubCheck.cs`; `data/Settings/GraphicsSettings.cs`; tests `ChuteWobble329Tests`, settings tests.
- Run: `-harness shadows -site pad`, `-harness site -craft <craft> -site pad` (JSON `site.deck`), `-harness hub -hub-tier N` (JSON `padDeck`), `PERIAPSIS_KSP_INSTALL=<install> dotnet test --filter ChuteWobble329`.
- Done when: shadows 21/21, settings tests green, full suite green.
