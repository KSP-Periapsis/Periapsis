// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Interior;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead.Iva;

/// <summary>
/// The first-person view (plan 403). The camera key steps <see cref="IvaCycle"/>: the external view, first person in each occupied seat of the controlled craft in turn, then the external view.
/// Nothing is built until the first step in. Entering a seat builds that part's interior (<see cref="InteriorNodes"/>) under the part's holder, hides the part's own model (the room is looked out
/// of, through its windows, into the one world), and seats a figure of the install's in-cockpit rig (the plan 352 portrait figure, with its body, head and face clips and the vessel's g-load
/// mood) in every occupied seat of that part; the viewer's own head is hidden. Leaving the part frees the interior and its figures, and stepping back to the external view frees every texture
/// and prop template of the session. The camera sits at the figure's <c>IVA EyeTransform</c> node (plus the seat's <c>kerbalEyeOffset</c>) looking the way the person faces; the right
/// button turns the head within <see cref="IvaLookRules"/>' limits and the wheel zooms. The view ends when the person leaves their seat, the craft changes, or the map opens.
/// </summary>
public sealed partial class IvaView : Node
{
    /// <summary>How often a seated figure's animation is updated, per second.</summary>
    public const double FigureHertz = 20.0;

    /// <summary>The most figures updated in one frame (the viewer's own always is).</summary>
    public const int FiguresPerFrame = 3;

    /// <summary>The near plane inside a room, metres (the external camera's is 0.05).</summary>
    public const float NearInRoom = 0.02f;

    private const float ExternalNear = 0.05f;
    private const float ExternalFov = 60f;
    private const string EyeNodeName = "IVA EyeTransform";

    private sealed class Seated
    {
        public IvaSeatRef Seat;
        public CrewFigureActor Figure = null!;
        public double Accumulated;
    }

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly OrbitCamera _camera;
    private readonly Func<CrewMood> _mood;
    private readonly string _installRoot;
    private readonly Action<string> _log;
    private InternalSpaceCatalogue? _catalogue;
    private ModelBuilder? _models;
    private Dictionary<string, Node3D?> _propTemplates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _seatsOfPart = new(StringComparer.Ordinal);
    private IReadOnlyList<IvaSeatRef> _seats = Array.Empty<IvaSeatRef>();
    private string? _person;

    private string? _builtPartId;
    private Node3D? _holder;
    private Node3D? _hiddenClone;
    private InteriorNodes? _interior;
    private readonly List<Seated> _figures = new();
    private readonly Queue<IvaSeatRef> _figureQueue = new();
    private double _yaw, _pitch;
    private double _fov = IvaLookRules.DefaultFovDegrees;
    private bool _turning;
    private bool _cameraInputWas = true;
    private double _refreshClock;

    /// <summary>How long the camera takes to move between the seat and a window camera, seconds (plan 683).</summary>
    public const double TransitionSeconds = 0.35;

    // Plan 683: the window camera in use (-1 = the seat's eye), the hovered one, and the move between the two. A pose is kept as its origin and directions in the room's own frame
    // (the room is carried and turned with its part), so the move follows a craft that turns under it.
    private int _window = -1;
    private int _hover = -1;
    private double _blend = 1.0;
    private (Vector3 Origin, Vector3 Forward, Vector3 Up)? _shown;
    private (Vector3 Origin, Vector3 Forward, Vector3 Up) _blendFrom;
    private double _blendFromFov = IvaLookRules.DefaultFovDegrees;
    private bool _handCursor;

    /// <summary>The window camera the view is at (an index of <see cref="InteriorNodes.Windows"/>), or -1 when it is at the seat's eye.</summary>
    public int WindowIndex => _window;

    /// <summary>The window whose collider the mouse is over, or -1.</summary>
    public int HoveredWindow => _hover;

    /// <summary>Harness: a screen position used for the hover and the click in place of the mouse's, or null.</summary>
    public Vector2? MouseOverride { get; set; }

    /// <summary>True while the camera is still moving between the seat and a window.</summary>
    public bool InTransition => _blend < 1.0;

    /// <summary>The seat index in <see cref="Seats"/> the camera is in, or <see cref="IvaCycle.External"/>.</summary>
    public int SeatIndex { get; private set; } = IvaCycle.External;

