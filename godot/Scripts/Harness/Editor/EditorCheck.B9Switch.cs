// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 678, a step of the <c>editor-variants</c> scenario: the player switches a B9 part switch subtype in the part window. No mod corpus is needed: a fixture part with two switchers
/// (the mount, which shows other objects of the stock twin-shroud engine model, and the tank, which holds fuel and weighs by its volume) is added to the editor's catalogue with the stock
/// model's file names. A symmetry pair is switched through the window's dropdowns; the objects drawn, the masses, the fills and the saved <c>currentSubtype</c> are checked, the
/// craft is saved and loaded back, and one picture is taken (<c>editor-b9-switch.png</c>).
/// </summary>
public sealed partial class EditorCheck
{
    private const string B9Fixture = "b9Fixture678";

    private const string B9FixtureConfig = """
        B9_TANK_TYPE
        {
            name = Fixture678Fuel
            tankMass = 0.0001
            tankCost = 0.375
            RESOURCE
            {
                name = LiquidFuel
                unitsPerVolume = 1
            }
        }
        PART
        {
            name = b9Fixture678
            title = B9 fixture
            MODEL
            {
                model = Squad/Parts/Engine/liquidEngineLV-909_v2/TerrierV2
            }
            rescaleFactor = 1
            node_stack_top = 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 1
            node_stack_bottom = 0.0, -0.83, 0.0, 0.0, -1.0, 0.0, 1
            mass = 0.5
            cost = 100
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Mount
                switcherDescription = Mount
                SUBTYPE
                {
                    name = Short
                    title = Short shroud
                    transform = ShortShroud
                    transform = SmTruss
                }
                SUBTYPE
                {
                    name = Truss
                    title = Truss mount
                    transform = TallShroud
                    transform = LgTruss
                    TEXTURE
                    {
                        texture = Squad/Parts/Command/mk1pod_v2/Mk1_v2
                    }
                }
            }
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Tank
                switcherDescription = Tank
                baseVolume = 400
                SUBTYPE
                {
                    name = Fuel
                    title = Liquid Fuel
                    tankType = Fixture678Fuel
                    addedMass = -0.5
                }
                SUBTYPE
                {
                    name = Empty
                    title = Structural
                }
            }
        }
        """;

    /// <summary><c>-mods-b9</c> (plan 1390): with <c>editor-part-mods</c>, the part switch of up to three third-party tank parts is switched through the part window and the numbers are checked, then one is launched.</summary>
    private bool _partModsB9;

