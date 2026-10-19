// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The vessel editor of one building (plan 274, roadmap step 7 in the Godot head): the draft being built, the scene that draws it, the part in hand
/// (<see cref="EditorPlacementController"/>), the catalogue, the symmetry bar and the top bar with Save, Load, Launch and Return. The hub opens it from the assembly
/// building or the spaceplane hangar and it keeps its draft while hidden. A craft is saved into the active game's <c>Ships/&lt;building&gt;</c> folder and launched through the
/// game's <c>Editor/launch.craft</c>, the files the Unity editor writes, by the shared <see cref="EditorCraftFiles"/>. Plan 275 added the staging column
/// (<see cref="EditorStagingColumn"/>, the shared <see cref="EditorStaging"/> rules) and the crew window (<see cref="EditorCrewWindow"/>, the shared
/// <see cref="EditorCrewAssignment"/>): the crew manifest is not saved into the craft file, it goes with the launch (<see cref="CrewManifest"/>). Plan 276 added the tool strip (Place, Move, Rotate) with the offset
/// gizmo (<see cref="EditorGizmo"/>, the shared <see cref="EditorGizmoRules"/>), the part windows (<see cref="EditorPartWindows"/>: launch settings through the shared <see cref="PartWindowModel.BuildEditor"/>) and
/// the building interior (<see cref="EditorInterior"/>, the shared <see cref="EditorInteriorLayout"/>).
/// </summary>
public sealed partial class VesselEditor : Node
{
    private readonly EditorFacility _facility;
    private readonly PartCatalogue _catalogue;
    private readonly LocalizationDictionary? _localization;
    private readonly Func<KeyBindings> _bindings;
    private readonly Func<string?> _shipsDirectory;
    private readonly Func<string?> _editorDirectory;
    private readonly Func<IReadOnlyList<CraftListEntry>> _craftList;
    private readonly Func<IReadOnlyDictionary<string, double>?> _densities;
    private readonly Func<string?> _persistentSave;
    private readonly EditorPartModels _models;
    private readonly string _dataDirectory;
    private readonly EditorStaging _staging;
    private EditorCrewAssignment _crew;
    private EditorStagingColumn _stagingColumn = null!;
    private EditorCrewWindow _crewWindow = null!;
    private EditorAssemblyDraft _draft;
    private EditorScene _scene = null!;
    private EditorPlacementController _placement = null!;
    private EditorGizmo _gizmo = null!;
    private EditorToolStrip _toolStrip = null!;
    private EditorPartWindows _partWindows = null!;
    private EditorInterior _interior = null!;
    private CataloguePanel _cataloguePanel = null!;
    private PartPreviewRenderer _previews = null!;
    private SymmetryBar _symmetry = null!;
    private EditorTopBar _topBar = null!;
    private EditorActionGroupsPanel _actionGroups = null!;
    private CanvasLayer _ui = null!;
    private CanvasLayer _modal = null!;
    private CraftPicker? _picker;
    private ConfirmDialog? _confirm;
    private bool _showCentres;
    private EditorCentres.Centres? _centres;
    private bool _showLift;
    private Vec3? _centreOfLift;
    private string _lastNote = "";
    private bool _wasPlacing;

