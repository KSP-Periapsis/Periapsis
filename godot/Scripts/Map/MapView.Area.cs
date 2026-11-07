// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 793: the place a contract asks for (a biome and a situation: splashed is the cells below sea level, landed the ones above) drawn on the body in the ore overlay's stripes, in its own colour. It
/// follows the highlighted contract (the one "View in tracking station" or the Missions list chose), is one row of the rail's Overlays tool, and its raster comes from the session, which makes it once per place on
/// a worker thread; a texture is made once per raster, never per frame.
/// </summary>
public sealed partial class MapView
{
    /// <summary>The id of the contract area's row in the Overlays tool.</summary>
    public const string ContractAreaOverlayId = "contract-area";

    /// <summary>One step above the ore overlay's shell, so the two never fight over the same depth.</summary>
    private const float AreaShellScale = 1.008f;

    private sealed class AreaNode
    {
        public MeshInstance3D Mesh = null!;
        public ContractAreaMap Map = null!;
        public ImageTexture Texture = null!;
    }

    private AreaNode? _area;
    private bool _areaOn = true;
    private ContractArea? _areaPlace;
    private bool _areaBuilding;

    /// <summary>True when the area overlay is switched on (on whenever a contract is viewed in the station).</summary>
    public bool ContractAreaOn
    {
        get => _areaOn;
        set => _areaOn = value;
    }

    /// <summary>The raster drawn now, or null while there is none (no contract highlighted, none with a place, or still being built).</summary>
    public ContractAreaMap? ContractAreaShown => _area?.Map;

    /// <summary>The overlay sphere of the area (for the harness), or null.</summary>
    public MeshInstance3D? ContractAreaMesh => _area?.Mesh;

    /// <summary>True while the highlighted contract's raster is still being made.</summary>
    public bool ContractAreaBuilding => _areaBuilding;

    private string ContractTitleOf(int contractId)
    {
        foreach (var choice in FlightAreaChoices)
        {
            if (choice.Id == contractId)
                return choice.Title;
        }
        return "";
    }

    /// <summary>The row's detail line: the place and how many cells it covers.</summary>
    public string ContractAreaDetail()
    {
        if (_areaPlace is not { } place)
            return "";
        if (_area is { } node)
        {
            var where = (StationMode ? "" : ContractTitleOf(HighlightedContractId) + ", ") + place.Describe();
            return node.Map.CellCount == 0 ? Txt.Get("#PERI_map_area_no_ground", where) : Txt.Get("#PERI_map_area_cells", where, node.Map.CellCount.ToString("N0", CultureInfo.InvariantCulture));
        }
        return Txt.Get(_areaBuilding ? "#PERI_map_area_working" : "#PERI_map_area_not_on_map", place.Describe());
    }

    /// <summary>"View in tracking station" of a contract with a place: highlights it, switches the overlay on and focuses its body.</summary>
    public void ViewContractArea(int contractId, int bodyId)
    {
        HighlightContract(contractId);
        _areaOn = true;
        FocusBody(bodyId);
    }

    private List<(int Id, string Title)> _flightAreaChoices = new();
    private ulong _flightAreaChoicesMsec = ulong.MaxValue;

    /// <summary>Plan 805: the accepted contracts with a place that the flight map can show (read at most twice a second).</summary>
    public IReadOnlyList<(int Id, string Title)> FlightAreaChoices
    {
        get
        {
            var now = Time.GetTicksMsec();
            if (_flightAreaChoicesMsec == ulong.MaxValue || now - _flightAreaChoicesMsec > 500)
            {
                _flightAreaChoices = _session.ActiveContractsWithArea();
                _flightAreaChoicesMsec = now;
            }
            return _flightAreaChoices;
        }
    }

    /// <summary>
    /// Plan 805: a press of the row in a flight's map steps through the accepted contracts that ask for a place (none, the first, the second, ...), because nothing else highlights a contract there; in the
    /// station the row stays a plain switch for the contract viewed.
    /// </summary>
    public void CycleFlightContractArea()
    {
        var choices = _flightAreaChoices = _session.ActiveContractsWithArea();
        _flightAreaChoicesMsec = Time.GetTicksMsec();
        var index = -1;
        for (var i = 0; i < choices.Count; i++)
        {
            if (choices[i].Id == HighlightedContractId)
                index = i;
        }
        if (index + 1 < choices.Count)
        {
            HighlightContract(choices[index + 1].Id);
            _areaOn = true;
        }
        else
            HighlightContract(0);
    }

    private void CreateContractAreaUi()
    {
        Overlays.Register(new OverlayEntry
        {
            Id = ContractAreaOverlayId,
            Group = Txt.Get("#PERI_map_group_contracts"),
            Label = Txt.Get("#PERI_map_contract_area"),
            Available = () => StationMode ? _areaPlace is not null : FlightAreaChoices.Count > 0,
            IsOn = () => _areaOn && (StationMode || HighlightedContractId != 0),
            Toggle = () =>
            {
                if (StationMode)
                    _areaOn = !_areaOn;
                else
                    CycleFlightContractArea();
            },
            Detail = () => !StationMode && HighlightedContractId == 0
                ? Txt.Get("#PERI_map_area_pick", FlightAreaChoices.Count.ToString(CultureInfo.InvariantCulture))
                : ContractAreaDetail(),
        });
    }

    private void FreeContractArea()
    {
        _area?.Mesh.QueueFree();
        _area = null;
    }

    /// <summary>Keeps one overlay sphere on the body of the highlighted contract's place once its raster is made (and none otherwise).</summary>
    private void UpdateContractArea(Periapsis.Sim.World.World world)
    {
        var place = HighlightedContractId != 0 ? _session.ContractAreaOf(HighlightedContractId) : null;
        _areaPlace = place;
        _areaBuilding = false;
        ContractAreaMap? map = null;
        if (place is not null)
        {
            var task = _session.ContractAreaMapTask(place);
            _areaBuilding = !task.IsCompleted;
            if (task.IsCompletedSuccessfully)
                map = task.Result;
        }
        var bodyId = -1;
        if (map is not null)
        {
            foreach (var body in world.Bodies)
            {
                if (body.Name == map.Area.Body)
                    bodyId = body.Id;
            }
        }
        if (map is null || bodyId < 0 || !_spheres.TryGetValue(bodyId, out var entry))
        {
            FreeContractArea();
            return;
        }
        if (_area is null || !ReferenceEquals(_area.Map, map) || _area.Mesh.GetParent() != entry.Root)
        {
            FreeContractArea();
            var image = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgba8, map.ToRgba());
            var texture = ImageTexture.CreateFromImage(image);
            var mesh = new MeshInstance3D
            {
                Name = "ContractArea",
                Mesh = new SphereMesh { Radius = AreaShellScale, Height = 2f * AreaShellScale, RadialSegments = 96, Rings = 48 },
                Layers = MapLayerMask,
                MaterialOverride = StripedMaterialFor(texture),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            entry.Root.AddChild(mesh);
            _area = new AreaNode { Mesh = mesh, Map = map, Texture = texture };
        }
        if (_area.Mesh.Visible != _areaOn)
            _area.Mesh.Visible = _areaOn;
    }
}
