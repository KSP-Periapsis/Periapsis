# 482-fsr2-stall-eva-ground.md - FSR 2.2 switch stall, and the EVA `ground` script on Kerbal X

**Status:** DONE (2026-10-22). Branch `482-fsr2-stall-eva-ground`.
**Fixes:** the known-bugs entry "Switching the upscaler from FSR 1 to FSR 2.2 stalls about 10 s" (deleted).

## FSR 2.2 switch

Harness: `PERIAPSIS_TOUR_FSR2_STALL=1 -harness tour [-tour-quality 1]` switches through the stored settings (what Apply does) FSR 1 -> FSR 2.2 -> FSR 1 -> FSR 2.2 at 67 % in the hub and on the pad, and writes `fsr2Stall` (the call, the longest frame of the next 40 frames) into the JSON. Fresh `APPDATA` gives a cold shader cache.

Measured (AMD integrated GPU, Medium): the 10 s is not reproduced. The first switch to FSR 2.2 is one frame of 135-140 ms (1152x648 and 1920x1080, cold and warm shader cache alike, so it is the renderer making its FSR 2.2 effect and targets, not shader compilation); later switches cost the same as FSR 1 (20-60 ms frames). The reported 10 s was most likely plan 477's per-press apply (every press of the display rows rebuilt the targets), which staging on Apply removed.

Cut: `DisplayApplier.WarmFsr2` draws one frame of a 256x144 throwaway view with FSR 2.2 at start-up (`PERIAPSIS_FSR2_WARMUP=off` to compare). First switch in the hub, longest frame: 140 ms before, 55 ms after (the level of any other switch).

## EVA `ground` script

`-harness eva -site pad -eva-script ground` fails with "never reached the ground" when run on the default craft (Kerbal X) on current main and on the commit before plans 477/481 (`e508c3fa`) alike: not a regression of those plans. The script is for the Crater Crawler (`-craft "Ships/SPH/Crater Crawler.craft"`, as the README says); on Kerbal X the person comes to rest about 4 m above the paving (still there after 40 s; altitude 11.7 m against the pad's 7.6 m, speed 0.02 m/s) and never reports the ground, most likely standing on the rocket (plans 442/454); that was not traced to the exact part. With the Crawler all 10 steps pass on main. The error text now names the cause and the `-craft` to use. Not a game regression, so no game change and no test.
