// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Diagnostics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The small ambient figures of a vessel-editor building (plan 546, <c>docs/observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md</c>): the ground crew, the mechanics and the scientists the
/// original's hangar and assembly building have walking about and working, read from the interior's own scene (<see cref="EditorAmbientCrewReader"/>: 41 figures in a hangar, 40 in an assembly
/// building, 35 waypoints), dressed and posed by the shared crew figure code (<see cref="CrewFigureActor"/>, driven here by <see cref="AmbientWalker"/> instead of the EVA clip table).
/// The vehicles are not here: the scene's own truck and elevator loops are the interior's animators (<see cref="FacilityAnimator"/>).
/// </summary>
/// <remarks>
/// <para><b>Cost.</b> A figure's pose and its CPU skin are the cost (a few hundred microseconds each), so only the figures in the camera's view are posed, at a rate that falls with distance
/// (<see cref="RateHertz"/>), and the poses of one frame stop at <see cref="TickBudgetMilliseconds"/> (the figures most overdue first). A figure out of view is hidden and not posed; its walker still
/// moves, so it is where it would be. The figures cast no shadows (small, and 41 shadow casters in every key light's map are not worth their look). <b>[H]</b></para>
/// <para>The built figures are built a few per frame after the room is ready (<see cref="StepBudgetMilliseconds"/>), the scene read and the textures decoded on a worker thread from the moment the room starts.</para>
/// </remarks>
public sealed partial class EditorAmbientFigures : Node3D
{
    /// <summary>Per-frame budget for building figures, in milliseconds (at least one figure a frame).</summary>
    public const double StepBudgetMilliseconds = 6.0;

    /// <summary>The same while the loading screen is up.</summary>
    public const double LoadingBudgetMilliseconds = 40.0;

    /// <summary>Per-frame budget for posing figures, in milliseconds (at least one figure a frame).</summary>
    public const double TickBudgetMilliseconds = 2.5;

    /// <summary>Beyond this distance from the camera a figure is hidden, metres.</summary>
    public const double HideMetres = 150.0;

    /// <summary>The radius of the sphere tested against the view's planes, metres (a figure is a metre tall; the margin keeps one at the edge from popping).</summary>
    public const float CullRadiusMetres = 2.0f;

    /// <summary>How often a figure is posed at a distance from the camera: clips are authored at 24 frames a second. <b>[H]</b></summary>
    public static double RateHertz(double distance) => distance <= 15.0 ? 30.0 : distance <= 40.0 ? 20.0 : distance <= 80.0 ? 10.0 : 5.0;

    private sealed class Figure
    {
        public EditorAmbientActor Actor = null!;
        public CrewFigureActor Node = null!;
        public AmbientWalker Walker = null!;
        public double Owed;
        public int AppliedVersion = -1;
        public bool Shown = true;
        public double Distance;
        public bool Wanted;
        public double Priority;
        public (double X, double Z, double Yaw) Written = (double.NaN, 0, 0);
    }

    private readonly string _dataDirectory;
    private readonly EditorFacility _facility;
    private readonly int _tier;
    private readonly Action<string> _log;
    private Task<Periapsis.Data.Scene.EditorAmbientCrew?>? _read;
    private readonly List<Figure> _figures = new();
    private readonly Queue<EditorAmbientActor> _toBuild = new();
    private readonly HashSet<string> _missingClips = new(StringComparer.Ordinal);
    private ulong _startedMs;
    private int _stage;

    public EditorAmbientFigures(string dataDirectory, EditorFacility facility, int tier, Action<string> log)
    {
        _dataDirectory = dataDirectory;
        _facility = facility;
        _tier = tier;
        _log = log;
        Name = "AmbientCrew";
    }

    /// <summary>The data the figures were made from, or null until the read finished (or when the scene has none).</summary>
    public Periapsis.Data.Scene.EditorAmbientCrew? Crew { get; private set; }

    /// <summary>Figures built so far.</summary>
    public int Built => _figures.Count;

    /// <summary>True once every figure is built (or the read found none).</summary>
    public bool Done => _stage >= 2;

    /// <summary>Figures drawn this frame (in view and near enough).</summary>
    public int ShownCount { get; private set; }

    /// <summary>Figures posed in the last frame, and the microseconds that took.</summary>
    public int PosedLastFrame { get; private set; }

    public ulong PoseMicrosecondsLastFrame { get; private set; }

    /// <summary>How many distinct clip names a walker asked for that its kind's list does not have (expected 0).</summary>
    public int MissingClipCount => _missingClips.Count;

    /// <summary>Walkers run this many times faster than the clock (harness: to see the figures move far in a short run). 1 in the game.</summary>
    public double TimeScale { get; set; } = 1.0;

