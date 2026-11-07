# 1544 task

1. Delete `_infoReasons` and `ReasonsShown` from `godot/Scripts/Tracking/TrackingStationView.cs`.
2. Delete `#PERI_ts_recover_x`, `#PERI_ts_fly_x` from all seven `data/Strings/*.cfg`.
3. `TrackingCheck.CheckActions`: assert no `Reasons` node.
4. Build `godot/`, run `-harness tracking`, quick tier tests.
