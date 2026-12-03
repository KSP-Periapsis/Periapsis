# 1951: the pad altitude (5.9 to 7.5 m) is measured from the terrain under the deck, not the deck

**Status:** on branch `1951-pad-altitude-vs-drawn-root` (from `origin/experimental-native-modssupport`, `85431b76`). Committed, not pushed. Follows plan 1949's open item ("sim altitude above the drawn ground still reads 5.9 to 7.5 m, while the drawn roots sit at Godot y 0").

## Question

Near the pad the sim reports altitude 5.95 m (the wrench, plan 1949 run 1) and 7.48 m (the craft, run 4) while the drawn vessel roots sit at Godot y 0. Which is wrong: the sim's altitude definition, or the presentation root placement?

## Finding

**The presentation is not the problem, and "y 0" is not a height.** At the pad Godot's +Y is not the local vertical: plan 1949 measured the vertical at the pad as (-0.58, 0, -0.81) in Godot. A vessel's Godot y is therefore a coordinate of the floating-origin frame, not its height above anything. The drawn root and the sim position are the same point (`GodotFrames.Position` is a fixed axis map of the sim position), so whatever the sim says about the vessel's radial height, the drawn root says too.

**The reading measures from the wrong surface.** The harness readout `DemoFreePlaySession.VesselAboveGround` takes the height above the *drawn terrain* under the vessel (`SurfaceQuery.DrawnGroundRadius`). The launch pad is a raised deck standing on that terrain, and the sim's own surface rule (`SurfaceRadiusUnder`, used by debris, the chute radar and landing) reads the deck inside the pad footprint (`IsInPadFootprint`, radius `PadDeckFootprintRadiusMetres` = 10 m). So the same vessel reads "above the ground" at 5.9 m and "above the surface it rests on" near 0.

The deck's height is not measured in this plan (the harness did not run, see below); it follows from the constants:

- `PadMarkerAboveSiteApronMetres` = 4.85 m: the deck stands this far above the site apron.
- `SiteTerrainRenderDropMetres` = 1.0 m: the drawn terrain under the space centre sits this far below the plane the facilities stand on.
- Deck above drawn terrain = 4.85 + 1.0 = **5.85 m** [P], which matches the wrench's 5.95 m (a wrench lying on the deck, its centre about 0.1 m up) and leaves the craft's reference point about 1.6 m above the deck (7.48 m).

So 5.9 m is the deck's own height above the terrain, not a sinking or floating craft. The sim's position and the drawn root agree; the altitude readout names the wrong reference.

## Change

- `sim/Presentation/DemoFreePlaySession.DroppedItems.cs`: the vessel-height logic moves to one private method `VesselHeight(index, surfaceAware)`. `VesselAboveGround` keeps its behaviour (drawn terrain). New public `VesselAboveSurface(index)` gives the same reading measured from `SurfaceRadiusUnder` (the deck inside the footprint, the drawn terrain elsewhere). Nothing else changes; the landing, the radar and the physics are untouched.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (the `-mods-kis-drop` close-up): one more line in the report, `close-up: sim above the surface it rests on`, beside the existing `sim above the drawn ground` line and the existing `pad deck above the drawn ground` line.
- `tests/Periapsis.Sim.Tests/DebrisPadDeck087Tests.cs`: new fast test `Vessel_on_the_pad_reads_its_height_above_the_deck_not_the_terrain`. It checks that the terrain reading minus the surface reading equals the deck's height above the terrain (within 0.05 m) on the pad fixture (no install, no stepping).

## Measurements

Not taken in this run. The double-precision Godot editor binary (`GODOT_BIN`) is not set in the environment, and I could not locate it without a broad search of the disk, which the shell policy refused. The harness run is therefore still to do: `-mods-kis-drop 0` with the 55-name plan 1891 list plus `KIS` (as plan 1949), reading the three lines above. Expected: above the drawn ground about 5.9 m for a vessel on the deck, above the surface about 0 to 1.6 m (its reference point above the deck), and the deck line about 5.85 m.

## Checks

- `dotnet build C:\tmp\p1951-wt\Periapsis.sln --no-incremental`: 0 warnings, 0 errors (`godot/Periapsis.Godot.csproj` built 0 warnings too).
- Targeted: `DebrisPadDeck087Tests` 3 of 3 pass, including the new test.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = `KSP-modtest`): ModHost.Native.Tests 370 passed, 7 skipped; Data.Tests 1347 passed; Sim.Tests 6209 passed, 6 failed, 1 skipped. The 6 failures are all `ChuteWobble329Tests`, which fail with `FileNotFoundException` on `periapsis-stock-view\...\PartDatabase.cfg` under the modded install. The same 6 pass when `PERIAPSIS_KSP_INSTALL` is the stock install (`Kerbal Space Program`), so they are an install-specific environment problem, not this change (the chute code is not touched).