    /// <summary>Seconds from the start of the read to the last figure built (0 before).</summary>
    public double ReadySeconds { get; private set; }

    /// <summary>The figures' state for the harness: name, kind, position in the crew root's frame, heading, walking, the clip asked for, whether it is drawn.</summary>
    public IEnumerable<(string Name, string Kind, double X, double Z, double Yaw, bool Walking, string Clip, bool Shown, int Waypoints)> Snapshot()
    {
        foreach (var f in _figures)
            yield return (f.Actor.Name, f.Actor.Kind.Name, f.Walker.X, f.Walker.Z, f.Walker.Yaw, f.Walker.Walking, f.Walker.Request.Clip, f.Shown, f.Actor.Waypoints.Count);
    }

    /// <summary>The figure nodes (harness).</summary>
    public IEnumerable<CrewFigureActor> Nodes()
    {
        foreach (var f in _figures)
            yield return f.Node;
    }

    /// <summary>Starts reading the scene and decoding the textures on a worker thread.</summary>
    public void Begin()
    {
        _startedMs = Time.GetTicksMsec();
        _read = Task.Run(() =>
        {
            var crew = EditorAmbientCrewReader.Read(_dataDirectory, _facility, _tier);
            if (crew is null)
                return null;
            foreach (var kind in crew.Kinds)
                CrewFigureLibrary.PrepareTextures(_dataDirectory, kind.Model, _log);
            return crew;
        });
    }

    public override void _Process(double delta)
    {
        if (_stage == 0)
        {
            if (_read is not { IsCompleted: true } done)
                return;
            _read = null;
            Start(done);
            return;
        }
        if (_stage == 1)
        {
            var budget = (ulong)((Ui.LoadingScreen.Current is not null ? LoadingBudgetMilliseconds : StepBudgetMilliseconds) * 1000.0);
            var deadline = Time.GetTicksUsec() + budget;
            using (FrameProfiler.Begin("ed.ambient-build"))
            {
                do
                {
                    if (_toBuild.Count == 0)
                        break;
                    BuildFigure(_toBuild.Dequeue());
                }
                while (Time.GetTicksUsec() < deadline);
            }
            if (_toBuild.Count == 0)
                Finished();
            return;
        }
        using var scope = FrameProfiler.Begin("ed.ambient");
        Run(Math.Min(delta, 0.1) * TimeScale, delta);
    }

    private void Start(Task<Periapsis.Data.Scene.EditorAmbientCrew?> done)
    {
        if (done.IsFaulted)
        {
            _log($"[Periapsis.Godot] editor ambient crew failed to read: {done.Exception?.GetBaseException().Message}");
            _stage = 2;
            return;
        }
        if (done.Result is not { } data)
        {
            _log($"[Periapsis.Godot] editor ambient crew: no crew in the scene for {_facility} tier {_tier}");
            _stage = 2;
            return;
        }
        Crew = data;
        var transform = Transform3D.Identity;
        foreach (var link in Crew.RootChain)
        {
            transform *= GodotFrames.ModelNodeTransform(
                new Vector3(link.Position[0], link.Position[1], link.Position[2]),
                new Quaternion(link.Rotation[0], link.Rotation[1], link.Rotation[2], link.Rotation[3]),
                new Vector3(link.Scale[0], link.Scale[1], link.Scale[2]));
        }
        Transform = transform;
        foreach (var actor in Crew.Actors)
            _toBuild.Enqueue(actor);
        _stage = 1;
    }

    private void BuildFigure(EditorAmbientActor actor)
    {
        var node = CrewFigureLibrary.BuildFromModel(_dataDirectory, actor.Kind.Model, _log);
        node.TableOff = true;
        node.Name = actor.Name + (_figures.Count + 1).ToString(CultureInfo.InvariantCulture);
        AddChild(node);
        // After it is in the tree: a node that overrides _Process has it switched on when it becomes ready, so a call before AddChild is undone (the figure and its skin would run every frame, 41 times over).
        node.SetProcess(false);
        node.Skin?.SetProcess(false);
        Prepare(node);
        var route = new List<(double X, double Z)>(actor.Waypoints.Count);
        foreach (var index in actor.Waypoints)
        {
            var w = Crew!.Waypoints[index];
            route.Add((w.X, w.Z));
        }
        var model = actor.Kind.Model;
        var clips = AmbientClipSet.From(model.ClipOrder, name => model.Clips.TryGetValue(name, out var clip) ? clip.Length : 0.0);
        var walker = new AmbientWalker(_figures.Count * 7919 + 13, actor.X, actor.Z, actor.Yaw, actor.Field0, route, clips);
        var figure = new Figure { Actor = actor, Node = node, Walker = walker };
        _figures.Add(figure);
        Place(figure);
    }

