# 333 task

Files: `sim/Physics/WaterBuoyancy.cs`, `sim/Presentation/DemoFreePlaySession.Water.cs`, `sim/Presentation/CameraClearance.cs`, `sim/Aero/{DragOcclusion,VesselAeroSampler}.cs`, `sim/Physics/{GroundContactDynamics,PhysicsIntegrator,PoweredPhysics}.cs`, `data/Parts/WheelPartData.cs`, `godot/Scripts/{CameraCollision,OrbitCamera,Boot,Hub/CameraInputCheck}.cs`.

Tests added: `Water333Tests`, `WheelSpeed333Tests`, `TerrainSteps333Tests`, `CameraClearance333Tests`; changed: `ChuteWobble329Tests`.

Run: `PERIAPSIS_KSP_INSTALL=<install> dotnet test Periapsis.sln` (two `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj`, harness `-harness camera` with temp `-saves`, `-content-settings`, `-game-settings`.
