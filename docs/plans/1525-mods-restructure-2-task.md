# Task 1525
1. Split `AeronauticsModules` into `mods/WBI/Sim`, `mods/AnimatedIntakes/Sim`, `mods/SCANsat/Sim`.
2. Generic core hooks `ClimbHold` and `ReadsScanWhenLanded`; the session reads them, no mod name left in `sim/Presentation/DemoFreePlaySession.Hover.cs` and `.Modules.cs`.
3. `DepthMaskData` to `mods/ReStock/Sim`; `IPeriapsisMod.HiddenObjects`; `PartVisibility.HideDepthMasks` asks `ModPlugins`.
4. `IPeriapsisMod.ModuleNotes`; the mod rows leave `ModdingSurfaceDoc`.
5. Mod projects in `Periapsis.sln` and `mods/Mods.props`.
6. Quick tier plus mod tests, an `editor-catalogue` harness run; 0 warnings; stub updated.
