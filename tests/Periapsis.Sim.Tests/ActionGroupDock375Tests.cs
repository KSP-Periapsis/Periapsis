// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 375: docking keeps the host's group states and unions the assignments, renaming the target's parts as the dock renames them.</summary>
public class ActionGroupDock375Tests
{
    private const int BodyId = 2;
    private const double Mu = 1e14;
    private static readonly Quat FaceBack = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI);
    private static readonly Vec3 PosA = new(700_000, 0, 0);

    private static CraftAssemblyPart Part(string id, string name, double y, string? parent) =>
        new(id, name, new Pose(new Vec3(0, y, 0), Quat.Identity), 1.0, ParentInstanceId: parent);

    private static RailsVessel Rails(string name, Vec3 pos)
    {
        var vel = new Vec3(0, System.Math.Sqrt(Mu / 700_000.0), 0);
        var el = TwoBody.ElementsFromState(Mu, new StateVector(pos, vel), 0, BodyId);
        return new RailsVessel(BodyId, el, 0, name);
    }

    [Fact]
    public void Dock_keeps_the_host_states_and_unions_the_assignments_by_part()
    {
        var w = new SimWorld(new[] { new BodyRecord(BodyId, 1e14, 1e12, null, 600_000) }, new Dictionary<int, Vec3> { [BodyId] = Vec3.Zero });
        var host = new[] { Part("a.pod", "test.pod", 0, null), Part("a.port", "test.dockingPort", 1, "a.pod") };
        var target = new[] { Part("b.pod", "test.pod", 0, null), Part("b.port", "test.dockingPort", 1, "b.pod") };
        w.AddVessel(Rails("Alpha", PosA), partNames: host.Select(p => p.PartName).ToList(), assemblyParts: host, attitude: Quat.Identity);
        w.AddVessel(Rails("Beta", PosA + new Vec3(0, 0, 2)), partNames: target.Select(p => p.PartName).ToList(), assemblyParts: target, attitude: FaceBack);

        var key = new ActionKey("ModuleCommand", 0, "HibernateToggle");
        w.SetActionAssignments(0, new Dictionary<string, ActionAssignments> { ["a.pod"] = ActionAssignments.Empty.With(key, ActionGroupFlags.Custom01, ActionGroupFlags.None) });
        w.SetActionAssignments(1, new Dictionary<string, ActionAssignments> { ["b.pod"] = ActionAssignments.Empty.With(key, ActionGroupFlags.Abort, ActionGroupFlags.None) });
        w.SetActionGroups(0, ActionGroupStates.AllOff.With(ActionGroupFlags.Custom02, true, 10));
        w.SetActionGroups(1, ActionGroupStates.AllOff.With(ActionGroupFlags.Custom03, true, 20));

        var r = w.TryDock(0, 1, maxDistance: 20, maxRelSpeed: 100);
        Assert.True(r.Success, r.Reason);
        var v = w.Vessels.Single();
        Assert.Equal(ActionGroupFlags.Custom01, v.ActionAssignmentsByPart!["a.pod"].GetOr(key, ActionGroupFlags.None));
        Assert.Equal(ActionGroupFlags.Abort, v.ActionAssignmentsByPart["b.pod"].GetOr(key, ActionGroupFlags.None));
        Assert.True(v.ActionGroups!.IsOn(ActionGroupFlags.Custom02));
        Assert.False(v.ActionGroups.IsOn(ActionGroupFlags.Custom03));
    }
}
