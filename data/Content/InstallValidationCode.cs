// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>Structured reason for install-path validation (no opaque exceptions for wrong folder).</summary>
public enum InstallValidationCode
{
    /// <summary>Path exists, is a directory, and contains a <c>GameData</c> directory.</summary>
    Ok = 0,

    /// <summary>Install path was null or whitespace (demo-only; not an error when install is optional).</summary>
    PathEmpty = 1,

    /// <summary>Path does not exist on disk.</summary>
    PathNotFound = 2,

    /// <summary>Path exists but is not a directory.</summary>
    NotADirectory = 3,

    /// <summary>Directory exists but has no <c>GameData</c> child (structure check only).</summary>
    MissingGameData = 4,
}
