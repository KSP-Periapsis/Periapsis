// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

public class PresentationAdapterTests
{
    const string TestBodies = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    [Fact]
    public void CaptureFrame_has_bodies_and_vessel()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var frame = session.CaptureFrame();

        Assert.True(frame.Bodies.Count >= 1);
        Assert.True(frame.Vessels.Count >= 1);
    }

    [Fact]
    public void Primary_vessel_is_near_camera_origin()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var frame = session.CaptureFrame();
        var primary = frame.Vessels[0];

        Assert.True(primary.CameraLocalPosition.Magnitude < 1e-2f,
            $"expected near-origin vessel, got mag={primary.CameraLocalPosition.Magnitude}");
    }

    [Fact]
    public void Step_advances_universal_time_and_frame_ut()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        Assert.Equal(0, session.UniversalTime, precision: 9);

        session.Step(10.0);
        Assert.Equal(10.0, session.UniversalTime, precision: 6);

        var frame = session.CaptureFrame();
        Assert.Equal(session.UniversalTime, frame.UniversalTime, precision: 9);
        Assert.True(frame.Vessels[0].CameraLocalPosition.Magnitude < 1e-2f);
    }

    [Fact]
    public void Same_world_and_origin_yield_bit_identical_vessel_position()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var origin = SimPresentationAdapter.ResolvePrimaryVesselOrigin(session.World);
        var a = SimPresentationAdapter.Capture(session.World, origin);
        var b = SimPresentationAdapter.Capture(session.World, origin);

        Assert.Equal(a.Vessels[0].CameraLocalPosition.X, b.Vessels[0].CameraLocalPosition.X);
        Assert.Equal(a.Vessels[0].CameraLocalPosition.Y, b.Vessels[0].CameraLocalPosition.Y);
        Assert.Equal(a.Vessels[0].CameraLocalPosition.Z, b.Vessels[0].CameraLocalPosition.Z);

        var worldPos = SimPresentationAdapter.VesselInertialPosition(session.World, session.World.Vessels[0].Vessel);
        var f1 = CameraProjection.ProjectToCameraLocal(worldPos, origin);
        var f2 = CameraProjection.ProjectToCameraLocal(worldPos, origin);
        Assert.Equal(f1.X, f2.X);
        Assert.Equal(f1.Y, f2.Y);
        Assert.Equal(f1.Z, f2.Z);
    }

    [Fact]
    public void Body_radius_metres_populated_for_planet()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var frame = session.CaptureFrame();
        var planet = frame.Bodies.FirstOrDefault(b => b.Id == 2);
        Assert.True(planet.RadiusMetres > 0);
    }

    /// <summary>
    /// End-to-end regression for the "symmetry copy renders upside down" bug
    /// (docs/plans/017c-editor-offset-and-rotate.md): every <see cref="EditorAssemblyDraft"/>
    /// entry is authored via Unity gizmo/ghost transforms (never parsed from a <c>.craft</c>
    /// file — see that type's own doc comment), so its stored <c>AssemblyPose.Rotation</c> is in
    /// the same "no handedness flip" convention throughout. This checks the full write→render
    /// round trip: build a Mirror pair the way <c>PlacementController.CollectUnityOrbitCopies</c>
    /// does, commit it through <c>CraftAssembly.BodyToAssemblyPose</c> (matching
    /// <c>EditorOffsetGizmo</c>/<c>PlacementController</c>'s <c>UnityWorldToAssemblyPose</c>
    /// family), and confirm <c>RenderPartSnapshot.VesselBodyLocalRotation</c> — read directly,
    /// with NO <c>Quat.ToUnityHandedness()</c>, matching <c>EditorPreviewRenderer.Pose()</c> —
    /// reconstructs each part's true Unity-space rotation for both the primary and its sibling.
    /// </summary>
    [Fact]
    public void BuildVesselSnapshot_mirror_pair_render_rotation_matches_unity_rotation_for_both_parts()
    {
        var pivot = Vec3.Zero;
        var cylinder = new Vec3(0, 1, 0); // Unity "up" — the stack/cylinder axis
        var primaryUnityPos = new Vec3(0, 0, 3);
        var primaryUnityRot = Quat.FromAxisAngle(new Vec3(0.3, 1, 0.1).Normalized, 0.8);

        var q180 = Quat.FromAxisAngle(cylinder, System.Math.PI);
        var siblingUnityPos = q180.Rotate(primaryUnityPos - pivot) + pivot;
        var siblingUnityRot = q180 * primaryUnityRot;

        Pose UnityToAssembly(Vec3 pos, Quat rot) =>
            CraftAssembly.BodyToAssemblyPose(new Pose(pos, rot));

        var draft = new EditorAssemblyDraft();
        var root = draft.PlaceRoot("core");
        Assert.True(AttachmentNode.TryParse("node_attach", "1,0,0,1,0,0", out var attach));
        var a = draft.AttachAt(root!, attach, "engine", attach, UnityToAssembly(primaryUnityPos, primaryUnityRot));
        var b = draft.AttachAt(root!, attach, "engine", attach, UnityToAssembly(siblingUnityPos, siblingUnityRot));
        draft.FormGroup(new[] { a, b });

        var snapshot = draft.Snapshot();
        var render = SimPresentationAdapter.BuildVesselSnapshot(0, "test", assemblyParts: snapshot.Parts);
        Assert.NotNull(render.Parts);
        Assert.Equal(3, render.Parts!.Count); // root + primary + sibling

        // render.Parts is in entry order: root, a, b.
        var aRender = render.Parts[1].VesselBodyLocalRotation; // no ToUnityHandedness — matches EditorPreviewRenderer.Pose()
        var bRender = render.Parts[2].VesselBodyLocalRotation;

        Assert.Equal(primaryUnityRot.X, aRender.X, precision: 6);
        Assert.Equal(primaryUnityRot.Y, aRender.Y, precision: 6);
        Assert.Equal(primaryUnityRot.Z, aRender.Z, precision: 6);
        Assert.Equal(primaryUnityRot.W, aRender.W, precision: 6);

        Assert.Equal(siblingUnityRot.X, bRender.X, precision: 6);
        Assert.Equal(siblingUnityRot.Y, bRender.Y, precision: 6);
        Assert.Equal(siblingUnityRot.Z, bRender.Z, precision: 6);
        Assert.Equal(siblingUnityRot.W, bRender.W, precision: 6);
    }
}