    /// <param name="facility">The building (the assembly building builds for the pad, the hangar for the runway).</param>
    /// <param name="catalogue">The part catalogue (the session's).</param>
    /// <param name="gameDataDirectory">The install's GameData folder (the part models).</param>
    /// <param name="localization">The install's localisation, for part names, or null.</param>
    /// <param name="bindings">The current key bindings.</param>
    /// <param name="shipsDirectory">The active game's <c>Ships/&lt;building&gt;</c> folder (Save writes here), or null with no game.</param>
    /// <param name="editorDirectory">The active game's <c>Editor</c> folder (Launch writes here), or null with no game.</param>
    /// <param name="craftList">The craft Load offers.</param>
    /// <param name="densities">The install's resource densities (kg per unit), for the stage readout.</param>
    /// <param name="persistentSave">The text of the active game's persistent save (its roster is the crew the seats choose from), or null.</param>
    public VesselEditor(
        EditorFacility facility, PartCatalogue catalogue, string gameDataDirectory, LocalizationDictionary? localization, Func<KeyBindings> bindings,
        Func<string?> shipsDirectory, Func<string?> editorDirectory, Func<IReadOnlyList<CraftListEntry>> craftList,
        Func<IReadOnlyDictionary<string, double>?> densities, Func<string?> persistentSave)
    {
        _densities = densities;
        _persistentSave = persistentSave;
        _staging = new EditorStaging(catalogue);
        _crew = new EditorCrewAssignment(CrewRoster.Default());
        _facility = facility;
        _catalogue = catalogue;
        _localization = localization;
        _bindings = bindings;
        _shipsDirectory = shipsDirectory;
        _editorDirectory = editorDirectory;
        _craftList = craftList;
        _models = new EditorPartModels(catalogue, gameDataDirectory, message => GD.Print(message));
        // The install's data folder sits beside GameData (the building interiors are read from it).
        _dataDirectory = Path.Combine(Path.GetDirectoryName(gameDataDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? gameDataDirectory, "KSP_x64_Data");
        _draft = new EditorAssemblyDraft(facility) { MissionFlag = FlagLibrary.Agency };
        _models.FlagProvider = () => CraftFlag;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Raised with the path of the launch file when Launch wrote one: the host spawns it.</summary>
    public event Action<string>? LaunchRequested;

    /// <summary>Raised when Return was pressed: the host gives the screen back to the hub.</summary>
    public event Action? ReturnRequested;

    /// <summary>The building.</summary>
    public EditorFacility Facility => _facility;

    /// <summary>The draft being built.</summary>
    public EditorAssemblyDraft Draft => _draft;

    /// <summary>The scene that draws the draft.</summary>
    public EditorScene Scene => _scene;

    /// <summary>The part in hand.</summary>
    public EditorPlacementController Placement => _placement;

    /// <summary>The catalogue panel.</summary>
    public CataloguePanel Catalogue => _cataloguePanel;

    /// <summary>The renders of the catalogue tiles (plan 317).</summary>
    public PartPreviewRenderer Previews => _previews;

    /// <summary>The install's texture catalogue (the category glyphs come from it), or null; set before the editor is added to the tree.</summary>
    public BodyTextureCatalog? TextureCatalog { get; init; }

    /// <summary>The symmetry bar.</summary>
    public SymmetryBar Symmetry => _symmetry;

    /// <summary>The top bar and status line.</summary>
    public EditorTopBar TopBar => _topBar;

    /// <summary>Plan 375: the Action Groups mode's panels.</summary>
    public EditorActionGroupsPanel ActionGroups => _actionGroups;

    /// <summary>Plan 375: true while the editor is in Action Groups mode (parts are not moved or placed; the default is Parts).</summary>
    public bool ActionGroupsMode { get; private set; }

    /// <summary>The craft picker Load opened, or null.</summary>
    public CraftPicker? OpenPicker => _picker;

    /// <summary>The Clear confirmation while it is up (plan 309), or null.</summary>
    public ConfirmDialog? OpenConfirm => _confirm;

    /// <summary>True while the centre-of-mass and centre-of-thrust markers are shown.</summary>
    public bool CentresShown => _showCentres;

    /// <summary>The centres the markers were last put at (the shared <see cref="EditorCentres"/> of the draft), or null for an empty draft.</summary>
    public EditorCentres.Centres? Centres => _centres;

    /// <summary>True while the centre-of-lift marker is shown (plan 353).</summary>
    public bool CentreOfLiftShown => _showLift;

    /// <summary>The centre of lift the marker was last put at (the shared <see cref="EditorCentreOfLift"/> of the draft), or null for a craft with no lifting surface.</summary>
    public Vec3? CentreOfLift => _centreOfLift;

    /// <summary>The install's physics configuration (its lift curves), for the centre-of-lift marker; null until the session has loaded it.</summary>
    public Func<Periapsis.Data.Physics.PhysicsConfig?>? PhysicsConfig { get; init; }

    /// <summary>The offset gizmo.</summary>
    public EditorGizmo Gizmo => _gizmo;

    /// <summary>The Place, Move and Rotate strip.</summary>
    public EditorToolStrip ToolStrip => _toolStrip;

    /// <summary>The editor's part windows.</summary>
    public EditorPartWindows PartWindows => _partWindows;

    /// <summary>The building interior (it is built a moment after the editor first exists: see <see cref="InteriorReady"/>).</summary>
    public EditorInterior Interior => _interior;

    /// <summary>Shows or hides the editor's panels (the harness measures the lit scene without them).</summary>
    public void SetUiVisible(bool visible)
    {
        _ui.Visible = visible;
        _modal.Visible = visible;
    }

    /// <summary>True once the building interior is drawn and the assembly origin is at its anchor.</summary>
    public bool InteriorReady => _interior.IsReady;

    /// <summary>The staging column.</summary>
    public EditorStagingColumn StagingColumn => _stagingColumn;

    /// <summary>The crew window.</summary>
    public EditorCrewWindow CrewWindow => _crewWindow;

    /// <summary>The shared staging rules this editor follows.</summary>
    public EditorStaging Staging => _staging;

    /// <summary>The crew assignment: the seats chosen so far.</summary>
    public EditorCrewAssignment Crew => _crew;

    /// <summary>The crew manifest that goes with a launch (part index in the draft to names), or null while every seat is the default fill.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>>? CrewManifest => _crew.Manifest();

    /// <summary>The install's resource densities the stage readout uses (the harness re-runs the analysis with them).</summary>
    public IReadOnlyDictionary<string, double>? Densities => _densities();

    /// <summary>The seats of a part by name (0 for none).</summary>
    public int CapacityOf(string partName) => PartCrewCapacity.Read(_models.Definition(partName));

    /// <summary>The part catalogue.</summary>
    public PartCatalogue PartCatalogue => _catalogue;

    /// <summary>True while the editor is shown (and takes input).</summary>
    public bool Active { get; private set; }

    /// <summary>Where a launch from this building goes: the assembly building to the pad, the hangar to the runway.</summary>
    public SpawnSite LaunchSite => _siteChoice ?? DefaultSite;

    private SpawnSite DefaultSite => _facility == EditorFacility.SPH ? SpawnSite.Runway : SpawnSite.Pad;

    private SpawnSite? _siteChoice;

    /// <summary>Plan 352: the sites the Launch button's list offers: the space centre's own first, then the building's other sites (runways for the hangar, pads for the assembly building, <see cref="SurfaceSites"/>).</summary>
    public IReadOnlyList<(SpawnSite Site, string Label)> LaunchSites()
    {
        var runway = _facility == EditorFacility.SPH;
        var sites = new List<(SpawnSite, string)> { (DefaultSite, runway ? "Space centre runway" : "Space centre launch pad") };
        foreach (var other in SurfaceSites.LaunchSitesFor(runway))
            sites.Add((other.Site, other.Label));
        return sites;
    }

    /// <summary>Launches the craft from another site than the default (a pick from the Launch button's list); returns the launch file's path, or null when the launch was refused.</summary>
    public string? LaunchAt(SpawnSite site)
    {
        _siteChoice = site;
        try
        {
            return Launch();
        }
        finally
        {
            _siteChoice = null;
        }
    }

    /// <summary>The part models (the harness reads the definitions through it).</summary>
    public EditorPartModels Models => _models;

    public override void _Ready()
    {
        _scene = new EditorScene(_facility, _models);
        AddChild(_scene);
        _placement = new EditorPlacementController(_scene, _models, () => _draft, _bindings);
        _placement.DraftChanged += OnDraftChanged;
        AddChild(_placement);
        _gizmo = new EditorGizmo(_scene, () => _draft);
        _gizmo.Changed += OnDraftChanged;
        _scene.AddChild(_gizmo);
        _placement.Gizmo = _gizmo;
        _interior = new EditorInterior(_dataDirectory, _facility, message => GD.Print(message));
        _interior.RoomReady += OnInteriorReady;
        _scene.AddChild(_interior);
        _interior.Begin();

        _ui = new CanvasLayer { Layer = 20, Name = "EditorUi" };
        AddChild(_ui);
        _modal = new CanvasLayer { Layer = 31, Name = "EditorModal" };
        AddChild(_modal);

        _previews = new PartPreviewRenderer(_models);
        AddChild(_previews);
        _cataloguePanel = new CataloguePanel(_catalogue.ListedParts, DisplayName, _previews, new CategoryGlyphs(TextureCatalog, message => GD.Print(message)));
        // Plan 327: with a part in hand, a click on a tile drops (discards) the held part, as a click on the grid's background does; it does not pick the tile's part.
        _cataloguePanel.PartPicked += part =>
        {
            if (_placement.Placing)
                _placement.Discard();
            else
                _placement.Pick(part);
        };
        _cataloguePanel.BackgroundPressed += () => _placement.Discard();
        _ui.AddChild(_cataloguePanel);

        _symmetry = new SymmetryBar(() => _draft);
        _ui.AddChild(_symmetry);

        _stagingColumn = new EditorStagingColumn(() => _draft, _staging, _densities, name => _models.Definition(name) is { } def ? DisplayName(def) : name);
        _stagingColumn.Hovered += ids => _scene.SetHighlight(IndicesOf(ids));
        _ui.AddChild(_stagingColumn);
        _crewWindow = new EditorCrewWindow(() => _draft, () => _crew, CapacityOf, name => _models.Definition(name) is { } def ? DisplayName(def) : name);
        _ui.AddChild(_crewWindow);

        _toolStrip = new EditorToolStrip(() => _draft);
        _toolStrip.ClearRequested += RequestClear;
        _toolStrip.MarkersToggled += () => ShowCentres(!_showCentres);
        _toolStrip.LiftToggled += () => ShowCentreOfLift(!_showLift);
        _toolStrip.ToolChosen += tool =>
        {
            if (tool == EditorHangarTool.Place)
                _gizmo.ClearSelection();
            UpdateStatus();
        };
        _ui.AddChild(_toolStrip);
        _partWindows = new EditorPartWindows(() => _draft, _models.Definition, DisplayName, _localization);
        _partWindows.VariantChanged += _ =>
        {
            // Plan 380: a variant changes the objects shown, the texture and the nodes (the draft moved what hangs on a moved node): draw the draft again.
            _gizmo.ClearSelection();
            _scene.Rebuild(_draft);
            RefreshCentres();
        };
        _partWindows.SettingChanged += _ =>
        {
            _scene.RefreshDeploy(_draft); // plan 332: a changed start state plays its animation
            _scene.RefreshFlags(_draft, CraftFlag); // plan 350: a flag decal shown, hidden or mirrored
            UpdateStatus();
            RefreshCentres(); // a fuel amount moves the centre of mass
        };
        _placement.PartWindowRequested += (index, position) =>
            _partWindows.HandleClick(index >= 0 && index < _draft.Entries.Count ? _draft.Entries[index].EntryId : null, position);
        _ui.AddChild(_partWindows);

        _topBar = new EditorTopBar(
            _facility == EditorFacility.SPH ? "Spaceplane Hangar" : "Vehicle Assembly Building",
            "Launch");
        _topBar.SaveRequested += name => Save(name);
        _topBar.LoadRequested += OpenLoad;
        _topBar.LaunchRequested += () => Launch();
        _topBar.SetLaunchSites(System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(LaunchSites(), s => s.Label)));
        _topBar.LaunchSiteRequested += index =>
        {
            var sites = LaunchSites();
            if (index >= 0 && index < sites.Count)
                LaunchAt(sites[index].Site);
        };
        _topBar.ReturnRequested += Return;
        _topBar.CrewRequested += () => _crewWindow.Toggle();
        _topBar.FlagRequested += OpenFlagPicker;
        _topBar.ActionGroupsRequested += () => SetActionGroupsMode(!ActionGroupsMode);
        _ui.AddChild(_topBar);

        // Plan 375: the Action Groups mode's panels (hidden until the top bar's button switches to them).
        _actionGroups = new EditorActionGroupsPanel(() => _draft, _catalogue, name => _models.Definition(name) is { } def ? DisplayName(def) : name) { Visible = false };
        _actionGroups.Hovered += ids => _scene.SetHighlight(IndicesOf(ids));
        _actionGroups.SelectionChanged += () => _scene.SetSelection(IndicesOf(_actionGroups.SelectedEntries));
        _actionGroups.Changed += () => { UpdateStatus(); };
        _placement.ActionGroupPartClicked += index =>
            _actionGroups.SelectEntry(index >= 0 && index < _draft.Entries.Count ? _draft.Entries[index].EntryId : null);
        _ui.AddChild(_actionGroups);
        _topBar.SetFlag(CraftFlag);

        _scene.Rebuild(_draft);
        UpdateStatus();
    }

    /// <summary>A part's display name (the localisation resolves a title key; the part name otherwise).</summary>
    public string DisplayName(PartDefinition part) => PartNameResolver.ResolveDisplayName(part, _localization);

    /// <summary>
    /// The room is built: its floor and lights replace the plain ones, the assembly origin moves to the build volume's centre height and the camera is framed on the room (the shared layout's limits).
    /// </summary>
    /// <summary>The graphics shadow level in force (plan 383, a <c>GraphicsSettings.ShadowQuality…</c> code): read when the room is ready and each time the editor is entered. The host sets it; null means Off.</summary>
    public Func<int>? ShadowQuality { get; set; }

    private void ApplyShadows() => _interior.ApplyShadows(ShadowQuality?.Invoke() ?? 0);

    private void OnInteriorReady(EditorInteriorPlan plan)
    {
        _scene.UseInterior(_interior, plan, _draft);
        ApplyShadows();
        RefreshCentres();
        if (plan.Camera is { } frame)
            _scene.Camera.FrameRoom(frame);
        FrameDraft();
        UpdateStatus();
    }

    // ---- showing and hiding ------------------------------------------------------------------------------------------------

    /// <summary>The indices in the draft of the entries with the given ids (those that are not in it are left out).</summary>
    private List<int> IndicesOf(IReadOnlyList<string> ids)
    {
        var indices = new List<int>();
        for (var i = 0; i < _draft.Entries.Count; i++)
        {
            foreach (var id in ids)
            {
                if (string.Equals(_draft.Entries[i].EntryId, id, StringComparison.Ordinal))
                    indices.Add(i);
            }
        }
        return indices;
    }

    /// <summary>
    /// Plan 375: switches between building (Parts, the default) and assigning actions to groups. In Action Groups mode the catalogue, tool strip, symmetry bar and
    /// staging column are hidden, the gizmo and the part in hand are put away and a click on the craft picks a part for the group panels; the camera still turns and zooms.
    /// </summary>
    public void SetActionGroupsMode(bool on)
    {
        if (on == ActionGroupsMode)
            return;
        _placement.Cancel();
        _gizmo.ClearSelection();
        _partWindows.CloseAll();
        _crewWindow.Close();
        _scene.SetHighlight(Array.Empty<int>());
        ActionGroupsMode = on;
        _placement.ActionGroupsMode = on;
        _gizmo.Enabled = !on && _picker is null && _confirm is null && _flagPicker is null;
        _cataloguePanel.Visible = !on;
        _toolStrip.Visible = !on;
        _symmetry.Visible = !on;
        _stagingColumn.Visible = !on;
        _actionGroups.Visible = on;
        _topBar.SetActionGroupsMode(on);
        if (on)
            _actionGroups.SelectEntry(null);
        else
        {
            _actionGroups.SelectEntry(null);
            _scene.SetSelection(Array.Empty<int>());
        }
        _outlinedId = null;
        UpdateStatus();
    }

    /// <summary>Shows the editor: it takes input, its camera is current and its panels are up. The crew is chosen from the game's roster as the save has it now.</summary>
    public void Enter()
    {
        _crew = new EditorCrewAssignment(EditorCrewAssignment.RosterFromSave(_persistentSave()));
        Active = true;
        ProcessMode = ProcessModeEnum.Inherit;
        _scene.Visible = true;
        _ui.Visible = true;
        _modal.Visible = true;
        _scene.Camera.MakeCurrent();
        ApplyShadows();
        FrameDraft();
        UpdateStatus();
    }

    /// <summary>Hides the editor, keeping its draft; any part in hand goes back where it came from.</summary>
    public void Leave()
    {
        _placement.Cancel();
        _gizmo.ClearSelection();
        _partWindows.CloseAll();
        ClosePicker();
        _crewWindow.Close();
        CloseConfirm();
        SetActionGroupsMode(false);
        _scene.SetHighlight(Array.Empty<int>());
        Active = false;
        _interior.ReleaseShadows();
        _scene.Visible = false;
        _ui.Visible = false;
        _modal.Visible = false;
        ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Points the camera at the middle of the draft (the origin when empty).</summary>
    public void FrameDraft()
    {
        var any = false;
        var centre = Vector3.Zero;
        foreach (var e in _draft.Entries)
        {
            centre += _scene.Frames.ToGodot(e.AssemblyPose.Position);
            any = true;
        }
        _scene.Camera.CentreOn(any ? centre / _draft.Entries.Count : _scene.Frames.Origin);
    }

    // ---- save, load, launch -----------------------------------------------------------------------------------------------

    /// <summary>Saves the draft as <paramref name="shipName"/> in the active game's building folder. Returns the path, or null (an empty draft, or no game).</summary>
    public string? Save(string shipName)
    {
        if (_draft.Entries.Count == 0)
        {
            Note("Nothing to save: the craft is empty.");
            return null;
        }
        if (_shipsDirectory() is not { } directory)
        {
            Note("Nothing saved: no game is active, so there is no Ships folder to write to.");
            return null;
        }
        try
        {
            var path = EditorCraftFiles.Save(_draft, _catalogue, shipName, directory);
            Note($"Saved {Path.GetFileName(path)}");
            GD.Print($"[Periapsis.Godot] editor saved {path}");
            return path;
        }
        catch (Exception ex)
        {
            Note("Save failed: " + ex.Message);
            GD.PushWarning($"[Periapsis.Godot] editor save failed: {ex}");
            return null;
        }
    }

    /// <summary>
    /// Loads a craft file into the editor, replacing the draft. Returns false (and says why in the status line) when it does not load. <paramref name="shipName"/> is the name
    /// the top bar shows (plan 324: a revert's file is not named after the ship); null shows the file's name.
    /// </summary>
    public bool LoadFile(string path, string? shipName = null)
    {
        _placement.Cancel();
        _gizmo.ClearSelection();
        _partWindows.CloseAll();
        var loaded = EditorCraftFiles.Load(path, _catalogue, out var warnings, out var error);
        if (loaded is null)
        {
            Note("Load failed: " + error.Split('\n')[0]);
            GD.PushWarning($"[Periapsis.Godot] editor load failed for {path}: {error}");
            return false;
        }
        _draft = loaded;
        _actionGroups.SelectEntry(null);
        _topBar.SetFlag(CraftFlag);
        _crew.Reset(); // the seats are by part index: another craft, other seats
        _topBar.SetShipName(shipName ?? Path.GetFileNameWithoutExtension(path));
        _scene.Rebuild(_draft);
        FrameDraft();
        RefreshCentres();
        Note($"Loaded {Path.GetFileName(path)}" + (warnings.Count > 0 ? $" ({warnings.Count} warning(s))" : ""));
        GD.Print($"[Periapsis.Godot] editor loaded {path}: {_draft.Entries.Count} part(s)");
        return true;
    }

    /// <summary>Starts again with an empty draft.</summary>
    public void Clear()
    {
        _placement.Cancel();
        _gizmo.ClearSelection();
        _partWindows.CloseAll();
        _draft = new EditorAssemblyDraft(_facility) { MissionFlag = FlagLibrary.Agency };
        _actionGroups.SelectEntry(null);
        _crew.Reset();
        _scene.Rebuild(_draft);
        RefreshCentres();
        Note("Cleared.");
    }

    /// <summary>The Clear button (plan 309): asks first, because it throws the craft away. An empty draft has nothing to clear.</summary>
    public void RequestClear()
    {
        if (_confirm is not null)
            return;
        if (_draft.Entries.Count == 0)
        {
            Note("Nothing to clear: the craft is empty.");
            return;
        }
        _placement.Cancel();
        var count = _draft.Entries.Count;
        _confirm = new ConfirmDialog("Clear the craft?", $"All {count} part{(count == 1 ? "" : "s")} are removed from the editor. A craft you saved is not touched.", "Clear");
        _confirm.Confirmed += () =>
        {
            CloseConfirm();
            Clear();
        };
        _confirm.Cancelled += CloseConfirm;
        _modal.AddChild(_confirm);
        SetWindowOpen(true);
    }

    private void CloseConfirm()
    {
        if (_confirm is null)
            return;
        _modal.RemoveChild(_confirm);
        _confirm.QueueFree();
        _confirm = null;
        SetWindowOpen(false);
    }

    // ---- centre markers --------------------------------------------------------------------------------------------------------------

    /// <summary>Shows or hides the centre-of-mass (yellow) and centre-of-thrust (cyan) markers (plan 309; hidden by default as in the Unity editor).</summary>
    public void ShowCentres(bool show)
    {
        _showCentres = show;
        _toolStrip.SetMarkersShown(show);
        RefreshCentres();
    }

    /// <summary>Shows or hides the centre-of-lift marker (plan 353; hidden by default).</summary>
    public void ShowCentreOfLift(bool show)
    {
        _showLift = show;
        _toolStrip.SetLiftShown(show);
        RefreshCentres();
    }

    /// <summary>Puts the markers at the shared <see cref="EditorCentres"/> and <see cref="EditorCentreOfLift"/> of the draft as it stands.</summary>
    public void RefreshCentres()
    {
        if (_scene is null)
            return;
        if (_draft.Entries.Count == 0)
        {
            _centres = null;
            _centreOfLift = null;
            _scene.SetCentres(null, null, _showCentres);
            _scene.SetCentreOfLift(null, _showLift);
            return;
        }
        var centres = EditorCentres.Compute(_draft, _catalogue);
        _centres = centres;
        _scene.SetCentres(centres.CentreOfMass, centres.CentreOfThrust, _showCentres);
        _centreOfLift = PhysicsConfig?.Invoke() is { } physics ? EditorCentreOfLift.Compute(_draft, _catalogue, physics) : null;
        _scene.SetCentreOfLift(_centreOfLift, _showLift);
    }

    // ---- autosave (plan 309) -------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Writes the draft as the building's autosave, <c>autosave-&lt;VAB|SPH&gt;.craft</c> in the active game's Editor folder (the shared <see cref="EditorCraftFiles"/> rule the Unity
    /// editor follows). Nothing is written for an empty draft or with no game. Returns the path, or null.
    /// </summary>
    public string? WriteAutosave()
    {
        if (_draft.Entries.Count == 0 || _editorDirectory() is not { } directory)
            return null;
        try
        {
            var path = EditorCraftFiles.WriteAutosave(_draft, _catalogue, directory);
            GD.Print($"[Periapsis.Godot] editor autosave {path}");
            return path;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Periapsis.Godot] editor autosave failed: {ex}");
            return null;
        }
    }

    /// <summary>
    /// Entering the building again: the craft last left or launched is loaded from the autosave, as the Unity editor does on entry. Only an empty draft is replaced (a craft
    /// already on the floor is newer than the file). False when there is no autosave or it does not load.
    /// </summary>
    public bool RestoreAutosave()
    {
        if (_draft.Entries.Count > 0 || _editorDirectory() is not { } directory)
            return false;
        var path = EditorCraftFiles.AutosavePath(directory, _facility);
        if (!File.Exists(path) || !LoadFile(path))
            return false;
        _topBar.SetShipName("");
        Note("Restored the craft you left (autosave).");
        return true;
    }

    /// <summary>Return (plan 309): the craft is autosaved, then the host gives the screen back to the hub.</summary>
    public void Return()
    {
        WriteAutosave();
        ReturnRequested?.Invoke();
    }

    /// <summary>
    /// Writes the draft as the game's launch file and asks the host to spawn it, at the building's site. Refused (with the reason in the status line) for an empty
    /// draft or with no game. Returns the launch file's path or null.
    /// </summary>
    public string? Launch()
    {
        if (_draft.Entries.Count == 0)
        {
            Note("Nothing to launch: the craft is empty.");
            return null;
        }
        if (_editorDirectory() is not { } directory)
        {
            Note("Nothing launched: no game is active, so there is no Editor folder to write to.");
            return null;
        }
        _placement.Cancel();
        try
        {
            var path = EditorCraftFiles.WriteLaunch(_draft, _catalogue, directory);
            GD.Print($"[Periapsis.Godot] editor launch file {path}");
            // The launched craft is what the building shows next time (plan 309; the Unity editor copies launch.craft the same way).
            EditorCraftFiles.CopyLaunchToAutosave(path, directory, _facility);
            LaunchRequested?.Invoke(path);
            return path;
        }
        catch (Exception ex)
        {
            Note("Launch failed: " + ex.Message);
            GD.PushWarning($"[Periapsis.Godot] editor launch failed: {ex}");
            return null;
        }
    }

    private void OpenLoad()
    {
        if (_picker is not null)
            return;
        _placement.Cancel();
        var entries = new List<CraftListEntry>();
        foreach (var entry in _craftList())
        {
            if (entry.Facility == (_facility == EditorFacility.SPH ? CraftFacility.Sph : CraftFacility.Vab))
                entries.Add(entry);
        }
        _picker = new CraftPicker("Load craft", $"{(_facility == EditorFacility.SPH ? "Spaceplane hangar" : "Assembly building")} craft: yours first, then the install's.", entries);
        _picker.Chosen += entry =>
        {
            ClosePicker();
            LoadFile(entry.Path);
        };
        _picker.Cancelled += ClosePicker;
        _modal.AddChild(_picker);
        SetWindowOpen(true);
    }

    private FlagPicker? _flagPicker;

    /// <summary>The craft's flag (plan 350): its own (<c>missionFlag</c>), else the agency flag.</summary>
    public string CraftFlag => FlagLibrary.UrlOrDefault(_draft.MissionFlag ?? FlagLibrary.Agency);

    /// <summary>The flag picker while it is open, or null.</summary>
    public FlagPicker? FlagPickerWindow => _flagPicker;

    /// <summary>Opens the craft's flag picker (what the top bar's flag button does).</summary>
    public void OpenFlagPicker()
    {
        if (_picker is not null || _flagPicker is not null)
            return;
        _placement.Cancel();
        FlagLibrary.EnsureUserFolder();
        FlagLibrary.Rescan();
        _flagPicker = new FlagPicker("Craft flag", CraftFlag);
        _flagPicker.Chosen += url =>
        {
            CloseFlagPicker();
            SetCraftFlag(url);
        };
        _flagPicker.Cancelled += CloseFlagPicker;
        _modal.AddChild(_flagPicker);
        SetWindowOpen(true);
    }

    private void CloseFlagPicker()
    {
        if (_flagPicker is null)
            return;
        _modal.RemoveChild(_flagPicker);
        _flagPicker.QueueFree();
        _flagPicker = null;
        SetWindowOpen(false);
    }

    /// <summary>Gives the craft a flag: every flag decal in the editor shows it, and Save and Launch write it as <c>missionFlag</c>.</summary>
    public void SetCraftFlag(string url)
    {
        _draft.MissionFlag = FlagLibrary.UrlOrDefault(url);
        _scene.RefreshFlags(_draft, _draft.MissionFlag);
        _topBar.SetFlag(CraftFlag);
        Note("Craft flag: " + FlagLibrary.DisplayName(_draft.MissionFlag));
    }

    private void ClosePicker()
    {
        if (_picker is null)
            return;
        _modal.RemoveChild(_picker);
        _picker.QueueFree();
        _picker = null;
        SetWindowOpen(false);
    }

    private void SetWindowOpen(bool open)
    {
        _scene.Camera.InputEnabled = !open;
        _placement.KeysEnabled = !open;
        _gizmo.Enabled = !open && !ActionGroupsMode;
    }

    // ---- state ---------------------------------------------------------------------------------------------------------------

    private void OnDraftChanged()
    {
        UpdateStatus();
        RefreshCentres();
    }

    private void Note(string text)
    {
        _lastNote = text;
        UpdateStatus();
    }

    /// <summary>The status line: the part in hand, else the last note, with the parts and the dry mass of the craft.</summary>
    public void UpdateStatus()
    {
        if (_topBar is null)
            return;
        var parts = _draft.Entries.Count;
        var mass = 0.0;
        foreach (var e in _draft.Entries)
            mass += e.MassTonnes ?? (_catalogue.TryGet(e.PartName, out var def) ? def?.MassTonnes ?? 0.0 : 0.0);
        var summary = string.Format(CultureInfo.InvariantCulture, "{0} part{1}, {2:F3} t dry", parts, parts == 1 ? "" : "s", mass);
        var line = ActionGroupsMode ? "Action groups: pick a group, click a part, Add or Remove. Parts of a symmetry set go together." : _placement.Placing ? _placement.DescribeHand() : _gizmo.Selected is not null ? DescribeGizmo() : _lastNote;
        _topBar.SetStatus(string.IsNullOrEmpty(line) ? summary : summary + "   |   " + line);
    }

    /// <summary>One line on the offset gizmo: the selected part, and the drag in progress with its amount.</summary>
    public string DescribeGizmo()
    {
        if (_gizmo.Selected is not { } id || !_draft.TryGetEntry(id, out var entry))
            return "";
        var ci = CultureInfo.InvariantCulture;
        if (_gizmo.Drag is { } drag)
        {
            var axis = "XYZ"[drag.Axis];
            return drag.IsRotate
                ? string.Format(ci, "{0}: rotating about {1} by {2:F0} deg", entry.PartName, axis, drag.Amount)
                : string.Format(ci, "{0}: moving along {1}{2} by {3:F2} m", entry.PartName, drag.Axis == 2 ? "-" : "", axis, drag.Amount);
        }
        return $"{entry.PartName} selected: drag a {(_draft.HangarTool == EditorHangarTool.Rotate ? "ring to turn it" : "arrow to move it")}. Escape deselects.";
    }

    private string? _outlinedId;
    private int _outlinedVersion = -1;
    private int _outlinedMembers = -1;

    /// <summary>Plan 353: the selected part (the Move or Rotate tool's) and the members of its symmetry set carry the outline; it follows the gizmo's selection and the scene's rebuilds.</summary>
    private void RefreshSelectionOutline()
    {
        // Plan 375: in Action Groups mode the outline is the clicked part set's, kept by the panel.
        if (ActionGroupsMode)
            return;
        var id = _draft.HangarTool == EditorHangarTool.Place ? null : _gizmo.Selected;
        var ids = new List<string>();
        if (id is not null && _draft.TryGetEntry(id, out _))
        {
            foreach (var member in _draft.GetGroupMembers(id))
                ids.Add(member.EntryId);
        }
        if (id == _outlinedId && _scene.Version == _outlinedVersion && ids.Count == _outlinedMembers)
            return;
        _outlinedId = id;
        _outlinedVersion = _scene.Version;
        _outlinedMembers = ids.Count;
        _scene.SetSelection(IndicesOf(ids));
    }

    private int _hoverTick;
    private string? _hoverEntry;
    private bool _hoverFrom3D;

    /// <summary>Plan 375: in Action Groups mode the part under the cursor that has an action lights up (its whole symmetry set), about 15 times a second.</summary>
    private void HoverActionGroupsPart()
    {
        if (++_hoverTick % 4 != 0)
            return;
        string? entry = null;
        if (!_actionGroups.Covers(_placement.Cursor))
        {
            var index = _placement.PartIndexUnderCursor();
            if (index >= 0 && index < _draft.Entries.Count)
            {
                var id = _draft.Entries[index].EntryId;
                if (_draft.IsConnectedToRoot(id) && EditorActionGroups.HasActions(_draft, _catalogue, id))
                    entry = id;
            }
        }
        else if (!_hoverFrom3D)
            return; // the pointer is over a panel: its own rows decide what is lit
        if (entry == _hoverEntry && (entry is not null || !_hoverFrom3D))
            return;
        _hoverEntry = entry;
        _hoverFrom3D = entry is not null;
        _scene.SetHighlight(entry is null ? Array.Empty<int>() : IndicesOf(_draft.GetGroupMembers(entry).Select(m => m.EntryId).ToList()));
    }

    public override void _Process(double delta)
    {
        if (!Active)
            return;
        RefreshSelectionOutline();
        if (ActionGroupsMode)
            HoverActionGroupsPart();
        if (_gizmo.Dragging)
            UpdateStatus();
        var typing = (_topBar.NameField?.HasFocus() ?? false) || (_cataloguePanel.SearchField?.HasFocus() ?? false);
        _placement.KeysEnabled = !typing && _picker is null;
        if (_placement.Placing || _wasPlacing)
            UpdateStatus();
        _wasPlacing = _placement.Placing;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // A click in the 3D view takes the keyboard back from a text field.
        if (@event is InputEventMouseButton { Pressed: true })
            GetViewport().GuiReleaseFocus();
        if (@event is not InputEventKey { Pressed: true, Echo: false } key || !_placement.KeysEnabled)
            return;
        var bindings = _bindings();
        if (bindings.Matches("editor.symmetry_cycle_count", key))
            _draft.CycleCount();
        else if (bindings.Matches("editor.symmetry_toggle_method", key))
            _draft.ToggleMethod();
        else if (bindings.Matches("editor.toggle_surface_snap", key))
            _draft.ToggleSurfaceSnap();
        else
            return;
        _symmetry.Refresh();
        if (_placement.Placing)
            _placement.Hover();
        GetViewport().SetInputAsHandled();
    }
}
