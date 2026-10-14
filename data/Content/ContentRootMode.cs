// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// How content roots are composed for a session.
/// Install is always optional; demo content works without a reference install.
/// </summary>
public enum ContentRootMode
{
    /// <summary>Committed synthetic <c>content/</c> only; no reference install path.</summary>
    DemoOnly = 0,

    /// <summary>
    /// Demo root plus a validated reference install root (read-only).
    /// Stock load is a later phase; this mode only means an install path is configured.
    /// </summary>
    InstallAndDemo = 1,
}
