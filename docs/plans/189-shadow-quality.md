# 189-shadow-quality.md — Shadow quality setting with a cheap default, measured in a player

**Status:** DONE (2026-10-12). Shadow quality Off/Low/Medium/High with Low default; player benchmark; player builds load again (shaders always included). Low costs under 0.6 ms in a player.
**Branch:** `189-shadow-quality`
**Fixes:** known-bugs "Shadow cost not measured outside the Editor". Also fixes, found on the way: built players crashed on loading (below).

## Goal

Settings → Graphics offers a shadow quality choice (Off / Low / Medium / High) instead of an on/off toggle. A new
game, or a settings file without the key, gets **Low**, the cheap level (owner, 2026-10-12). Each level's frame cost is
measured in a built Windows player, not the Editor.

## Problem

`data/Settings/GraphicsSettings.cs` has `Shadows` (bool, default true) and `ShadowDistanceMetres` (600).
`GraphicsSettingsApplier.ApplyShadows` always sets 4 cascades and stable fit, and `BodyRenderer` sets the sun to
`LightShadows.Soft`. So "on" means the most expensive configuration. Plan 113 measured 0.4–2.8 ms per frame in noisy
Editor play; nothing has measured a player.

## Solution

**M1 — setting.** `GraphicsSettings` gains `ShadowQuality` (int constants `Off = 0, Low = 1, Medium = 2, High = 3`,
default `Low`). It replaces `Shadows` for application and keeps `Shadows => ShadowQuality != Off` as a read-only
convenience. `GameSettingsStore` reads a new `ShadowQuality` key. Migration: a file with the legacy `Shadows = false`
and no `ShadowQuality` maps to Off; anything else without the key maps to Low. The levels:

| Level | Sun shadow type | Cascades | Resolution (`QualitySettings.shadowResolution`) |
|---|---|---|---|
| Off | none | — | — |
| Low (default) | hard | 2 | Medium |
| Medium | soft | 2 | High |
| High | soft | 4 | VeryHigh |

`GraphicsSettingsApplier.ApplyShadows` applies the cascades and resolution. The sun light's type is set from the level
wherever `BodyRenderer` sets it today, and again when the setting changes at run time. The settings pane replaces the
toggle with a dropdown in the same row style (`UiKit`, `PopulateDropdown`). The distance slider stays. The level names
are UI strings.

**M2 — player benchmark.** `BootArguments` gains `-shadow-benchmark <secondsPerLevel>`, used with `-craft` and `-site`.
Once the flight is ready, it waits 5 s to settle. Then for each level (Off, Low, Medium, High) it applies the level,
waits 2 s, and records frame times for the given seconds. It writes one log line per level: mean and 95th-percentile
frame ms, frame count, level. Then it quits. It uses the real apply path, not a shortcut. Optional `-shadow-benchmark-view
map` switches to map view first, to cover the map-view case.

**M3 — measure.** Build a Windows player over MCP (`BuildPipeline.BuildPlayer`, output under the gitignored
`unity/Build/`). Run it on the pad and the runway with the stock plane, and once in map view. Read `Player.log` and
record the table here. If Low costs more than ~1 ms over Off, lower its default distance or resolution and re-measure.

## File Changes Summary

| File | Change |
|---|---|
| `data/Settings/GraphicsSettings.cs`, `data/Settings/GameSettingsStore.cs` | `ShadowQuality`, migration |
| `tests/Periapsis.Data.Tests/` (settings tests) | Defaults and migration pinned |
| `unity/Assets/Periapsis/Scripts/GraphicsSettingsApplier.cs`, `BodyRenderer.cs` | Apply per level |
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | Dropdown replaces the toggle |
| `unity/Assets/Periapsis/Scripts/BootArguments.cs` (+ a small benchmark MonoBehaviour) | `-shadow-benchmark` |
| `docs/TESTING.md` | Benchmark usage |

## Verification

- Unit: the default is Low; legacy `Shadows = false` maps to Off and legacy `true` to Low; a round-trip keeps the level.
- Live (Editor, MCP): the dropdown shows four entries with Low selected on a fresh settings file; choosing High
  changes `QualitySettings.shadowCascades` to 4 and the sun to soft.
- Player: the M3 table.

## Found on the way: built players could not load

The first player build threw `ArgumentNullException` in `NavballAssets.EnsureLoaded` during the LoadingScene and never
reached flight. `m_AlwaysIncludedShaders` (`unity/ProjectSettings/GraphicsSettings.asset`) listed only Unity's default
built-ins. `Standard` and every `Periapsis/*` shader that code finds by name were stripped, so `Shader.Find` returned
null and `new Material(null)` threw. All 17 names passed to `Shader.Find` are now listed. New
`tests/Periapsis.Data.Tests/AlwaysIncludedShadersTests.cs` fails when a `Shader.Find` literal has no entry (checked by
removing one), and when a new built-in name is not in its table.

## Outcome (built Windows player, 1600×900 windowed, vsync and frame cap off, `Aeris 4A`)

`-shadow-benchmark 6 -shadow-benchmark-rounds 3`: levels interleaved over 3 rounds after a 15 s settle; each value is
the median of the three round medians, in ms per frame.

| Scene | Off | Low | Medium | High |
|---|---|---|---|---|
| Pad | 11.96 | 11.98 (+0.02) | 12.57 (+0.61) | 12.23 (+0.27) |
| Runway | 10.44 | 10.47 (+0.03) | 10.59 (+0.15) | 10.58 (+0.14) |
| Pad, map view | 9.18 | 9.74 (+0.56) | 10.07 (+0.89) | 10.04 (+0.86) |

Every level stays under plan 113's ~1 ms aim, and Low is effectively free in flight, so the default stays Low at 600 m.
Medium and High are within noise of each other. The machine is the development PC with the Editor open in the
background. The owner checks other hardware. Earlier single-pass runs were discarded: one pass in a fixed order (and
one run with a test suite competing for the CPU) read Medium faster than Off. Hence the rounds.

Also checked live in the Editor: a settings file without the key gives Low, applied as 2 cascades, Medium resolution
and a Hard sun.