    /// <summary>
    /// Plan 1390 (<c>-harness editor-part-mods -mods-parts 0 -mods-b9 1 -install &lt;modded copy&gt;</c>): up to three third-party parts with one switcher of at least two subtypes that fill the tank with different
    /// tank types are placed as the root, each subtype is chosen in the part window, and the part's mass and resources are checked against the documented rule worked out here from the tank types
    /// (the mass differs between subtypes by the added mass plus the volume times the tank mass, a resource holds the volume times its units per volume). The first part is then launched in its last subtype and the
    /// session's inventory is checked for the same resources, its dry mass and the physics state's mass.
    /// </summary>
    private void AddB9ModsScript()
    {
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(_installPath)).Catalogue;
        var candidates = catalogue.Parts
            .Where(p => p.SourceNode.SourceFile is { } s && s.IndexOf('/') > 0 && !s.StartsWith("Squad/", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("SquadExpansion/", StringComparison.OrdinalIgnoreCase)
                        && !p.HiddenFromCatalogue && p.B9Modules.Count == 1 && p.B9Modules[0].ParentId is null && p.B9Modules[0].BaseVolume > 0 && p.B9Modules[0].Subtypes.Count >= 2
                        && p.B9Modules[0].Subtypes.Select(st => st.TankType ?? p.B9Modules[0].TankType).Distinct().Count() >= 2)
            .Take(3).ToList();
        _report["b9Candidates"] = candidates.Select(c => c.Name).ToArray();
        _report["b9PartsWithSwitch"] = catalogue.Parts.Count(p => p.B9Modules.Count > 0);
        _report["b9PartsWithModulePatch"] = catalogue.Parts.Count(p => p.B9Modules.Any(m => m.Subtypes.Any(st => st.ModulePatches is { Count: > 0 })));
        Check(candidates.Count > 0, "the install has a third-party part with a fuel switch to check");
        if (candidates.Count == 0)
            return;
        var rows = new List<string>(); // the VAB is open already (AddPartModsScript)
        _report["b9Rows"] = rows;
        foreach (var candidate in candidates)
        {
            var name = candidate.Name;
            var module = candidate.B9Modules[0];
            var firstMass = double.NaN;
            B9Subtype? first = null;
            var lastMass = double.NaN;
            Do(() =>
            {
                Editor.Clear();
                PickFromCatalogue(name);
            });
            foreach (var subtype in module.Subtypes.Take(4))
            {
                var st = subtype;
                Do(() =>
                {
                    var entry = Editor.Draft.Entries[0];
                    Check(Editor.PartWindows.Open(entry.EntryId, new Vector2(40, 140)) == "opened", name + ": the window opens");
                    Check(Editor.PartWindows.Find(entry.EntryId)!.ChooseB9(module.ModuleId, st.Name), $"{name}: {st.Name} is chosen in the window");
                });
                Add(() => _stepSeconds > 0.4);
                Do(() =>
                {
                    var entry = Editor.Draft.Entries[0];
                    var mass = entry.MassTonnes ?? double.NaN;
                    lastMass = mass;
                    var tank = (st.TankType ?? module.TankType) is { } tn && catalogue.B9TankTypes.TryGetValue(tn, out var t) ? t : null;
                    first ??= st;
                    if (double.IsNaN(firstMass))
                        firstMass = mass;
                    var firstTank = (first!.TankType ?? module.TankType) is { } ftn && catalogue.B9TankTypes.TryGetValue(ftn, out var ft) ? ft : null;
                    var expectedDelta = (st.AddedMass - first.AddedMass) +module.BaseVolume * ((tank?.TankMass ?? 0.0) - (firstTank?.TankMass ?? 0.0));
                    Check(Math.Abs((mass - firstMass) - expectedDelta) < 1e-6, $"{name}/{st.Name}: mass {mass:0.#####} t differs from the first subtype's by {mass - firstMass:0.#####}, the rule says {expectedDelta:0.#####}");
                    var resources = PartWindowModel.BuildEditor(Editor.Draft, entry.EntryId, Editor.PartCatalogue.ByName[name], "x").Resources;
                    var expected = (tank?.Resources ?? new List<B9TankResource>()).ToDictionary(r => r.Name, r => module.BaseVolume * r.UnitsPerVolume);
                    foreach (var own in st.Resources)
                        expected[own.Name] = module.BaseVolume * own.UnitsPerVolume;
                    var same = resources.Count == expected.Count && resources.All(r => expected.TryGetValue(r.Name, out var units) && Math.Abs(units - r.MaxAmount) < 1e-6);
                    Check(same, $"{name}/{st.Name}: the window lists {string.Join(",", resources.Select(r => r.Name + "=" + r.MaxAmount))}, the tank type says {string.Join(",", expected.Select(r => r.Key + "=" + r.Value))}");
                    rows.Add($"{name}/{st.Name}: {mass:0.#####} t; " + string.Join(",", resources.Select(r => r.Name + "=" + r.MaxAmount)));
                });
            }
            if (!ReferenceEquals(candidate, candidates[^1]))
                continue;
            // Launch the last part in the last subtype it was switched to.
            Do(() =>
            {
                // A craft with nobody aboard and no probe core does not launch (plan 832): a stock probe core goes on top of the tank.
                Editor.PartWindows.CloseAll();
                var probe = Editor.PartCatalogue.ByName["probeCoreSphere_v2"];
                var tankEntry = Editor.Draft.Entries[0];
                var tankPart = Editor.PartCatalogue.ByName[name];
                var topNode = tankPart.WithSavedB9(tankEntry.KeptModules).GetAttachmentNodes().First(n => n.Key == "node_stack_top");
                Editor.Draft.Attach(tankEntry.EntryId, topNode, probe.Name, probe.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom"), probe.MassTonnes);
                Editor.Scene.Rebuild(Editor.Draft);
                lastMass += probe.MassTonnes ?? 0.0;
                Editor.Scene.Camera.ClearFreeView();
                Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
            });
            Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 6.0);
            Do(() =>
            {
                var session = Flight!.Session!;
                var inventory = session.PrimaryInventory;
                Check(inventory is not null, name + ": the launch has an inventory");
                if (inventory is null)
                    return;
                var last = module.Subtypes.Take(4).Last();
                var tank = (last.TankType ?? module.TankType) is { } tn && catalogue.B9TankTypes.TryGetValue(tn, out var t) ? t : null;
                var expected = (tank?.Resources ?? new List<B9TankResource>()).ToDictionary(r => r.Name, r => module.BaseVolume * r.UnitsPerVolume);
                foreach (var own in last.Resources)
                    expected[own.Name] = module.BaseVolume * own.UnitsPerVolume;
                var held = inventory.Tanks.GroupBy(x => x.Definition.Name).ToDictionary(g => g.Key, g => g.Sum(x => x.MaxAmount));
                foreach (var (resource, units) in expected)
                    Check(held.TryGetValue(resource, out var have) && Math.Abs(have - units) < 1e-6, $"{name} launched in {last.Name}: {resource} holds {(held.TryGetValue(resource, out var h) ? h : 0)}, the tank type says {units}");
                Check(Math.Abs(inventory.DryMassKg - lastMass * 1000.0) < 1e-3 * Math.Max(1.0, inventory.DryMassKg),
                    $"{name} launched: dry mass {inventory.DryMassKg:0.###} kg, the editor's part weighed {lastMass * 1000.0:0.###} kg");
                var physics = session.PrimaryPhysics?.Mass ?? double.NaN;
                Check(Math.Abs(physics - inventory.TotalMassKg) < 0.005 * inventory.TotalMassKg, $"{name} launched: the physics state weighs {physics:0.##} kg, the inventory {inventory.TotalMassKg:0.##} kg");
                _report["b9Launched"] = $"{name}/{last.Name}: dry {inventory.DryMassKg:0.###} kg, total {inventory.TotalMassKg:0.###} kg, physics {physics:0.###} kg, tanks {string.Join(",", held.Select(r => r.Key + "=" + r.Value))}";
            });
        }
    }

