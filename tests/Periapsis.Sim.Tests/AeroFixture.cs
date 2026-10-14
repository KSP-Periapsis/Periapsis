// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Data.Geometry;
using Periapsis.Data.Physics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The player's own test craft as an aero fixture: Mk1 pod + FL-T100 + LV-T45, at the part positions
/// from <c>launch.craft</c>, expressed in the body frame about the centre of mass.
/// <para>
/// Geometry is the real thing rather than round numbers, because the bound
/// <see cref="AirframeHalfExtentMetres"/> asserts on is a physical property of this craft: masses
/// 0.8 / 0.5625 / 1.5 t at assembly y = 0 / −0.960 / −1.5155 put the centre of mass at y = −0.983,
/// so in body coordinates (+Z along the stack, origin at the CoM) the three parts sit at
/// z = +0.983, +0.023 and −0.533.
/// </para>
/// </summary>
internal static class AeroFixture
{
    public static PhysicsConfig Physics => DragCubeSamplerTests.Fixture();

    /// <summary>
    /// Furthest any real surface of this craft lies from its centre of mass, in metres.
    /// <para>
    /// Derived, not chosen: the pod's centre is 0.983 m forward of the CoM and the pod is about
    /// 1.2 m tall, so its nose cap reaches roughly 1.58 m; the engine's centre is 0.533 m aft and the
    /// bell reaches roughly 1.3 m. A centre of pressure further out than this is outside the
    /// aircraft, which is impossible regardless of what any reference implementation does. Rounded up
    /// to 1.6 m so the bound is a real physical limit and not a tight fit to current behaviour.
    /// </para>
    /// </summary>
    public const double AirframeHalfExtentMetres = 1.6;

    public readonly struct CraftFixture
    {
        public CraftFixture(CraftAssemblyPart[] parts, IReadOnlyDictionary<string, PartDragCubes> dragCubes)
        {
            Parts = parts;
            DragCubes = dragCubes;
        }

        public CraftAssemblyPart[] Parts { get; }
        public IReadOnlyDictionary<string, PartDragCubes> DragCubes { get; }
    }

    public static CraftFixture Craft()
    {
        var parts = new[]
        {
            new CraftAssemblyPart("pod_1", "pod", new Pose(new Vec3(0, 0, 0.983), Quat.Identity), MassKg: 800.0),
            new CraftAssemblyPart("tank_1", "tank", new Pose(new Vec3(0, 0, 0.023), Quat.Identity), MassKg: 562.5),
            new CraftAssemblyPart("engine_1", "engine", new Pose(new Vec3(0, 0, -0.533), Quat.Identity), MassKg: 1500.0),
        };

        // 1.25 m stack: axial faces about 1.23 m^2, side faces the silhouette of each part.
        var dragCubes = new Dictionary<string, PartDragCubes>
        {
            ["pod"] = Cube("Test/pod", axial: 1.23, side: 1.25 * 1.2),
            ["tank"] = Cube("Test/tank", axial: 1.23, side: 1.25 * 1.1),
            ["engine"] = Cube("Test/engine", axial: 1.23, side: 1.25 * 1.5),
        };

        return new CraftFixture(parts, dragCubes);
    }

    /// <summary>
    /// A full six-face cube: <paramref name="side"/> on the four lateral faces (what crossflow at
    /// angle of attack sees, and therefore what sets the aerodynamic moment) and
    /// <paramref name="axial"/> on the fore/aft pair.
    /// </summary>
    private static PartDragCubes Cube(string url, double axial, double side)
    {
        var faces = new[]
        {
            new DragCubeFace(side, 0.8, 0.5),   // +X
            new DragCubeFace(side, 0.8, 0.5),   // -X
            new DragCubeFace(side, 0.8, 0.5),   // +Y
            new DragCubeFace(side, 0.8, 0.5),   // -Y
            new DragCubeFace(axial, 0.8, 0.5),  // +Z
            new DragCubeFace(axial, 0.8, 0.5),  // -Z
        };

        return new PartDragCubes(url, new[]
        {
            new DragCube("Default", faces, new Vec3d(0, 0, 0), new Vec3d(1.25, 1.25, 1.25)),
        });
    }
}
