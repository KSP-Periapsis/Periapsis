// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The planted flags (plan 285): every vessel of the frame that is a single flag part is drawn as the install's own flag (plan 1561: its pole and skinned cloth, the deployment clip played once
/// from the moment of planting, <see cref="FlagFigures"/>), posed like a vessel root (position and the nose and up of the snapshot). Until the prefab is read, or when the install has none,
/// the project-authored stand-in (<see cref="CrewFigureNodes.BuildFlag"/>) is drawn in its place. Other vessels (a craft left behind, debris) are the next plan's; a flag is the one non-primary
/// vessel a person outside makes themselves. Nodes are pooled: a flag is one node, and the pool grows and shrinks with the flags in the frame.
/// </summary>
public sealed class FlagNodes
{
    private readonly Node3D _parent;
    private readonly List<Node3D> _pool = new();

    public FlagNodes(Node3D parent) => _parent = parent;

    /// <summary>The plaque text of the flag vessel with a world index (plan 350), or null.</summary>
    public Func<int, string?>? PlaqueOf { get; set; }

    /// <summary>Plan 1561: seconds since the flag that is a world vessel was planted in this session, or null when it already stood (<see cref="DemoFreePlaySession.FlagPlantAgeSeconds"/>).</summary>
    public Func<int, double?>? PlantAgeOf { get; set; }

    /// <summary>Plan 1561: what the install's flag part says about itself (<c>deployVisibilityDelay</c>, the cloth object); null when the catalogue has no such part.</summary>
    public FlagSiteData? Site { get; set; }

    /// <summary>Metres within which a flag's plaque sign shows (the original shows it in the flag's own window, reached by walking up to the flag).</summary>
    public const double PlaqueRangeMetres = 40.0;

    /// <summary>How many flags were drawn at the last <see cref="Update"/>.</summary>
    public int Count { get; private set; }

    /// <summary>The drawn flag nodes (the first <see cref="Count"/> are in use).</summary>
    public IReadOnlyList<Node3D> Nodes => _pool;

    /// <summary>How many of the drawn flags are the install's own figure (the rest are the stand-in).</summary>
    public int OriginalCount
    {
        get
        {
            var n = 0;
            for (var i = 0; i < Count; i++)
                if (_pool[i] is OriginalFlagFigure)
                    n++;
            return n;
        }
    }

    /// <summary>Hides every flag (plan 345: the flight is put away behind the hub; a flight frame shows the ones in its frame again).</summary>
    public void HideAll()
    {
        foreach (var node in _pool)
            node.Visible = false;
        Count = 0;
    }

    private Node3D NewNode()
    {
        if (FlagFigures.TryBuild(Site?.DeployVisibilityDelaySeconds ?? 0.0, Site?.ClothObjectNames) is { } original)
            return original;
        return CrewFigureNodes.BuildFlag();
    }

    /// <summary>Poses a node per flag in the frame (vessel 0, the primary, is never a flag).</summary>
    public void Update(RenderFrameSnapshot frame)
    {
        var used = 0;
        for (var i = 1; i < frame.Vessels.Count; i++)
        {
            var vessel = frame.Vessels[i];
            if (vessel.Parts is not { Count: 1 } parts || parts[0].PartName != DemoFreePlaySession.FlagPartName)
                continue;
            if (used == _pool.Count)
            {
                var node = NewNode();
                _parent.AddChild(node);
                _pool.Add(node);
            }
            else if (_pool[used] is not OriginalFlagFigure && FlagFigures.Ready)
            {
                // The prefab was read after this flag was first drawn: the stand-in gives way to the install's flag.
                var old = _pool[used];
                var node = NewNode();
                _parent.AddChild(node);
                _pool[used] = node;
                old.QueueFree();
            }
            var flag = _pool[used++];
            var url = parts[0].FlagUrl ?? FlagLibrary.Agency;
            if (flag is OriginalFlagFigure figure)
            {
                if (figure.BoundVessel != vessel.Index)
                {
                    figure.BoundVessel = vessel.Index;
                    figure.Begin(PlantAgeOf?.Invoke(vessel.Index));
                }
                FlagFigures.SetFlag(figure, url);
                flag.Visible = figure.ShouldShow;
            }
            else
            {
                flag.Visible = true;
                CrewFigureNodes.SetFlag(flag, url);
            }
            flag.Transform = new Transform3D(
                GodotFrames.RotationFromBodyAxes(vessel.CameraLocalForward, vessel.CameraLocalUp),
                GodotFrames.Position(vessel));
            if (flag.GetNodeOrNull<Label3D>("Plaque") is { } sign)
            {
                var plaque = PlaqueOf?.Invoke(vessel.Index);
                // Plan 388: only a plaque the flag really carries is drawn (the original's are empty); the flag's name stays in the tracking station and the hover.
                var text = string.IsNullOrWhiteSpace(plaque) ? "" : plaque!;
                if (sign.Text != text)
                    sign.Text = text;
                var camera = _parent.GetViewport()?.GetCamera3D();
                sign.Visible = flag.Visible && text.Length > 0 && camera is not null && camera.GlobalPosition.DistanceTo(flag.GlobalPosition) <= PlaqueRangeMetres;
            }
        }
        for (var i = used; i < _pool.Count; i++)
            _pool[i].Visible = false;
        Count = used;
    }
}
