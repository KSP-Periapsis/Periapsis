# 304 - atmosphere scenario checks the sky for its own sun

## Problem
`-harness atmosphere` exited 1 on main: "sky at the ground is dark: zenith 0.192". Plan 283 measured 0.307 at 15 m with the sun 70 degrees up.

## Cause
The sky did not change. The scenario never set its own sun: with no `-sun-elevation` the start sun comes from the start time, which plan 293
moved to about 30 degrees (rules value 0.192 there). The check assumed a high sun (hint defaulted to 90) and held a fixed floor of 0.2.

## Fix
- The scenario fixes its own sun: `AtmosphereCheck.DefaultSunElevationDegrees` (70), passed as the start sun unless `-sun-elevation` is given, and used as the hint.
- The ground-sky check compares the rendered zenith with `AtmosphereRules.ZenithBrightness` for that camera and sun elevation
  (`AtmosphereNodes.RulesZenithBrightness`), within 5 % + 0.01, instead of a fixed 0.2.

## Result
`atmosphere` zenith at 15 m is 0.307 again (plan 283's number); see the merge for `hub` and `launch`.
