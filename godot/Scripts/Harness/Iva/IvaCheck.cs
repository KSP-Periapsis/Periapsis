// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Iva;

/// <summary>
/// The <c>iva</c> scenario (plan 403). Run with <c>-site pad</c> and a crewed craft (<c>-craft</c>): the Mk1 Command Pod, the Mk1 Cockpit and the Mk1-3 Pod are the three it was made for.
/// The camera key is pressed through the real input path; each occupied seat is entered in turn (front, left, right and down looks and a picture of each), then the key steps back to the external
/// view. Read: the interior's own counts (meshes, props placed and missing, lights, seats found), whether the eye is inside the room, the exterior model hidden, one figure per occupied seat of
/// the part with the viewer's head hidden, the build and entry times, the frame cost with the view on, and that the part is as it was (the clone shown, no interior node left) after the last step out.
/// Pictures: <c>iva-external.png</c> and <c>iva-s&lt;n&gt;-&lt;look&gt;.png</c>, <c>iva-after.png</c>.
/// </summary>
public sealed partial class IvaCheck
{
    public const string Scenario = "iva";

    /// <summary>The longest the scenario runs, simulated seconds.</summary>
    public const double ScenarioSeconds = 120.0;

    /// <summary>
    /// The <c>iva-spaces</c> scenario: every crewed part's internal space of the install built on its own (no craft needed), a figure in its first seat, a picture from that seat's eye, and the
    /// counts of what was built: the coverage of <c>docs/32-internal-spaces.md</c>.
    /// </summary>
    public const string SpacesScenario = "iva-spaces";

    /// <summary>
    /// The <c>iva-windows</c> scenario (plan 683): in the first seat, every window collider of the room is aimed at (the ray must hit that collider or one nearer), double-clicked through the
    /// real event path, and the camera must settle on the window camera node's own pose; the camera key then returns to the seat's eye. Pictures: <c>iva-window-hover.png</c> (the hover
    /// highlight) and <c>iva-window-&lt;n&gt;.png</c> (the view from a window camera).
    /// </summary>
    public const string WindowsScenario = "iva-windows";

