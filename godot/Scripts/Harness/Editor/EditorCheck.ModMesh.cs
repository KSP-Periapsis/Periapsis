// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1763, <c>editor-part-mods -mods-kpbs-mesh</c> (native layer on with Kerbal Planetary Base Systems named in <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>). Four states of the
/// corridor (<c>KKAOSS_corridor_6</c>), each shot as the editor draws it: alone; with a stock pod on its top; with a stock tank on its front node as well; the
/// tank taken off again. The corridor's module turns model objects off or on from its attachments; the editor reads them from the provider's editor craft and
/// hides them by name. Plan 1766: the corridor is placed as a player's first part (<c>EditorPlacementController.Pick</c>), and every later edit the script makes is
/// followed by <c>EditorPlacementController.DraftEdited</c>, the refresh a placement makes (the building, the status, the mods' craft).
/// The module's rule, measured in flight (<c>ModelObjectVisibilityTests</c>): with no attachment at all it turns nothing off; with something on its top, its
/// unattached ends (Front included) go off. The strict checks say so: alone reports nothing, the pod on top hides Front, a tank on the front keeps it.
/// Plan 1766 also probes the three other parts that carry the same module (<c>KKAOSS_drill</c> on its back node, <c>KKAOSS_CrossSection_g</c> and
/// <c>KKAOSS_corridor_4</c> on their top node): each alone, then with a pod on that node. Recorded, not asserted (the expected rule is not measured for them).
/// <c>kpbs-mesh-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    private const string KpbsCorridorPart = "KKAOSS_corridor_6";
    private const string KpbsPodPart = "mk1pod_v2";

    /// <summary>Plan 1766: the other parts of the same module, each with the stack node a pod goes on.</summary>
    private static readonly (string Part, string Node)[] KpbsProbeParts =
    {
        ("KKAOSS_drill", "node_stack_back"),
        ("KKAOSS_CrossSection_g", "node_stack_top"),
        ("KKAOSS_corridor_4", "node_stack_top"),
    };

    private void AddKpbsMeshScript()
    {
        string? corridorId = null;
        string? tankId = null;
        var mesh = new Dictionary<string, string>(StringComparer.Ordinal);
        _report["kpbsMesh"] = mesh;
        Do(() =>
        {
            Editor.Draft.Clear();
            Editor.Placement.DraftEdited(); // the empty craft, as a New craft gives it
            Editor.Placement.Pick(Editor.PartCatalogue.ByName[KpbsCorridorPart]);
            corridorId = Editor.Draft.RootEntryId;
            Check(corridorId is not null, "the corridor is the craft's root part");
        });
        // The craft reaches the provider at most every 0.5 s; the modules react to it, then the editor takes the change.
        Wait(3.0);
        Do(() =>
        {
            var alone = HiddenObjectsOf(corridorId);
            mesh["alone"] = alone;
            mesh["partsAlone"] = Editor.Draft.Entries.Count.ToString(CultureInfo.InvariantCulture);
            Check(Editor.Draft.Entries.Count == 1, "the corridor alone is the one part in the draft");
            Check(alone.Length == 0, "the corridor with nothing attached reports nothing off (as the module does in flight)");
            Shot("kpbs-mesh-corridor-alone.png");
        });
        Do(() =>
        {
            var corridor = Editor.PartCatalogue.ByName[KpbsCorridorPart];
            var pod = Editor.PartCatalogue.ByName[KpbsPodPart];
            var top = corridor.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
            var podBottom = pod.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
            Editor.Draft.Attach(corridorId!, top, KpbsPodPart, podBottom, pod.MassTonnes);
            Editor.Placement.DraftEdited();
        });
        Wait(3.0);
        Do(() =>
        {
            var podded = HiddenObjectsOf(corridorId);
            mesh["pod"] = podded;
            mesh["podFrontOff"] = podded.Split(',').Contains("Front") ? "yes" : "no";
            mesh["partsPod"] = Editor.Draft.Entries.Count.ToString(CultureInfo.InvariantCulture);
            Check(mesh["partsPod"] == "2", "the pod on the corridor's top is in the draft (two parts)");
            Check(mesh["podFrontOff"] == "yes", "the corridor with a pod on its top and nothing on its front hides Front");
            Shot("kpbs-mesh-corridor-pod.png");
        });
        Do(() =>
        {
            var corridor = Editor.PartCatalogue.ByName[KpbsCorridorPart];
            var tank = Editor.PartCatalogue.ByName["fuelTank"];
            var front = corridor.GetAttachmentNodes().First(n => n.Key == "node_stack_front");
            var top = tank.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
            tankId = Editor.Draft.Attach(corridorId!, front, "fuelTank", top, tank.MassTonnes);
            Editor.Placement.DraftEdited();
        });
        Wait(3.0);
        Do(() =>
        {
            var tanked = HiddenObjectsOf(corridorId);
            mesh["tank"] = tanked;
            mesh["tankFrontOff"] = tanked.Split(',').Contains("Front") ? "yes" : "no";
            mesh["partsTanked"] = Editor.Draft.Entries.Count.ToString(CultureInfo.InvariantCulture);
            Check(mesh["partsTanked"] == "3", "the tank on the front is in the draft (three parts)");
            Check(mesh["tankFrontOff"] == "no", "the corridor with a tank on its front does not hide Front");
            Shot("kpbs-mesh-corridor-tank.png");
        });
        Do(() =>
        {
            Editor.Draft.Detach(tankId!);
            Editor.Placement.DraftEdited();
        });
        Wait(3.0);
        Do(() =>
        {
            var again = HiddenObjectsOf(corridorId);
            mesh["detached"] = again;
            mesh["detachedFrontOff"] = again.Split(',').Contains("Front") ? "yes" : "no";
            Check(mesh["detachedFrontOff"] == "yes", "the corridor after its tank is taken off hides Front again");
        });
        foreach (var (part, node) in KpbsProbeParts)
        {
            var key = part.Replace("KKAOSS_", "", StringComparison.Ordinal);
            string? probeId = null;
            Do(() =>
            {
                Editor.Draft.Clear();
                Editor.Placement.DraftEdited();
                Editor.Placement.Pick(Editor.PartCatalogue.ByName[part]);
                probeId = Editor.Draft.RootEntryId;
                Check(probeId is not null, part + " is placed as the root");
            });
            Wait(3.0);
            Do(() =>
            {
                mesh[key + "-alone"] = HiddenObjectsOf(probeId);
                Shot("kpbs-mesh-" + key + "-alone.png");
            });
            Do(() =>
            {
                var probe = Editor.PartCatalogue.ByName[part];
                var pod = Editor.PartCatalogue.ByName[KpbsPodPart];
                var at = probe.GetAttachmentNodes().First(n => n.Key == node);
                var podBottom = pod.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
                Editor.Draft.Attach(probeId!, at, KpbsPodPart, podBottom, pod.MassTonnes);
                Editor.Placement.DraftEdited();
            });
            Wait(3.0);
            Do(() =>
            {
                mesh[key + "-pod"] = HiddenObjectsOf(probeId);
                Check(Editor.Draft.Entries.Count == 2, part + " with a pod on " + node + " is two parts in the draft");
                Shot("kpbs-mesh-" + key + "-pod.png");
            });
        }
        Do(Finish);
    }

    /// <summary>Plan 1763: the model objects the editor part's modules changed, comma separated (empty when none), as the provider reports them.</summary>
    private static string HiddenObjectsOf(string? entryId) =>
        entryId is null ? "" : string.Join(",", ExternalModules.Provider?.EditorHiddenObjects(entryId) ?? Array.Empty<string>());
}
