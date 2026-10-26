// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-plane</c> scenario (plan 299): the stock <c>Aeris 4A</c> opened in the spaceplane hangar. A plane loaded from a file must stand level, nose and tail at one height
/// (the file's own numbers are level: nose +Z, up +Y), and the gear must stay drawn and inside the view after the plane is turned (the Rotate tool's drag, through the same draft operation) and
/// after the camera is orbited. Arguments as for <c>editor</c> (no <c>-compare</c>). Writes <c>harness-editor-plane.json</c>, <c>editor-plane-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The plane-in-the-hangar scenario (plan 299, <c>EditorCheck.Plane.cs</c>).</summary>
    public const string PlaneScenario = "editor-plane";

    private bool _planeMode;
    private string _installPath = "";

    private void AddPlaneScript()
    {
        OpenAndWait(CraftFacility.Sph);
        Do(() =>
        {
            var path = Path.Combine(_installPath, "Ships", "SPH", "Aeris 4A.craft");
            Check(Editor.LoadFile(path), "the Aeris 4A must load into the hangar");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Measure("load");
            var load = (Dictionary<string, object?>)_report["load"]!;
            Check(Math.Abs((double)load["pitchDegrees"]!) < 1.0, $"the loaded plane must stand level, its fuselage is pitched {load["pitchDegrees"]} degrees");
            Shot("editor-plane-load.png");
        });
        // The markers in the hangar (the rotated root): where the shared centres of the loaded plane project.
        Do(() => Editor.ShowCentres(true));
        Add(() => _stepSeconds > 0.3);
        Do(() => CheckCentres("plane"));
        // Plan 654: the marker is the launch mass centre of the file as the flight would spawn it (the same rule, full tanks), and a fuel edit moves it.
        Do(() =>
        {
            var path = Path.Combine(_installPath, "Ships", "SPH", "Aeris 4A.craft");
            var assembly = CraftAssembly.Build(CraftDocument.Parse(File.ReadAllText(path)), Editor.PartCatalogue, Editor.Densities);
            var shown = Editor.Centres!.Value.CentreOfMass;
            // The hangar turns the loaded plane about the root (the spawn frame differs from the editor's by that rotation): compare the distance from the root, which a rotation keeps.
            var rootAt = Editor.Draft.Entries[0].AssemblyPose.Position;
            var distanceOff = Math.Abs((assembly.CentreOfMass - assembly.Parts[0].LocalPose.Position).Magnitude - (shown - rootAt).Magnitude);
            _report["plane654"] = new { Spawn = assembly.CentreOfMass.ToString(), Shown = shown.ToString(), DistanceFromRootOff = distanceOff };
            Check(distanceOff < 0.05, $"the CoM marker must be as far from the root as the spawned craft's centre of mass, {distanceOff:F3} m off");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 11;
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot("editor-plane654-full-tanks.png"));
        Do(() =>
        {
            var shown = Editor.Centres!.Value.CentreOfMass;
            var dry = Editor.Draft;
            foreach (var entry in dry.Entries.ToList())
            {
                if (Editor.Models.Definition(entry.PartName) is not { } def)
                    continue;
                var settings = entry.LaunchSettings ?? default;
                foreach (var spec in CraftResourceBuilder.ParseResourceNodes(def.SourceNode))
                    settings = settings.WithResourceFill(spec.Name, 0);
                dry.SetLaunchSettings(entry.EntryId, settings);
            }
            Editor.RefreshCentres();
            var empty = Editor.Centres!.Value.CentreOfMass;
            _report["plane654Empty"] = new { Empty = empty.ToString(), Moved = (empty - shown).Magnitude };
            Check((empty - shown).Magnitude > 0.02, "emptying the tanks must move the CoM marker");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot("editor-plane-empty-tanks.png"));
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", "SPH", "Aeris 4A.craft")), "the Aeris 4A must reload after the fuel edit"));
        Add(() => _stepSeconds > 0.3);

        // The plane turned by the Rotate tool's own operation: 20 degrees about each of the root's axes in turn, the way a ring drag stores it.
        Do(() =>
        {
            var root = Editor.Draft.Entries[0];
            Check(Editor.Draft.TryApplyLocalDelta(root.EntryId, new Pose(Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitZ, 20.0 * Math.PI / 180.0)), clampTranslation: false), "the roll must apply");
            Editor.Scene.RefreshPoses(Editor.Draft);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Measure("rolled");
            Shot("editor-plane-rolled.png");
        });
        Do(() =>
        {
            var root = Editor.Draft.Entries[0];
            Check(Editor.Draft.TryApplyLocalDelta(root.EntryId, new Pose(Vec3.Zero, Quat.FromAxisAngle(Vec3.UnitX, 20.0 * Math.PI / 180.0)), clampTranslation: false), "the pitch must apply");
            Editor.Scene.RefreshPoses(Editor.Draft);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Measure("pitched");
            Shot("editor-plane-pitched.png");
        });

        // The camera orbited.
        Do(() =>
        {
            Editor.Scene.Camera.YawDegrees += 70;
        });
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Measure("orbited");
            Shot("editor-plane-orbited.png");
        });
    }

    /// <summary>The craft's pitch and the gear's drawn bounds, in the Godot world, into the report under <paramref name="label"/>.</summary>
    private void Measure(string label)
    {
        var draft = Editor.Draft;
        var frames = Editor.Scene.Frames;
        var entries = draft.Entries;
        // The fuselage: the root pod (the nose) down its chain of bottom stack nodes to the aftmost part.
        var nose = entries[0];
        var tail = entries[0];
        while (true)
        {
            var tailId = tail.EntryId;
            var next = entries.Where(e => e.ParentEntryId == tailId && e.ParentNodeKey == "node_stack_bottom").Cast<EditorAssemblyDraftEntry?>().FirstOrDefault();
            if (next is null)
                break;
            tail = next.Value;
        }
        var n = frames.ToGodot(nose.AssemblyPose.Position);
        var t = frames.ToGodot(tail.AssemblyPose.Position);
        var horizontal = Math.Sqrt((n.X - t.X) * (n.X - t.X) + (n.Z - t.Z) * (n.Z - t.Z));
        var pitch = Math.Atan2(n.Y - t.Y, horizontal) * 180.0 / Math.PI;
        var camera = Editor.Scene.Camera;
        var gears = new List<Dictionary<string, object?>>();
        for (var i = 0; i < entries.Count; i++)
        {
            if (!entries[i].PartName.Contains("Gear", StringComparison.OrdinalIgnoreCase))
                continue;
            var meshes = Editor.Scene.MeshesOf(i).ToList();
            var visible = meshes.Count(m => m.IsVisibleInTree());
            Aabb? box = null;
            foreach (var m in meshes)
            {
                var b = m.GlobalTransform * m.Mesh.GetAabb();
                box = box is { } a ? a.Merge(b) : b;
            }
            var centre = box is { } bb ? bb.GetCenter() : Vector3.Zero;
            gears.Add(new Dictionary<string, object?>
            {
                ["part"] = entries[i].PartName,
                ["meshes"] = meshes.Count,
                ["visibleMeshes"] = visible,
                ["min"] = box is { } m1 ? $"{m1.Position.X:F2},{m1.Position.Y:F2},{m1.Position.Z:F2}" : null,
                ["max"] = box is { } m2 ? $"{m2.End.X:F2},{m2.End.Y:F2},{m2.End.Z:F2}" : null,
                ["inFrustum"] = box is not null && !camera.IsPositionBehind(centre) && camera.GetViewport().GetVisibleRect().HasPoint(camera.UnprojectPosition(centre)),
            });
        }
        Check(gears.Count == 3 && gears.All(g => (int)g["visibleMeshes"]! == (int)g["meshes"]! && (int)g["meshes"]! > 0 && (bool)g["inFrustum"]!),
            $"{label}: all three gear parts must be drawn and inside the view");
        _report[label] = new Dictionary<string, object?>
        {
            ["noseWorldY"] = Math.Round(n.Y, 3),
            ["tailWorldY"] = Math.Round(t.Y, 3),
            ["pitchDegrees"] = Math.Round(pitch, 2),
            ["nosePart"] = nose.PartName,
            ["tailPart"] = tail.PartName,
            ["gear"] = gears,
        };
    }
}
