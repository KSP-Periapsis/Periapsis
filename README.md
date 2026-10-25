# Periapsis

An open-source, independently implemented spaceflight simulation engine. Periapsis contains **no game
assets** — it reads the data files of a copy of the original game that you already own, and ships
nothing from it.

The model is the one OpenMW and OpenTTD use: original engine code, player-supplied game data.

- 64-bit world coordinates, so distances are represented at real scale.
- A simulation core with no engine dependency, and a Godot 4 (double-precision) presentation layer on top of it.
- Moddable by design rather than by accident.

**You need your own legally obtained copy of the original game.** Periapsis will not run a flight
scene without one; there is a small set of synthetic demo files for the headless tools, but the real
content comes from your install, read in place and never copied or modified.

## Requirements

| | |
|---|---|
| .NET SDK | 8.0 or later |
| Godot | 4.7.2 .NET, **double-precision**, built from source by `godot/build-engine.ps1` / `.sh` — for the graphical client only |
| Game install | A legally obtained copy of the original game, for its data files |

The .NET side — simulation, data loaders, headless tools, tests — builds and runs without Godot. Players do not
need any of this: ready builds come from the distributable-build workflow (`godot/README.md`).

## Setup

```bash
git clone https://github.com/onack/Periapsis.git
cd Periapsis
dotnet test Periapsis.sln
```

If the tests pass, the simulation and data layers are working. To run the graphical client:

**1. Build the double-precision engine** once per machine with `godot/build-engine.ps1` (Windows) or
`godot/build-engine.sh` (Linux, macOS). It also puts the matching engine packages in `godot/.nuget-local`; the
stock Godot downloads are single-precision and will not work. Details: `godot/README.md`.

**2. Build and run** `godot/` with that editor (`dotnet build godot/Periapsis.Godot.csproj`, then open the
project or start the editor binary with `--path godot`). The head references `sim/` and `data/` directly,
so there is no sync step.

**3. Pick your install.** On first run a path picker asks for your game install folder — choose the directory
containing `GameData`. The choice is remembered, and can be changed later from the settings screen.

The first launch is slow: textures, models and part definitions are converted and cached. Later
launches read the cache and start quickly. The loading screen tells you which kind of run you are
getting, and why.

### Git hooks (one-time, per clone)

The repo ships version-controlled hooks under `.githooks/`. Enable them once after cloning:

```bash
git config core.hooksPath .githooks
```

They enforce the two rules that prose alone has already failed to enforce:

- **`pre-commit`** refuses a direct commit on `main`. Work happens on a feature branch;
  `git merge --squash` onto `main` is detected and allowed.
- **`pre-push`** refuses a force-push to, or deletion of, `main`.

Escape hatches exist for genuine edge cases and are documented in the hook files themselves
(`PERIAPSIS_ALLOW_MAIN_COMMIT=1`, `PERIAPSIS_ALLOW_MAIN_REWRITE=1`). Do not use `--no-verify` — if a
hook is wrong, fix the hook.

Hooks live in `.git/hooks` by default, which is *not* version-controlled, so without the config line
above they silently do nothing on a fresh clone.

### Where files are written

Periapsis never writes to your game install. Derived data goes to a cache folder outside the
repository:

| Platform | Cache location |
|---|---|
| Windows | `%LOCALAPPDATA%\Periapsis\Cache` |
| macOS | `~/Library/Caches/Periapsis` |
| Linux | `$XDG_CACHE_HOME/Periapsis`, else `~/.cache/Periapsis` |

Everything in there is derived and safe to delete — a `README.txt` in the folder says so too. Deleting
it costs one slow start. Expect it to reach a couple of gigabytes once fully warm.

Saves are user data, not cache; do not delete them:

| Platform | Saves (`GameSaveService.SavesRoot`) |
|---|---|
| Windows | `%LOCALAPPDATA%\Periapsis\Saves` |
| macOS | `~/Library/Application Support/Periapsis/Saves` |
| Linux | `$XDG_DATA_HOME/Periapsis/Saves`, else `~/.local/share/Periapsis/Saves` |

**Your own flags** (plan 350): put flag images (PNG, 2 : 1; 512 x 256 is the stock size) in the folder `Flags` next to the saves root: `%LOCALAPPDATA%\Periapsis\Flags` on Windows, `~/Library/Application Support/Periapsis/Flags` on macOS,
`$XDG_DATA_HOME/Periapsis/Flags` (else `~/.local/share/Periapsis/Flags`) on Linux. The flag picker lists them after the install's own flags. Details: `docs/31-flags.md`.

## Headless tools

The simulation runs without a presentation engine, which is how most of it is exercised. `tools/Headless` ticks a
session and prints telemetry:

```bash
# ten one-second steps of the demo scenario
dotnet run --project tools/Headless -- --steps 10 --dt 1

# powered flight: burn for five seconds, then hand off to rails
dotnet run --project tools/Headless -- --steps 30 --dt 1 --physics --burn-seconds 5

# an impulsive 80 m/s prograde burn at UT=2, on rails
dotnet run --project tools/Headless -- --steps 15 --dt 1 --dv-prograde 80 --dv-at 2

# a circular-to-circular Hohmann transfer to 400 km
dotnet run --project tools/Headless -- --steps 10 --dt 1 --alt 200000 --hohmann-to-alt 400000

# read your own install instead of the demo content
dotnet run --project tools/Headless -- --install "/path/to/install" --steps 1
```

`--help` lists every option, and there are many more: atmosphere and drag, staging, resource flow
modes, rendezvous and docking, time warp, thermal, save/load, multi-body SOI transitions.

`tools/Validate` checks the loaders against a real install, which is how the format work is kept
honest:

```bash
dotnet run --project tools/Validate -- --root "/path/to/install" --mode cfg
dotnet run --project tools/Validate -- --root "/path/to/install" --mode mu --allow-residual
```

Modes and exit codes are documented in `docs/13-validation-harness.md`.

## Layout

```
data/     Format loaders — config files, textures, models
sim/      Simulation core: frames, orbits, physics, resources, staging, docking
godot/    Godot 4 presentation head, the game client (ADR-016)
unity/    Former Unity 6 presentation host, frozen since 2026-10-16 and no longer developed (ADR-017)
tools/    Headless session runner and corpus validator
tests/    Unit tests
docs/     Format specifications and architecture decisions
content/  Small synthetic demo fixtures (no game data)
```

`sim/` has no dependency on a presentation engine and never will — see `docs/07-architecture-decisions.md`.

## Documentation

- `docs/` — the file-format specifications the loaders are written from, plus architecture decisions.
- `docs/00-project-plan.md` — the standing plan and roadmap.
- `docs/plans/` — one plan per feature, numbered.
- `docs/CONTRIBUTING.md` — how specifications are derived, and the provenance rules that apply.

## Contributing

Contributions are welcome, with one absolute constraint: **everything here is clean-room.**
Specifications are derived from the bytes of the shipped data files, never from decompiled or
reverse-engineered game code, and nothing derived from such sources can be accepted. If you have read
decompiled game source, please do not contribute to the affected areas.

Game assets must never be committed — not a texture, not an icon.

`docs/plans/how-to-implement-a-plan.md` describes how larger changes are planned and reviewed.

## Licence

Apache-2.0 — see [`LICENSE`](LICENSE) and [`NOTICE`](NOTICE). The reasoning, including why plain GPLv3
was rejected, is recorded in `docs/07-architecture-decisions.md` (ADR-005).

The licence covers this project's code, specifications and documentation. It does not cover the
original game's data files, which belong to their rights holders and are supplied by you from your own
copy.
