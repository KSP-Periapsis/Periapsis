# 1602-update-channels.md - Experimental channels in the game's update selector (Steam betas style) (plan only)

**Status:** slices 0 to 6 IMPLEMENTED on branch `1602-update-channels` (2026-11-10; open decision A decided: option 1, see "Decision A" below); slice 7 (the real `upscalers` channel) waits for plan 1601. The CI workflow was written but not run (the owner runs it once, see Outcome). Owner request 2026-11-10: "the game should support experimental branches in the selector, like the Steam betas tab". Task doc: `1602-update-channels-task.md`.
**Builds on:** plan 718 / ADR-018 (self-updater), plan 1601 (the experimental upscaler engine build is the first customer), ADR-015 (three OSes).
**Marks:** **[checked]** read in the repo today; **[assumed]** inference to verify in the named slice; **[owner]** owner statement.

**Wording (owner, 2026-11-10):** the thing a player follows is a **channel**, in the UI, the docs and the code (`UpdateChannel`, `updates.channel` already say so). Steam calls it a "branch"; we do not.

## Decisions 2026-11-10 [owner]

1. **Replace in place.** A channel switch uses the existing swap on the one install folder. The game is 80 to 100 MB and the player's cache is a couple of GB, so one archive download each way is cheap; side by side is dropped (it stays in "Out of scope"). Stable is only the one kept previous build plus "re-downloadable".
2. **Experimental channels are published only by a manual `workflow_dispatch`** (by the owner). No `exp/*` push trigger, no per-channel schedule in v1.
3. **Not every channel is visible.** Once the repository opens up there may be pull-request builds, so the picker must not list everything a release list holds. The concrete format is **open decision A** below.
4. **Same saves folder** for every channel; no warning beyond the existing one ("a build from another channel may write saves another build cannot read"). Open question 4 is closed; the separate-saves-folder idea is dropped.
5. **`channel.json` text is English only.** The picker's own labels stay localised (`data/Strings`, seven languages).
6. **Keep only the latest release per channel.** CI deletes the previous release (and its tag) of a channel when it publishes the next one. Replaces "keep the last 3". Consequence: `per_page=50` is no longer needed for pruning (one release per channel; the list stays small), and a client that checks just after a delete sees the new release or, at worst, one fewer row, never a half-built one if CI publishes first and deletes second.
7. **Say "Channel"** in the UI and the docs. "Branch" is removed from this plan; git branches are still called branches.

**Decision A (owner, 2026-11-10): option 1.** `"listed": true|false` in `channel.json` (default false), only the owner's `workflow_dispatch` input can write true, a pull-request build always writes false (CI refuses the input outside a hand-started run), the picker lists Stable, Dev and every channel whose newest release says `listed: true`, and an "Enter a channel code" box looks a hidden channel up in the already fetched releases. Implemented as written below.

### Decision A, the options considered

Constraint: a release list can hold things the project never meant to advertise (a pull-request build, a half-finished experiment). Listing must be a deliberate act, not a side effect of a release existing.

- **Option 1 (recommended): a `listed` flag in `channel.json`, plus a code box for the rest.**
  `channel.json` gets `"listed": true|false` (default **false** when missing, so an old or hand-made release never appears by accident). Only a `workflow_dispatch` input `listed` (default false, set true by the owner) writes `true`; **pull-request builds, if they ever exist, always write `false` and CI refuses the input for them**. The picker lists Stable, Dev and every channel whose newest release says `listed: true`. A player can also type a **channel code** (the channel id, e.g. `upscalers` or `pr-1234`) in a text box at the bottom of the picker ("Enter a channel code"); the client looks it up in the releases it already fetched and, if found, shows it as a row (listed or not) for that session and remembers the id in `updates.channel` once chosen. No secret is involved: an unlisted channel is hidden, not protected (the repo token and the checksums are the real protection). Cost: one flag, one text box, one rule in CI.
- **Option 2: an allow-list file in the repo** (`eng/channels/listed.json`, fetched through `UpdateClient`). Listing is a commit, reviewable, and can list a channel before its first release; but it is a second source of truth and a second fetch, and one more thing the token must reach.
- **Option 3: the release is not a pre-release.** Reuse GitHub's own flag (listed channels are published as releases, unlisted as pre-releases or drafts). No new data, but it overloads the flag Stable/Dev already use and a draft is not visible to the API without a token that can see drafts.

PR builds never being listed holds for all three options.

## Goal

