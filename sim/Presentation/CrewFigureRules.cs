// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

/// <summary>The primitive a figure piece is drawn as (the unit shapes both heads' engines have: capsule 2 tall and 1 wide, sphere 1, cube 1, cylinder 2 tall and 1 wide).</summary>
public enum FigureShape
{
    Capsule = 0,
    Sphere = 1,
    Cube = 2,
    Cylinder = 3,
}

/// <summary>An RGB colour in [0, 1].</summary>
public readonly record struct FigureColour(double R, double G, double B);

/// <summary>
/// One piece of a figure. <see cref="X"/>/<see cref="Y"/>/<see cref="Z"/> is its centre and <see cref="SX"/>/<see cref="SY"/>/<see cref="SZ"/> its scale on the unit shape,
/// both in the figure's own frame, which is the body frame of a person outside: +Y up, +Z facing, +X sideways (a flag is drawn in the same frame, with its cloth toward +X).
/// The origin is the figure's centre of mass for a person and the pole's foot for a flag.
/// </summary>
public readonly record struct FigurePiece(string Name, FigureShape Shape, double X, double Y, double Z, double SX, double SY, double SZ, FigureColour Colour);

/// <summary>
/// The look of a person outside and of a planted flag, shared by both heads (plan 285; plan 071c's stand-ins moved out of the Unity head). Project-authored shapes
/// and colours: nothing comes from the install, because the look of the original's crew and flags is its own.
/// </summary>
public static class CrewFigureRules
{
    /// <summary>Height of a standing person's centre above the feet, m (the sim's EVA radius).</summary>
    public const double FeetBelowCentreMetres = 0.35;

    /// <summary>Suit colour per role. [H] our choice.</summary>
    public static FigureColour RoleColour(string? role) => role switch
    {
        "Engineer" => new FigureColour(0.95, 0.65, 0.15),
        "Scientist" => new FigureColour(0.25, 0.75, 0.35),
        "Tourist" => new FigureColour(0.75, 0.75, 0.8),
        _ => new FigureColour(0.2, 0.45, 0.95),
    };

    /// <summary>A figure about 1.25 m tall: a capsule body, a sphere helmet with a dark visor and a backpack box behind.</summary>
    public static IReadOnlyList<FigurePiece> Person(FigureColour suit)
    {
        const double feet = -FeetBelowCentreMetres;
        return new[]
        {
            new FigurePiece("Body", FigureShape.Capsule, 0, feet + 0.45, 0, 0.42, 0.45, 0.36, suit),
            new FigurePiece("Helmet", FigureShape.Sphere, 0, feet + 1.05, 0, 0.38, 0.38, 0.38, new FigureColour(0.92, 0.92, 0.95)),
            new FigurePiece("Visor", FigureShape.Cube, 0, feet + 1.06, 0.15, 0.26, 0.16, 0.1, new FigureColour(0.08, 0.1, 0.15)),
            new FigurePiece("Backpack", FigureShape.Cube, 0, feet + 0.62, -0.24, 0.36, 0.48, 0.18, new FigureColour(0.35, 0.36, 0.4)),
        };
    }

    /// <summary>A pole and a cloth panel in our own colours (no flag image), origin at the pole's foot.</summary>
    public static IReadOnlyList<FigurePiece> Flag() => new[]
    {
        new FigurePiece("Pole", FigureShape.Cylinder, 0, 1.2, 0, 0.05, 1.2, 0.05, new FigureColour(0.8, 0.8, 0.82)),
        new FigurePiece("Cloth", FigureShape.Cube, 0.45, 2.0, 0, 0.9, 0.6, 0.02, new FigureColour(0.15, 0.35, 0.75)),
        new FigurePiece("Stripe", FigureShape.Cube, 0.45, 2.0, 0.012, 0.9, 0.12, 0.01, new FigureColour(0.95, 0.85, 0.2)),
    };

    /// <summary>True for a part name the install's models must not be used for: a person outside or a flag (plan 071 section 16).</summary>
    public static bool IsCrewOrFlagPart(string partName) =>
        partName.StartsWith(DemoFreePlaySession.EvaPartName, StringComparison.Ordinal)
        || string.Equals(partName, DemoFreePlaySession.FlagPartName, StringComparison.Ordinal);
}
