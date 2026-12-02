# Plan 2147: one pad and runway vessel feature, not two

## Problem

Two plans solved the same owner complaint (a vessel or person standing on the pad or runway could not be reached from the space centre):

- Plan 2127 (on the mod branch): a marker over an occupied site with Recover, Fly or Leave it, the editor's Launch and the craft list asking before loading, `DemoFreePlaySession.VesselsOnSite` (rows with crew count and the recover and fly refusals), `LaunchSiteVesselsTests`, harness `hub -pad-vessel`.
- Plan 2145 (on main): a window "Vessels on the launch pad" with Fly only, `LaunchSiteOccupancy`, its own `SiteVessel` and `VesselsOnSite`.

Both define `SiteVessel` and `VesselsOnSite`, so merging main into the mod branch did not compile.

## Decision (owner)

Keep plan 2127's design, with Recover, as the one feature on both branches. Plan 2145's window, occupancy helper, tests, harness check, strings and plan doc are removed. Nothing of 2145 was kept: its list (name, icon, class, Fly) is covered by the 2127 marker dialog, and its rule is the same radius (`LaunchSiteClearMetres`) and the same reading (`ObstructingIndices`) 2127 reuses.

## EVA

The complaint that led to 2145 was a person on EVA standing on the pad. 2127 reads `ObstructingIndices`, which counts every craft or person landed within 100 m of the site point (only flags and released clamps are skipped), so a person is listed. A new test (`A_person_standing_on_the_pad_is_listed_beside_the_pod_and_can_be_flown_and_recovered`) covers the controlled person, the person as a held vessel after control moves to the pod, Fly to them, and Recover of only them.

## Outcome

2127's files ported onto `origin/main` and 2145's removed; `LaunchSiteVesselsTests` 8 of 8. The two mod-branch-only lines of the cherry-pick (plan 2100 launch checks in the craft picker, the hub harness's `WindowRows`) are left out here, since main has neither; the mod branch keeps them.
