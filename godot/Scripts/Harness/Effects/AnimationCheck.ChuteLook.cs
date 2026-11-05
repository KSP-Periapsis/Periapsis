// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1491: the look of a parachute in the <c>chute</c> scenario with <c>PERIAPSIS_CHUTE_LOOK=1</c>. The phases are forced as in the plain scenario (the sim's own rule cuts a
/// chute that is open on the pad), but slowly and with the air coming from straight above, as in a descent: the semi stage at <see cref="SemiAt"/>, the full stage at
/// <see cref="FullAt"/>. One picture from the side and one from the other horizontal side (the chute's "behind") one and five seconds after each stage, named by
/// <c>PERIAPSIS_CHUTE_TAG</c> (<c>day</c>, <c>night</c>). Each picture records how bright the canopy and the pod are (the mean luminance of a small patch of the saved picture over each
/// one's centre, on screen), so a canopy that ignores the light shows as the same number by day and by night.
/// </summary>
public sealed partial class AnimationCheck
{
    /// <summary>True when <c>PERIAPSIS_CHUTE_LOOK</c> is <c>1</c> (phases forced) or <c>descent</c> (a real descent, see <see cref="ChuteDescent"/>); read once.</summary>
    public static readonly bool ChuteLook = System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_LOOK") is "1" or "descent";

    /// <summary>
    /// <c>PERIAPSIS_CHUTE_LOOK=descent</c>: the craft is put <see cref="DescentHeightMetres"/> over the ground falling at <see cref="DescentSpeed"/> and the chute is deployed by the part action; the
    /// sim's own phases open it, and the pictures are taken relative to the first frame each stage shows.
    /// </summary>
    public static readonly bool ChuteDescent = System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_LOOK") == "descent";

    /// <summary><c>PERIAPSIS_CHUTE_DESCENT=height:speed</c> (metres over the ground, m/s down) sets where the descent starts; default 3000 m at 100 m/s.</summary>
    private static readonly (double Height, double Speed) Descent = ReadDescent();

    private static double DescentHeightMetres => Descent.Height;

    private static double DescentSpeed => Descent.Speed;

