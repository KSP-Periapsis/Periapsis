# Task 1497: tour vsync held off

Add the vsync-off guard at the start of `TourCheck.Sample` (see `1497-tour-vsync-held-off.md`). Verify: `dotnet build godot/Periapsis.Godot.csproj` (0 warnings), quick tier, `-harness tour -tour-bodies 1` steps 5 and 6 no longer flat at 16.67 ms.