A tester can open Settings > Updates, see the channels the project lists (Stable, Dev, and named experimental ones such as `upscalers`), read what each is, switch to one, and switch back to Stable, the way the Steam Betas tab works. A channel may be a different build in more than the code: it may carry a different engine build and extra libraries (plan 1601's XeSS/DLSS test engine), and it never reaches players who did not choose it.

## What "the selector" is today [checked]

- Settings > General > Updates (`godot/Scripts/Ui/SettingsGeneralPage.cs`, `AddUpdatesSection`): a **Check at start** box, a **two-entry drop-down Stable / Dev** (`UpdateChannel` enum in `sim/Updates/UpdateVersion.cs`; stored as `updates.channel` = `stable`|`dev` in `data/Settings/UpdateSettings.cs`, a bool `DevChannel`), Check now, installed version, an Update button, Restore previous version.
- The "selection" is `sim/Updates/ReleaseSelector.cs`: it reads `GET /repos/<repo>/releases?per_page=10`, skips drafts, **Stable = releases with `prerelease == false`, Dev = everything**, needs a plain calendar tag (see slice 0), picks an asset named `periapsis-*<platform suffix>` and `SHA256SUMS`, and offers the highest version only when it is newer than the running build.
- CI: `.github/workflows/release-weekly.yml` (Friday cron, `main` only, skipped when the commit already has a `v*` tag) calls `distributable-build.yml`, which builds the double-precision engine and export templates per OS (cached by Godot tag and the build scripts), exports, writes `update-manifest.json`, and publishes `v<YYYY.MM.DD.N>` as a **pre-release** (= dev) with three archives and `SHA256SUMS`; the owner unticks "pre-release" to promote to Stable.
- Install and rollback: the swap helper replaces the install folder (or the `.app`) in place, keeps **one** previous build in `<userdata>/Updates/backup/<version>/`, "Restore previous" runs the swap backwards. Saves and settings live in per-user data outside the install.

So there is one release line with two audiences, split only by a flag. There is nowhere to put a third kind of build.

## The compatibility trap this plan must avoid [checked] (slice 0: fixed 2026-11-10)

Every build already out there treated **every non-draft pre-release with a parsable tag as Dev**. `UpdateVersion`'s lenient pattern accepted a tag with any `-suffix`, so `v2026.11.12.3-upscalers` published as a pre-release would have been **offered to every existing Dev-channel tester as a normal update**, and they would have installed an experimental engine by accident.

**Fixed in slice 0**: the selector now reads tags with `UpdateVersion.TryParseTag`, which accepts exactly `v<yyyy>.<m>.<d>.<n>` and nothing else. A suffixed tag or `exp-...` is ignored by Stable and Dev. Builds that shipped before the fix still carry the lenient parser, so **a channel's tag must still not parse under the old rule either**: the tag of a channel build is `exp-<id>-<YYYY.MM.DD.N>` (starts with `exp-`, rejected by the old anchored pattern as well as the new one). New clients read the `exp-` releases; old clients skip them as "no parsable tag". The only people with an old build are the handful of current testers, who update from Stable/Dev as usual.

## Solution

### 1. Channel model

| Channel | Meaning | Release shape | Who sees it |
|---|---|---|---|
| `stable` | an owner-promoted weekly build | `v<cal>`, not a pre-release | everyone, default |
| `dev` | every weekly build | `v<cal>`, pre-release | whoever chose Dev |
| `<id>` (e.g. `upscalers`) | a named experimental channel | **pre-release** tagged `exp-<id>-<cal>`, assets `periapsis-<cal>-<id>-{windows.zip,linux.tar.gz,macos.zip}`, `SHA256SUMS`, and a small **`channel.json`** asset | listed per open decision A; reachable by its code; invisible to old clients (tag) |

- `<id>`: lower-case letters, digits, hyphen; `stable` and `dev` reserved. `<cal>`: the existing calendar version of the built commit.
- `channel.json` (one per release, written by CI from a workflow input and a file in the repo): `{ "id": "upscalers", "title": "Upscalers (XeSS, DLSS)", "description": "...", "engine": "custom upscaler build", "notes": "...", "ended": false, "successor": "stable", "listed": true }`. **English only** (decision 5); the picker's own labels are localised.
- **Discovery needs no separate manifest service**: the same releases request (one request per start, same throttle, same token rules) returns the experimental releases; the picker shows the **newest release per id**. With only the latest release kept per channel (decision 6), the list stays inside one page; `per_page` is raised from 10 to 30 for headroom, not for history. A hosted `channels.json` elsewhere was rejected: a second source of truth and, while the repo is private, a second thing the token must reach.
- **Version order is per channel.** Offers inside a channel compare calendar versions as today. Switching channel is an explicit player action and never goes through "newer than installed" (the N-per-day caveat of plan 718 means a channel build can tie or invert against `main` builds on one day; harmless because only one channel is compared at a time).
- **A build knows its own channel**: `eng/BuildVersion.targets` takes a `PeriapsisChannel` property (CI passes it; a local build is `dev`, as its version is today) and the build's `update-manifest.json` gains `"channel"`. `BuildInfo` exposes it; Settings and a bug report show "version (channel)".
- A channel that ends (merged, abandoned): CI publishes a last release with `ended: true, successor: "stable"`. The game then offers once "This channel has ended; return to Stable?". A channel that vanishes from the list without that (deleted) is treated the same way, falling back to offering Stable.

### 2. Settings model

- `updates.channel` becomes a string id (`stable` | `dev` | `<id>`); the existing `stable`/`dev` values read exactly as now (no migration), `DevChannel` stays as a computed property for callers until slice 3 replaces them. An unknown id from a hand-edited file reads as `stable`.
- `updates.declinedVersion` is cleared when the channel changes (declining a Dev build must not hide a channel build).
- Keys stay in the Godot head's `HeadSettings` section (the frozen Unity head ignores them).

### 3. The picker (Steam Betas style)

- In Settings > Updates the drop-down becomes a **Channel** row: the current channel's name and a button that opens a modal list built with `UiKit` (`TitleBar`, `WindowStyle`, `FitToScreen`, `CloseOnEscape`). The list is filled from the last check and refreshed by Check now ("Checking..." and the reason on failure, like Check now today).
- One row per listed channel: radio mark for the current one, **name**, description (`channel.json`), the newest **version** and **build date** (the release's `published_at`), size for this OS (asset `size`), and an "ended" tag. Stable and Dev rows come first with fixed localised text (`#PERI_...` keys in `data/Strings`, all seven languages); experimental rows follow, by date.
- Compact controls are icons with tooltips (owner rule 2026-11-04): a refresh glyph, an arrow glyph; the row's primary action is a **Switch** text button. One new class (`UpdateChannelPicker`) plus a row type, not a page rewrite.
- A **code box** at the bottom (per open decision A, option 1): "Enter a channel code", look-up in the already fetched releases, no extra request.
- **Opt in** is a confirm dialog on Switch, never a click-through: the channel title, that it is experimental, what will happen (download, close, replace the installed build, reopen), that the current build is kept as the one previous build, and the existing one-line **saves warning** (section 5). **Opt out** is the same row action on Stable ("Switch back to Stable").

### 4. Install model: replace in place (decided)

- A channel build is a full export in the same archive layout, so `UpdateInstaller`/`UpdateApplier` (download, size and SHA-256 check, stage, manifest check, swap, backup, auto-rollback on a missing start marker) work unchanged; the only new rule is that the **manifest must match the version and channel that were asked for**. One tested swap on all three OSes (ADR-015), one install folder, one shortcut, one place saves attach to.
- Stable is **kept as the one backup** and always **re-downloadable**. Leaving a channel downloads the newest Stable (or the player chooses Restore previous when the backup is the stable build). Cost: one archive download each way (the Windows export is 158 MB, plan 718 Outcome; owner 2026-11-10: acceptable).
- Writable-install rules, App Translocation, read-only folder fallback (open the release page): unchanged from plan 718 section 5.

### 5. Downgrade and saves

- Joining or leaving is an explicit "install this build" request: it **ignores "newer than installed"** and may move to a lower calendar version. `UpdateApplier` should only need the manifest to equal what was requested (assumed from the 718 task doc; verified in slice 3), so no applier change is expected beyond the channel field.
- **Saves**: the same saves folder for every channel (decision 4). The Switch and Switch-back confirms keep the existing single sentence that a build from another channel may write saves another build cannot read; nothing more (no backup flow, no refusal, no version gate; same decision as plan 718 question 6).

### 6. CI: how a channel is published

- `distributable-build.yml` gets optional inputs `channel` (default empty = today's behaviour), `ref` (the git branch to build; default the dispatching ref) and `listed` (default false; decision A). With `channel` set: the release job tags `exp-<channel>-<cal>`, always pre-release, names archives `periapsis-<cal>-<channel>-<os>`, writes `channel.json` (from `eng/channels/<id>.json` in the built ref plus the build date and the `listed` input) and `"channel"` into `update-manifest.json`, builds with `-p:PeriapsisChannel=<id>`, and **deletes the channel's previous release and tag after the new one is published** (decision 6). The gate that skips a commit with a `v*` tag does not apply to channel builds. Channel releases are **manual** (`workflow_dispatch` only, decision 2).
- **Engine differences.** A channel may need its own engine: the engine cache key (`engine-<os>-<runner>-<godot tag>-<hash of build scripts>`) gains the channel and the hash of that channel's engine patch list, so `upscalers` (plan 1601 slice 1: PR #114670 plus bekaIva XeSS and DLSS commits) caches separately and never evicts or poisons the stable engine. The patch list is data in the built ref (patch files or a ref list read by `godot/build-engine.{ps1,sh}`), not CI YAML. A cold engine build takes an hour or more per OS (workflow comment), so the first run is long and later ones cache.
- **Third-party libraries** (XeSS DLL, DLSS DLL, their licence files) are fetched from the vendors' release downloads by the channel's export step, placed beside the executable and **never committed** (plan 1601); the archive carries each licence file next to its DLL. Whether Stable may ever carry them is plan 1601 slice 3, not decided here.
- The weekly release and stable promotion are untouched; `UPDATE_READ_TOKEN` is passed to the channel build as to the weekly one (without it a channel build cannot check for updates while the repo is private).

### 7. Verification, checksums, token (reuse, nothing new)

- Archive size and SHA-256 against `SHA256SUMS` and the manifest check are the same code (`Checksums`, `UpdateArchive`, `UpdateInstaller`). `channel.json` is **display data only**: nothing in it is executed or trusted for installation (plain text, length capped, shown as a label; `ended`/`successor` can only offer Stable, a known id; `listed` only decides whether a row shows).
- `BuildInfo.UpdateToken` goes only to `UpdateClient` and only on the API host; `channel.json` and the archives are fetched through `UpdateClient` like `SHA256SUMS`, so no new path touches the token. Test: a fake server asserts the token is absent on the redirect host and on every request when the build has none; no log line or settings key holds it (the 718 tests extended to the new fetches).
- Same limits as 718: no signing; a corrupt or partial download is caught, a compromised repository is not.

### 8. Harness and tests

- `-harness update` (plan 718's scenario: fake release server on localhost, temp folders, `ExternalOpen.Stub`, `UpdateEnvironment.Scripted`, never the player's settings, started with `-update-api`) gets a second part, `update channels`: the fake server serves stable, dev, a listed and an unlisted `exp-` release, an ended one, an old-style dev pre-release and a release with a bad `channel.json`; the check asserts the picker lists exactly the right rows (unlisted only after its code is entered) with the right text, a Switch swaps a fake install tree and records the manifest channel, Switch back swaps back, an ended or deleted channel offers Stable, a bad `channel.json` leaves the rest of the list intact, and the Stable/Dev selector offers none of the `exp-` releases.
- Unit tests in `tests/Periapsis.Sim.Tests/Updates/`: see the task doc.
- The CI workflow is reviewed as YAML and run once by the owner (workflows were never run by agents, plan 718 Outcome).

### 9. Platform notes (ADR-015)

All of it is platform-neutral logic plus the existing per-OS swap; asset suffix and manifest name come from `UpdatePlatforms`. A channel may exist for fewer than three OSes (XeSS and DLSS are Windows-first, plan 1601): the release then has fewer archives, and the picker shows that channel **greyed with "not available on this system"** when the release has no asset for the running OS, never hidden silently and never a failed download. Linux and macOS swaps remain unrun by agents (plan 718 Outcome): the owner's first real switch on each is the check.

## Out of scope

Password-protected channels (a code box only hides, it does not protect), per-channel update schedules, delta updates, signing, a changelog browser, automatic switching, localising `channel.json`, side-by-side installs (decision 1), a separate saves folder per channel (decision 4), the Unity head (frozen).

## Slices (sizes are guesses; each stops for the owner)

0. **DONE 2026-11-10 - tag safety fix.** `UpdateVersion.TryParseTag` (exactly `v<yyyy>.<m>.<d>.<n>`), `ReleaseSelector` uses it; the lenient `TryParse` stays for the build's own display string (`2026.10.25.3 (a1b2c3d)`) and the installer's manifest version. Tests in `tests/Periapsis.Sim.Tests/Updates/UpdaterTests.cs`: 9 tag cases and 2 channel cases (Stable, Dev) added; `Updates` filter: 54 passed, 0 failed; Sim quick tier and the godot build run on the branch (results in the hand-back).
1. **Pure logic** (`sim/Updates`): `UpdateChannelId`, `ChannelInfo` (parse `channel.json`, incl. `listed`), `ReleaseSelector.ListChannels` (newest per id, `exp-` tag, platform availability, ended, listed), `Select` for a chosen channel; tests. Small.
2. **Settings**: string channel id, `stable`/`dev` unchanged, declined version cleared on change, tests. Small.
3. **Service and install**: `UpdateService` carries the channel list from a check, `SwitchTo(channelId)` downloads and installs ignoring "newer", manifest channel check, `BuildInfo.Channel`, ended-channel offer. Medium.
4. **Picker UI and strings**: `UpdateChannelPicker`, code box, confirm dialog, seven languages, harness part 1. Medium.
5. **CI and build version**: workflow inputs (`channel`, `ref`, `listed`), tag/asset naming, `channel.json`, `PeriapsisChannel`, manifest field, engine cache key, delete-previous-release step; the owner runs it once. Medium; blocks slice 7.
6. **Harness `update channels` and docs**: scenario, ADR-018 addendum, `docs/00-project-plan.md`. Small.
7. **First channel `upscalers`** after plan 1601 slice 1 yields an engine build: a real publish and a real switch on the owner's machine and the RTX tester's. Depends on 1601.

## Acceptance

- `dotnet test Periapsis.sln` prints two `Passed!` lines; the quick tier plus `--filter` on the `Updates` classes.
- `-harness update` (both parts) passes: rows correct and localised (key count equal in all seven languages), switch and switch back leave the fake install byte-identical to the corresponding build, a checksum mismatch leaves the install untouched, an ended channel offers Stable, opt-out makes no request.
- The Stable/Dev selector, run on a releases JSON that holds `exp-` or suffixed pre-releases, offers nothing for them (slice 0 test), and an existing Stable/Dev player's choice reads and offers exactly as before.
- A real `workflow_dispatch` with `channel=upscalers` yields the `exp-upscalers-<cal>` pre-release with the archives, `SHA256SUMS`, `channel.json` and deletes the channel's previous release; the next weekly run is unchanged; switching on Windows (owner) works and Switch back restores Stable with saves and settings intact.
- 0 new build warnings (`dotnet build Periapsis.sln`, `godot/Periapsis.Godot.csproj`); no token in logs or settings.

## Open questions for the owner

A. **Which channels are listed** (open decision A above): `listed` flag plus code box (recommended), an allow-list file, or the pre-release flag. Q1, Q2, Q4, Q5, Q6, Q7 are answered (decisions 1, 2, 4, 5, 6, 7).

## Sources

Repo: plan 718 and its task doc, ADR-018, `sim/Updates/*`, `godot/Scripts/Updates/*`, `godot/Scripts/Ui/SettingsGeneralPage.cs`, `data/Settings/UpdateSettings.cs`, `.github/workflows/release-weekly.yml` and `distributable-build.yml`, plan 1601, ADR-015.

## Outcome (slices 0 to 6, 2026-11-10)

- **Pure logic** (`sim/Updates`): `UpdateChannelId`, `ChannelInfo`, `ChannelRelease`, `ChannelListing` (rows, code look-up, `Decide`), `ReleaseSelector.ListChannels`/`ForChannel`, `UpdateClient.CheckAsync(channelId)` (one request, `per_page=30`, `channel.json` of the followed and the 8 newest channels, ended and gone), `UpdateManifest.Channel` and `Stage(..., expectedChannel)`. `UpdateSettings.Channel` (string; `stable`/`dev` read as before, malformed reads `stable`, a changed channel clears the declined version).
- **Head**: `UpdateService` (`Listing`, `SwitchTo`, `LookUpCode`, `EndNotice`, Restore follows the kept build's manifest channel), `UpdateChannelPicker` (window with `UiKit.TitleBar`/`WindowStyle`/`FitToScreen`, refresh and go glyph buttons with tooltips, radio mark, greyed rows, ended tag, code box, confirm view), the Settings Channel row, the start dialog's ended-channel text. `BuildInfo.Channel` ("" for an ordinary build) shown beside the version (Settings, version label, boot line, bug report).
- **CI** (`distributable-build.yml`): inputs `channel`, `ref`, `listed`; plan job validates them (listed only from a hand-started run, no `stable` with a channel, `eng/channels/<id>.json` required with matching id), makes `channel.json`; tag `exp-<id>-<calendar>`, archive names, manifest `channel`, `PERIAPSIS_CHANNEL`, engine cache key and `PERIAPSIS_ENGINE_PATCHES` (the engine build scripts do not read it yet: plan 1601), previous release and tag of the channel deleted after publishing. Not run by an agent and not machine-parsed as YAML.
- **Not done**: slice 7. Not verified: the CI run, Linux and macOS swaps, a real switch on the owner's machine.