    private static (double, double) ReadDescent()
    {
        var fields = System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_DESCENT")?.Split(':');
        if (fields is { Length: 2 }
            && double.TryParse(fields[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h)
            && double.TryParse(fields[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s))
            return (h, s);
        return (3000.0, 100.0);
    }

    /// <summary>How long the look run is, seconds (a real descent needs the time to fall to the full deploy height).</summary>
    public static readonly double ChuteLookSeconds = ChuteDescent ? 80.0 : 15.0;

    private const double SemiAt = 1.0;
    private const double FullAt = 8.0;
    private const double SemiRamp = 0.5;
    private const double FullRamp = 1.0;

    /// <summary>One picture: seconds after the stage began, the stage, the view.</summary>
    private sealed record LookPhoto(double After, string Stage, string View);

    private static readonly LookPhoto[] LookPhotos =
    {
        new(1.0, "semi", "side"), new(1.3, "semi", "behind"),
        new(5.0, "semi", "side"), new(5.3, "semi", "behind"),
        new(1.0, "full", "side"), new(1.3, "full", "behind"),
        new(5.0, "full", "side"), new(5.3, "full", "behind"),
    };

    /// <summary>When each stage was first seen (seconds of the scenario clock), NaN before. The forced run knows them; the descent reads them from the chute's state.</summary>
    private double _semiSeen = double.NaN, _fullSeen = double.NaN;
    private bool _descentPlaced, _descentDeployed;

    private double DueTime(LookPhoto photo)
    {
        var start = photo.Stage == "semi" ? _semiSeen : _fullSeen;
        return double.IsNaN(start) ? double.PositiveInfinity : start + photo.After;
    }

    /// <summary>The look camera: metres from the aim point, and the aim point's height over the chute housing (<c>PERIAPSIS_CHUTE_SHOT=distance:rise:aimUp</c> overrides the first and last).</summary>
    private static readonly (float Distance, float AimUp) LookFraming = ReadFraming();

    private static float LookDistance => LookFraming.Distance;

    private static float LookAimUp => LookFraming.AimUp;

    private static (float, float) ReadFraming()
    {
        var fields = System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_SHOT")?.Split(':');
        if (fields is { Length: 3 }
            && float.TryParse(fields[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
            && float.TryParse(fields[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a))
            return (d, a);
        return (40f, 9f);
    }

    private int _lookNext;
    private readonly List<object> _lookReport = new();
    private string _lookCamera = "side";

    private static string LookTag => System.Environment.GetEnvironmentVariable("PERIAPSIS_CHUTE_TAG") is { Length: > 0 } tag ? tag : "look";

    private void DriveChuteLook(double t)
    {
        if (ChuteDescent)
        {
            DriveDescent(t);
            return;
        }
        ParachutePhase phase;
        double fraction;
        if (t < SemiAt)
            (phase, fraction) = (ParachutePhase.Stowed, 0.0);
        else if (t < SemiAt + SemiRamp)
            (phase, fraction) = (ParachutePhase.SemiDeploying, (t - SemiAt) / SemiRamp);
        else if (t < FullAt)
            (phase, fraction) = (ParachutePhase.SemiDeployed, 1.0);
        else if (t < FullAt + FullRamp)
            (phase, fraction) = (ParachutePhase.Deploying, (t - FullAt) / FullRamp);
        else
            (phase, fraction) = (ParachutePhase.Deployed, 1.0);
        ForceChuteStates(phase, fraction);
        // The air comes from straight above, as in a descent.
        _vessel.AirflowOverride = t >= SemiAt ? _up().Normalized() : null;
        _vessel.AirspeedOverride = 30.0;
    }

    /// <summary>A real descent: placed over the ground at t = 0.3 s, the chute part's own deploy action at 0.6 s; every phase after that is the sim's.</summary>
    private void DriveDescent(double t)
    {
        if (!_descentPlaced && t >= 0.3)
        {
            _descentPlaced = true;
            PlaceDescent();
        }
        if (_descentPlaced && !_descentDeployed && t >= 0.6)
        {
            _descentDeployed = true;
            foreach (var (id, _) in PartsWith(i => _vessel.Chutes[i] is not null))
                Act(DemoFreePlaySession.ActionParachuteDeploy, id);
        }
    }

    private void PlaceDescent()
    {
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            return;
        var theta = body.RotationAngleAt(_session.UniversalTime);
        var here = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = here.Normalized;
        var position = BodyFixedFrame.ToInertial(up * (here.Magnitude + DescentHeightMetres), theta);
        var velocity = BodyFixedFrame.ToInertial(up * -DescentSpeed, theta) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
        _session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, position, velocity, _session.UniversalTime, phys.Mass));
    }

    private int ChuteIndex()
    {
        for (var i = 0; i < _vessel.Chutes.Count; i++)
        {
            if (_vessel.Chutes[i] is not null)
                return i;
        }
        return -1;
    }

    private void SampleChuteLook(IReadOnlyList<RenderPartSnapshot> parts, double t, OrbitCamera camera)
    {
        var chuteIndex = ChuteIndex();
        if (chuteIndex < 0 || chuteIndex >= _vessel.PartNodes.Count)
            return;
        // The stages are the first frames the chute's state shows them (the sim's own in a descent, the forced ones otherwise).
        if (chuteIndex < parts.Count && parts[chuteIndex].Parachute is { } state)
        {
            if (double.IsNaN(_semiSeen) && state.Phase is ParachutePhase.SemiDeploying or ParachutePhase.SemiDeployed or ParachutePhase.Deploying or ParachutePhase.Deployed)
                _semiSeen = t;
            if (double.IsNaN(_fullSeen) && state.Phase is ParachutePhase.Deploying or ParachutePhase.Deployed)
                _fullSeen = t;
        }
        // The camera look is chosen from the next picture due (the "behind" view for the odd ones), a tenth of a second ahead of it.
        if (_lookNext < LookPhotos.Length)
            _lookCamera = LookPhotos[_lookNext].View;
        var up = _up().Normalized();
        var xAxis = _vessel.Root.GlobalBasis * GodotFrames.Direction(SimVec3.UnitX);
        var side = up.Cross(xAxis).Normalized();
        if (side.LengthSquared() < 0.5)
            side = up.Cross(Vector3.Right).Normalized();
        var behind = side.Cross(up).Normalized();
        var direction = _lookCamera == "side" ? side : behind;
        var target = _vessel.PartNodes[chuteIndex].GlobalPosition + up * LookAimUp;
        camera.SetFreeView(target + direction * LookDistance + up * 2.0f, target, up);

        if (_lookNext >= LookPhotos.Length || t < DueTime(LookPhotos[_lookNext]))
            return;
        var photo = LookPhotos[_lookNext++];
        var name = $"chute-{LookTag}-{photo.Stage}-{photo.View}-{photo.After:F0}s.png";
        var path = Path.Combine(_outDir, name);
        _saveShot(path);
        var chute = _vessel.Chutes[chuteIndex]!;
        var canopyCentre = DomeCentre(chute.Canopy);
        // The pod: the first part with no chute and a mesh.
        Vector3? podCentre = null;
        for (var i = 0; i < _vessel.PartNodes.Count; i++)
        {
            if (_vessel.Chutes[i] is null)
            {
                podCentre = CentreOf(_vessel.PartNodes[i]);
                break;
            }
        }
        if (_lookMeshes.Count == 0 && photo.Stage == "full")
        {
            DescribeMeshes(_vessel.PartNodes[chuteIndex], _lookMeshes);
            // Every particle system and multimesh the scene draws right now: a puff that is not the chute's own shows here with its parent.
            foreach (var node in _vessel.Root.GetTree().Root.FindChildren("*", "", true, false))
            {
                if (node is GpuParticles3D { Emitting: true } gp)
                    _lookScene.Add(new { kind = "GpuParticles3D", path = gp.GetPath().ToString() });
                else if (node is MultiMeshInstance3D { Visible: true } mm && mm.Multimesh is { VisibleInstanceCount: not 0 } multi)
                    _lookScene.Add(new { kind = "MultiMesh", path = mm.GetPath().ToString(), instances = multi.VisibleInstanceCount < 0 ? multi.InstanceCount : multi.VisibleInstanceCount });
            }
        }
        var image = Image.LoadFromFile(path);
        var canopyLuma = canopyCentre is { } c ? PatchLuma(image, camera, c) : double.NaN;
        var podLuma = podCentre is { } p ? PatchLuma(image, camera, p) : double.NaN;
        _lookReport.Add(new { name, t = Math.Round(t, 2), canopyLuma = Finite(canopyLuma), podLuma = Finite(podLuma), canopyOverPod = Finite(canopyLuma / Math.Max(podLuma, 1e-6)) });
    }

    private readonly List<object> _lookMeshes = new();
    private readonly List<object> _lookScene = new();

    /// <summary>Every drawable under a node: path, visibility, world size, and how its surfaces blend and are shaded (what a floating half-disc would be).</summary>
    private static void DescribeMeshes(Node root, List<object> into)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Mesh is { } m)
            {
                var surfaces = new List<string>();
                for (var s = 0; s < m.GetSurfaceCount(); s++)
                {
                    var material = mesh.GetActiveMaterial(s);
                    surfaces.Add(material switch
                    {
                        BaseMaterial3D b => $"{b.GetType().Name} shading={b.ShadingMode} transparency={b.Transparency} blend={b.BlendMode} emission={b.EmissionEnabled}",
                        ShaderMaterial sm => $"ShaderMaterial {sm.Shader?.ResourcePath}",
                        null => "none",
                        _ => material.GetType().Name,
                    });
                }
                var size = m.GetAabb().Size * mesh.GlobalTransform.Basis.Scale;
                into.Add(new { path = mesh.GetPath().ToString(), visible = mesh.IsVisibleInTree(), size = new[] { Math.Round(size.X, 2), Math.Round(size.Y, 2), Math.Round(size.Z, 2) }, surfaces });
            }
            else if (child is GpuParticles3D or CpuParticles3D)
                into.Add(new { path = child.GetPath().ToString(), particles = true });
            DescribeMeshes(child, into);
        }
    }

