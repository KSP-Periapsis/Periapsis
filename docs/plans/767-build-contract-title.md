# Plan 767: the build contract's parent line has no empty argument

**Fixes:** known-bugs entry "Contracts: a station/base contract's group line reads "Build a new station that ."" (deleted).

**Diagnosis:** the parent line is `#autoLOC_7001085` = "Build a new <<1>> <<2>> that <<3>>.". `MakeBuild` filled <<1>> with "" (a double space in a real contract) and the plan 756 screenshot fixture left <<3>> empty ("that .").

**Fix:** <<1>> is the place word, "orbital" for a station and "surface" for an outpost, matching the install's own "Build a new orbital station" (7001020) and "Build a new surface outpost" (7001080) `[H]`; <<2>> stays the vessel word, <<3>> the capabilities phrase. The screenshot fixture and the 756 test fixture pass real arguments.

**Check:** `Generated_station_and_base_parent_lines_have_no_empty_argument` renders both generated parent lines and finds no " ." and no double space.
