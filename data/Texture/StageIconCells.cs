// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Texture;

/// <summary>
/// Where each staging icon sits in the install's stage icon atlas (<c>StageIconMapDefault</c>, <c>sharedassets6.assets</c>, plan 267): a
/// fact about that texture, shared by both heads. The atlas is square, 8 cells per row, cells counted from the top-left of the picture.
/// Kinds are keyed by the numeric value of <c>StageIconKind</c> (which lives in <c>sim/</c>, a layer above this one).
/// </summary>
public static class StageIconCells
{
    /// <summary>Cells per atlas row (the atlas is 512 px wide with 64 px cells).</summary>
    public const int CellsPerRow = 8;

    /// <summary>The atlas name in <c>sharedassets6.assets</c>.</summary>
    public const string AtlasName = "StageIconMapDefault";

    /// <summary>The file the atlas is looked up in (never first-match anywhere: other files hold same-named textures).</summary>
    public const string AtlasFile = "sharedassets6.assets";

    private static readonly (int Kind, int Col, int Row)[] Table =
    {
        (0, 0, 0), // Unknown
        (1, 1, 0), // LiquidEngine
        (2, 2, 0), // SolidBooster
        (4, 4, 0), // DecouplerStack
        (5, 5, 0), // DecouplerRadial
        (7, 7, 0), // Parachute
    };

    /// <summary>Every kind code that has a cell.</summary>
    public static IEnumerable<int> KindCodes
    {
        get
        {
            foreach (var entry in Table)
                yield return entry.Kind;
        }
    }

    /// <summary>The (column, row) of a kind's cell, rows from the top of the picture; false for a code with no cell.</summary>
    public static bool TryGetCell(int kindCode, out int column, out int row)
    {
        foreach (var entry in Table)
        {
            if (entry.Kind == kindCode)
            {
                column = entry.Col;
                row = entry.Row;
                return true;
            }
        }
        column = row = 0;
        return false;
    }

    /// <summary>The cell edge in pixels for an atlas of <paramref name="atlasWidth"/> pixels.</summary>
    public static int CellSize(int atlasWidth) => atlasWidth / CellsPerRow;
}
