# Periapsis

An open-source, independently implemented spaceflight simulation engine. Periapsis contains **no game
assets** — it reads the data files of a copy of the original game that you already own, and ships
nothing from it.

The model is the one OpenMW and OpenTTD use: original engine code, player-supplied game data.

- 64-bit world coordinates, so distances are represented at real scale.
- A simulation core with no engine dependency, and a Godot 4 (double-precision) presentation layer on top of it.
- Moddable by design rather than by accident.

**Community:** join the [Periapsis Discord](https://discord.gg/kw84DAQuT) for questions, bug reports and builds.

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
git clone https://github.com/KSP-Periapsis/Periapsis.git
cd Periapsis
dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"   # quick tier, about a minute; drop the filter for the full suite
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

**macOS players:** point Periapsis at your own install of the original game's macOS edition (the folder that holds
`GameData`, `Physics.cfg` and the game's `.app` bundle). Periapsis reads the data folder inside the bundle and expects
its files to match the Windows edition's; that has not been checked on a real Mac install yet. If it fails, the
Windows edition (for example through the store's platform option) is the fallback.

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
tools/    Headless session runner and corpus validator
tests/    Unit tests
docs/     Format specifications and architecture decisions
content/  Small synthetic demo fixtures (no game data)
```

`sim/` has no dependency on a presentation engine and never will — see `docs/07-architecture-decisions.md`.

## Documentation

- `docs/` — the file-format specifications the loaders are written from, plus architecture decisions.
- `docs/00-project-plan.md` — the standing plan and roadmap.
- `docs/42-modding-surface.md` and `docs/43-mod-compatibility.md` — what a mod can contain, and which tested mods work and which do not.
- `docs/plans/` — one plan per feature, numbered.
- `docs/CONTRIBUTING.md` — how specifications are derived, and the provenance rules that apply.

## How this is built

Much of this code is written with AI assistance (Claude, by Anthropic). The owner directs the work and is the
accountable reviewer: nothing reaches `main` without being read and approved. What keeps that trustworthy is the
process, which is written down and checkable in this repository.

**Process.**
- Every non-trivial change starts as a written plan in `docs/plans/` (a plan and a task document), and the owner
  approves the plan before any code is written. See `docs/plans/how-to-implement-a-plan.md`.
- Work happens on feature branches, is reviewed as a diff, and is squash-merged to `main`. The git hooks in
  `.githooks/` refuse commits on `main` and force-pushes to it.
- Known problems are kept in `docs/plans/known-bugs.md`, which holds open problems only; solved entries are
  deleted, not left as marked-off history.

**Verification.**
- An automated test suite of about 7,000 test cases (theories run several cases each), run with
  `dotnet test Periapsis.sln`. The quick tier, about a minute and what a contributor runs while working, is
  `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`; the full suite adds the install tier and the slow
  simulations (`tools/test-timings.ps1` or `.sh` runs it and lists the slowest tests).
- About 330 test classes (the install tier, `[Trait("Tier", "Install")]`) read a real game install and are reported
  as skipped on machines without one, so a green run on such a machine proves less; the test run prints a note when
  that is the case.
- Harness scenarios in the Godot client start the real game, drive it, and write JSON measurements and
  screenshots, so behaviour is checked in the running game and not only in unit tests.

**Clean-room provenance.**
- No decompiled or reverse-engineered source is used anywhere in this repository.
- File-format specifications in `docs/` are derived from the bytes of the shipped data files, and carry
  confidence labels: `[C]` confirmed by a test that was run, `[P]` probable, `[H]` hypothesis. Corrections are
  recorded in place with the reason the earlier reading was wrong. See `docs/04-specification-standard.md` and
  `docs/05-reverse-engineering-method.md`.
- No game content is redistributed. It is read at runtime from your own install.

**What it does on your machine.**
- Your game install is only ever read, never modified. Derived data goes to a cache folder and saves to a saves
  folder (see "Where files are written").
- The code in this repository contains no telemetry and no analytics, and makes no network requests of its own.
  The pause menu's bug-report button opens a prefilled GitHub issue page in your browser when you press it; you
  decide whether to submit it, and file paths are scrubbed from it first.
- The one network use is the update check (plan 718, ADR-018): when the game starts it asks GitHub's releases API
  (at most every 12 hours, in the background) whether a newer build exists for your channel (stable or dev) and, if so,
  asks you Yes/No before downloading anything. The request carries only what any HTTPS request does (your IP address and
  a `Periapsis/<version>` user agent): no identifiers, no telemetry. Turn it off in Settings (Updates), or set
  `PERIAPSIS_NO_UPDATE_CHECK=1`. Developer builds, the editor and scripted runs never check. While the repository is
  private, official builds carry a read-only repository token for this; builds you make yourself carry none and ask
  anonymously.

**Supply chain.**
- Dependabot is configured (`.github/dependabot.yml`) for weekly grouped NuGet and GitHub Actions updates.
- Every release carries a `SHA256SUMS` file (plan 718) for the Windows, Linux and macOS archives; the game's updater
  checks each download against it, and you can check a manual download with `sha256sum -c SHA256SUMS`. The builds are
  not code-signed (macOS is not notarised), so the checksums guard against damage, not against a compromised release.

## Contributing

Contributions are welcome, with one absolute constraint: **everything here is clean-room.**
Specifications are derived from the bytes of the shipped data files, never from decompiled or
reverse-engineered game code, and nothing derived from such sources can be accepted. If you have read
decompiled game source, please do not contribute to the affected areas.

Game assets must never be committed — not a texture, not an icon.

`docs/plans/how-to-implement-a-plan.md` describes how larger changes are planned and reviewed.

## Supporting the project

Periapsis is free and stays free. Every feature is in every build, and nothing is ever sold or locked behind a payment.

The ready builds are not code-signed yet. Windows warns before it starts an unknown program (SmartScreen), and macOS refuses an
unnotarised app until you allow it by hand in its security settings. Signing makes both warnings go away and lets the self-updater
check that a release really came from this project, not only that it arrived undamaged. Signing costs money every year: Apple's
developer membership for notarising the macOS build, and a code-signing certificate or signing service for the Windows build.

Donations through the **Sponsor** button at the top of this repository go to those signing costs first, and then to build and
hosting costs. They are not payment for the game: you still need your own copy of the original game, and Periapsis ships none of it.

## Licence

Apache-2.0 — see [`LICENSE`](LICENSE) and [`NOTICE`](NOTICE). The reasoning, including why plain GPLv3
was rejected, is recorded in `docs/07-architecture-decisions.md` (ADR-005).

The licence covers this project's code, specifications and documentation. It does not cover the
original game's data files, which belong to their rights holders and are supplied by you from your own
copy.
