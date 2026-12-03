// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 412: an experiment part that carries a deploy animation in its config opens it when the experiment runs and closes it when the experiment is reset. In the install that is
/// the Mystery Goo unit and the Science Jr. (a <c>ModuleAnimateGeneric</c> clip <c>Deploy</c>: the doors) and the magnetometer (<c>ModuleDeployablePart</c> clip <c>Deploy</c>: the boom).
/// The animation is the part's ordinary deploy state (<see cref="DeployState"/>): it is saved with the vessel, a loaded craft shows the part as it was left, the head plays the clip from the
/// state's fraction, and the part flies the drag cube of its open or closed pose where the config defines both (<c>DragCubeBlend.ForAnimateGenericFraction</c>). Which parts: any
/// part with both an experiment module and a generic or deployable animation, decided from the part's data, never from its name. The robot-arm scanners (<c>ModuleRobotArmScanner</c>
/// clips) are the robotics roadmap's, and the Mk2 lander cabin's hatch doors are a separate toggle from its crew report (its config ties them to nothing).
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The module name of the boom-style deployable (the magnetometer): a clip named by <c>animationName</c>, like the generic animation.</summary>
    public const string DeployablePartModuleName = "ModuleDeployablePart";

    /// <summary>True when the part's experiment plays the part's own animation (it carries both an experiment module and a generic or deployable animation with a clip).</summary>
    public bool ExperimentOpensPart(string? partName)
    {
        if (partName is null || _partCatalogueByName is null || !_partCatalogueByName.TryGetValue(partName, out var def))
            return false;
        var experiment = false;
        var animation = false;
        foreach (var node in def.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var name = node.GetValues("name") is { Count: > 0 } n ? n[0].Trim() : "";
            if (name == "ModuleScienceExperiment")
            {
                // The crew report is a person's report from a seat: the Mk2 lander cabin's hatch doors are their own toggle, not part of it.
                if (!(node.GetValues("experimentID") is { Count: > 0 } id && string.Equals(id[0].Trim(), CrewReportExperimentId, StringComparison.Ordinal)))
                    experiment = true;
            }
            else if ((name == AnimateGenericDeploy.ModuleName || name == DeployablePartModuleName) && node.GetValues("animationName") is { Count: > 0 } clip && !string.IsNullOrWhiteSpace(clip[0]))
                animation = true;
        }
        return experiment && animation;
    }

    /// <summary>Starts the part's open (or close) animation after its experiment ran (or was reset); a part with no animation of its own is left alone.</summary>
    /// <param name="clipOwner">
    /// Plan 1981: the experiment is a DLL module that plays the part's deploy clip itself (DMagic's laser: <c>DMModuleScienceAnimate</c>, which is no stock
    /// animation family, so the port's config check does not see its clip). Its own state opens the part; the one-shot rule still applies.
    /// </param>
    private void PlayExperimentAnimation(int vesselIndex, string partId, string? partName, bool open, bool clipOwner = false)
    {
        if (!clipOwner && !ExperimentOpensPart(partName))
            return;
        // Plan 1571: a one-shot clip (a SIGINT dish: "cannot be retracted") stays out when its experiment is reset.
        if (!open && partName is not null && IsAnimateGenericOneShotName(partName))
            return;
        SetDeployState(vesselIndex, partId, extending: open);
    }
}
