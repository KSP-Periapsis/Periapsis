// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-attach</c> scenario (plan 490). (1) A NERV held upside down over a tank's top node mates by its own top node (the one that now faces down) and snaps; upright it mates by its bottom node.
/// (2) A size-0 probe core held over the 10 m inflatable heat shield's node (two size classes apart) is legal and snaps, and the shield is not put in a stage. (3) The catalogue pictures of the
/// radial parachutes, an RCS block and a radial decoupler show the side that faces away from the hull. Arguments as for <c>editor</c>. Writes <c>harness-editor-attach.json</c>, <c>editor-attach-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The attach scenario (plan 490, <c>EditorCheck.Attach.cs</c>).</summary>
    public const string AttachScenario = "editor-attach";

    private bool _attachMode;

    private void AddAttachScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => Editor.SetUiVisible(false));

        // 1. A NERV upside down over a tank's top node.
        Do(() =>
        {
            PickFromCatalogue("fuelTank");
            Check(Editor.Draft.Entries.Count == 1, "the tank goes on as the root");
        });
        Do(() => PickFromCatalogue("nuclearEngine"));
        Do(() => Aim(NodeWorld(0, "node_stack_top") - Editor.Placement.FreeRotation.Rotate(NodeLocal(Editor.PartCatalogue, "nuclearEngine", "node_stack_bottom")), Front));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _log.Add("upright over the tank: " + text);
            Check(text.StartsWith("candidate=0/node_stack_top<-node_stack_bottom"), "an upright engine mates by its bottom node: " + text);
        });
        Do(() => Editor.Placement.Rotate(EditorRotationStep.XPositive, flip: true));
        Do(() =>
        {
            var turned = Editor.Placement.FreeRotation.Rotate(Vec3.UnitY);
            Check(turned.Y < -0.99, "a half turn about X must turn the engine upside down: " + turned.Y);
            Aim(NodeWorld(0, "node_stack_top") - Editor.Placement.FreeRotation.Rotate(NodeLocal(Editor.PartCatalogue, "nuclearEngine", "node_stack_top")), Front);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _report["flippedHover"] = text;
            Check(text.StartsWith("candidate=0/node_stack_top<-node_stack_top"), "an engine held upside down must mate by its top node and snap: " + text);
            Shot("editor-attach-1-flipped-hover.png");
        });
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2, "the flipped engine must be placed: " + Editor.Draft.Entries.Count);
            if (Editor.Draft.Entries.Count == 2)
            {
                var engine = Entry(1);
                Check(engine.ParentEntryId == Entry(0).EntryId && engine.ChildNodeKey == "node_stack_top" && engine.ParentNodeKey == "node_stack_top", $"the engine must hang on the tank's top node by its own top node: {engine.ParentNodeKey}/{engine.ChildNodeKey}");
                var topNode = Entry(1).AssemblyPose.TransformPoint(NodeLocal(Editor.PartCatalogue, "nuclearEngine", "node_stack_top"));
                Check((topNode - NodeWorld(0, "node_stack_top")).Magnitude < 0.01, "the engine's top node must sit on the tank's top node");
                var up = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY);
                Check(up.Y < -0.99, "the placed engine must stay upside down: " + up.Y);
            }
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-attach-2-flipped-placed.png"));

        // 2. The 10 m heat shield, with a size-0 probe core over it.
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.Clear();
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
        });
        Wait(0.4);
        Do(() =>
        {
            PickFromCatalogue("InflatableHeatShield");
            Check(Editor.Draft.Entries.Count == 1, "the heat shield goes on as the root");
        });
        Do(() => PickFromCatalogue("probeCoreOcto_v2"));
        Do(() => Aim(NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "probeCoreOcto_v2", "node_stack_bottom"), Front));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _report["shieldHover"] = text;
            Check(text.StartsWith($"candidate={Entry(0).EntryId}/node_stack_bottom<-node_stack_bottom"), "a size-0 probe core must snap to the size-2 heat shield node: " + text);
            Shot("editor-attach-3-shield-hover.png");
        });
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2, "the probe core must be placed on the shield: " + Editor.Draft.Entries.Count);
            Check(Entry(0).Stage is null, "the heat shield must not be in a stage: " + Entry(0).Stage);
            _report["shieldStage"] = Entry(0).Stage?.ToString() ?? "none";
            _report["stages"] = Editor.Draft.GetStages().Count(r => r.Members.Count > 0);
            Editor.FrameDraft();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-attach-4-shield-placed.png"));

        // 3. The catalogue pictures of radial parts show their outer side.
        var radial = new[] { "parachuteRadial", "radialDrogue", "RCSBlock_v2", "radialDecoupler" };
        Do(() => Editor.Previews.Request(radial));
        Add(() => radial.All(n => Editor.Previews.Get(n) is not null) || (_stepSeconds > 30 && FailOnce("radial previews not ready")));
        Do(() =>
        {
            var toCamera = new Godot.Vector3(0.8f, 0f, 1.0f).Normalized();
            foreach (var name in radial)
            {
                var definition = Editor.Models.Definition(name)!;
                var holder = Editor.Models.Instance(name, false);
                var bounds = EditorPartModels.MeshBoundsLocal(holder);
                var outward = bounds is { } b ? PartPreviewRules.OutwardDirection(definition, b.Centre, b.Size) : null;
                if (outward is not { } o)
                {
                    _log.Add($"{name}: no outer side (plate, strut or no surface node)");
                    holder.QueueFree();
                    continue;
                }
                var pose = PartPreviewRenderer.TurnedToFaceCamera(PartPreviewRenderer.HolderTransform(definition), definition, holder);
                var stageOutward = pose.Basis * GodotFrames.ModelBasis * new Godot.Vector3((float)o.X, (float)o.Y, (float)o.Z);
                var flat = new Godot.Vector3(stageOutward.X, 0f, stageOutward.Z);
                var facing = flat.Length() < 0.01f ? 1f : flat.Normalized().Dot(toCamera);
                _report["facing-" + name] = Math.Round(facing, 3);
                _log.Add($"{name}: outer side {o.X:F2},{o.Y:F2},{o.Z:F2}; facing the camera {facing:F3}");
                // Plan 530: a three-quarter view, 0.7 rad short of square on (cos 0.765), not face-on.
                Check(Math.Abs(stageOutward.Y) > 0.9f || (facing > 0.3f && facing < 0.85f), $"{name}: its outer side must face the camera at a slant, not square on ({facing:F3})");
                holder.QueueFree();
                var image = Editor.Previews.Get(name)?.GetImage();
                if (image is null)
                    continue;
                image.Resize(image.GetWidth() * 3, image.GetHeight() * 3, Image.Interpolation.Lanczos);
                image.SavePng(Path.Combine(_outDir, "editor-attach-preview-" + name + ".png"));
            }
        });

        // 4. Plan 530: wheels and a spread of other parts, drawn in the three-quarter view, as a contact sheet and with the share of the tile each silhouette fills.
        var sheetNames = new[] { "roverWheel1", "roverWheel2", "roverWheel3", "wheelMed", "GearSmall", "parachuteRadial", "radialDrogue", "RCSBlock_v2", "radialDecoupler", "fuelTank", "liquidEngine", "Decoupler_1", "Decoupler_2", "Separator_1", "radialDecoupler2", "HeatShield1", "HeatShield2", "dockingPort2", "dockingPortLarge", "solarPanels1", "solarPanels2", "solarPanels3", "solarPanels4", "solarPanels5", "navLight1", "telescopicLadder", "parachuteSingle", "MiniDrill", "RadialDrill", "ladder1", "telescopicLadderBay", "spotLight1" };
        Do(() => Editor.Previews.Request(sheetNames));
        Add(() => sheetNames.All(n => Editor.Models.Definition(n) is null || Editor.Previews.Get(n) is not null) || (_stepSeconds > 40 && FailOnce("sheet previews not ready")));
        Do(() =>
        {
            const int tile = PartPreviewRenderer.Size;
            var sheet = Image.CreateEmpty(tile * 6, tile * 6, false, Image.Format.Rgba8);
            sheet.Fill(new Color(0.18f, 0.2f, 0.24f));
            var index = 0;
            foreach (var name in sheetNames)
            {
                var image = Editor.Previews.Get(name)?.GetImage();
                if (image is null)
                {
                    _log.Add($"{name}: no picture (not in this install)");
                    continue;
                }
                image.Convert(Image.Format.Rgba8);
                int x0 = tile, y0 = tile, x1 = -1, y1 = -1;
                for (var y = 0; y < image.GetHeight(); y++)
                    for (var x = 0; x < image.GetWidth(); x++)
                        if (image.GetPixel(x, y).A > 0.1f)
                        {
                            x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                            y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                        }
                var fill = x1 < 0 ? 0.0 : Math.Max(x1 - x0 + 1, y1 - y0 + 1) / (double)tile;
                _report["fill-" + name] = Math.Round(fill, 3);
                _log.Add($"{name}: silhouette spans {fill:P0} of the tile");
                Check(fill > 0.5, $"{name}: silhouette fills only {fill:P0} of its tile");
                sheet.BlitRect(image, new Rect2I(0, 0, image.GetWidth(), image.GetHeight()), new Vector2I(index % 6 * tile, index / 6 * tile));
                index++;
            }
            sheet.SavePng(Path.Combine(_outDir, "editor-attach-contact-sheet.png"));
        });

        // 5. Plan 1430: a radial part aimed at an open lattice girder attaches to it (box pick); at a tank it attaches to the tank (mesh pick).
        foreach (var rootPart in new[] { "trussPiece1x", "strutOcto", "strutCube", "fuelTank", "structuralMiniNode", "Size1p5_Strut_Decoupler" })
        {
            var rootName = rootPart;
            Do(() =>
            {
                Editor.Placement.Cancel();
                Editor.Clear();
                Editor.Scene.Camera.ClearFreeView();
                Editor.FrameDraft();
            });
            Wait(0.4);
            Do(() =>
            {
                PickFromCatalogue(rootName);
                Check(Editor.Draft.Entries.Count == 1, rootName + " goes on as the root");
            });
            Do(() => PickFromCatalogue("RCSBlock_v2"));
            Do(() => Aim(Entry(0).AssemblyPose.TransformPoint(Vec3.Zero), Front));
            Add(() => _stepSeconds > 0.4);
            Do(() => ClickAim());
            Add(() => _stepSeconds > 0.4);
            Do(() =>
            {
                var placed = Editor.Draft.Entries.Count == 2;
                Check(placed, rootName + ": the radial part must be placed: " + Editor.Draft.Entries.Count);
                var onRoot = placed && Entry(1).ParentEntryId == Entry(0).EntryId;
                _report["girderAttach-" + rootName] = onRoot;
                Check(onRoot, rootName + ": the radial part must attach to the part aimed at");
            });
        }

        AddGapAttach();
        AddControlSurfaceAttach();
    }

    /// <summary>
    /// Plan 1434: a radial part aimed through a GAP of a box-picked part (the struts of the Size 1.5 decoupler, the bars of a girder) must still attach to that part, with nothing behind it and with a tank stacked below it
    /// (the camera looks down through the gap, so the ray meets the tank behind). The aim point is found by scanning the part's box for a point whose ray misses every drawn triangle of the part.
    /// </summary>
    /// <summary>
    /// Plan 1434: with the radial part in hand, hovers through many gaps of the part (entry 0) from many camera directions (the owner's report is about gaps all over the part, not one near the centre) and
    /// counts the hovers that do not name entry 0's surface although no other placed part stands in front of the gap along the ray.
    /// </summary>
    private void GapSweep(string label)
    {
        var frames = Editor.Scene.Frames;
        var b = BoundsOf(0);
        var centre = Centre(b);
        var half = Extent(b).Max() / 2.0;
        var views = new[] { Front, new Vec3(0.5, 1.0, 0.3), new Vec3(0.5, -1.0, 0.3), new Vec3(1, 0.15, 0), new Vec3(0, 0.15, 1), new Vec3(-1, 0.4, -1), new Vec3(1, -0.4, 1), new Vec3(0.2, 1, 0.9) };
        var total = 0;
        var bad = 0;
        var firstBad = "";
        foreach (var raw in views)
        {
            var view = raw.Normalized;
            var up = Math.Abs(view.Y) < 0.9 ? Vec3.UnitY : Vec3.UnitX;
            var u = Vec3.Cross(view, up).Normalized;
            var v = Vec3.Cross(view, u).Normalized;
            // "Open": the part's drawn mesh is not met in the near half of the ray (nothing at all, or only a strut of the far side), so the part's own near box face is what the player aims at.
            bool Misses(Vec3 p) => !_truthRays.TryCast(Editor.Scene.MeshesOf(0), frames.ToGodot(p + view * AimDistance), frames.DirectionToGodot(-view), out var meshHit, out _, out _)
                || (meshHit - frames.ToGodot(p + view * AimDistance)).Length() > AimDistance + 0.1;
            var points = new List<Vec3>();
            for (var iu = -24; iu <= 24; iu++)
            for (var iv = -24; iv <= 24; iv++)
            {
                var p = centre + u * (iu * half / 24.0) + v * (iv * half / 24.0);
                if (p.X < b.Min.X || p.X > b.Max.X || p.Y < b.Min.Y || p.Y > b.Max.Y || p.Z < b.Min.Z || p.Z > b.Max.Z)
                    continue;
                if (Misses(p) && Misses(p + u * 0.02) && Misses(p - u * 0.02) && Misses(p + v * 0.02) && Misses(p - v * 0.02))
                    points.Add(p);
            }
            var step = Math.Max(1, points.Count / 12);
            for (var k = 0; k < points.Count; k += step)
            {
                var p = points[k];
                var camera = Editor.Scene.Camera;
                camera.SetFreeView(frames.ToGodot(p + view * AimDistance), frames.ToGodot(p));
                camera.Pose();
                var screen = camera.UnprojectPosition(frames.ToGodot(p));
                Editor.Placement.Cursor = screen;
                Editor.Placement.Hover();
                // Another placed part nearer the camera than the gap hides it legitimately.
                var inFront = false;
                for (var e = 1; e < Editor.Draft.Entries.Count; e++)
                {
                    if (_truthRays.TryCast(Editor.Scene.MeshesOf(e), frames.ToGodot(p + view * AimDistance), frames.DirectionToGodot(-view), out var hit, out _, out _)
                        && (hit - frames.ToGodot(p + view * AimDistance)).Length() < AimDistance - 1e-3)
                        inFront = true;
                }
                if (inFront)
                    continue;
                total++;
                // The mount point must lie on the near side (not on a strut of the far side the ray reached through the gap). The 0.35 m allowance is the meridian snap (it turns the point round the axis, up to
                // about 0.2 m on the decoupler's rim); the defect this catches puts the point a part's width (a metre or more) behind.
                var cameraAt = p + view * AimDistance;
                var ok = Editor.Placement.Candidate is { Surface: true } c && c.ParentEntryId == Entry(0).EntryId
                    && (Editor.Placement.SurfaceHit.Point - cameraAt).Magnitude <= AimDistance + 0.35;
                if (!ok)
                {
                    bad++;
                    if (firstBad.Length == 0)
                        firstBad = "view " + view + " point " + p + " hover " + Editor.Placement.HoverText;
                }
            }
        }
        _report[label + "-sweep"] = bad + " of " + total + " gap hovers missed the part" + (bad > 0 ? ": " + firstBad : "");
        Check(total > 0 && bad == 0, label + ": " + bad + " of " + total + " gap hovers missed the part. " + firstBad);
    }

    private void AddGapAttach()
    {
        foreach (var rootPart in new[] { "Size1p5_Strut_Decoupler", "trussPiece1x", "trussPiece3x", "trussAdapter", "strutOcto", "strutCube" })
        foreach (var behind in new[] { false, true })
        {
            var rootName = rootPart;
            var withTank = behind;
            var label = "gap-" + rootName + (withTank ? "-tankBehind" : "-alone");
            Do(() =>
            {
                Editor.Placement.Cancel();
                Editor.Clear();
                Editor.Scene.Camera.ClearFreeView();
                Editor.FrameDraft();
            });
            Wait(0.4);
            Do(() => PickFromCatalogue(rootName));
            if (withTank)
            {
                Do(() => PickFromCatalogue("fuelTank"));
                Do(() =>
                {
                    var b = BoundsOf(0);
                    Aim(new Vec3(Centre(b).X, b.Min.Y, Centre(b).Z), -Vec3.UnitY);
                });
                Add(() => _stepSeconds > 0.4);
                Do(() => ClickAim());
                Add(() => _stepSeconds > 0.4);
                Do(() => Check(Editor.Draft.Entries.Count == 2, label + ": the tank must be stacked below the part: " + Editor.Draft.Entries.Count));
            }
            Do(() => PickFromCatalogue("RCSBlock_v2"));
            foreach (var handName in new[] { "solarPanels5", "GooExperiment", "RCSBlock_v2" })
            {
                var h = handName;
                Do(() =>
                {
                    Editor.Placement.Cancel();
                    PickFromCatalogue(h);
                });
                Add(() => _stepSeconds > 0.2);
                Do(() => GapSweep(label + "-" + h));
            }
            Do(() =>
            {
                // The tank is stacked on whichever node the aim at the part's bottom found; the camera looks from the far side of the part so the tank is behind it, as the owner's report has it.
                var tankAbove = withTank && Editor.Draft.Entries[1].AssemblyPose.Position.Y > Editor.Draft.Entries[0].AssemblyPose.Position.Y;
                var view = withTank ? new Vec3(0.5, tankAbove ? -1.0 : 1.0, 0.3).Normalized : Front;
                var b = BoundsOf(0);
                var frames = Editor.Scene.Frames;
                var up = Math.Abs(view.Y) < 0.9 ? Vec3.UnitY : Vec3.UnitX;
                var u = Vec3.Cross(view, up).Normalized;
                var v = Vec3.Cross(view, u).Normalized;
                var centre = Centre(b);
                var half = Extent(b).Max() / 2.0;
                bool Misses(Vec3 p) => !_truthRays.TryCast(Editor.Scene.MeshesOf(0), frames.ToGodot(p + view * 7.0), frames.DirectionToGodot(-view), out _, out _, out _);
                var found = false;
                Vec3 gapPoint = default;
                var bestD = double.MaxValue;
                for (var iu = -20; iu <= 20; iu++)
                for (var iv = -20; iv <= 20; iv++)
                {
                    var p = centre + u * (iu * half / 20.0) + v * (iv * half / 20.0);
                    if (p.X < b.Min.X || p.X > b.Max.X || p.Y < b.Min.Y || p.Y > b.Max.Y || p.Z < b.Min.Z || p.Z > b.Max.Z)
                        continue;
                    var d = (p - centre).Magnitude;
                    if (d >= bestD || !Misses(p) || !Misses(p + u * 0.03) || !Misses(p - u * 0.03) || !Misses(p + v * 0.03) || !Misses(p - v * 0.03))
                        continue;
                    bestD = d;
                    gapPoint = p;
                    found = true;
                }
                Check(found, label + ": a gap in the part's drawn mesh was found to aim through");
                if (found)
                    Aim(gapPoint, view);
            });
            Add(() => _stepSeconds > 0.4);
            Do(() => ClickAim());
            Add(() => _stepSeconds > 0.4);
            Do(() =>
            {
                var attached = Editor.Draft.Entries.Any(e => e.PartName == "RCSBlock_v2" && e.ParentEntryId == Entry(0).EntryId);
                _report[label] = attached;
                Check(attached, label + ": the radial part aimed through a gap must attach to the part (entries " + Editor.Draft.Entries.Count + ", parents " + string.Join(",", Editor.Draft.Entries.Select(e => e.PartName + ">" + (e.ParentEntryId == null ? "-" : Editor.Draft.Entries.First(p => p.EntryId == e.ParentEntryId).PartName))) + ")");
            });
        }
    }

    /// <summary>
    /// Plan 774: control surfaces (elevon, canard, rudder) held over the face of a wing with real cursor motion and a click, in both buildings, angle snap on and off, no symmetry, Radial 2x and Mirror 2x:
    /// the hover must name the wing's surface node (a surface candidate) and the click must place the surface on that wing, plus its twin.
    /// </summary>
    private void AddControlSurfaceAttach()
    {
        var wings = new[] { "structuralWing", "deltaWing" };
        var surfaces = new[] { "StandardCtrlSrf", "elevon2", "wingShuttleElevon1", "AdvancedCanard" };
        foreach (var facility in new[] { CraftFacility.Vab, CraftFacility.Sph })
        {
            OpenAndWait(facility);
            Do(() => Editor.SetUiVisible(false));
            foreach (var wingName in wings)
            foreach (var surfaceName in surfaces)
            foreach (var snap in new[] { true, false })
            foreach (var mode in new[] { "none", "radial", "mirror" })
            {
                var wing = wingName;
                var surface = surfaceName;
                var snapOn = snap;
                var symmetry = mode;
                var label = $"{facility}-{wing}-{surface}-snap{(snapOn ? "On" : "Off")}-{symmetry}";
                ResetHangar(wing);
                Do(() =>
                {
                    Editor.Draft.SurfaceSnap = snapOn;
                    if (symmetry != "none")
                    {
                        PressSegment(Editor.Symmetry.MethodRow, symmetry == "mirror" ? 1 : 0);
                        PressSegment(Editor.Symmetry.CountRow, 1);
                    }
                    else
                    {
                        PressSegment(Editor.Symmetry.CountRow, 0);
                    }
                    PickFromCatalogue(surface);
                    var box = BoundsOf(0);
                    var thin = Thinnest(Extent(box));
                    var towardCamera = Axis(thin);
                    var other = new[] { 0, 1, 2 }.Where(a => a != thin).ToArray();
                    // A point on the face a third of the way along its longer side, seen along the thin axis.
                    var target = Centre(box) + Axis(other[0]) * (Extent(box)[other[0]] * 0.2);
                    Aim(target, towardCamera);
                });
                Add(() => _stepSeconds > 0.4);
                Do(() =>
                {
                    var text = Describe(Editor.Draft, Editor.Placement);
                    _log.Add($"{label}: {text}");
                    Check(text.Contains(" surface", StringComparison.Ordinal) && text.StartsWith($"candidate={Entry(0).EntryId}/", StringComparison.Ordinal), $"{label}: a control surface over a wing's face must name a surface candidate on the wing: {text}");
                    _report["cs-hover-" + label] = text;
                });
                Do(() => ClickAim());
                Add(() => _stepSeconds > 0.3);
                Do(() =>
                {
                    var expected = symmetry == "none" ? 2 : 3;
                    var onWing = Editor.Draft.Entries.Count(e => e.ParentEntryId == Entry(0).EntryId && e.PartName == surface);
                    Check(onWing == expected - 1, $"{label}: {expected - 1} control surface(s) on the wing expected, found {onWing} (entries {Editor.Draft.Entries.Count})");
                    Editor.Placement.Cancel();
                });
            }
        }
    }
}
