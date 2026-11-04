# 1480 task

1. `RcsData`: carry each nozzle direction through the scale and rotation of every transform from the model root (`CarryDirection`), normalise; expose `DirectionsFromModel`.
2. Test `RcsMirroredNozzleTests` with a synthetic mirrored-cluster model.
3. Count the parts whose directions change (stock 0 of 8, modded copy 10 of 74); `-harness rcs -site orbit` on `command-ppd-1` and a stock pod.
Acceptance: quick tier green, `dotnet build godot` 0 warnings, rcs harness passes on `command-ppd-1`.