    /// <summary>The middle of the canopy's dome in the world: the mean of the first surface's vertices of every mesh under it (the shroud lines are other surfaces, so they do not drag the point into the sky).</summary>
    private static Vector3? DomeCentre(Node3D canopy)
    {
        var sum = Vector3.Zero;
        var count = 0;
        void Walk(Node n)
        {
            if (n is MeshInstance3D { Visible: true } mesh && mesh.Mesh is { } m && m.GetSurfaceCount() > 0
                && m.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array() is { Length: > 0 } vertices)
            {
                var transform = mesh.GlobalTransform;
                foreach (var v in vertices)
                {
                    sum += transform * v;
                    count++;
                }
            }
            foreach (var child in n.GetChildren())
                Walk(child);
        }
        Walk(canopy);
        return count == 0 ? null : sum / count;
    }

    private static Vector3? CentreOf(Node3D root)
    {
        var sum = Vector3.Zero;
        var count = 0;
        void Walk(Node n)
        {
            if (n is MeshInstance3D { Visible: true } mesh && mesh.Mesh is { } m)
            {
                sum += mesh.GlobalTransform * m.GetAabb().GetCenter();
                count++;
            }
            foreach (var child in n.GetChildren())
                Walk(child);
        }
        Walk(root);
        return count == 0 ? null : sum / count;
    }