    public static bool IsScenario(string? scenario) =>
        string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase) || string.Equals(scenario, SpacesScenario, StringComparison.OrdinalIgnoreCase) || string.Equals(scenario, WindowsScenario, StringComparison.OrdinalIgnoreCase) || string.Equals(scenario, GaugesScenario, StringComparison.OrdinalIgnoreCase);

    private static readonly (string Name, double Yaw, double Pitch)[] Looks = { ("front", 0, 0), ("left", 75, 0), ("right", -75, 0), ("down", 0, -50), ("up", 0, 45) };

    private readonly DemoFreePlaySession _session;
    private readonly IvaView _view;
    private readonly FlightInput _input;
    private readonly Hud _hud;
    private readonly OrbitCamera _camera;
    private readonly VesselNodes _vessel;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<Dictionary<string, object?>> _steps = new();
    private readonly List<string> _problems = new();
    private readonly Queue<(int Wait, Action Act)> _queue = new();
    private int _wait = 90;
    private bool _planned;
    private int _seatCount;
    private int _framesTimed;
    private ulong _updateTotal;
    private ulong _updateWorst;
    private int _nodesBefore;
    private double _wallBefore;
    private double _externalWallStart;
    private double _externalWallMsPerFrame;
    private Vector3 _externalBack = Vector3.Back;

    /// <summary>True when a held value failed.</summary>
    public bool Failed { get; private set; }

    private readonly string _scenario;
    private readonly string _installRoot;
    private readonly Action<string> _log;

    public IvaCheck(string scenario, string installRoot, Action<string> log, DemoFreePlaySession session, IvaView view, FlightInput input, Hud hud, OrbitCamera camera, VesselNodes vessel, Action finish, Action<string> saveShot, string outDir)
    {
        _scenario = scenario;
        _installRoot = installRoot;
        _log = log;
        _session = session;
        _view = view;
        _input = input;
        _hud = hud;
        _camera = camera;
        _vessel = vessel;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    private void Press() => _input.Apply(new FlightKeyState { CycleIva = true }, Harness.FixedStepSeconds);

    private void Shot(string name) => _saveShot(Path.Combine(_outDir, name + ".png"));

    private void Plan()
    {
        _planned = true;
        _nodesBefore = CountNodes(_vessel.Root);
        _queue.Enqueue((2, () =>
        {
            _hud.Visible = true;
            _externalBack = _camera.GlobalBasis.Z;
            Shot("iva-external");
            _externalWallStart = Time.GetTicksMsec();
            _steps.Add(new Dictionary<string, object?> { ["step"] = "external", ["active"] = _view.Active, ["nodesBefore"] = _nodesBefore });
        }));
        // The external frame, for the cost of the view against it: 90 frames of the craft as the player sees it, the wall time per frame.
        _queue.Enqueue((90, () => { }));
        // First press: enters seat 0 and tells how many seats there are; each seat's steps are queued when the one before is done.
        _queue.Enqueue((1, () =>
        {
            _externalWallMsPerFrame = (Time.GetTicksMsec() - _externalWallStart) / 92.0;
            Press();
            _seatCount = _view.Seats.Count;
            if (_seatCount == 0)
            {
                Problem("the camera key found no occupied seat in a part with an interior");
                PlanTail();
                return;
            }
            PlanSeat(0);
        }));
    }

    private void PlanSeat(int seat)
    {
        // Wait for the seated figures (one is built a frame) and the first redraw.
        _queue.Enqueue((45, () => _hud.Visible = false));
        if (seat == 0 && Periapsis.Sim.World.ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider native)
        {
            // Plan 1647: a cockpit whose props carry a mod's screens (RasterPropMonitor): its first update comes 60 frames after its start, then a
            // menu page with text is shown on every screen (as a press on its page button would), and the pictures go onto the room's screens.
            _queue.Enqueue((120, () =>
            {
                _view.SetLook(0, -20);
                _steps.Add(new Dictionary<string, object?> { ["step"] = "mod-screens-default", ["shown"] = _view.ModScreensShown, ["screens"] = native.IvaScreens().Count });
            }));
            _queue.Enqueue((4, () => Shot("iva-mod-screens-default")));
            _queue.Enqueue((2, () => _steps.Add(new Dictionary<string, object?> { ["step"] = "mod-screens-page", ["switched"] = native.ShowScreenPage(System.Environment.GetEnvironmentVariable("PERIAPSIS_IVA_MOD_PAGE") ?? "menuFlight") })));
            _queue.Enqueue((30, () =>
            {
                var screens = native.IvaScreens();
                var lit = screens.Count(s => s.Rgba.Where((_, i) => i % 4 == 0).Distinct().Count() > 2);
                _steps.Add(new Dictionary<string, object?> { ["step"] = "mod-screens", ["shown"] = _view.ModScreensShown, ["screens"] = screens.Count, ["screensWithContent"] = lit });
                if (_view.ModScreensShown == 0)
                    Problem("no mod screen picture was put on the room's screens");
            }));
            _queue.Enqueue((4, () => Shot("iva-mod-screens")));
            _queue.Enqueue((1, () =>
            {
                _view.SetLook(0, -42);
                _view.SetFov(26);
            }));
            _queue.Enqueue((6, () => Shot("iva-mod-screens-close")));
            _queue.Enqueue((1, () =>
            {
                _view.SetLook(0, 0);
                _view.SetFov(IvaLookRules.DefaultFovDegrees);
            }));
        }
        if (seat == 0)
        {
            // The room seen from outside it: through the part's own model drawn see-through, from the side, the other side and above, and bare (how the room sits in its hull).
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_IVA_TINT_SEATS") == "1" && _view.Interior is { } tinted)
            {
                // Diagnostic: the seat meshes red, so where the room puts its seats shows against where the figures sit.
                var red = new StandardMaterial3D { AlbedoColor = new Color(1, 0, 0), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
                foreach (var node in tinted.Root.FindChildren("*", "MeshInstance3D", true, false))
                {
                    if (node is MeshInstance3D mesh && mesh.GetParent()?.GetParent()?.GetParent() is { } g && g.HasMeta(ModelBuilder.ModelNodeNameMeta) && g.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString().StartsWith("seat", StringComparison.OrdinalIgnoreCase)
                        || node is MeshInstance3D m2 && m2.GetParent() is { } p && p.HasMeta(ModelBuilder.ModelNodeNameMeta) && p.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() == "Seat002")
                        ((MeshInstance3D)node).MaterialOverride = red;
                }
            }
            // Axes are the part's own: +x, +z (model numbers) and the nose (+y); a view looks at the room's centre from that side with the nose up (the top view with +z up).
            var views = new (string Label, int Axis, float Ghost, float Hull, double Distance)[]
            {
                ("ghost-x", 0, 0.8f, 1f, 4.0), ("ghost-z", 1, 0.8f, 1f, 4.0), ("ghost-nose", 2, 0.8f, 1f, 4.0), ("ghost-minus-x", 3, 0.8f, 1f, 4.0), ("ghost-minus-z", 4, 0.8f, 1f, 4.0),
                ("room-x", 0, 0f, 0f, 3.0), ("room-z", 1, 0f, 0f, 3.0), ("room-nose", 2, 0f, 0f, 3.0), ("room-minus-x", 3, 0f, 0f, 3.0), ("room-minus-z", 4, 0f, 0f, 3.0),
            };
            foreach (var v in views)
            {
                var view = v;
                _queue.Enqueue((5, () =>
                {
                    var origin = _view.Interior?.Root.GlobalPosition ?? Vector3.Zero;
                    var holder = _view.Interior?.Root.GetParent() as Node3D;
                    var basis = holder?.GlobalBasis ?? Basis.Identity;
                    var f = GodotFrames.ModelBasis;
                    Vector3 Axis(float x, float y, float z) => (basis * (f * new Vector3(x, y, z))).Normalized();
                    var nose = Axis(0, 1, 0);
                    var dir = view.Axis switch { 0 => Axis(1, 0, 0), 1 => Axis(0, 0, 1), 2 => nose, 3 => Axis(-1, 0, 0), _ => Axis(0, 0, -1) };
                    var upLook = view.Axis == 2 ? Axis(0, 0, 1) : nose;
                    var eye = origin + dir * (float)view.Distance;
                    _view.DebugPose = new Transform3D(Basis.LookingAt((origin - eye).Normalized(), upLook), eye);
                    _view.SetHullShown(view.Hull > 0f);
                    _view.SetHullGhost(view.Ghost);
                }));
                _queue.Enqueue((6, () => Shot("iva-outside-" + view.Label)));
            }
            _queue.Enqueue((2, () =>
            {
                _view.DebugPose = null;
                _view.SetHullGhost(0f);
                _view.SetHullShown(false);
            }));
        }
        foreach (var (name, yaw, pitch) in Looks)
        {
            var look = (name, yaw, pitch);
            _queue.Enqueue((4, () => _view.SetLook(look.yaw, look.pitch)));
            _queue.Enqueue((4, () =>
            {
                // Only the first seat is pictured at every look; the others from the front (a 16-seat cabin would be 80 pictures).
                if (seat == 0 || look.name == "front")
                    Shot($"iva-s{seat + 1}-{look.name}");
                if (look.name == "front")
                    _steps.Add(Read(seat));
            }));
        }
        if (seat == 0)
        {
            // A vessel rebuilt under the view (the interior goes with its part's holder): the next frames build it again, the same person in the same seat, the hull hidden, nobody ticked on freed nodes.
            _queue.Enqueue((1, () => _view.DropInterior()));
            _queue.Enqueue((30, () =>
            {
                var again = Read(0);
                again["step"] = "rebuilt";
                again["interiorBuilt"] = _view.Interior is not null;
                _steps.Add(again);
                if (_view.Interior is null || !_view.Active)
                    Problem("the view did not build the interior again after it was lost");
            }));
        }
        _queue.Enqueue((2, () =>
        {
            _view.SetLook(0, 0);
            if (seat + 1 < _seatCount)
            {
                Press();
                PlanSeat(seat + 1);
            }
            else
                PlanTail();
        }));
    }

    private void PlanTail()
    {
        // The seats are done; time the frame with the view on, then step out with the key.
        _queue.Enqueue((1, () =>
        {
            _updateTotal = 0;
            _updateWorst = 0;
            _framesTimed = 0;
            _wallBefore = Time.GetTicksMsec();
        }));
        _queue.Enqueue((120, () => { }));
        _queue.Enqueue((1, () =>
        {
            _hud.Visible = true;
            Shot("iva-hud");
            _hud.Visible = false;
            Summarise();
            Press(); // from the last seat: the external view
        }));
        _queue.Enqueue((8, () =>
        {
            _hud.Visible = true;
            Shot("iva-after");
            _steps.Add(new Dictionary<string, object?>
            {
                ["step"] = "after",
                ["active"] = _view.Active,
                ["interiorFreed"] = _view.Interior is null,
                ["nodesAfter"] = CountNodes(_vessel.Root),
                ["nodesBefore"] = _nodesBefore,
                ["cameraNear"] = _camera.Near,
                ["cameraFov"] = _camera.Fov,
            });
        }));
        _queue.Enqueue((2, () => _finish()));
    }

    // ---- iva-windows (plan 683) ----

    private readonly List<Dictionary<string, object?>> _windowRows = new();
    private Vector3 _seatEye;

    private void PlanWindows()
    {
        _planned = true;
        _hud.Visible = false;
        _queue.Enqueue((45, () => Press()));
        _queue.Enqueue((45, () =>
        {
            _seatEye = _camera.GlobalPosition;
            if (_view.Interior is not { } interior)
            {
                Problem("no interior built");
                return;
            }
            var windows = interior.Windows;
            _windowRows.Add(new Dictionary<string, object?>
            {
                ["step"] = "room",
                ["space"] = interior.Space.Name,
                ["switches"] = windows.Count,
                ["usable"] = windows.Count(w => w.Usable),
                ["colliderNodes"] = windows.Count(w => w.Collider is not null),
                ["cameraNodes"] = windows.Count(w => w.Camera is not null),
                ["shapes"] = windows.Select(w => w.Shapes.Count).ToList(),
            });
            if (windows.Count != interior.Space.CameraSwitches.Count)
                Problem("a camera switch has no window entry");
            if (!windows.Any(w => w.Usable))
                Problem("the room has no usable window");
            var shots = 0;
            foreach (var window in windows.Where(w => w.Usable))
            {
                var w = window;
                var number = shots++;
                var first = number == 0;
                // The head is turned to the collider (as the player's would be), so it is on screen for the mouse.
                _queue.Enqueue((4, () =>
                {
                    var local = _camera.GlobalBasis.Inverse() * (w.Centre() - _camera.GlobalPosition).Normalized();
                    var yaw = Mathf.RadToDeg(Math.Atan2(-local.X, -local.Z));
                    var pitch = Mathf.RadToDeg(Math.Atan2(local.Y, Math.Sqrt(local.X * local.X + local.Z * local.Z)));
                    _view.SetLook(_view.Look.Yaw + yaw, _view.Look.Pitch + pitch);
                }));
                _queue.Enqueue((3, () =>
                {
                    var centre = w.Centre();
                    var screen = _camera.UnprojectPosition(centre);
                    var onScreen = !_camera.IsPositionBehind(centre) && screen.X > 0 && screen.Y > 0 && screen.X < _camera.GetViewport().GetVisibleRect().Size.X && screen.Y < _camera.GetViewport().GetVisibleRect().Size.Y;
                    var origin = _camera.GlobalPosition;
                    var direction = (centre - origin).Normalized();
                    var hit = _view.PickWindow(origin, direction, out var hitDistance);
                    var own = w.TryHit(origin, direction, out var ownDistance);
                    var row = new Dictionary<string, object?>
                    {
                        ["step"] = "window", ["index"] = w.Index, ["collider"] = w.ColliderName, ["camera"] = w.CameraName,
                        ["centreOnScreen"] = onScreen, ["centreBehind"] = _camera.IsPositionBehind(centre), ["screenAt"] = screen.ToString("F0"), ["centreDistance"] = Math.Round(origin.DistanceTo(centre), 3), ["rayHit"] = hit, ["ownHitDistance"] = own ? Math.Round(ownDistance, 3) : -1.0, ["hitDistance"] = Math.Round(hitDistance, 3),
                    };
                    _windowRows.Add(row);
                    // The aimed-at collider must be hit, or one nearer than it (windows that overlap along the ray).
                    if (!own || hit < 0 || (hit != w.Index && hitDistance > ownDistance + 1e-4f))
                        Problem($"window {w.Index}: a ray at its centre hit {hit} at {hitDistance:0.000}, its own at {(own ? ownDistance : -1f):0.000}");
                    if (!onScreen)
                    {
                        row["viaDoubleClick"] = false;
                        _view.ToWindow(w.Index);
                        return;
                    }
                    row["viaDoubleClick"] = true;
                    // The real path: the mouse over the collider, then a double-click event at it.
                    _view.MouseOverride = screen;
                    row["screen"] = screen.ToString("F0");
                }));
                _queue.Enqueue((3, () =>
                {
                    var row = _windowRows.Last();
                    if (row["viaDoubleClick"] is true)
                    {
                        row["hovered"] = _view.HoveredWindow;
                        row["highlightShown"] = w.Shapes.Any(s => s.Highlight is { Visible: true });
                        if (first)
                            Shot("iva-window-hover");
                        var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true, Position = _view.MouseOverride ?? Vector2.Zero };
                        _view._UnhandledInput(click);
                        _view.MouseOverride = null;
                        row["windowAfterClick"] = _view.WindowIndex;
                        if (_view.WindowIndex < 0)
                            Problem($"window {w.Index}: the double-click did not switch");
                        if (_view.HoveredWindow != w.Index && _view.HoveredWindow >= 0)
                            row["hoverElsewhere"] = _view.HoveredWindow;
                    }
                }));
                // The move takes 0.35 s; wait for it to settle, then compare the camera with the window camera node's own pose.
                _queue.Enqueue((45, () => { }));
                _queue.Enqueue((2, () =>
                {
                    var row = _windowRows.Last();
                    if (!_view.Active || _view.WindowIndex < 0)
                        return;
                    var expected = _view.Interior!.Windows[_view.WindowIndex].CameraPose();
                    var actual = _camera.GlobalTransform;
                    row["pose"] = _view.WindowIndex;
                    row["originError"] = Math.Round(actual.Origin.DistanceTo(expected.Origin), 5);
                    row["forwardDot"] = Math.Round((-actual.Basis.Z).Dot(-expected.Basis.Z), 6);
                    row["upDot"] = Math.Round(actual.Basis.Y.Dot(expected.Basis.Y), 6);
                    row["fov"] = Math.Round(_camera.Fov, 2);
                    row["inTransition"] = _view.InTransition;
                    if (actual.Origin.DistanceTo(expected.Origin) > 1e-3f || (-actual.Basis.Z).Dot(-expected.Basis.Z) < 0.9999f || actual.Basis.Y.Dot(expected.Basis.Y) < 0.9999f)
                        Problem($"window {_view.WindowIndex}: the camera is not at the window camera node's pose");
                    if (number < 3)
                        Shot("iva-window-" + _view.WindowIndex);
                }));
                _queue.Enqueue((45, () => Press()));
                _queue.Enqueue((4, () =>
                {
                    var row = _windowRows.Last();
                    var seatError = _view.SeatPose() is { } sp ? _camera.GlobalPosition.DistanceTo(sp.Origin) : 1e9;
                    row["backAtSeat"] = _view.WindowIndex < 0 && seatError < 1e-3;
                    row["originErrorSeat"] = Math.Round(seatError, 5);
                    if (_view.WindowIndex >= 0 || seatError > 1e-3)
                        Problem($"window {w.Index}: the camera key did not return to the seat's eye");
                    _view.SetLook(0, 0);
                }));
                _queue.Enqueue((4, () => { }));
            }
            _queue.Enqueue((1, () =>
            {
                // The second double-click returns too: in a window, then double-click anywhere.
                var usable = _view.Interior?.Windows.FirstOrDefault(x => x.Usable);
                if (usable is null)
                    return;
                _view.ToWindow(usable.Index);
            }));
            _queue.Enqueue((45, () =>
            {
                _view.MouseOverride = new Vector2(1, 1);
                _view._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, DoubleClick = true, Position = new Vector2(1, 1) });
                _view.MouseOverride = null;
            }));
            _queue.Enqueue((45, () =>
            {
                var back = _view.WindowIndex < 0 && _view.SeatPose() is { } sp && _camera.GlobalPosition.DistanceTo(sp.Origin) < 1e-3;
                _windowRows.Add(new Dictionary<string, object?> { ["step"] = "double-click away returns", ["backAtSeat"] = back });
                if (!back)
                    Problem("a double-click away from any window did not return to the seat");
                Press(); // out of the seat
            }));
            _queue.Enqueue((5, () => _finish()));
        }));
    }

    // ---- iva-spaces ----

    private readonly List<Dictionary<string, object?>> _spaces = new();
    private Node3D? _scratch;
    private InteriorNodes? _built;
    private CrewFigureActor? _figure;
    private int _spacesCrewedParts;
    private void PlanSpaces()
    {
        _planned = true;
        var gameData = Path.Combine(_installRoot, "GameData");
        var catalogue = Periapsis.Data.Interior.InternalSpaceCatalogue.Load(gameData);
        var models = new ModelBuilder(new TextureCache(_log)) { SkipDepthMask = true, UseNormalMaps = true };
        var templates = new Dictionary<string, Node3D?>(StringComparer.Ordinal);
        // Every crewed part with an interior, once per space (parts that share a space are listed under it).
        var bySpace = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var crewed = 0;
        if (_vessel.Catalogue is { } parts)
        {
            foreach (var part in parts.Parts)
            {
                if (Periapsis.Data.Parts.PartCrewCapacity.Read(part) <= 0)
                    continue;
                crewed++;
                if (Periapsis.Data.Interior.InternalSpaceCatalogue.InternalNameOf(part) is { } name)
                {
                    if (!bySpace.TryGetValue(name, out var list))
                        bySpace[name] = list = new List<string>();
                    if (!list.Contains(part.Name))
                        list.Add(part.Name);
                }
            }
        }
        _spacesCrewedParts = crewed;
        _hud.Visible = false;
        foreach (var (spaceName, partNames) in bySpace)
        {
            var space = spaceName;
            var names = partNames;
            _queue.Enqueue((1, () => BuildSpace(space, names, catalogue, gameData, models, templates)));
            _queue.Enqueue((6, () => PoseSpace(space)));
            _queue.Enqueue((0, () => Shot("iva-space-" + space)));
            if (OutsideWanted)
            {
                _queue.Enqueue((6, () => OutsideSpace(space)));
                _queue.Enqueue((0, () => Shot("iva-space-out-" + space)));
            }
        }
        _queue.Enqueue((1, () =>
        {
            FreeSpace();
            _view.Holding = false;
            _camera.FirstPersonPose = null;
        }));
        _queue.Enqueue((2, () => _finish()));
    }

    private void FreeSpace()
    {
        _figure = null;
        _built = null;
        if (_scratch is not null && GodotObject.IsInstanceValid(_scratch))
        {
            _scratch.GetParent()?.RemoveChild(_scratch);
            _scratch.QueueFree();
        }
        _scratch = null;
    }

    private void BuildSpace(string spaceName, List<string> partNames, Periapsis.Data.Interior.InternalSpaceCatalogue catalogue, string gameData, ModelBuilder models, Dictionary<string, Node3D?> templates)
    {
        FreeSpace();
        var entry = new Dictionary<string, object?> { ["space"] = spaceName, ["parts"] = partNames };
        _spaces.Add(entry);
        if (!catalogue.TryGetSpace(spaceName, out var space))
        {
            Problem($"{spaceName}: space not found");
            return;
        }
        var interior = InteriorNodes.Build(space, catalogue, gameData, models, templates, _log);
        // The room on its own, in the world above the vessel: its parent has no turn of its own (the room-to-part turn is on the interior's own root).
        _scratch = new Node3D { Name = "IvaSpaceScratch" };
        _vessel.Root.GetParent()?.AddChild(_scratch);
        _scratch.GlobalPosition = _vessel.Root.GlobalPosition + new Vector3(0, 40f, 0);
        // A person sits facing the part's nose with the part's -z (a plane's top) as their up. In the room's own node frame that is facing -z and upside down; the room is turned so
        // the person faces horizontally (along the craft's own sideways axis) with the pad's up as their up, which is how a person in a craft on its side would sit.
        var root = _session.World.Vessels.Count > 0 && _session.World.Vessels[0].AssemblyParts is { Count: > 0 } assembly ? _vessel.PartHolder(assembly[0].PartInstanceId) : null;
        if (root is not null)
        {
            var f = GodotFrames.ModelBasis;
            var up = (root.GlobalBasis * (f * new Vector3(0, 1, 0))).Normalized();
            var side = (root.GlobalBasis * (f * new Vector3(1, 0, 0))).Normalized();
            _scratch.GlobalBasis = new Basis(up.Cross(side), -up, -side);
        }
        _scratch.AddChild(interior.Root);
        _built = interior;
        entry["meshes"] = interior.MeshCount;
        entry["propsPlaced"] = interior.PropsBuilt;
        entry["propsMissing"] = interior.PropsMissing;
        entry["propsInSpace"] = space.Props.Count;
        entry["lights"] = interior.LightCount;
        entry["normalMapsTotal"] = models.NormalMapsApplied; // plan 1454: cumulative over the run (the builder is shared)
        // Plan 1110: the gauges and buttons of the room; a press at the centre of every clickable (a ray that starts inside the node's box) must find one and toggle the lamps.
        {
            var gauges = interior.Gauges;
            var litBefore = gauges.Buttons.Lit;
            var pressesFound = 0;
            var pressesTried = 0;
            foreach (var (_, centre) in gauges.ClickableCentres.ToList())
            {
                pressesTried++;
                if (gauges.PickClickable(centre, Vector3.Up, true) is not null)
                    pressesFound++;
            }
            entry["gauges"] = gauges.Count;
            entry["gaugeKinds"] = gauges.Rows.GroupBy(r => r.Kind).ToDictionary(g => g.Key, g => g.Count());
            entry["gaugesMissed"] = gauges.Missed;
            entry["clickables"] = gauges.ClickableCount;
            entry["buttons"] = gauges.Buttons.Total;
            entry["pressesFound"] = pressesFound;
            entry["buttonsLitAfterPresses"] = gauges.Buttons.Lit;
            if (pressesTried > 0 && pressesFound == 0)
                Problem($"{spaceName}: no press at a clickable's centre found it");
            if (gauges.Buttons.Total > 0 && gauges.Buttons.Lit == litBefore)
                Problem($"{spaceName}: pressing the buttons lit none");
        }
        // Plan 1536: no drawn prop mesh may be left without its image (a plain white square where the original shows a picture).
        var plainFaces = PlainFaces(interior);
        entry["plainFaces"] = plainFaces;
        if (plainFaces.Count > 0)
            Problem($"{spaceName}: props with a drawn mesh that has no texture: {string.Join(", ", plainFaces.Keys)}");
        entry["seatsInSpace"] = space.Seats.Count;
        entry["seatNodesFound"] = interior.SeatNodes.Count(n => n is not null);
        entry["buildMs"] = Math.Round(interior.BuildMilliseconds, 1);
        if (interior.PropsMissing > 0)
            Problem($"{spaceName}: {interior.PropsMissing} props could not be built");
        if (interior.SeatNodes.Any(n => n is null))
            Problem($"{spaceName}: a seat transform is missing from the model");
        // A figure in every seat of a small room; the first only in a big one (a 16-seat cabin would be 16 figures).
        var limit = space.Seats.Count <= 4 ? space.Seats.Count : 1;
        var placed = 0;
        for (var i = 0; i < limit; i++)
        {
            if (interior.SeatNodes[i] is not { } seatNode)
                continue;
            var figure = CrewFigureLibrary.CreatePortrait(Periapsis.Data.Content.InstallLayout.DataDirectory(_installRoot), i % 2 == 1, CrewFigureLibrary.SeedFor(spaceName + i), _log, slim: (i + spaceName.Length) % 3 == 0); // plan 1454: a third of the figures wear the slim suit; a rig that cannot be read leaves "no figure could be seated"
            if (figure is null)
                continue;
            seatNode.AddChild(figure);
            figure.Transform = Transform3D.Identity;
            figure.ShowHelmet(false);
            figure.ShowHead(i != 0);
            figure.PortraitTick(0.05f, CrewMood.Calm);
            if (i == 0)
                _figure = figure;
            placed++;
        }
        entry["figures"] = placed;
        if (placed == 0 && space.Seats.Count > 0)
            Problem($"{spaceName}: no figure could be seated");
        _view.Holding = true;
    }

    private void PoseSpace(string spaceName)
    {
        var entry = _spaces.Last();
        if (_built is null || _figure is null || _figure.NodeNamed("IVA EyeTransform") is not { } eye)
            return;
        var space = _built.Space;
        var e = space.Seats[0].EyeOffset;
        var pose = IvaView.EyePose(eye.GlobalTransform, new Vector3(e[0], e[1], e[2]), 0, -30);
        _camera.FirstPersonPose = pose;
        _camera.Fov = (float)IvaLookRules.DefaultFovDegrees;
        entry["eyeInsideRoom"] = EyeInside(_built, pose.Origin);
        if (entry["eyeInsideRoom"] is false)
            Problem($"{spaceName}: the eye is outside the room");
        entry["eyeWorld"] = pose.Origin.ToString("F2");
        entry["eyeForward"] = (-pose.Basis.Z).ToString("F2");
    }

    /// <summary>Diagnostic (<c>PERIAPSIS_IVA_SPACE_OUTSIDE=1</c>): the room from outside, 4 m off along the world's +x.</summary>
    private void OutsideSpace(string spaceName)
    {
        if (!OutsideWanted || _scratch is null)
            return;
        var centre = _scratch.GlobalPosition;
        var from = centre + new Vector3(4f, 0.5f, 0.5f);
        _camera.FirstPersonPose = new Transform3D(Basis.LookingAt((centre - from).Normalized(), Vector3.Up), from);
    }

    private static bool OutsideWanted => System.Environment.GetEnvironmentVariable("PERIAPSIS_IVA_SPACE_OUTSIDE") == "1";

    private void Problem(string text)
    {
        _problems.Add(text);
        Failed = true;
    }

    private static int CountNodes(Node root) => 1 + root.GetChildren().Sum(c => CountNodes(c));

    private Dictionary<string, object?> Read(int seat)
    {
        var interior = _view.Interior;
        var read = new Dictionary<string, object?> { ["step"] = "seat", ["seat"] = seat, ["seatsOccupied"] = _seatCount, ["active"] = _view.Active };
        if (_view.Active && _view.Seats.Count > _view.SeatIndex)
        {
            var seatRef = _view.Seats[_view.SeatIndex];
            read["person"] = seatRef.PersonName;
            read["part"] = seatRef.PartName;
        }
        if (interior is null)
        {
            Problem($"seat {seat}: no interior built");
            return read;
        }
        read["space"] = interior.Space.Name;
        read["meshes"] = interior.MeshCount;
        read["propsBuilt"] = interior.PropsBuilt;
        read["propsMissing"] = interior.PropsMissing;
        read["lights"] = interior.LightCount;
        read["seatNodesFound"] = interior.SeatNodes.Count(n => n is not null);
        // Where each seat is in the space's own numbers (a seat outside the room's bounds is a mis-placed figure).
        string At(string name) => InteriorNodes.FindModelNode(interior.Root, name) is { } n ? GodotFrames.ToModelVector(interior.Root.ToLocal(n.GlobalPosition)).ToString("F3") : "none";
        read["seatMeshHolders"] = interior.Space.Seats.Select((s, i) => s.SeatTransformName + " " + At(s.SeatTransformName) + " | " + At("pilot seat_0" + (i + 1)) + " | cam " + At(s.PortraitCameraName ?? "")).ToList();
        read["seatPositions"] = interior.SeatNodes.Select(n => n is null ? "none" : GodotFrames.ToModelVector(interior.Root.ToLocal(n.GlobalPosition)).ToString("F3")).ToList();
        read["seatsInSpace"] = interior.Space.Seats.Count;
        read["buildMs"] = Math.Round(interior.BuildMilliseconds, 1);
        read["enterMs"] = Math.Round(_view.LastEnterMilliseconds, 1);
        var holder = interior.Root.GetParent() as Node3D;
        var clone = holder?.GetNodeOrNull<Node3D>("clone");
        read["exteriorHidden"] = clone is not null && !clone.Visible;
        if (clone is null || clone.Visible)
            Problem($"seat {seat}: the part's own model is not hidden");
        var figures = _view.Figures;
        read["figures"] = figures.Count;
        var seatsOfPart = _view.Seats.Count(s => _view.Seats.Count > _view.SeatIndex && s.PartInstanceId == _view.Seats[_view.SeatIndex].PartInstanceId);
        read["occupiedSeatsOfPart"] = seatsOfPart;
        if (figures.Count != seatsOfPart)
            Problem($"seat {seat}: {figures.Count} figures for {seatsOfPart} occupied seats of the part");
        var viewer = _view.Active && _view.Seats.Count > _view.SeatIndex ? _view.Seats[_view.SeatIndex].PersonName : "";
        foreach (var (person, figure) in figures)
        {
            if (person == viewer)
            {
                read["viewerHeadHidden"] = !figure.HeadShown;
                read["viewerHeadPieces"] = figure.HeadPieceCount;
                if (figure.HeadShown)
                    Problem($"seat {seat}: the viewer's head is drawn");
            }
            else if (!figure.HeadShown)
                Problem($"seat {seat}: another person's head is hidden");
        }
        read["figureClips"] = figures.Select(f => f.Figure.PortraitClips.Body ?? "").ToList();
        var pose = _camera.GlobalPosition;
        read["eyeInsideRoom"] = EyeInside(interior, pose);
        if (read["eyeInsideRoom"] is false)
            Problem($"seat {seat}: the eye is outside the room");
        read["cameraNear"] = _camera.Near;
        read["cameraFov"] = Math.Round(_camera.Fov, 2);
        // How the person sits in the part: the camera's up and forward against the part's nose (+y), side (+x) and back (+z) axes in the world, at the front look.
        if (holder is not null && _view.Look is (0.0, 0.0))
        {
            var f = GodotFrames.ModelBasis;
            Vector3 PartAxis(float x, float y, float z) => (holder.GlobalBasis * (f * new Vector3(x, y, z))).Normalized();
            var up = -_camera.GlobalBasis.Z.Cross(_camera.GlobalBasis.X).Normalized();
            up = _camera.GlobalBasis.Y;
            var forward = -_camera.GlobalBasis.Z;
            string Dots(Vector3 v) => $"nose {v.Dot(PartAxis(0, 1, 0)):F2}, +x {v.Dot(PartAxis(1, 0, 0)):F2}, +z {v.Dot(PartAxis(0, 0, 1)):F2}";
            read["eyeUp"] = Dots(up);
            read["eyeForward"] = Dots(forward);
        }
        return read;
    }

    /// <summary>Whether a world point is inside the bounding box of the room's own meshes (the shell and what is built into it, not the props).</summary>
    private static bool EyeInside(InteriorNodes interior, Vector3 world)
    {
        var inverse = interior.Root.GlobalTransform.AffineInverse();
        var local = inverse * world;
        var any = false;
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        foreach (var node in interior.Root.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D mesh || mesh.Mesh is null || HasPropAncestor(mesh, interior.Root))
                continue;
            var toRoot = inverse * mesh.GlobalTransform;
            var box = mesh.Mesh.GetAabb();
            for (var c = 0; c < 8; c++)
            {
                var corner = box.Position + new Vector3((c & 1) != 0 ? box.Size.X : 0, (c & 2) != 0 ? box.Size.Y : 0, (c & 4) != 0 ? box.Size.Z : 0);
                var p = toRoot * corner;
                min = new Vector3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                max = new Vector3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
                any = true;
            }
        }
        return any && local.X >= min.X && local.X <= max.X && local.Y >= min.Y && local.Y <= max.Y && local.Z >= min.Z && local.Z <= max.Z;
    }

    private static bool HasPropAncestor(Node node, Node root)
    {
        for (var p = node.GetParent(); p is not null && p != root; p = p.GetParent())
        {
            if (p.Name.ToString().StartsWith("Prop_", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>One frame after the nodes were posed.</summary>
    public void Sample(double t)
    {
        if (_view.Active && _framesTimed >= 0)
        {
            _updateTotal += _view.LastUpdateMicroseconds;
            _updateWorst = Math.Max(_updateWorst, _view.LastUpdateMicroseconds);
            _framesTimed++;
        }
        if (_wait > 0)
        {
            _wait--;
            return;
        }
        if (!_planned)
        {
            if (string.Equals(_scenario, SpacesScenario, StringComparison.OrdinalIgnoreCase))
                PlanSpaces();
            else if (string.Equals(_scenario, WindowsScenario, StringComparison.OrdinalIgnoreCase))
                PlanWindows();
            else if (string.Equals(_scenario, GaugesScenario, StringComparison.OrdinalIgnoreCase))
                PlanGauges();
            else
                Plan();
        }
        if (_queue.Count == 0)
            return;
        var (wait, act) = _queue.Dequeue();
        act();
        _wait = wait;
    }

    private void Summarise()
    {
        _summary = new Dictionary<string, object?>
        {
            ["updateMicrosecondsMean"] = _framesTimed > 0 ? Math.Round((double)_updateTotal / _framesTimed, 1) : 0,
            ["updateMicrosecondsWorst"] = _updateWorst,
            ["framesTimed"] = _framesTimed,
            ["wallMsOverTimedSpan"] = Math.Round(Time.GetTicksMsec() - _wallBefore, 1),
            ["wallMsPerFrameInSeat"] = _framesTimed > 0 ? Math.Round((Time.GetTicksMsec() - _wallBefore) / _framesTimed, 2) : 0,
            ["wallMsPerFrameExternal"] = Math.Round(_externalWallMsPerFrame, 2),
        };
    }

    private Dictionary<string, object?>? _summary;

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        if (string.Equals(_scenario, WindowsScenario, StringComparison.OrdinalIgnoreCase))
            return new { rows = _windowRows, problems = _problems, failed = Failed };
        if (string.Equals(_scenario, GaugesScenario, StringComparison.OrdinalIgnoreCase))
            return new { rows = _gaugeRows, problems = _problems, failed = Failed };
        var after = _steps.LastOrDefault(s => (string?)s["step"] == "after");
        if (_spaces.Count > 0)
        {
            // iva-spaces has no step out of a seat to read.
        }
        else if (after is null)
            Problem("the scenario did not reach its last step");
        else
        {
            if (after["active"] is true)
                Problem("the view is still active after stepping out");
            if (after["interiorFreed"] is false)
                Problem("the interior was not freed on stepping out");
            if (after["nodesAfter"] is int a && after["nodesBefore"] is int b && Math.Abs(a - b) > 4)
                Problem($"the vessel's node count changed by {a - b} over the view");
        }
        if (_spaces.Count > 0)
        {
            var built = _spaces.Count;
            var propsPlaced = _spaces.Sum(s => (int)(s["propsPlaced"] ?? 0));
            var propsInSpaces = _spaces.Sum(s => (int)(s["propsInSpace"] ?? 0));
            var seats = _spaces.Sum(s => (int)(s["seatsInSpace"] ?? 0));
            var seatsFound = _spaces.Sum(s => (int)(s["seatNodesFound"] ?? 0));
            var inside = _spaces.Count(s => s.TryGetValue("eyeInsideRoom", out var v) && v is true);
            return new
            {
                crewedParts = _spacesCrewedParts,
                spacesBuilt = built,
                propsPlaced,
                propsInSpaces,
                seatsFound,
                seatsInSpaces = seats,
                eyesInsideRoom = inside,
                spaces = _spaces,
                problems = _problems,
                failed = Failed,
            };
        }
        return new { seats = _seatCount, steps = _steps, cost = _summary, problems = _problems, failed = Failed };
    }
}
