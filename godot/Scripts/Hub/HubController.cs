// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The space-centre hub's front (plan 273): the part of the hub that is the player's. It owns the <see cref="HubView"/> (title pill, cursor label, notices) and the
/// <see cref="FacilityPicker"/> (hover and click on the drawn facilities), frames the camera on the site (the Unity hub's 676 m, 30 degrees, orbit about the pad),
/// and turns a click into the shared <see cref="HubFacilityRules"/> outcome, which the boot node carries out. What the hub shows is the site
/// <see cref="Boot"/> builds under the home body (plan 262) with the session frozen; this class never touches the session.
/// </summary>
public sealed partial class HubController : Node
{
    /// <summary>The Unity hub's default orbit distance in metres (<c>HubCameraOrbit.DefaultDistance</c>) and pitch in degrees.</summary>
    public const double DefaultDistanceMetres = CameraFramingRules.HubDistanceMetres;
    public const double DefaultPitchDegrees = CameraFramingRules.HubPitchDegrees;

    /// <summary>How near and far the hub camera may go: the whole space centre, from a building's wall to the runway's far end.</summary>
    public const double MinDistanceMetres = 30.0;
    public const double MaxDistanceMetres = 4500.0;

    /// <summary>How high above the pad the camera looks, in metres (the Unity hub's look-at height).</summary>
    public const double LookHeightMetres = 10.0;

    private readonly OrbitCamera _camera;
    private readonly Func<SpaceCentreNodes?> _site;
    private readonly Func<bool> _vesselInWorld;
    private bool _active;
    private bool _bearingPending;

    public HubController(OrbitCamera camera, Func<SpaceCentreNodes?> site, Func<bool> vesselInWorld)
    {
        _camera = camera;
        _site = site;
        _vesselInWorld = vesselInWorld;
        View = new HubView { Visible = false };
        Picker = new FacilityPicker(camera, site, vesselInWorld) { Enabled = false };
    }

    /// <summary>The overlay.</summary>
    public HubView View { get; }

    /// <summary>The facility picker.</summary>
    public FacilityPicker Picker { get; }

    /// <summary>True while the hub is shown and its camera and clicks are live.</summary>
    public bool Active => _active;

    /// <summary>Raised when a click-target facility was clicked: its roster name and what the shared rule makes of the click.</summary>
    public event Action<string, HubClick>? FacilityClicked;

    /// <summary>Plan 417: raised when a building with an info panel was right-clicked: its roster name.</summary>
    public event Action<string>? FacilityRightClicked;

    /// <summary>Plan 417: the level line a hover adds under a building's name ("Level 2 of 3"), or null when the game keeps no levels. Set by the host.</summary>
    public Func<string, string?>? LevelLineOf { get; set; }

    public override void _Ready()
    {
        AddChild(View);
        AddChild(Picker);
        Picker.Clicked += (name, _) => FacilityClicked?.Invoke(name, HubFacilityRules.Resolve(name, _vesselInWorld()));
        Picker.RightClicked += (name, _) => FacilityRightClicked?.Invoke(name);
    }

    /// <summary>Shows the hub: the title, the camera framing the site, the picker live.</summary>
    /// <param name="gameName">The active game's name for the title line (empty for a run with no game).</param>
    public void Enter(string gameName, string modeLine = "", string? mode = null)
    {
        _active = true;
        View.Visible = true;
        View.SetGame(gameName);
        View.SetMode(modeLine);
        View.SetResourceMode(mode);
        View.SetResumeVisible(_vesselInWorld());
        _camera.MinDistanceMetres = MinDistanceMetres;
        _camera.MaxDistanceMetres = MaxDistanceMetres;
        FrameSite();
        Picker.Enabled = true;
    }

    /// <summary>Hides the hub and gives the camera back to a flight.</summary>
    public void Leave()
    {
        _active = false;
        View.Visible = false;
        Picker.Enabled = false;
        Picker.ClearHover();
        View.SetHover(null, "", Vector2.Zero);
        _camera.MinDistanceMetres = 3.0;
        _camera.MaxDistanceMetres = 2000.0;
    }

    /// <summary>The camera at the hub's default framing of the site.</summary>
    public void FrameSite()
    {
        _camera.Distance = DefaultDistanceMetres;
        _camera.PitchDegrees = DefaultPitchDegrees;
        // The bearing needs the site's up and north, which the scene knows when it is posed (<see cref="Frame"/>).
        _bearingPending = true;
        _camera.ClearUserMoved();
    }

