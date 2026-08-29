using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

public class MomentOfInertiaTests
{
    [Fact]
    public void Matches_hand_computed_value_for_three_part_craft()
    {
        // CoM at origin. Parts:
        //  a: mass 2 at (3, 0, 0)  -> r^2 = 9  -> contributes 2 * 9  = 18
        //  b: mass 1 at (0, 4, 0)  -> r^2 = 16 -> contributes 1 * 16 = 16
        //  c: mass 3 at (0, 0, 1)  -> r^2 = 1  -> contributes 3 * 1  = 3
        // I = 18 + 16 + 3 = 37
        var parts = new[]
        {
            new CraftAssemblyPart("a_1", "a", new Pose(new Vec3(3, 0, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("b_2", "b", new Pose(new Vec3(0, 4, 0), Quat.Identity), 1.0),
            new CraftAssemblyPart("c_3", "c", new Pose(new Vec3(0, 0, 1), Quat.Identity), 3.0),
        };

        var i = MomentOfInertia.Compute(parts, Vec3.Zero);

        Assert.Equal(37.0, i, precision: 9);
    }

    [Fact]
    public void Offsets_from_a_nonzero_centre_of_mass_are_honoured()
    {
        // CoM at (1, 0, 0). Parts:
        //  a: mass 2 at (3, 0, 0)  -> offset (2,0,0), r^2 = 4  -> contributes 2 * 4 = 8
        //  b: mass 5 at (1, 2, 0)  -> offset (0,2,0), r^2 = 4  -> contributes 5 * 4 = 20
        // I = 28
        var parts = new[]
        {
            new CraftAssemblyPart("a_1", "a", new Pose(new Vec3(3, 0, 0), Quat.Identity), 2.0),
            new CraftAssemblyPart("b_2", "b", new Pose(new Vec3(1, 2, 0), Quat.Identity), 5.0),
        };

        var i = MomentOfInertia.Compute(parts, new Vec3(1, 0, 0));

        Assert.Equal(28.0, i, precision: 9);
    }

    [Fact]
    public void Parts_with_unknown_mass_are_skipped_not_treated_as_zero()
    {
        // Only part "b" has known mass; "a" (null mass) must be excluded from the sum entirely.
        // b: mass 4 at (2, 0, 0), CoM at origin -> r^2 = 4 -> I = 16
        var parts = new[]
        {
            new CraftAssemblyPart("a_1", "a", new Pose(new Vec3(10, 10, 10), Quat.Identity), null),
            new CraftAssemblyPart("b_2", "b", new Pose(new Vec3(2, 0, 0), Quat.Identity), 4.0),
        };

        var i = MomentOfInertia.Compute(parts, Vec3.Zero);

        Assert.Equal(16.0, i, precision: 9);
    }
}
