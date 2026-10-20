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

    private string DataDirectory => Path.Combine(_installRoot, "KSP_x64_Data");

    /// <summary>The camera key: the next view of <see cref="IvaCycle"/>. Returns a message for the player when there is nothing to see, else null.</summary>
    public string? Cycle()
    {
        if (_session.PrimaryKind != VesselKind.Craft)
            return Active ? Leave() : "A person outside has no seat to look out of";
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
        if (_builtPartId != seat.PartInstanceId || !IsBuilt())
            BuildFor(seat);
        // The viewer's own figure is made now (the eye is on it); the others one a frame.
        EnsureFigure(seat);
        QueueOthers(seat);
        UpdateHeads();
        LastEnterMilliseconds = (Time.GetTicksUsec() - started) / 1000.0;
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
        FreeInterior();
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
        _models ??= new ModelBuilder(new TextureCache(_log)) { SkipDepthMask = true };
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
        var female = _session.Roster.Find(seat.PersonName)?.Female == true;
        var actor = CrewFigureLibrary.CreatePortrait(DataDirectory, female, CrewFigureLibrary.SeedFor(seat.PersonName), _log);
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
        PlaceCamera();
        LastUpdateMicroseconds = Time.GetTicksUsec() - started;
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
            return;
        _camera.FirstPersonPose = DebugPose ?? EyePose(g, offset, _yaw, _pitch);
        _camera.Fov = (float)_fov;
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

    /// <summary>Harness: the camera is held at a pose of the check's own (the near plane is the room's), with no seat entered.</summary>
    public bool Holding { get; set; }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Active)
            return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _turning = button.Pressed;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _turning = button.Pressed;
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