    /// <summary>The figure's layer and no shadows, on every mesh it has.</summary>
    private static void Prepare(Node node)
    {
        if (node is VisualInstance3D visual)
            visual.Layers = EditorPartModels.EditorLayer;
        if (node is GeometryInstance3D geometry)
            geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (var child in node.GetChildren())
            Prepare(child);
    }

    private void Finished()
    {
        _stage = 2;
        ReadySeconds = (Time.GetTicksMsec() - _startedMs) / 1000.0;
        _log($"[Periapsis.Godot] editor ambient crew ready: {_facility} tier {_tier}, {_figures.Count} figures of {Crew!.Kinds.Count} kinds, {Crew.Waypoints.Count} waypoints, "
            + $"{Crew.MalformedScripts} malformed scripts, {Crew.PrototypeMismatches} prototype mismatches, {ReadySeconds.ToString("F1", CultureInfo.InvariantCulture)} s");
    }

    private void Place(Figure f)
    {
        var w = f.Walker;
        if (Math.Abs(w.X - f.Written.X) < 1e-6 && Math.Abs(w.Z - f.Written.Z) < 1e-6 && Math.Abs(w.Yaw - f.Written.Yaw) < 1e-6)
            return;
        f.Written = (w.X, w.Z, w.Yaw);
        var half = (float)(w.Yaw * 0.5);
        f.Node.Transform = GodotFrames.ModelNodeTransform(
            new Vector3((float)w.X, f.Actor.Y, (float)w.Z),
            new Quaternion(0f, Mathf.Sin(half), 0f, Mathf.Cos(half)),
            Vector3.One);
    }

    private static bool Outside(Godot.Collections.Array<Plane> planes, Vector3 centre, float radius)
    {
        foreach (var plane in planes)
        {
            if (plane.DistanceTo(centre) > radius)
                return true;
        }
        return false;
    }

    private void Run(double simDelta, double frameDelta)
    {
        foreach (var f in _figures)
            f.Walker.Update(simDelta);

        var camera = GetViewport()?.GetCamera3D();
        var planes = camera?.GetFrustum();
        var cameraPosition = camera?.GlobalPosition ?? Vector3.Zero;
        var toWorld = GlobalTransform;
        var wanted = new List<Figure>();
        var shown = 0;
        foreach (var f in _figures)
        {
            var visible = true;
            if (camera is not null && planes is not null)
            {
                var centre = toWorld * GodotFrames.ModelNodeTransform(new Vector3((float)f.Walker.X, f.Actor.Y + 0.5f, (float)f.Walker.Z), Quaternion.Identity, Vector3.One).Origin;
                f.Distance = cameraPosition.DistanceTo(centre);
                visible = f.Distance < HideMetres && !Outside(planes, centre, CullRadiusMetres);
            }
            if (visible != f.Shown)
            {
                f.Shown = visible;
                f.Node.Visible = visible;
                if (!visible)
                    f.AppliedVersion = -1;
            }
            if (!visible)
            {
                f.Owed = 0.0;
                continue;
            }
            shown++;
            Place(f);
            f.Owed += frameDelta * TimeScale;
            var interval = 1.0 / RateHertz(f.Distance);
            if (f.Owed >= interval || f.AppliedVersion < 0)
            {
                f.Priority = f.AppliedVersion < 0 ? double.MaxValue : f.Owed / interval;
                wanted.Add(f);
            }
        }
        ShownCount = shown;
        wanted.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        var started = Time.GetTicksUsec();
        var posed = 0;
        foreach (var f in wanted)
        {
            var request = f.Walker.Request;
            if (f.AppliedVersion != request.Version)
            {
                var fade = f.AppliedVersion < 0 ? 0f : (float)request.FadeSeconds;
                if (!f.Node.ForceClip(request.Clip, request.Loop, fade) && _missingClips.Add(request.Clip))
                    _log($"[Periapsis.Godot] editor ambient crew: {f.Actor.Kind.Name} has no clip '{request.Clip}'");
                f.AppliedVersion = request.Version;
            }
            f.Node.Tick((float)Math.Min(f.Owed, 0.25));
            f.Owed = 0.0;
            posed++;
            if ((Time.GetTicksUsec() - started) / 1000.0 > TickBudgetMilliseconds)
                break;
        }
        PosedLastFrame = posed;
        PoseMicrosecondsLastFrame = Time.GetTicksUsec() - started;
        FrameProfiler.Add("ed.ambient-pose", PoseMicrosecondsLastFrame / 1000.0);
    }
}
