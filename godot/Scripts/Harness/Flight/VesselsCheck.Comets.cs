// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 799: the <c>comets</c> scenario (<c>-site orbit</c>, Kerbal X). A class G comet of the intermediate type is put 30,000 km from the craft on a star orbit that follows the craft; its coma and two
/// tails are drawn (sizes from <see cref="CometVfx"/>, the tails pointing away from the star within a degree); the station lists it as an unknown object, tracking it names it a comet and gives its
/// type; the world's save text carries its <c>COMET</c> node and reads back as the same comet. One screenshot, of the comet in the sky with its tails, at the quality the run was started at
/// (the camera is turned to look across the sun's direction and the comet put in its view).
/// </summary>
public sealed partial class VesselsCheck
{
    public const string CometsScenario = "comets";

    private const double CometOffsetMetres = 3.0e7;

    private IEnumerator<int> CometsScript()
    {
        yield return 30;
        var world = Session.World;
        var home = world.Bodies.First(b => b.Id == Session.PadBodyId);
        var homeSma = home.Ephemeris!.Value.Elements.SemiMajorAxis;
        var starId = home.ParentId!.Value;
        var star = world.Bodies.First(b => b.Id == starId);

        // The craft is turned a quarter of an orbit about the body's axis so that it is in sunlight when the picture is taken (as the asteroids scenario does).
        Session.TryPrimaryPhys(out var start, out _);
        Session.SetPrimaryPhysics(start with { Position = new Vec3(-start.Position.Y, start.Position.X, start.Position.Z), Velocity = new Vec3(-start.Velocity.Y, start.Velocity.X, start.Velocity.Z) });
        yield return 4;

        // The camera yaw that looks across the sun's direction (so the tails lie across the picture), found by turning the camera and reading where it looks.
        var camera = _boot.FlightCamera!;
        camera.Distance = CometShotDistance;
        camera.PitchDegrees = CometShotPitch;
        var homeNow = TwoBody.StateFromElements(star.Mu, home.Ephemeris!.Value.Elements, world.UniversalTime);
        var sunward = homeNow.Position.Normalized;
        var bestYaw = 0.0;
        var bestDot = 2.0;
        for (var yaw = 0; yaw < 360; yaw += 30)
        {
            camera.YawDegrees = yaw;
            yield return 2;
            var dot = Math.Abs(Vec3.Dot(SimDirection(-camera.GlobalBasis.Z), sunward));
            if (dot < bestDot)
            {
                bestDot = dot;
                bestYaw = yaw;
            }
        }
        camera.YawDegrees = bestYaw;
        yield return 4;

        // The comet follows the craft: its star-frame state is the home body's, plus the craft's, plus an offset that puts it behind the craft, a little above the middle of the picture.
        Session.TryPrimaryPhys(out var phys, out var body);
        var ut = world.UniversalTime;
        var homeState = TwoBody.StateFromElements(star.Mu, home.Ephemeris!.Value.Elements, ut);
        var toward = (SimDirection(-camera.GlobalBasis.Z) * 0.92 + SimDirection(camera.GlobalBasis.Y) * 0.25).Normalized;
        var cometState = new StateVector(homeState.Position + phys.Position + toward * CometOffsetMetres, homeState.Velocity + phys.Velocity);
        var elements = TwoBody.ElementsFromState(star.Mu, cometState, epoch: ut, bodyRefId: starId);
        var comet = CometGenerator.GenerateAt(20261031, 7001, ut, elements, "intermediate", 6);
        var index = Session.AddSpaceObject(comet);
        yield return 8;

        var shape = CometVfx.Shape(comet.Comet!.Value, cometState.Position.Magnitude, homeSma);
        var coma = _boot.Comets?.ComaFor(index);
        var dust = _boot.Comets?.DustTailFor(index);
        var away = GodotFrames.Direction(cometState.Position.Normalized);
        var tailAxis = dust is null ? Vector3.Zero : dust.GlobalTransform.Basis.Y.Normalized();
        var tailError = dust is null ? double.NaN : Mathf.RadToDeg(away.AngleTo(tailAxis));
        var comaScale = coma is null ? double.NaN : coma.GlobalTransform.Basis.Y.Length();
        Step("drawn", new Dictionary<string, object?>
        {
            ["comets"] = _boot.Comets?.Count,
            ["comaRadiusMetres"] = Round(shape.ComaRadius, 0),
            ["tailLengthMetres"] = Round(shape.TailLength, 0),
            ["drawnComaRadiusMetres"] = Round(comaScale, 0),
            ["tailDirectionErrorDegrees"] = Round(tailError, 3),
            ["starDistanceOverHome"] = Round(cometState.Position.Magnitude / homeSma, 4),
            ["effectStartOverHome"] = Round(CometVfx.StartDistanceRatio(comet.Comet.Value), 4),
            ["nucleusRadiusMetres"] = comet.RadiusMetres,
            ["massTonnes"] = Round(comet.MassTonnes, 1),
        }, _boot.Comets?.Count >= 1 && coma is not null && dust is not null && tailError < DirectionToleranceDegrees
            && !shape.IsNone && Math.Abs(comaScale - shape.ComaRadius) / shape.ComaRadius < 0.01);

        // The picture: the craft in front, the comet and its tails behind it.
        yield return 8;
        Shot("comets-tail.png");

        // Plan 1092: the same place, but on an orbit about the home body (a comet captured into its sphere of influence): the tail still points away from the star.
        var capturedLocal = new StateVector(phys.Position + toward * CometOffsetMetres, phys.Velocity);
        var capturedElements = TwoBody.ElementsFromState(home.Mu, capturedLocal, epoch: ut, bodyRefId: home.Id);
        var captured = CometGenerator.GenerateAt(20261031, 7002, ut, capturedElements, "intermediate", 6);
        var capturedIndex = Session.AddSpaceObject(captured);
        yield return 8;
        var capturedDust = _boot.Comets?.DustTailFor(capturedIndex);
        var capturedAway = GodotFrames.Direction((homeState.Position + capturedLocal.Position).Normalized);
        var capturedError = capturedDust is null ? double.NaN : Mathf.RadToDeg(capturedAway.AngleTo(capturedDust.GlobalTransform.Basis.Y.Normalized()));
        var wrongError = capturedDust is null ? double.NaN : Mathf.RadToDeg(GodotFrames.Direction(capturedLocal.Position.Normalized).AngleTo(capturedDust.GlobalTransform.Basis.Y.Normalized()));
        Step("captured", new Dictionary<string, object?>
        {
            ["tailDirectionErrorDegrees"] = Round(capturedError, 3),
            ["errorIfAwayFromTheBodyDegrees"] = Round(wrongError, 3),
        }, capturedDust is not null && capturedError < DirectionToleranceDegrees);

        // The station: an unknown object until tracked, then a comet with its type.
        var rows = TrackingStationModel.Rows(Session.VesselList());
        var row = rows.FirstOrDefault(r => r.Index == index);
        var untrackedName = row is null ? null : TrackingStationModel.DisplayName(row);
        var error = Session.SetSpaceObjectTracked(index, true);
        yield return 3;
        row = TrackingStationModel.Rows(Session.VesselList()).FirstOrDefault(r => r.Index == index);
        var info = row is null ? null : TrackingStationModel.InfoRows(row, Session.TrackingInfoFor(index)!);
        Step("tracked", new Dictionary<string, object?>
        {
            ["untrackedName"] = untrackedName,
            ["error"] = error,
            ["typeText"] = row is null ? null : TrackingStationModel.TypeText(row),
            ["subtitle"] = row is null ? null : TrackingStationModel.SubtitleText(row),
            ["info"] = info?.Select(l => l.Caption + "=" + l.Value).ToArray(),
        }, untrackedName == "Unknown Object" && error is null && row is not null && TrackingStationModel.TypeText(row) == "comet"
            && TrackingStationModel.DisplayName(row) == comet.Name && info!.Any(l => l.Caption == "Orbit type" && l.Value == "intermediate"));

        // The save: the comet's node, whole, and it reads back as a comet.
        var text = world.ToFlightSaveText();
        var back = FlightSave.FindVessels(text).Where(v => v.Kind == VesselKind.SpaceObject && v.SpaceObjectNode is not null).ToList();
        var restored = back.Select(b => AsteroidState.TryFromNode(b.SpaceObjectNode!, out var s) ? s : null).FirstOrDefault(s => s is { IsComet: true });
        Step("save", new Dictionary<string, object?>
        {
            ["spaceObjects"] = back.Count,
            ["restoredType"] = restored?.Comet?.Type,
            ["restoredClass"] = restored?.Comet?.ClassLetter.ToString(),
        }, restored is not null && restored.Comet == comet.Comet && restored.Name == comet.Name);

        // Plan 1535: geysers and near dust. The first comet is 30,000 km away (no plume, no dust: the effects show within 150 km and ten radii); a second is put 600 m off, inside both.
        var farGeysers = _boot.Comets?.GeyserCountDrawn(index);
        var farDust = _boot.Comets?.DustCountDrawn(index);
        Session.TryPrimaryPhys(out var phys2, out _);
        var ut2 = world.UniversalTime;
        var homeState2 = TwoBody.StateFromElements(star.Mu, home.Ephemeris!.Value.Elements, ut2);
        var nearState = new StateVector(homeState2.Position + phys2.Position + toward * CometNearMetres, homeState2.Velocity + phys2.Velocity);
        var nearElements = TwoBody.ElementsFromState(star.Mu, nearState, epoch: ut2, bodyRefId: starId);
        var near = CometGenerator.GenerateAt(20261031, 7003, ut2, nearElements, "intermediate", 6);
        var nearIndex = Session.AddSpaceObject(near);
        yield return 8;
        var nearComet = near.Comet!.Value;
        var geysers = _boot.Comets?.GeyserCountDrawn(nearIndex);
        var motes = _boot.Comets?.DustCountDrawn(nearIndex);
        var starRatio = nearState.Position.Magnitude / homeSma;
        Step("detail", new Dictionary<string, object?>
        {
            ["farGeysersDrawn"] = farGeysers,
            ["farDustDrawn"] = farDust,
            ["nearDistanceMetres"] = CometNearMetres,
            ["geysersDrawn"] = geysers,
            ["geysersExpected"] = CometDetail.GeyserCount(nearComet),
            ["dustDrawn"] = motes,
            ["dustExpected"] = CometDetail.DustCount(nearComet),
            ["geyserSizeMetres"] = Round(CometDetail.GeyserSize(nearComet), 3),
            ["geyserScale"] = Round(CometDetail.GeyserScale(nearComet, nearState.Position.Magnitude, homeSma), 4),
            ["dustScale"] = Round(CometDetail.NearDustScale(nearComet, nearState.Position.Magnitude, homeSma), 4),
            ["dustVisibility"] = Round(CometDetail.NearDustVisibility(nearComet, CometNearMetres), 4),
            ["starDistanceOverHome"] = Round(starRatio, 4),
        }, farGeysers == 0 && farDust == 0 && geysers == CometDetail.GeyserCount(nearComet) && motes == CometDetail.DustCount(nearComet) && geysers > 0 && motes > 0);
    }

    private const double CometNearMetres = 600.0;

    /// <summary>The camera's pitch and distance for the screenshot; the yaw is found in the run.</summary>
    private const double CometShotPitch = 12.0;
    private const double CometShotDistance = 120.0;

    /// <summary>A Godot-world direction as the sim's (the inverse of <see cref="GodotFrames.Direction(Vec3)"/>).</summary>
    private static Vec3 SimDirection(Vector3 g) => new(g.X, -g.Z, g.Y);
}
