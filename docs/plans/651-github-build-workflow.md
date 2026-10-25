# Plan 651: GitHub Actions workflow for the distributable builds

**Branch:** `651-github-build-workflow`

## Problem

Owner, 2026-10-25: Windows, Linux and macOS builds of the Godot head from a manual GitHub run. The head needs the double-precision engine and templates, built from source (plan 650).

## Design

- `.github/workflows/distributable-build.yml`, `workflow_dispatch` with a boolean input per platform. A `plan` job makes the matrix and the version name (plan 641's parts from git);
  a `build` job per platform runs on windows-2022, ubuntu-24.04 or macos-14.
- Engine editor, NuGet packages and release template are built with the plan 650 scripts (`build-engine`, `build-export-templates`) only on a cache miss; the cache holds
  `godot/bin`, `nuget-feed` and `export-templates`, keyed by Godot tag, runner and the hash of the two scripts. The scripts needed no change.
- Export with `build-export.{ps1,sh}` (its install-type check fails the job; user, machine and repository name warnings go to the job summary). Artifact `periapsis-<version>-<platform>`.
- Actions pinned by exact version tag (not commit SHA: none could be looked up offline). No secrets; macOS signing is a commented, disabled step.

## Not tested

Nothing ran on GitHub. Unverified: YAML syntax beyond review, the Linux package list, the macOS Vulkan SDK step (`misc/scripts/install_vulkan_sdk_macos.sh`), the Linux/macOS scripts
(plan 650 never ran them either), the cache sizes against the 10 GB repository limit, the cold-run times in the README, whether `windows-2022` finds MSVC for SCons as expected.
