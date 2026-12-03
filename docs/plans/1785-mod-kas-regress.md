# Plan 1785: KAS cable regressions (the link at the first step, the cable that never settles at rest)

**Status:** done on branch `mod-kas-regress` (owner's request, 2026-11-18, follows `1783`). Squashed onto `experimental-native-modssupport`; see the hand-back for the hash.

## Goal

Plan 1783's `kas-cable` run raised two things on the current tip (`2b5ba33e`, native layer on by default since 1781):

1. the log line right after `LinkToTarget` reads `session links 0; rest NaN m`, where plan 1762 had one session link with rest 4.22 m: is the joint-to-vessel
   link (plan 1760's `NativeModuleProvider.VesselLinks`) still made?
2. an idle cable recomputes 31 to 61 times a second, where plan 1770 had 0 a second at rest after the swing.

## Diagnosis

### 1. The link is made; the log line is read before the step that makes it

`SyncVesselLinks` runs at the head of the provider's step (`NativeModuleProvider.Step`), so the link appears in the first physics step after
`LinkToTarget`, not during the call. The log line is written in the same frame, before that step: `session links 0; rest NaN m` is the expected value there.
The run at tip shows the link from the first per-second line (3 s): `session links 1, rest 4.2204 m` (plan 1762 had 4.220 m: the separation).
The winch test `KasFromDllTests.Kas_winch_links_to_a_port_on_a_second_craft_on_the_ground` passes at tip (install copy with KAS 1.12).

### 2. The idle churn is a texture-scale string compare, from plan 1773

`NativeModuleProvider.RenderObjects` reuses a recorded object only while its owner, its mesh references, its file and its numbers are unchanged. Plan 1773
added the material's texture scale and offset to that check as exact text (`texturePath|scale,offset`, rounded with `"R"`). The KAS cable's material scale
follows the cable's length and drifts a little every tick while the rope settles. Instrumented (a temporary log, removed) on tip, the rebuild reasons of
one cable object over its first seconds were all the same one:

| tick | `mainTextureScale.y` recorded | now |
|---|---|---|
| 1 | 42.916626 | 42.91656 |
| 2 | 42.91656 | 42.916485 |
| 3 | 42.916485 | 42.91641 |

The geometry itself was within the 1 mm tolerance (`numbers=True`), the mesh references were the same (`first`, `second`, `third` all True), and the
file was the same. Only the text of the scale differed, by about 7e-5 a tick, which the picture cannot show.

Bisect (the same harness on each commit, `kas-cable -mods KAS -site pad`, `PERIAPSIS_KAS_SHOT_SECONDS=20`, recomputes in each second from 7 s):

| commit | plan | recomputes a second at rest (7 to 20 s) |
|---|---|---|
| `f4224e2d` | 1770 | 0 |
| `c800850e` | 1772 (texture stand-in) | 0 |
| `f2ca9ac6` | 1773 (render textures) | 17 to 20 (same mechanism assumed, not instrumented there) |
| `4c233dc4` | 1780 | 14 to 20 |
| `2b5ba33e` | 1783 (tip) | 13 to 22 |

1781 and 1782 were not run separately: the change is in 1773 and 1780 already has it.

### 3. The rope does not hold the craft at rest (found on the way; not caused by 1770 to 1783)

The per-second line now carries the two craft's separation and which of them is held on the surface (`held 01`: the winch craft is not held, the port is).
At rest the separation is 5.234 m from 6 s on, with the rope at 4.2204 m. The same separation (5.229 m) is in the 1770 and 1772 runs, so the state is not new.
The cause is in `DemoFreePlaySession.ApplyVesselLinks` (plan 1755): a link acts only on a vessel in physics; a vessel on rails or held on the surface is
skipped. The port is held; the winch craft is not held, and it is at rest in the flight's rails state, so the link has no free end to pull (the rails state
is read from the code, not from a flight-mode probe [P]). A held end as a fixed tether end was tried (see below) and changed nothing in this scene, because
the other end is not in physics either. Waking a craft at rest so a stretched rope can pull it is a sim design question, not a churn fix. Recorded in
`known-bugs.md`.

## What was built

- **Provider** (`modhost/Runtime/NativeModuleProvider.cs`): the texture transform is compared within a relative tolerance (`UvWithin`, 1e-3 of the value,
  at least 1e-6), not as text; `RenderEntry.Uv` holds the recorded values. The file name is still compared exactly (`Surface`).
- **Harness** (`godot/Scripts/Harness/Flight/KasCableCheck.cs`): every whole second after the link also logs the session links, the rest length, each
  craft's displacement in that second (inertial positions; the common orbital motion of about 9112 m a second is in both) and the separation and held
  flags. The `LinkToTarget` line now says the count is taken before the next step (no `rest NaN` claim).
- **Tried and reverted:** `ApplyVesselLinks` treating a held vessel as a fixed end at its held point (with the body's turn as its velocity). It is
  physically the right end for a held craft, but in the regression scene the winch craft is not in physics at rest, so the link still did nothing and
  the per-second lines were identical to the run without it.

## Outcome

Runs: `-harness kas-cable -mods KAS -site pad -sun-elevation 80 -craft <winch craft>` with `PERIAPSIS_MODHOST_NATIVE=1
PERIAPSIS_MODHOST_NATIVE_MODS=KAS PERIAPSIS_SITE_CLOSE=cable PERIAPSIS_HUD=off PERIAPSIS_QUALITY=0 PERIAPSIS_KAS_SHOT_SECONDS=20`, the reference install
plus KAS 1.12 (`github.com/ihsoft/KAS`, tag `1.12`, `KAS_v1.12.zip`, its `GameData` overlaid on a copy), `--max-fps 30 --audio-driver Dummy`.

- **Link (regression 1):** `LinkToTarget returned True; session links before the next step 0` (expected); at 3 s `session links 1, rest 4.2204 m`;
  the picture holds one link. Winch test `KasFromDllTests`: 5 of 5 passed.
- **Idle recomputes (regression 2), before:** tip, 7 to 20 s: 13 to 22 a second (run 2: 17, 17, 20, 13, 14, 16, 19, 16, 17, 20 at 8 to 20 s); head builds
  rise by the same count (349 to 369 from 19 to 20 s).
  **After:** 0 a second from 7 to 20 s; the head's builds stay at 106 from 6 s on; `idle second: recomputes 106 -> 106, head builds/drawn 106/1 -> 106/1`.
  Pictures: `C:\tmp\kas12\harness-out\run5\kas-cable.png` (one cable, sun 80 degrees).
- **Separation:** 5.234 m against a 4.2204 m rope from 6 s to 20 s, before and after (see Diagnosis 3).
- **Tests:** `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data.Tests 1318 passed; Sim.Tests 6187 passed, 1 skipped (as before);
  ModHost.Native.Tests 106 passed; 0 failed. ModHost.Native.Tests with `PERIAPSIS_MOD_CORPUS` at the KAS copy: 125 passed, 113 skipped (no other
  mod in that copy), 0 failed.
- **Warnings:** see the hand-back (`dotnet build godot/Periapsis.Godot.csproj --no-incremental`).
- **No unit test was added for the tolerance.** The provider's render path needs an install-shaped GameData texture to reach it; the harness run above is
  the measurement. A focused test is a possible follow-up.

## Not done / gaps

- The rope at rest (Diagnosis 3): a stretched link does not pull a craft that is on rails or held. Needs a decision on waking a craft for a link, then
  a flight test with the port held and the winch craft in physics. Recorded in `known-bugs.md`.
- Why the cable's texture scale drifts (the winch's cable length changes slowly at rest, by the scale's ratio [H]) is not traced. The tolerance now absorbs it.
