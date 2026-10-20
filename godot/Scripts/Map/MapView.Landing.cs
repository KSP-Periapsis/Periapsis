// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Orbit;

namespace Periapsis.GodotHead.Map;

public sealed partial class MapView
{
    private MapLandingMarkers _landing = null!;

    /// <summary>The landing crosses of the last update (plan 386), for the harness.</summary>
    public MapLandingMarkers LandingMarkers => _landing;

    /// <summary>
    /// Plan 386: the red cross at the predicted landing of the vessel's path and a lighter one for each planned node's path that reaches a surface (bodies without air only: the session
    /// already leaves the others out). Each is put on the drawn globe at the point's direction from the body's centre, where the surface point is at the present time.
    /// </summary>
    private void UpdateLandingCrosses()
    {
        _landing.Begin();
        var aids = _session.LandingAids;
        if (aids.Current is { } current)
            AddLandingCross("landing", current, node: false, -1);
        // Plan 435: while a handle is held the nodes' predictions are the ones before the drag, so they are left out until the release.
        for (var i = 0; i < aids.Nodes.Count && !_session.ManoeuvreDragActive; i++)
        {
            if (aids.Nodes[i] is { } spot)
                AddLandingCross("landing" + i, spot, node: true, i);
        }
        _landing.End();
    }

    private void AddLandingCross(string key, LandingSpot spot, bool node, int nodeIndex)
    {
        if (!_spheres.TryGetValue(spot.BodyId, out var entry))
            return;
        var direction = Periapsis.GodotHead.GodotFrames.Direction(_session.LandingSpotInertialRelative(spot)).Normalized();
        var radius = entry.Root.Basis.Scale.X;
        _landing.Add(key, entry.Root.Position + direction * radius, entry.Root.Position, _camera, node, nodeIndex);
    }
}
