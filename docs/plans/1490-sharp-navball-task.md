# 1490 task (approved by the owner 2026-11-06)

1. `sim/Presentation/NavballTextureGenerator.cs`: mesh UV rule, heading layout, stroke font, `Generate`; tests in `NavballTextureGeneratorTests` (the rule against mesh vertices, heading longitude against `NavballPose.HeadingOf`, base colours, horizon, poles, pitch lines, determinism).
2. `NavballSharpMap` (worker-thread generation, sampled base colours) and `NavballAssets.Sharp`.
3. `NavballView`: viewport at screen size (`UpdateBallResolution`), `TextureRect` instead of the stretching container, anisotropic filtering, `Sharp` switch, `PreviewAttitude`, `BallLocalUnderReticle`.
4. Setting `navballSharp`, `Hud.NavballSharp`, `Boot` wiring and `PERIAPSIS_NAVBALL_STYLE`; Settings > General "Navball picture" drop-down; 7 languages.
5. Harness look sequence (`NavballCheck.Look.cs`); photos at UI scale 100 % and 150 %, original and generated.
6. Docs: plan Outcome, project plan, `godot/README.md`.
