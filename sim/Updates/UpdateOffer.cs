// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Updates;

/// <summary>A newer release the player can install (plan 718).</summary>
/// <param name="Version">The release's calendar version.</param>
/// <param name="Tag">The release's tag.</param>
/// <param name="Title">The release's title.</param>
/// <param name="Notes">The release notes (GitHub's generated notes), capped in length.</param>
/// <param name="PageUrl">The release's page for a browser.</param>
/// <param name="AssetName">The archive's file name.</param>
/// <param name="AssetUrl">The API address the archive is fetched from (the asset's own <c>url</c>, not the browser address: private assets need the API).</param>
/// <param name="AssetSize">The archive's size in bytes, or 0 when unknown.</param>
/// <param name="ChecksumsUrl">The API address of the release's <c>SHA256SUMS</c> file, or null when the release has none (the update is then refused).</param>
/// <param name="Prerelease">True for a dev (pre-release) build.</param>
/// <param name="Channel">The channel this install is for (plan 1602): <c>stable</c>, <c>dev</c> or an experimental id; empty when not stated. The staged archive's manifest must agree with it.</param>
public sealed record UpdateOffer(
    UpdateVersion Version, string Tag, string Title, string Notes, string PageUrl, string AssetName, string AssetUrl, long AssetSize, string? ChecksumsUrl, bool Prerelease,
    string Channel = "");
