# 1894: a full MechJeb ascent of the Kerbal X after the gimbal fix (1890)

Branch `1894-mechjeb-ascent-after-gimbal`, from `1890-ignition-kick` (752fc62b). Not pushed, not merged.

## Goal

One full MechJeb ascent with the Kerbal X, 45-minute cap, to see whether the circularisation burn now works after plan 1890's gimbal fix.
Pass: periapsis above 70 km, apoapsis 80 to 120 km, attitude error and cutoff reported from `[ascent-sample]`.

## Run

- Build: `dotnet build godot/Periapsis.Godot.csproj` in the worktree, 0 warnings, 0 errors.
- Launch: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent -mod-log info`, with
  `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` set to the same list,
  `-install <KSP-modtest, read only>`, fresh `-saves`, `-content-settings`, `-game-settings`, `-out`, `--log-file`, `--max-fps 30`,
  `--audio-driver Dummy`, TEMP/TMP in the run's own folder.
- The list is every GameData entry of KSP-modtest except Squad and the ModuleManager cache files (ConfigCache, ConfigSHA, Physics,
  TechTree). That is 62 entries, not 60: it keeps `ModuleManager.4.2.3.dll`, `999_Scale_Redist.dll`, `Custom_FARAeroData.cfg` and
  `SquadExpansion`. The rule was followed as written.
- The run was started 09:41 and stopped by hand at about 10:17, when the 45-minute cap was near and the sample span (to UT 13494)
  could not finish inside it. No `harness-editor-part-mods.json` was written, so every number here comes from the `[ascent-sample]`
  lines in the run's `godot.log`.
- Mod-side warnings at start (KerbalEngineer asset bundle version 15, TweakScale `Scaletype==null` for many parts, KerbalAlarmClock
  settings `AlarmSound` constructor, FAR `CountPixels`, Kopernicus `Squad/Sun` body load) are mod-side and did not stop the run.
  `modExc` rose from 47 to 49 during the coast (UT 11983 and 12085).

## Result: the ascent reached orbit, the circularisation burn overshot

| Quantity | Value (game time, `[ascent-sample]`) |
|---|---|
| Ascent cutoff (first stage 3 coast) | UT 11797: thrust 0, apoapsis 80001 m, periapsis -456386 m |
| Coast to apoapsis | UT 11797 to 11907: apoapsis held 80016 to 80011 m; periapsis -456 km |
| Circularisation ignition | UT 11907: thrust 1500 kN, throttle 1.00, `remainingDv` 1148.66 m/s (node planned 1186.00 m/s at UT 11906) |
| Burn cutoff | UT 11942 (thrust 135 kN at 11940, 0 at 11942): `remainingDv` 8.01 m/s at 11940 |
| Periapsis after burn | +7.9 km at UT 11934, 72.5 km at 11936, 79947 m final (target above 70 km: met) |
| Apoapsis after burn | 80007 m at UT 11934, then 147728 m at 11937, 234246 m at 11940, final **236317 m** (target 80 to 120 km: **not met**) |

Attitude error during the burn (`err` is in degrees, the same unit as plan 1888; an earlier note in this plan said rad, which
was wrong):

- UT 11907 to 11934 (the part where the periapsis rises): 0.005 to 0.09 degrees, typically 0.01 to 0.02.
- UT 11936 to 11940 (apoapsis jumps, throttle falls): 0.15, 1.03, 0.11, 0.66 degrees.
- Body rate `|w|` stayed 0.008 to 0.019 rad/s through the burn.
- So the attitude controller held the burn; no attitude failure at the circularisation burn.

Ascent attitude (`err`, degrees): stage 6 (UT 11694 to 11706) 0.01 to 0.7; a spike to about 0.8 at UT 11704, then 1.8 to 8.8 at UT
11742 to 11781 (stage 3 climb, staging at 11706 and 11722 and 11741); about 0.6 to 2.9 at UT 11760 to 11787. These spikes are
during the ascent under full throttle, before the burn; they did not stop the ascent. Stage 3 burned through to cutoff with throttle
1.00 until UT 11793.

`remainingDv` over the burn (m/s): 1148.66 (11907), 1103.02 (11909), 1009.50 (11912), 912.88 (11915), 761.70 (11919), 656.43 (11922),
491.20 (11927), 375.74 (11930), 255.67 (11933), 130.64 (11936), 66.20 (11937), 9.91 (11940), 8.01 (11940). The node was 1186 m/s
at ignition. So the burn delivered about 1178 m/s, within 1 % of the planned 1186 m/s: the node was executed as planned.

## Where it fails

The circularisation does not circularise: the burn delivered its planned dV, but the apoapsis went to 236 km, not 80 to 120 km.

- Hypothesis [H], not measured: the node is sized to a periapsis-raise target that does not match MechJeb's own circular-orbit
  estimate. A vis-viva check from the pre-burn orbit (periapsis -456 km, apoapsis 80 km, Kerbin radius 600 km, GM 3.53e12) gives a
  circular speed at 80 km of about 2280 m/s, against an apoapsis speed of about 1350 m/s, so about 930 m/s would circularise. The
  node asked for 1186 m/s, about 250 m/s more. Whether the mod's node solver or our sim's orbit model is wrong has not been checked.
- Not the attitude (the burn error was 0.02 degrees or less for most of the burn), not the cutoff (the throttle fell to zero within 2 s
  of the 80 km target, and the remaining dV was 8 m/s at cutoff), not staging (none during the burn).

## Not done

- The sample span was not run to its end (UT 13494); no harness JSON was written. Final values are the last `[ascent-sample]` line
  of UT 11947: apoapsis 236317 m, periapsis 79947 m, no thrust.
- The node was not re-solved after the apoapsis overshoot; no fix was made in this plan (the cause is not a one-line obvious bug).
- No mod exception was investigated; the 49 exceptions are from mod-side setup (TweakScale, KerbalAlarmClock, FAR, Kopernicus, KSPTextureLoader).