    /// <summary>True while the camera is in a seat.</summary>
    public bool Active => SeatIndex >= 0;

    /// <summary>The occupied seats of the controlled craft as of the last refresh.</summary>
    public IReadOnlyList<IvaSeatRef> Seats => _seats;

    /// <summary>The interior built now, or null (harness).</summary>
    public InteriorNodes? Interior => _interior;

    /// <summary>The figures seated in the built interior (harness): person, node.</summary>
    public IReadOnlyList<(string Person, CrewFigureActor Figure)> Figures => _figures.Select(f => (f.Seat.PersonName, f.Figure)).ToList();

    /// <summary>The viewer's turn, degrees (harness).</summary>
    public (double Yaw, double Pitch) Look => (_yaw, _pitch);

    /// <summary>Wall time of the last interior build and of the last seat entry, milliseconds (harness).</summary>
    public double LastBuildMilliseconds { get; private set; }

    public double LastEnterMilliseconds { get; private set; }

    /// <summary>Wall time of the last frame's update while in a seat, microseconds (harness).</summary>
    public ulong LastUpdateMicroseconds { get; private set; }

    /// <summary>Harness: a camera pose used in place of the eye's (a picture of the room from outside it), or null.</summary>
    public Transform3D? DebugPose { get; set; }

    /// <summary>Harness: frees the built interior and its figures as a vessel rebuild would (the holder they hang from is freed), so the next frame must notice and build them again.</summary>
    public void DropInterior()
    {
        if (_interior is not null && GodotObject.IsInstanceValid(_interior.Root))
            _interior.Root.Free();
    }

    /// <summary>Harness: shows or hides the part's own model while the interior is built (a picture of how the room sits in its hull).</summary>
    public void SetHullShown(bool shown)
    {
        if (_hiddenClone is not null && GodotObject.IsInstanceValid(_hiddenClone))
            _hiddenClone.Visible = shown;
    }

