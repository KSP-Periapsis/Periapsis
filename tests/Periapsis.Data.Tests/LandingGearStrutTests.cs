// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Numerics;
using Periapsis.Data.Model;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 840: which axis the LY-10's strut slides along when its spring compresses.</summary>
[Trait("Tier", "Install")]
public sealed class LandingGearStrutTests
{
    private static ObjectNode? Find(ObjectNode node, string name, List<ObjectNode> chain)
    {
        chain.Add(node);
        if (node.Name == name)
            return node;
        foreach (var child in node.Children)
        {
            if (Find(child, name, chain) is { } found)
                return found;
        }
        chain.RemoveAt(chain.Count - 1);
        return null;
    }

    private static Vector3 Up(IEnumerable<ObjectNode> chain)
    {
        var q = Quaternion.Identity;
        foreach (var n in chain)
            q = q * new Quaternion(n.Rotation[0], n.Rotation[1], n.Rotation[2], n.Rotation[3]);
        return Vector3.Transform(Vector3.UnitY, q);
    }

    [InstallFact]
    public void Ly10StrutOwnAxisIsTheModelVertical_NotItsParentsY()
    {
        var path = Path.Combine(KspCorpus.InstallRootRequired, "GameData", "Squad", "Parts", "Wheel", "LandingGear", "GearSmall.mu");
        var model = InstallCache.MuExtract(path);
        var chain = new List<ObjectNode>();
        Assert.NotNull(Find(model.RootObject!, "SuspensionPivot", chain));
        // The strut's own +Y (the damper axis) through the whole chain is the model's vertical; the parent's +Y (what a slide along "local Y of the parent" would use) is the horizontal.
        Assert.True(Math.Abs(Up(chain).Y) > 0.99, $"strut own axis {Up(chain)}");
        Assert.True(Math.Abs(Up(chain.Take(chain.Count - 1)).Y) < 0.1, $"parent axis {Up(chain.Take(chain.Count - 1))}");
    }
}
