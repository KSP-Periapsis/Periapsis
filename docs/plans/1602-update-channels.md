# 1602-update-channels.md - Experimental branches in the game's update selector (Steam betas style) (plan only)

**Status:** PLAN, awaiting owner approval (nothing implemented). Owner request 2026-11-10: "the game should support experimental branches in the selector, like the Steam betas tab". Task doc: `1602-update-channels-task.md`.
**Builds on:** plan 718 / ADR-018 (self-updater), plan 1601 (the experimental upscaler engine build is the first customer), ADR-015 (three OSes).
**Marks:** **[checked]** read in the repo today; **[assumed]** inference to verify in the named slice; **[owner]** owner statement.

## Goal

A tester can open Settings > Updates, see the branches the project publishes (Stable, Dev, and named experimental ones such as `upscalers`), read what each is, switch to one, and switch back to Stable, the way the Steam Betas tab works. A branch may be a different build in more than the code: it may carry a different engine build and extra libraries (plan 1601's XeSS/DLSS test engine), and it never reaches players who did not choose it.

## What "the selector" is today [checked]

- Settings > General > Updates (`godot/Scripts/Ui/SettingsGeneralPage.cs`, `AddUpdatesSection`): a **Check at start** box, a **two-entry drop-down Stable / Dev** (`UpdateChannel` enum in `sim/Updates/UpdateVersion.cs`; stored as `updates.channel` = `stable`|`dev` in `data/Settings/UpdateSettings.cs`, a bool `DevChannel`), Check now, installed version, an Update button, Restore previous version.
- The "selection" is `sim/Updates/ReleaseSelector.cs`: it reads `GET /repos/<repo>/releases?per_page=10`, skips drafts, **Stable = releases with `prerelease == false`, Dev = everything**, needs a tag that `UpdateVersion` parses, picks an asset named `periapsis-*<platform suffix>` and `SHA256SUMS`, and offers the highest version only when it is newer than the running build.
- CI: `.github/workflows/release-weekly.yml` (Friday cron, `main` only, skipped when the commit already has a `v*` tag) calls `distributable-build.yml`, which builds the double-precision engine and export templates per OS (cached by Godot tag and the build scripts), exports, writes `update-manifest.json`, and publishes `v<YYYY.MM.DD.N>` as a **pre-release** (= dev) with three archives and `SHA256SUMS`; the owner unticks "pre-release" to promote to Stable.
- Install and rollback: the swap helper replaces the install folder (or the `.app`) in place, keeps **one** previous build in `<userdata>/Updates/backup/<version>/`, "Restore previous" runs the swap backwards. Saves and settings live in per-user data outside the install.

So there is one release line with two audiences, split only by a flag. There is nowhere to put a third kind of build.

## The compatibility trap this plan must avoid [checked]

Every build already out there treats **every non-draft pre-release with a parsable tag as Dev**. `UpdateVersion`'s pattern is `^\s*v?(\d{4})\.(\d{1,2})\.(\d{1,2})\.(\d{1,5})(?:[\s\-\(].*)?$`: it accepts a tag with any `-suffix`, so `v2026.11.12.3-upscalers` published as a pre-release would be **offered to every existing Dev-channel tester as a normal update**, and they would install an experimental engine by accident. The tag of a branch build must therefore **not parse as a calendar version**: `exp-<id>-<YYYY.MM.DD.N>` (starts with `exp-`, rejected by the anchored pattern; pinned by a test in slice 1). New clients read the `exp-` releases; old clients skip them as "no parsable tag". This is the single most important design constraint.

## Solution

### 1. Channel model

| Channel | Meaning | Release shape | Who sees it |
|---|---|---|---|
| `stable` | an owner-promoted weekly build | `v<cal>`, not a pre-release | everyone, default |
| `dev` | every weekly build | `v<cal>`, pre-release | whoever chose Dev |
| `<id>` (e.g. `upscalers`) | a named experimental branch | **pre-release** tagged `exp-<id>-<cal>`, assets `periapsis-<cal>-<id>-{windows.zip,linux.tar.gz,macos.zip}`, `SHA256SUMS`, and a small **`channel.json`** asset | whoever chose it; invisible to old clients (tag) |

- `<id>`: lower-case letters, digits, hyphen; `stable` and `dev` reserved. `<cal>`: the existing calendar version of the built commit.
- `channel.json` (one per release, written by CI from a workflow input and a file in the repo): `{ "id": "upscalers", "title": "Upscalers (XeSS, DLSS)", "description": "...", "engine": "custom upscaler build", "notes": "...", "ended": false, "successor": "stable" }`. English only in v1 (it comes from a release, not from `data/Strings`); the picker's own labels are localised (open question 5).
- **Discovery needs no separate manifest service**: the same releases request (raised from `per_page=10` to `per_page=50`; still one request per start, same throttle, same token rules) returns the experimental releases; the picker lists the **newest release per id**. CI prunes a channel to its last 3 releases so the list stays inside one page. A hosted `channels.json` somewhere else was rejected: a second source of truth and, while the repo is private, a second thing the token must reach.
- **Version order is per channel.** Offers inside a channel compare calendar versions as today. Switching channel is an explicit player action and never goes through "newer than installed" (the N-per-day caveat of plan 718 means a branch build can tie or invert against `main` builds on one day; harmless because only one channel is compared at a time).
- **A build knows its own channel**: `eng/BuildVersion.targets` takes a `PeriapsisChannel` property (CI passes it; a local build is `dev`, as its version is today) and the build's `update-manifest.json` gains `"channel"`. `BuildInfo` exposes it; Settings and a bug report show "version (channel)".
- A branch that ends (merged, abandoned): CI publishes a last release with `ended: true, successor: "stable"`. The game then offers once "This branch has ended; return to Stable?". A channel that vanishes from the list without that (pruned or deleted) is treated the same way, falling back to offering Stable.

### 2. Settings model

- `updates.channel` becomes a string id (`stable` | `dev` | `<id>`); the existing `stable`/`dev` values read exactly as now (no migration), `DevChannel` stays as a computed property for callers until slice 3 replaces them. An unknown id from a hand-edited file reads as `stable`.
- `updates.declinedVersion` is cleared when the channel changes (declining a Dev build must not hide a branch build).
- Keys stay in the Godot head's `HeadSettings` section (the frozen Unity head ignores them).

### 3. The picker (Steam Betas style)

- In Settings > Updates the drop-down becomes a **Branch** row: the current branch's name and a button that opens a modal list built with `UiKit` (`TitleBar`, `WindowStyle`, `FitToScreen`, `CloseOnEscape`). The list is filled from the last check and refreshed by Check now ("Checking..." and the reason on failure, like Check now today).
- One row per channel: radio mark for the current one, **name**, description (`channel.json`), the newest **version** and **build date** (the release's `published_at`), size for this OS (asset `size`), and an "ended" tag. Stable and Dev rows come first with fixed localised text (`#PERI_...` keys in `data/Strings`, all seven languages); experimental rows follow, by date.
- Compact controls are icons with tooltips (owner rule 2026-11-04): a refresh glyph, an arrow glyph; the row's primary action is a **Switch** text button (one word is clearer than an icon for an action that replaces the game). One new class (`UpdateBranchPicker`) plus a row type, not a page rewrite.
- **Opt in** is a confirm dialog on Switch, never a click-through: the branch title, that it is experimental, what will happen (download, close, replace the installed build, reopen), that the current build is kept as the one previous build, and the **save warning** (section 5). **Opt out** is the same row action on Stable ("Switch back to Stable").
- Hidden branches (Steam's beta codes): not in v1. Every branch the repo publishes is listed (open question 3).

### 4. Install model: replace in place (recommended) vs side by side

- **Recommended: replace in place with the existing swap.** A branch build is a full export in the same archive layout, so `UpdateInstaller`/`UpdateApplier` (download, size and SHA-256 check, stage, manifest check, swap, backup, auto-rollback on a missing start marker) work unchanged; the only new rule is that the **manifest must match the version and channel that were asked for**. That reuses a tested path on all three OSes (ADR-015) and keeps one install folder, one shortcut, one place saves attach to.
- Stable is not "kept untouched" in place; it is **kept as the one backup** and always **re-downloadable**. Leaving a branch downloads the newest Stable (or the player chooses Restore previous when the backup is the stable build). Cost: one archive download each way (the Windows export is 158 MB, plan 718 Outcome).
- **Side by side** (a separate folder per channel, the game launching the other build) was considered and is not recommended: doubles disk use (about 160 MB each), needs a launcher or relaunch chooser, per-OS shortcut and `.app` handling, and the helper's "never run from the folder being replaced" rule gets harder. It is the option that never loses the stable install; open question 1 asks whether that matters more than the work.
- Writable-install rules, App Translocation, read-only folder fallback (open the release page): unchanged from plan 718 section 5.

### 5. Downgrade and saves

- Joining or leaving is an explicit "install this build" request: it **ignores "newer than installed"** and may move to a lower calendar version. `UpdateApplier` should only need the manifest to equal what was requested (assumed from the 718 task doc; verified in slice 3), so no applier change is expected beyond the channel field.
- **Save warning (owner: no old-save compatibility promise yet).** The Switch and Switch-back confirms say once, in one sentence, that a build from another branch may write saves another build cannot read. No backup flow, no refusal, no version gate (same decision as plan 718 question 6).
- Open question 4 asks whether an experimental branch should use its **own saves folder** by default (a hard guard that Stable saves cannot be touched). `PERIAPSIS_SAVES_ROOT` exists (AGENTS.md), but it changes where testers find their games.

### 6. CI: how a branch is published

- `distributable-build.yml` gets two optional inputs, `channel` (default empty = today's behaviour) and `ref` (the git branch to build; default the dispatching ref). With `channel` set: the release job tags `exp-<channel>-<cal>`, always pre-release, names archives `periapsis-<cal>-<channel>-<os>`, writes `channel.json` (from `eng/channels/<id>.json` in the branch plus the build date) and `"channel"` into `update-manifest.json`, builds with `-p:PeriapsisChannel=<id>`, and prunes the channel to its last 3 releases. The gate that skips a commit with a `v*` tag does not apply to branch builds. A branch release is **manual** (`workflow_dispatch`) at first; a per-branch schedule is a later switch.
- **Engine differences.** A branch may need its own engine: the engine cache key (`engine-<os>-<runner>-<godot tag>-<hash of build scripts>`) gains the channel and the hash of that branch's engine patch list, so `upscalers` (plan 1601 slice 1: PR #114670 plus bekaIva XeSS and DLSS commits) caches separately and never evicts or poisons the stable engine. The patch list is data in the branch (patch files or a ref list read by `godot/build-engine.{ps1,sh}`), not CI YAML. A cold engine build takes an hour or more per OS (workflow comment), so the first run is long and later ones cache.
- **Third-party libraries** (XeSS DLL, DLSS DLL, their licence files) are fetched from the vendors' release downloads by the branch's export step, placed beside the executable and **never committed** (plan 1601); the archive carries each licence file next to its DLL. Whether Stable may ever carry them is plan 1601 slice 3, not decided here.
- The weekly release and stable promotion are untouched; `UPDATE_READ_TOKEN` is passed to the branch build as to the weekly one (without it a branch build cannot check for updates while the repo is private).

### 7. Verification, checksums, token (reuse, nothing new)

- Archive size and SHA-256 against `SHA256SUMS` and the manifest check are the same code (`Checksums`, `UpdateArchive`, `UpdateInstaller`). `channel.json` is **display data only**: nothing in it is executed or trusted for installation (plain text, length capped, shown as a label; `ended`/`successor` can only offer Stable, a known id).
- `BuildInfo.UpdateToken` goes only to `UpdateClient` and only on the API host; `channel.json` and the archives are fetched through `UpdateClient` like `SHA256SUMS`, so no new path touches the token. Test: a fake server asserts the token is absent on the redirect host and on every request when the build has none; no log line or settings key holds it (the 718 tests extended to the new fetches).
- Same limits as 718: no signing; a corrupt or partial download is caught, a compromised repository is not.

### 8. Harness and tests

- `-harness update` (plan 718's scenario: fake release server on localhost, temp folders, `ExternalOpen.Stub`, `UpdateEnvironment.Scripted`, never the player's settings, started with `-update-api`) gets a second part, `update branches`: the fake server serves stable, dev, two `exp-` releases (one ended), an old-style dev pre-release and a release with a bad `channel.json`; the check asserts the picker lists exactly the right rows with the right text, a Switch swaps a fake install tree and records the manifest channel, Switch back swaps back, an ended or pruned branch offers Stable, a bad `channel.json` leaves the rest of the list intact, and today's selector offers none of the `exp-` releases.
- Unit tests in `tests/Periapsis.Sim.Tests/Updates/`: see the task doc.
- The CI workflow is reviewed as YAML and run once by the owner (workflows were never run by agents, plan 718 Outcome).

### 9. Platform notes (ADR-015)

All of it is platform-neutral logic plus the existing per-OS swap; asset suffix and manifest name come from `UpdatePlatforms`. A branch may exist for fewer than three OSes (XeSS and DLSS are Windows-first, plan 1601): the release then has fewer archives, and the picker shows that branch **greyed with "not available on this system"** when the release has no asset for the running OS, never hidden silently and never a failed download. Linux and macOS swaps remain unrun by agents (plan 718 Outcome): the owner's first real switch on each is the check.

## Out of scope

Hidden or password-protected branches, per-branch update schedules, delta updates, signing, a changelog browser, automatic switching, localising `channel.json`, side-by-side installs (unless question 1 flips), the Unity head (frozen).

## Slices (sizes are guesses; each stops for the owner)

1. **Pure logic** (`sim/Updates`): `UpdateChannelId`, `ChannelInfo` (parse `channel.json`), `ReleaseSelector.ListChannels` (newest per id, `exp-` tag, platform availability, ended), `Select` for a chosen channel; tests incl. the old-client invisibility test. Small.
2. **Settings**: string channel id, `stable`/`dev` unchanged, declined version cleared on change, tests. Small.
3. **Service and install**: `UpdateService` carries the channel list from a check, `SwitchTo(channelId)` downloads and installs ignoring "newer", manifest channel check, `BuildInfo.Channel`, ended-branch offer. Medium.
4. **Picker UI and strings**: `UpdateBranchPicker`, confirm dialog, seven languages, harness part 1 (rows, texts, greyed row). Medium.
5. **CI and build version**: workflow inputs, tag/asset naming, `channel.json`, `PeriapsisChannel`, manifest field, engine cache key, pruning; the owner runs it once. Medium; blocks slice 7.
6. **Harness `update branches` and docs**: scenario, ADR-018 addendum, `docs/00-project-plan.md`. Small.
7. **First branch `upscalers`** after plan 1601 slice 1 yields an engine branch: a real publish and a real switch on the owner's machine and the RTX tester's. Depends on 1601.

## Acceptance

- `dotnet test Periapsis.sln` prints two `Passed!` lines; the quick tier plus `--filter` on the `Updates` classes.
- `-harness update` (both parts) passes: rows correct and localised (key count equal in all seven languages), switch and switch back leave the fake install byte-identical to the corresponding build, a checksum mismatch leaves the install untouched, an ended branch offers Stable, opt-out makes no request.
- Today's `ReleaseSelector` rules, run on a releases JSON that holds an `exp-` pre-release, offer nothing for it (the old-client test), and an existing Stable/Dev player's choice reads and offers exactly as before.
- A real `workflow_dispatch` with `channel=upscalers` yields the `exp-upscalers-<cal>` pre-release with the archives, `SHA256SUMS`, `channel.json`; the next weekly run is unchanged; switching on Windows (owner) works and Switch back restores Stable with saves and settings intact.
- 0 new build warnings (`dotnet build Periapsis.sln`, `godot/Periapsis.Godot.csproj`); no token in logs or settings.

## Open questions for the owner

1. **Replace in place (recommended) or side by side?** In place is one tested swap and one install; side by side never touches Stable but costs disk, a launcher and new per-OS work. Is "Stable is only the re-downloadable backup" acceptable?
2. **Who can publish a branch?** Manual `workflow_dispatch` by you only (recommended), or any push to a branch matching `exp/*`?
3. **Hidden branches** (a code to unlock, like Steam) or every published branch visible to every player in Settings? Recommended: all visible; players on Stable are never moved, and the audience is small.
4. **Separate saves folder for an experimental branch** (hard protection for Stable saves, but testers must find their saves elsewhere), or the shared saves with the one-line warning (recommended, matches the no-compat-promise decision)?
5. **`channel.json` text in English only** (recommended for v1) or per-language fields?
6. **Pruning:** keep the last 3 releases per branch (recommended) or all?
7. **Wording:** "Branch" (Steam) or keep "Channel" as in today's settings? Recommended: "Branch" for the list, with Stable and Dev shown as its first two entries.

## Sources

Repo: plan 718 and its task doc, ADR-018, `sim/Updates/*`, `godot/Scripts/Updates/*`, `godot/Scripts/Ui/SettingsGeneralPage.cs`, `data/Settings/UpdateSettings.cs`, `.github/workflows/release-weekly.yml` and `distributable-build.yml`, plan 1601, ADR-015.
