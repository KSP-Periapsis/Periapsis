# 337 task

Files: `data/Scene/LaunchSiteDecalCatalog.cs`, `data/Scene/BodyElevationSampler.cs` (fingerprint), `data/Settings/GodotGraphicsSettings.cs`, `sim/Presentation/{FlightHudSnapshot,HudText,DemoFreePlaySession}.cs`, `godot/Scripts/{TerraceCheck,TerrainCheck,Boot}.cs`, `godot/Scripts/Ui/{FlightReadouts,SettingsGraphicsPage}.cs`.

Tests added: `DecalTerraces337Tests` (Data), `TerrainTerraces337Tests` (install-backed, Sim), `HudCoordinates337Tests` (Sim).

Run: `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`, harness `-harness terrain` and `-harness hud-layout` with temp `-saves`, `-content-settings`, `-game-settings`.
