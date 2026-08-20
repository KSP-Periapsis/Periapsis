using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

public class AssemblyToBodyTests
{
    // --- Position mapping: assembly +Y → body +Z ---

    [Fact]
    public void Demo_tank_2m_along_assembly_Y_maps_to_2m_along_body_Z()
    {
        var body = CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 2, 0));
        Assert.Equal(0, body.X, precision: 9);
        Assert.Equal(0, body.Y, precision: 9);
        Assert.Equal(2, body.Z, precision: 9);
    }

    [Fact]
    public void Origin_stays_origin()
    {
        var body = CraftAssembly.AssemblyToBodyPosition(Vec3.Zero);
        Assert.Equal(Vec3.Zero, body);
    }

    [Fact]
    public void Assembly_X_maps_to_body_X()
    {
        var body = CraftAssembly.AssemblyToBodyPosition(new Vec3(3, 0, 0));
        Assert.Equal(3, body.X, precision: 9);
        Assert.Equal(0, body.Y, precision: 9);
        Assert.Equal(0, body.Z, precision: 9);
    }

    // --- Orientation mapping: conjugation, not composition ---

    [Fact]
    public void Identity_orientation_stays_identity()
    {
        var body = CraftAssembly.AssemblyToBodyOrientation(Quat.Identity);
        Assert.Equal(0, body.X, precision: 9);
        Assert.Equal(0, body.Y, precision: 9);
        Assert.Equal(0, body.Z, precision: 9);
        Assert.Equal(1, body.W, precision: 9);
    }

    [Fact]
    public void Conjugation_not_composition_non_identity_rotation()
    {
        // 45° about assembly +Y — a non-identity, non-180° rotation that
        // distinguishes conjugation (q' = B*q*B⁻¹) from composition (q' = B*q).
        // Composition would return B*q ≠ identity when q = identity, and for
        // a non-trivial q the results differ.
        var assemblyRot = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 4.0);
        var body = CraftAssembly.AssemblyToBodyOrientation(assemblyRot);

        // Conjugation by B (90° about +X) maps assembly +Y rotation to body +Z rotation.
        // A 45° rotation about assembly +Y should become a 45° rotation about body +Z.
        var expected = Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 4.0);
        Assert.Equal(expected.X, body.X, precision: 6);
        Assert.Equal(expected.Y, body.Y, precision: 6);
        Assert.Equal(expected.Z, body.Z, precision: 6);
        Assert.Equal(expected.W, body.W, precision: 6);

        // Verify it is NOT composition (B * q):
        var composed = (CraftAssembly.AssemblyToBodyBasis * assemblyRot).Normalized;
        var isComposition = System.Math.Abs(body.X - composed.X) < 1e-6
                         && System.Math.Abs(body.Y - composed.Y) < 1e-6
                         && System.Math.Abs(body.Z - composed.Z) < 1e-6
                         && System.Math.Abs(body.W - composed.W) < 1e-6;
        Assert.False(isComposition, "Result matches composition B*q — should be conjugation B*q*B⁻¹");
    }

    // --- Full pose mapping ---

    [Fact]
    public void Full_pose_maps_position_and_orientation()
    {
        var assemblyPose = new Pose(
            new Vec3(0, 2, 0),
            Quat.Identity);
        var body = CraftAssembly.AssemblyToBodyPose(assemblyPose);
        Assert.Equal(0, body.Position.X, precision: 9);
        Assert.Equal(0, body.Position.Y, precision: 9);
        Assert.Equal(2, body.Position.Z, precision: 9);
        Assert.Equal(Quat.Identity, body.Rotation);
    }
}

public class QuatUnityHandednessTests
{
    [Fact]
    public void Sim_90_about_Z_maps_to_Unity_90_about_Y()
    {
        // Sim: 90° about +Z (up in sim) → Unity: 90° about +Y (up in Unity)
        var sim = Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2.0);
        var unity = sim.ToUnityHandedness();
        var expected = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2.0);
        Assert.Equal(expected.X, unity.X, precision: 6);
        Assert.Equal(expected.Y, unity.Y, precision: 6);
        Assert.Equal(expected.Z, unity.Z, precision: 6);
        Assert.Equal(expected.W, unity.W, precision: 6);
    }

    [Fact]
    public void Sim_90_about_Y_maps_to_Unity_90_about_Z()
    {
        var sim = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2.0);
        var unity = sim.ToUnityHandedness();
        var expected = Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI / 2.0);
        Assert.Equal(expected.X, unity.X, precision: 6);
        Assert.Equal(expected.Y, unity.Y, precision: 6);
        Assert.Equal(expected.Z, unity.Z, precision: 6);
        Assert.Equal(expected.W, unity.W, precision: 6);
    }

    [Fact]
    public void Sim_90_about_X_negates_in_Unity_handedness()
    {
        // X is unchanged by the Y↔Z swap, but handedness flips rotation direction
        var sim = Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0);
        var unity = sim.ToUnityHandedness();
        var expected = Quat.FromAxisAngle(Vec3.UnitX, -System.Math.PI / 2.0);
        Assert.Equal(expected.X, unity.X, precision: 6);
        Assert.Equal(expected.Y, unity.Y, precision: 6);
        Assert.Equal(expected.Z, unity.Z, precision: 6);
        Assert.Equal(expected.W, unity.W, precision: 6);
    }

    [Fact]
    public void Identity_stays_identity()
    {
        var unity = Quat.Identity.ToUnityHandedness();
        Assert.Equal(0, unity.X, precision: 12);
        Assert.Equal(0, unity.Y, precision: 12);
        Assert.Equal(0, unity.Z, precision: 12);
        Assert.Equal(1, unity.W, precision: 12);
    }
}