    /// <summary>The mean luminance (0 to 1) of an 11 by 11 patch of the picture over a world point; NaN when the point is off the picture or behind the camera.</summary>
    private static double PatchLuma(Image image, Camera3D camera, Vector3 world)
    {
        if (camera.IsPositionBehind(world))
            return double.NaN;
        var screen = camera.UnprojectPosition(world);
        var size = camera.GetViewport().GetVisibleRect().Size;
        var sx = image.GetWidth() / size.X;
        var sy = image.GetHeight() / size.Y;
        var cx = (int)(screen.X * sx);
        var cy = (int)(screen.Y * sy);
        double sum = 0;
        var n = 0;
        for (var y = cy - 5; y <= cy + 5; y++)
        {
            for (var x = cx - 5; x <= cx + 5; x++)
            {
                if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight())
                    continue;
                var px = image.GetPixel(x, y);
                sum += 0.2126 * px.R + 0.7152 * px.G + 0.0722 * px.B;
                n++;
            }
        }
        return n == 0 ? double.NaN : sum / n;
    }

    private object ReportChuteLook()
    {
        var photosOk = _lookReport.Count == LookPhotos.Length;
        Failed |= !photosOk;
        return new
        {
            mode = "look (PERIAPSIS_CHUTE_LOOK=1): phases forced slowly with the air from above, pictures one and five seconds after each stage",
            tag = LookTag,
            descent = ChuteDescent,
            semiSeenAt = Finite(_semiSeen),
            fullSeenAt = Finite(_fullSeen),
            photos = _lookReport,
            chutePartMeshes = _lookMeshes,
            particleSystemsAtFullStage = _lookScene,
            photosTaken = _lookReport.Count,
            photosWanted = LookPhotos.Length,
            within = photosOk,
        };
    }
}