    /// <summary>Harness: draws the part's own model see-through (<paramref name="transparency"/> 0 to 1) so the room can be seen in its hull.</summary>
    public void SetHullGhost(float transparency)
    {
        if (_hiddenClone is null || !GodotObject.IsInstanceValid(_hiddenClone))
            return;
        foreach (var node in _hiddenClone.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is MeshInstance3D mesh)
                mesh.Transparency = transparency;
        }
    }

    /// <summary>Set by the harness to turn the head without the mouse.</summary>
    public void SetLook(double yawDegrees, double pitchDegrees)
    {
        _yaw = Math.Clamp(yawDegrees, -IvaLookRules.YawLimitDegrees, IvaLookRules.YawLimitDegrees);
        _pitch = Math.Clamp(pitchDegrees, -IvaLookRules.PitchLimitDegrees, IvaLookRules.PitchLimitDegrees);
    }

    /// <summary>Plan 1647: set by the harness to zoom without the wheel (degrees of view).</summary>
    public void SetFov(double degrees) => _fov = degrees;

    /// <summary>The head's field of view, degrees (harness).</summary>
    public double Fov => _fov;

    public IvaView(DemoFreePlaySession session, VesselNodes vessel, OrbitCamera camera, Func<CrewMood> mood, string installRoot, Action<string> log)
    {
        Name = "IvaView";
        _session = session;
        _vessel = vessel;
        _camera = camera;
        _mood = mood;
        _installRoot = installRoot;
        _log = log;
    }

    private string GameData => Path.Combine(_installRoot, "GameData");

    private string DataDirectory => Periapsis.Data.Content.InstallLayout.DataDirectory(_installRoot);

    /// <summary>The camera key: the next view of <see cref="IvaCycle"/>. Returns a message for the player when there is nothing to see, else null.</summary>
    public string? Cycle()
    {
        if (_session.PrimaryKind != VesselKind.Craft)
            return Active ? Leave() : "A person outside has no seat to look out of";
        // From a window camera the key goes back to the seat (plan 683).
        if (_window >= 0)
        {
            ToSeat();
            return null;
        }
        RefreshSeats();
        if (_seats.Count == 0)
            return Active ? Leave() : "No one aboard sits in a part with an interior";
        var next = IvaCycle.Next(SeatIndex, _seats.Count);
        if (next == IvaCycle.External)
            return Leave();
        Enter(next);
        return null;
    }

    /// <summary>Goes to first person in the seat <paramref name="index"/> of <see cref="Seats"/> (harness and the key).</summary>
    public void Enter(int index)
    {
        if (index < 0 || index >= _seats.Count)
            return;
        var started = Time.GetTicksUsec();
        var seat = _seats[index];
        if (!Active)
        {
            _cameraInputWas = _camera.InputEnabled;
            _camera.InputEnabled = false;
            _camera.Near = NearInRoom;
            _yaw = 0;
            _pitch = 0;
            _fov = IvaLookRules.DefaultFovDegrees;
        }
        else if (_seats[Math.Clamp(SeatIndex, 0, _seats.Count - 1)].PartInstanceId != seat.PartInstanceId || SeatIndex != index)
        {
            _yaw = 0;
            _pitch = 0;
        }
        SeatIndex = index;
        _person = seat.PersonName;
        ResetWindow();
        if (_builtPartId != seat.PartInstanceId || !IsBuilt())
            BuildFor(seat);
        // The viewer's own figure is made now (the eye is on it); the others one a frame.
        EnsureFigure(seat);
        QueueOthers(seat);
        UpdateHeads();
        TellModsIva(seat.PartInstanceId); // plan 1644
        LastEnterMilliseconds = (Time.GetTicksUsec() - started) / 1000.0;
    }

    /// <summary>
    /// Plan 1644: the native mod layer hears which part the player sits in (null: back outside), so a mod that updates cockpit screens only while the
    /// player is in the pod (RasterPropMonitor) runs them. Nothing when the layer is off.
    /// </summary>
    private static void TellModsIva(string? partInstanceId)
    {
        try
        {
            Periapsis.Sim.World.ExternalModules.Provider?.EnterIva(partInstanceId);
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] IVA: " + e.Message);
        }
    }

    /// <summary>Queues the figures of the other occupied seats of <paramref name="seat"/>'s part, one is built a frame.</summary>
    private void QueueOthers(IvaSeatRef seat)
    {
        foreach (var other in _seats.Where(s => s.PartInstanceId == seat.PartInstanceId && s.PersonName != seat.PersonName))
        {
            if (_figures.All(f => f.Seat.PersonName != other.PersonName) && !_figureQueue.Any(q => q.PersonName == other.PersonName))
                _figureQueue.Enqueue(other);
        }
    }

    /// <summary>Back to the external view; frees everything built for the session. Returns null.</summary>
    public string? Leave()
    {
        if (!Active && _interior is null)
            return null;
        TellModsIva(null); // plan 1644
        FreeInterior();
        ResetWindow();
        foreach (var template in _propTemplates.Values)
        {
            if (template is not null && GodotObject.IsInstanceValid(template))
                template.Free();
        }
        _propTemplates = new Dictionary<string, Node3D?>(StringComparer.Ordinal);
        _models = null;
        SeatIndex = IvaCycle.External;
        _person = null;
        _camera.FirstPersonPose = null;
        _camera.InputEnabled = _cameraInputWas;
        _camera.Near = ExternalNear;
        _camera.Fov = ExternalFov;
        return null;
    }

    private bool IsBuilt() => _interior is not null && GodotObject.IsInstanceValid(_interior.Root) && _interior.Root.GetParent() is not null && _holder is not null && GodotObject.IsInstanceValid(_holder);

    private void RefreshSeats()
    {
        _catalogue ??= LoadCatalogue();
        var vessels = _session.World.Vessels;
        var parts = new List<(string, string)>();
        if (vessels.Count > DemoFreePlaySession.PrimaryVesselIndex && vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts is { } assembly)
        {
            foreach (var p in assembly)
                parts.Add((p.PartInstanceId, p.PartName));
        }
        _seats = IvaSeating.Occupied(parts, _session.PrimaryCrew, SeatsOf);
    }

    private InternalSpaceCatalogue LoadCatalogue()
    {
        var started = Time.GetTicksUsec();
        var catalogue = InternalSpaceCatalogue.Load(GameData);
        _log($"[Periapsis.Godot] interiors: {catalogue.Spaces.Count} spaces, {catalogue.Props.Count} props read in {(Time.GetTicksUsec() - started) / 1000.0:0.0} ms");
        return catalogue;
    }

    private InternalSpaceDefinition? SpaceOf(string partName)
    {
        if (_catalogue is null || _vessel.Catalogue is not { } parts || !parts.TryGet(partName, out var definition) || definition is null)
            return null;
        return InternalSpaceCatalogue.InternalNameOf(definition) is { } name && _catalogue.TryGetSpace(name, out var space) ? space : null;
    }

    private int SeatsOf(string partName)
    {
        if (_seatsOfPart.TryGetValue(partName, out var cached))
            return cached;
        var count = SpaceOf(partName)?.Seats.Count ?? 0;
        _seatsOfPart[partName] = count;
        return count;
    }

    private void BuildFor(IvaSeatRef seat)
    {
        FreeInterior();
        var space = SpaceOf(seat.PartName);
        var holder = _vessel.PartHolder(seat.PartInstanceId);
        if (space is null || holder is null || _catalogue is null)
            return;
        _models ??= new ModelBuilder(new TextureCache(_log)) { SkipDepthMask = true, UseNormalMaps = true };
        var interior = InteriorNodes.Build(space, _catalogue, GameData, _models, _propTemplates, _log);
        holder.AddChild(interior.Root);
        // The part's own model is looked out of, not at: its hull would stand between the eye and the world.
        _hiddenClone = holder.GetNodeOrNull<Node3D>("clone");
        if (_hiddenClone is not null)
            _hiddenClone.Visible = false;
        _holder = holder;
        _interior = interior;
        _builtPartId = seat.PartInstanceId;
        LastBuildMilliseconds = interior.BuildMilliseconds;
        _log($"[Periapsis.Godot] interior '{space.Name}' built in {interior.BuildMilliseconds:0.0} ms: {interior.MeshCount} meshes, {interior.PropsBuilt} props ({interior.PropsMissing} missing), {interior.LightCount} lights, {interior.SeatNodes.Count(n => n is not null)} of {space.Seats.Count} seats");
    }

    private void FreeInterior()
    {
        ResetWindow();
        foreach (var seated in _figures)
        {
            if (GodotObject.IsInstanceValid(seated.Figure))
                seated.Figure.QueueFree();
        }
        _figures.Clear();
        _figureQueue.Clear();
        if (_hiddenClone is not null && GodotObject.IsInstanceValid(_hiddenClone))
            _hiddenClone.Visible = true;
        _hiddenClone = null;
        if (_interior is not null && GodotObject.IsInstanceValid(_interior.Root))
            _interior.Root.QueueFree();
        _interior = null;
        _holder = null;
        _builtPartId = null;
    }

    private bool EnsureFigure(IvaSeatRef seat)
    {
        if (_figures.Any(f => f.Seat.PersonName == seat.PersonName))
            return true;
        if (_interior is null || _interior.SeatNodes.Count <= seat.SeatIndex || _interior.SeatNodes[seat.SeatIndex] is not { } node || !GodotObject.IsInstanceValid(node))
            return false;
        var member = _session.Roster.Find(seat.PersonName);
        var female = member?.Female == true;
        var actor = CrewFigureLibrary.CreatePortrait(DataDirectory, female, CrewFigureLibrary.SeedFor(seat.PersonName), _log, slim: member?.IsSlimSuit == true);
        if (actor is null)
            return false;
        // The figure is built in the model axes with its origin at the seat; the space allows or forbids the crew helmet.
        node.AddChild(actor);
        actor.Transform = Transform3D.Identity;
        actor.ShowHelmet(false);
        _figures.Add(new Seated { Seat = seat, Figure = actor });
        return true;
    }

    private void UpdateHeads()
    {
        foreach (var seated in _figures)
            seated.Figure.ShowHead(seated.Seat.PersonName != _person);
    }

    /// <summary>One frame. Call after the vessel was posed and before the camera is placed.</summary>
    public void Update(double deltaSeconds, bool mapShown)
    {
        if (!Active)
            return;
        var started = Time.GetTicksUsec();
        if (mapShown || _session.PrimaryKind != VesselKind.Craft)
        {
            Leave();
            return;
        }
        _refreshClock += deltaSeconds;
        // A vessel rebuilt under the view (staging, a part gone) took the interior with its part's holder: that is seen at once, never ticked on freed nodes.
        var lost = !IsBuilt();
        if (lost || _refreshClock >= 0.25)
        {
            _refreshClock = 0;
            RefreshSeats();
            var keep = IvaCycle.Keep(_seats, _person);
            if (keep == IvaCycle.External)
            {
                Leave();
                return;
            }
            if (keep != SeatIndex)
                SeatIndex = keep;
            if (lost)
            {
                // The same person, in the new craft's part: build again.
                var seat = _seats[SeatIndex];
                BuildFor(seat);
                EnsureFigure(seat);
                QueueOthers(seat);
                UpdateHeads();
            }
        }
        if (!IsBuilt())
            return;
        if (_figureQueue.Count > 0)
        {
            var next = _figureQueue.Dequeue();
            EnsureFigure(next);
            UpdateHeads();
        }
        TickFigures(deltaSeconds);
        TickGauges(deltaSeconds);
        TickModScreens(deltaSeconds);
        if (_blend < 1.0)
            _blend = Math.Min(1.0, _blend + deltaSeconds / TransitionSeconds);
        UpdateHover();
        PlaceCamera();
        LastUpdateMicroseconds = Time.GetTicksUsec() - started;
    }

    /// <summary>How often the vessel's readings are taken for the gauges, per second (plan 787); the needles ease toward the last reading every frame.</summary>
    public const double GaugeHertz = 20.0;

    /// <summary>Plan 1536: the flight navball's assets (palette and glyph field), which the room's navball balls are drawn with; null until the HUD has them.</summary>
    public Func<Periapsis.GodotHead.Ui.NavballAssets?>? NavballAssets { get; set; }

    /// <summary>Plan 1536: whether the navball setting is the generated face (true) or the install's map.</summary>
    public Func<bool>? NavballSharp { get; set; }

    private FlightHudSnapshot? _gaugeReading;
    private double _gaugeClock;
    private InteriorGauges? _gaugesFor;

    /// <summary>Plan 1647: how often the mods' screen pictures are copied onto the room's screens.</summary>
    public const double ModScreenHertz = 5.0;

    private double _modScreenClock = double.MaxValue;
    private readonly Dictionary<(int Prop, string Transform), (ImageTexture Texture, int Version)> _modScreens = new();
    private InteriorNodes? _modScreensFor;

    /// <summary>Plan 1647: screens the mods drew onto (count of model objects that show a mod picture now), for checks.</summary>
    public int ModScreensShown => _modScreens.Count;

    /// <summary>
    /// Plan 1647: the pictures the native mod layer's cockpit screens drew (RasterPropMonitor) go onto the screen objects of the room's props: the
    /// prop by its place in the space's PROP list, the object by the name the mod gives, its meshes drawn unshaded with the picture. A picture is copied
    /// again only when the mod drew into it. Nothing when the layer is off or no mod draws a screen here.
    /// </summary>
    private void TickModScreens(double deltaSeconds)
    {
        if (_interior is not { } room || Periapsis.Sim.World.ExternalModules.Provider is not { } provider)
            return;
        if (!ReferenceEquals(_modScreensFor, room))
        {
            _modScreens.Clear();
            _modScreensFor = room;
            _modScreenClock = double.MaxValue;
        }
        _modScreenClock += deltaSeconds;
        if (_modScreenClock < 1.0 / ModScreenHertz)
            return;
        _modScreenClock = 0;
        IReadOnlyList<Periapsis.Sim.World.ExternalIvaScreen> screens;
        try
        {
            screens = provider.IvaScreens();
        }
        catch (Exception e)
        {
            GD.PushWarning("[modhost-native] IVA screens: " + e.Message);
            return;
        }
        foreach (var screen in screens)
        {
            if (screen.PropIndex < 0 || screen.PropIndex >= room.PropHolders.Count || room.PropHolders[screen.PropIndex] is not { } holder || !GodotObject.IsInstanceValid(holder))
                continue;
            var key = (screen.PropIndex, screen.TransformName);
            if (_modScreens.TryGetValue(key, out var shown) && shown.Version == screen.Version)
                continue;
            var image = Image.CreateFromData(screen.Width, screen.Height, false, Image.Format.Rgba8, screen.Rgba);
            if (shown.Texture is { } existing && existing.GetWidth() == screen.Width && existing.GetHeight() == screen.Height)
            {
                existing.Update(image);
                _modScreens[key] = (existing, screen.Version);
                continue;
            }
            var target = InteriorNodes.FindModelNode(holder, screen.TransformName);
            if (target is null)
                continue;
            var texture = ImageTexture.CreateFromImage(image);
            var material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoTexture = texture };
            var meshes = target is MeshInstance3D self ? new List<Node> { self } : new List<Node>();
            meshes.AddRange(target.FindChildren("*", "MeshInstance3D", true, false));
            foreach (var node in meshes)
                if (node is MeshInstance3D mesh)
                    mesh.MaterialOverride = material;
            _modScreens[key] = (texture, screen.Version);
        }
    }

    private void TickGauges(double deltaSeconds)
    {
        if (_interior is not { Gauges.Count: > 0 } room)
            return;
        var fresh = !ReferenceEquals(_gaugesFor, room.Gauges);
        if (NavballAssets?.Invoke() is { } navballAssets)
            room.Gauges.SetNavballLook(navballAssets, NavballSharp?.Invoke() ?? true);
        _gaugeClock += deltaSeconds;
        if (fresh || _gaugeClock >= 1.0 / GaugeHertz)
        {
            _gaugeClock = 0;
            _gaugeReading = _session.BuildFlightHudSnapshot();
        }
        if (_gaugeReading is { } reading)
        {
            room.Gauges.Update(reading, _session.CurrentControls, deltaSeconds, fresh);
            _gaugesFor = room.Gauges;
        }
    }

    private void TickFigures(double deltaSeconds)
    {
        var mood = _mood();
        foreach (var seated in _figures)
            seated.Accumulated += deltaSeconds;
        var budget = FiguresPerFrame;
        // The viewer's own first, then whoever has waited longest.
        foreach (var seated in _figures.OrderByDescending(f => f.Seat.PersonName == _person ? double.MaxValue : f.Accumulated))
        {
            if (budget == 0)
                break;
            var viewer = seated.Seat.PersonName == _person;
            if (!viewer && seated.Accumulated < 1.0 / FigureHertz)
                continue;
            if (viewer && seated.Accumulated < 1.0 / FigureHertz)
                continue;
            seated.Figure.PortraitTick((float)Math.Min(seated.Accumulated, 0.25), mood);
            seated.Accumulated = 0;
            budget--;
        }
    }

    private void PlaceCamera()
    {
        if (SeatPose() is not { } seatPose)
            return;
        var windowPose = _window >= 0 && _interior is { } interior && _window < interior.Windows.Count && interior.Windows[_window] is { Usable: true } w ? w.CameraPose() : (Transform3D?)null;
        PlaceCamera(seatPose, windowPose);
    }

    /// <summary>The pose of the seat's eye now, with the head turn (null before a seat is entered).</summary>
    public Transform3D? SeatPose()
    {
        Transform3D? frame = null;
        var offset = Vector3.Zero;
        if (_seats.Count > SeatIndex && SeatIndex >= 0)
        {
            var seat = _seats[SeatIndex];
            var definition = SpaceOf(seat.PartName);
            if (definition is not null && definition.Seats.Count > seat.SeatIndex)
            {
                var e = definition.Seats[seat.SeatIndex].EyeOffset;
                offset = new Vector3(e[0], e[1], e[2]);
            }
            var seated = _figures.FirstOrDefault(s => s.Seat.PersonName == seat.PersonName);
            if (seated is not null && seated.Figure.NodeNamed(EyeNodeName) is { } eye)
                frame = eye.GlobalTransform;
            else if (_interior is not null && _interior.SeatNodes.Count > seat.SeatIndex && _interior.SeatNodes[seat.SeatIndex] is { } seatNode && GodotObject.IsInstanceValid(seatNode))
            {
                // No figure yet: the eye is where the figure's own eye node would be from its seat transform (the prefab's node, model numbers).
                frame = seatNode.GlobalTransform * GodotFrames.ModelNodeTransform(new Vector3(0f, 0.602f, 0.154f), Quaternion.Identity, Vector3.One);
            }
        }
        if (frame is not { } g)
            return null;
        return EyePose(g, offset, _yaw, _pitch);
    }

    private void PlaceCamera(Transform3D seatPose, Transform3D? windowPose)
    {
        var target = windowPose ?? seatPose;
        var targetFov = windowPose is null ? _fov : IvaLookRules.DefaultFovDegrees;
        var shown = target;
        var shownFov = targetFov;
        if (_blend < 1.0 && _shown is not null && _interior is { } room)
        {
            // The move between the seat and a window: from where the camera was when it began to the target, both in the room's frame, eased.
            var fraction = Math.Clamp(_blend, 0.0, 1.0);
            var eased = (float)(fraction * fraction * (3.0 - 2.0 * fraction));
            var toLocal = room.Root.GlobalTransform.AffineInverse();
            var toBasis = toLocal.Basis;
            var end = (Origin: toLocal * target.Origin, Forward: (toBasis * (-target.Basis.Z)).Normalized(), Up: (toBasis * target.Basis.Y).Normalized());
            var from = _blendFrom;
            var origin = from.Origin.Lerp(end.Origin, eased);
            var forward = from.Forward.Slerp(end.Forward, eased);
            var up = from.Up.Slerp(end.Up, eased);
            var world = room.Root.GlobalTransform;
            var f = (world.Basis * forward).Normalized();
            var u = (world.Basis * up).Normalized();
            shown = new Transform3D(Basis.LookingAt(f, u), world * origin);
            shownFov = _blendFromFov + (targetFov - _blendFromFov) * eased;
        }
        _camera.FirstPersonPose = DebugPose ?? shown;
        _camera.Fov = (float)shownFov;
        _shownFov = shownFov;
        RememberShown(shown);
    }

    private double _shownFov = IvaLookRules.DefaultFovDegrees;

    /// <summary>Keeps the camera's pose in the room's frame, the start of the next move.</summary>
    private void RememberShown(Transform3D pose)
    {
        if (_interior is not { } room || !GodotObject.IsInstanceValid(room.Root))
            return;
        var toLocal = room.Root.GlobalTransform.AffineInverse();
        _shown = (toLocal * pose.Origin, (toLocal.Basis * (-pose.Basis.Z)).Normalized(), (toLocal.Basis * pose.Basis.Y).Normalized());
    }

    private void ResetWindow()
    {
        SetHover(-1);
        _window = -1;
        _blend = 1.0;
        _shown = null;
    }

    private void StartMove()
    {
        if (_shown is { } shown)
        {
            _blendFrom = shown;
            _blendFromFov = _shownFov;
            _blend = 0.0;
        }
    }

    /// <summary>Moves the camera to window camera <paramref name="index"/> of the built room (a double-click on its collider). False when there is no such usable window.</summary>
    public bool ToWindow(int index)
    {
        if (!Active || _interior is null || index < 0 || index >= _interior.Windows.Count || !_interior.Windows[index].Usable)
            return false;
        if (index == _window)
            return true;
        StartMove();
        _window = index;
        SetHover(-1);
        return true;
    }

    /// <summary>Moves the camera back to the seat's eye (a double-click, or the camera key).</summary>
    public void ToSeat()
    {
        if (_window < 0)
            return;
        StartMove();
        _window = -1;
    }

    /// <summary>The window whose collider the ray (<paramref name="origin"/>, unit <paramref name="direction"/>, world space) hits first, or -1; <paramref name="distance"/> is how far along it.</summary>
    public int PickWindow(Vector3 origin, Vector3 direction, out double distance)
    {
        distance = double.MaxValue;
        var best = -1;
        if (_interior is null)
            return best;
        foreach (var window in _interior.Windows)
        {
            if (window.TryHit(origin, direction, out var d) && d < distance)
            {
                distance = d;
                best = window.Index;
            }
        }
        return best;
    }

    private (Vector3 Origin, Vector3 Direction) MouseRay(Vector2 screen) => (_camera.ProjectRayOrigin(screen), _camera.ProjectRayNormal(screen));

    private void SetHover(int index)
    {
        if (index == _hover)
            return;
        if (_interior is { } interior)
        {
            if (_hover >= 0 && _hover < interior.Windows.Count)
                interior.Windows[_hover].Hover = false;
            if (index >= 0 && index < interior.Windows.Count)
                interior.Windows[index].Hover = true;
        }
        _hover = index;
        UpdateCursor();
    }

    private void UpdateCursor()
    {
        var hand = _hover >= 0 || _overClickable;
        if (hand != _handCursor)
        {
            _handCursor = hand;
            Input.SetDefaultCursorShape(hand ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
        }
    }

    /// <summary>The hover of this frame: the window under the mouse, none while the head is being turned.</summary>
    private void UpdateHover()
    {
        if (_turning || _interior is null || !IsInsideTree())
        {
            _overClickable = false;
            SetHover(-1);
            UpdateCursor();
            return;
        }
        var screen = MouseOverride ?? GetViewport().GetMousePosition();
        var (origin, direction) = MouseRay(screen);
        var window = PickWindow(origin, direction, out _);
        _overClickable = window < 0 && _window < 0 && _interior.Gauges.ClickableCount > 0 && _interior.Gauges.PickClickable(origin, direction, false) is not null;
        SetHover(window);
        UpdateCursor();
    }

    /// <summary>A double-click at <paramref name="screen"/>: on a window's collider goes to its camera, anywhere else from a window goes back to the seat.</summary>
    public void DoubleClick(Vector2 screen)
    {
        if (!Active)
            return;
        var (origin, direction) = MouseRay(screen);
        var hit = PickWindow(origin, direction, out _);
        if (hit >= 0 && hit != _window)
            ToWindow(hit);
        else if (_window >= 0)
            ToSeat();
    }

    /// <summary>
    /// The camera pose of a person at <paramref name="eyeFrame"/> (the global transform of the figure's <c>IVA EyeTransform</c> node, a model-axes node), with the seat's eye offset
    /// (model numbers) and the head turned <paramref name="yawDegrees"/> to the left and <paramref name="pitchDegrees"/> up. The person faces model +z with model +y up; both go to the world
    /// through the model map (<see cref="GodotFrames.ModelBasis"/>), which is a reflection, so the pose is built from the mapped directions, never from the node's basis alone.
    /// </summary>
    public static Transform3D EyePose(Transform3D eyeFrame, Vector3 eyeOffset, double yawDegrees, double pitchDegrees)
    {
        var f = GodotFrames.ModelBasis;
        var origin = eyeFrame * (f * eyeOffset);
        var forward = (eyeFrame.Basis * (f * new Vector3(0f, 0f, 1f))).Normalized();
        var up = (eyeFrame.Basis * (f * new Vector3(0f, 1f, 0f))).Normalized();
        forward = new Basis(up, (float)(yawDegrees * Math.PI / 180.0)) * forward;
        var right = forward.Cross(up).Normalized();
        var pitch = new Basis(right, (float)(pitchDegrees * Math.PI / 180.0));
        return new Transform3D(Basis.LookingAt(pitch * forward, pitch * up), origin);
    }

    /// <summary>How far the mouse may move between press and release for the release to count as a click, in pixels.</summary>
    public const float ClickSlopPixels = 5f;

    private Vector2 _pressAt;
    private bool _overClickable;

    /// <summary>Presses the room's button under <paramref name="screen"/>; its kind, or null when there is none.</summary>
    public string? ClickAt(Vector2 screen)
    {
        if (!Active || _interior is null || _window >= 0)
            return null;
        var (origin, direction) = MouseRay(screen);
        return _interior.Gauges.PickClickable(origin, direction, true);
    }

    /// <summary>Harness: the camera is held at a pose of the check's own (the near plane is the room's), with no seat entered.</summary>
    public bool Holding { get; set; }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Active)
            return;
        switch (@event)
        {
            // Plan 683: a double-click on a window's collider moves to its camera; another double-click (or the camera key) returns to the seat.
            case InputEventMouseButton { Pressed: true, DoubleClick: true, ButtonIndex: MouseButton.Left } click:
                DoubleClick(MouseOverride ?? click.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right or MouseButton.Left } when _window >= 0:
                _turning = false;
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } when _window >= 0:
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _turning = button.Pressed;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _turning = button.Pressed;
                // Plan 1110: a press that did not turn the head is a click on a button of the panel.
                if (button.Pressed)
                    _pressAt = button.Position;
                else if (button.Position.DistanceTo(_pressAt) < ClickSlopPixels)
                    ClickAt(MouseOverride ?? button.Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                _fov = IvaLookRules.Zoom(_fov, 1);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                _fov = IvaLookRules.Zoom(_fov, -1);
                break;
            case InputEventMouseMotion motion when _turning:
                (_yaw, _pitch) = IvaLookRules.Turn(_yaw, _pitch, motion.Relative.X, motion.Relative.Y);
                break;
        }
    }
}
