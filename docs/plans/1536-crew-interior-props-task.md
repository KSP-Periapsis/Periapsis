# 1536 task (pre-approved by the owner 2026-11-07)

1. `sim/Presentation/IvaNavballRules.cs`: marker enum, `Place`, `DirectionOf`, constants. Tests: `IvaNavballRulesTests`.
2. `godot/Scripts/Ui/NavballShader.cs`: `to_flight` uniform and a `CreateMaterial(..., Basis toFlight)` overload; `NavballView.Assets`.
3. `godot/Scripts/Iva/InteriorGauges.cs`: `InternalNavBall` hides the prop's marker quads, hangs the symbols, `SetNavballLook`, harness readings (`NavballMeasures`, `NavballMarkers`, `NavballsSharp`, `PropMarkerQuadsVisible`); `IvaView` calls it with the HUD's assets (`NavballAssets`, `NavballSharp`), set in `Boot`.
4. Harness: `iva-gauges` `navball` row and the `iva-gauges-navball` picture; `plainFaces` in `iva-gauges` and `iva-spaces` (a drawn prop mesh with no texture is a problem).
5. Docs: plan, stub `crew-iva-portraits`, `docs/32` section 6 and 9, `docs/00-project-plan.md`.
