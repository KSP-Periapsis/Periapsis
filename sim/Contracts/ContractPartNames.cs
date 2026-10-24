// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts;

/// <summary>
/// Plan 636: a part has two spellings. The config writes <c>science_module</c>; craft files and saves write the dotted form <c>science.module</c>. A contract names a part by one and a vessel by the other, so
/// every comparison goes through here.
/// </summary>
public static class ContractPartNames
{
    /// <summary>True when both names are the same part, whichever spelling each has.</summary>
    public static bool Same(string? a, string? b) =>
        a is not null && b is not null && (string.Equals(a, b, StringComparison.Ordinal) || string.Equals(Normal(a), Normal(b), StringComparison.Ordinal));

    /// <summary>The config spelling (dots to underscores).</summary>
    public static string Normal(string name) => name.Replace('.', '_');
}