    /// <summary>The flag pole's centre in the Godot world once it is drawn, or null.</summary>
    public Vector3? FlagCentre => _site()?.FacilityCentre("FlagPole");

    /// <summary>
    /// Called each frame the hub is posed, after the camera's up is set: turns a pending framing to the shared bearing (south-west of the flag, plan 279) and returns the point
    /// the camera orbits: the flag pole's centre, else (before it is built) the pad's point <see cref="LookHeightMetres"/> above the scene origin.
    /// </summary>
    /// <param name="up">The site's radial up in the Godot world.</param>
    public Vector3 Frame(Vector3 up)
    {
        if (_bearingPending)
        {
            // Surface north is the projection of the sim pole (Godot +Y) onto the tangent plane; east = north x up.
            var north = (Vector3.Up - up * Vector3.Up.Dot(up)).Normalized();
            var east = north.Cross(up).Normalized();
            _camera.SetBearing(CameraFramingRules.HubFlagBearingDegrees, north, east);
            _bearingPending = false;
            _lastNorthAngle = null;
        }
        FollowBodySpin(up);
        return FlagCentre ?? up * (float)LookHeightMetres;
    }

    private double? _lastNorthAngle;

    /// <summary>
    /// Plan 332: the camera's yaw is measured in a frame built from the site's up by shortest arc, which twists against the ground as the body spins under the camera (a warp
    /// to the morning turned the whole space centre on screen). The surface's north (the sim pole projected on the tangent plane) is fixed on the ground, so each frame the yaw
    /// moves by how far north has turned in that frame: the camera keeps its bearing to the ground, and during a warp only the sky and the sun move.
    /// </summary>
    private void FollowBodySpin(Vector3 up)
    {
        var north = Vector3.Up - up * Vector3.Up.Dot(up);
        if (north.LengthSquared() < 1e-12)
            return;
        var local = new Basis(new Quaternion(Vector3.Up, up)).Inverse() * north.Normalized();
        var angle = Math.Atan2(local.X, local.Z);
        if (_lastNorthAngle is double last)
        {
            var delta = Math.IEEERemainder(angle - last, 2.0 * Math.PI);
            _camera.YawDegrees += delta * 180.0 / Math.PI;
        }
        _lastNorthAngle = angle;
    }

    /// <summary>Stops the facilities taking the mouse while a window (the craft picker, the settings) is over the hub.</summary>
    public void SetInputEnabled(bool enabled)
    {
        Picker.Enabled = enabled && _active;
        if (!enabled)
            View.SetHover(null, "", Vector2.Zero);
    }

    /// <summary>The line a hover shows under a facility's name.</summary>
    public static string HintFor(HubClick click) => click.Kind switch
    {
        HubClickKind.OpenCraftPicker => "Click to pick a craft",
        HubClickKind.ResumeFlight => "Click to go on with the flight",
        HubClickKind.EnterTrackingStation => "Click to open the tracking station",
        HubClickKind.OpenScienceArchive => "Click to open the science archive",
        HubClickKind.OpenTechTree => "Click to open research and development",
        HubClickKind.OpenAstronautComplex => "Click to open the astronaut complex",
        HubClickKind.OpenMissionControl => "Click to open mission control",
        HubClickKind.OpenAdministration => "Click to open the administration",
        HubClickKind.OpenVesselEditor => "Vessel editor (not in this head yet)",
        _ => "Not implemented yet",
    };

    /// <summary>Counts <paramref name="deltaSeconds"/> of time and refreshes what follows the scene (the status line, the cursor label).</summary>
    public void Tick(double deltaSeconds)
    {
        if (!_active)
            return;
        View.Tick(deltaSeconds);
        var site = _site();
        View.SetStatus(site is null
            ? "Waiting for the home body"
            : site.Done ? "" : $"Building the site: {site.FacilitiesBuilt} of {site.FacilityCount}");
        if (Picker.Hovered is { } name)
        {
            var click = HubFacilityRules.Resolve(name, _vesselInWorld());
            var hint = HintFor(click);
            // Plan 417: a building with levels says its level and that a right click opens its info and upgrade panel.
            if (LevelLineOf?.Invoke(name) is { } level)
                hint = click.Kind == HubClickKind.None ? level + " - right-click for details" : level + " - " + hint + "; right-click for details";
            View.SetHover(HubFacilityRules.DisplayName(name), hint, Picker.CursorPosition);
        }
        else
        {
            View.SetHover(null, "", Vector2.Zero);
        }
        View.SetResumeVisible(_vesselInWorld());
        View.SetResources(Ui.CareerFiles.State);
    }
}