    private string _b9A = "", _b9B = "";

    private PartDefinition RegisterB9Fixture()
    {
        var fixture = PartCatalogue.FromText(B9FixtureConfig).ByName[B9Fixture];
        // The editor's catalogue is built from the install; the fixture joins it as a loaded mod part would (the dictionary behind ByName).
        ((Dictionary<string, PartDefinition>)Editor.PartCatalogue.ByName)[B9Fixture] = fixture;
        return fixture;
    }

    private void AddB9SwitchScript()
    {
        // Two fixture parts as a symmetry pair, each with the pack's default subtypes.
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.PartWindows.CloseAll();
            Editor.Draft.Clear();
            var part = RegisterB9Fixture();
            // Stacked (a craft that is not one piece cannot be saved), and one symmetry set so the window's choice reaches both.
            _b9A = Editor.Draft.PlaceRoot(B9Fixture, part.MassTonnes);
            _b9B = Editor.Draft.Attach(_b9A, part.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom"), B9Fixture, part.GetAttachmentNodes().First(n => n.Key == "node_stack_top"), part.MassTonnes);
            Editor.Draft.FormGroup(new[] { _b9A, _b9B });
            Editor.Scene.Rebuild(Editor.Draft);
            VAim(_b9A, 9);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() =>
        {
            Check(Editor.PartWindows.Open(_b9A, new Vector2(40, 140)) == "opened", "the B9 fixture's window opens");
            var window = Editor.PartWindows.Find(_b9A)!;
            var modules = window.B9ModuleIds.ToArray();
            _variantsReport["b9Switches"] = modules;
            Check(modules.SequenceEqual(new[] { "Mount", "Tank" }), "the window has one switch per B9 module: " + string.Join(",", modules));
            Check(window.B9SubtypeNames("Mount").SequenceEqual(new[] { "Short", "Truss" }), "the mount switch lists its subtypes");
            Check(window.SelectedB9Subtype("Mount") == "Short" && window.SelectedB9Subtype("Tank") == "Fuel", "the defaults are the first subtype of each");
            Check(ObjectShown(_b9A, "ShortShroud") == true && ObjectShown(_b9A, "TallShroud") == false, "by default the short shroud is drawn, the tall one is not");
            Check(Math.Abs(Editor.Draft.Entries.First(e => e.EntryId == _b9A).MassTonnes!.Value - 0.04) < 1e-9, "the default tank weighs 400 x 0.0001 t");
            Check(!Draws(_b9A, "Squad/Parts/Command/mk1pod_v2/Mk1_v2"), "plan 679: by default the part is not drawn with the Truss subtype's texture");
        });
        Do(() =>
        {
            var window = Editor.PartWindows.Find(_b9A)!;
            Check(window.ChooseB9("Mount", "Truss"), "the mount's Truss is chosen in the dropdown");
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            foreach (var id in new[] { _b9A, _b9B })
            {
                var saved = B9PartSwitch.SavedChoices(Editor.Draft.KeptModulesOf(id) ?? Array.Empty<Periapsis.Data.Config.ConfigNode>());
                Check(saved.TryGetValue("Mount", out var mount) && mount == "Truss mount", $"{id}: the draft keeps the Truss mount as its currentSubtype");
                Check(ObjectShown(id, "TallShroud") == true && ObjectShown(id, "LgTruss") == true && ObjectShown(id, "ShortShroud") == false && ObjectShown(id, "SmTruss") == false,
                    $"{id}: the truss mount objects are drawn, the short ones are not");
                Check(Draws(id, "Squad/Parts/Command/mk1pod_v2/Mk1_v2"), $"plan 679: {id} is drawn with the Truss subtype's TEXTURE");
            }
            var window = Editor.PartWindows.Find(_b9A)!;
            Check(window.SelectedB9Subtype("Mount") == "Truss", "the window shows the chosen mount");
            _variantsReport["b9TankMassBefore"] = Editor.Draft.Entries.First(e => e.EntryId == _b9A).MassTonnes;
            Check(window.ChooseB9("Tank", "Empty"), "the tank's Structural is chosen");
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            foreach (var id in new[] { _b9A, _b9B })
                Check(Math.Abs(Editor.Draft.Entries.First(e => e.EntryId == id).MassTonnes!.Value - 0.5) < 1e-9, $"{id}: the structural subtype weighs the part's own 0.5 t");
            Check(PartWindowModel.BuildEditor(Editor.Draft, _b9A, Editor.PartCatalogue.ByName[B9Fixture], "x").Resources.Count == 0, "the structural subtype holds no fuel");
            Check(Editor.PartWindows.Find(_b9A)!.ChooseB9("Tank", "Fuel"), "back to the fuel tank");
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            foreach (var id in new[] { _b9A, _b9B })
                Check(Math.Abs(Editor.Draft.Entries.First(e => e.EntryId == id).MassTonnes!.Value - 0.04) < 1e-9, $"{id}: the fuel subtype weighs 0.04 t again");
            var rows = PartWindowModel.BuildEditor(Editor.Draft, _b9A, Editor.PartCatalogue.ByName[B9Fixture], "x").Resources;
            Check(rows.Count == 1 && rows[0].Name == "LiquidFuel" && Math.Abs(rows[0].MaxAmount - 400) < 1e-9, "the fuel subtype holds 400 units of fuel");
            _variantsReport["b9FuelUnits"] = rows.Select(r => r.Name + "=" + r.MaxAmount).ToArray();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-b9-switch.png"));

        // Saved and loaded back: the choice is the craft's currentSubtype and the part is drawn in it again.
        Do(() =>
        {
            var path = Editor.Save("B9 switch harness");
            var text = path is not null && File.Exists(path) ? File.ReadAllText(path) : "";
            _variantsReport["b9SavedCraft"] = path;
            Check(text.Split("currentSubtype = Truss mount").Length - 1 == 2 && text.Contains("currentSubtype = Liquid Fuel"), "the saved craft carries both parts' currentSubtype of both switches");
            Editor.PartWindows.CloseAll();
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            Check(path is not null && Editor.LoadFile(path), "the saved B9 craft loads back");
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2, "both fixture parts load back");
            foreach (var entry in Editor.Draft.Entries)
            {
                Check(ObjectShown(entry.EntryId, "TallShroud") == true && ObjectShown(entry.EntryId, "ShortShroud") == false, "a loaded part is drawn in its saved mount");
                Check(Draws(entry.EntryId, "Squad/Parts/Command/mk1pod_v2/Mk1_v2"), "plan 679: a loaded part is drawn with its saved subtype's texture");
                Check(Math.Abs(entry.MassTonnes!.Value - 0.04) < 1e-9, "a loaded part weighs its saved tank");
            }
        });
    }
}
