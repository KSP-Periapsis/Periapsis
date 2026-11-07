# Task 1560: no notice for newly offered contracts

1. Remove the offered-notice batching in `sim/Presentation/DemoFreePlaySession.Contracts.cs`.
2. Replace the announce-once test in `MissionControl422Tests` with one asserting no offer message.
3. Delete the known-bugs entry.
4. Run `MissionControl422Tests`, the quick tier, build sim and godot (0 new warnings).
