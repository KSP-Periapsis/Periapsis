// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1539: the words of the part window's action list that many places share (the reason a command is greyed on a craft the player does not
/// control, the reason a person outside is told instead). Read per call so a language change shows at once; equality checks against them must use the
/// property, never a literal.
/// </summary>
public static class ActionText
{
    /// <summary>The greyed-out reason on a vessel that is not the controlled one.</summary>
    public static string NotControlled => OwnText.Get("#PERI_act_not_controlled");

    /// <summary>What a person outside is told in place of <see cref="NotControlled"/>.</summary>
    public static string BoardToUse => OwnText.Get("#PERI_act_board_to_use");

    /// <summary>The label of a deploy action on a deployable of the given kind (<c>panel</c>, <c>antenna</c>, <c>radiator</c>, <c>leg</c>, <c>gear</c>, <c>drill</c>).</summary>
    public static string Deploy(string noun) => noun switch
    {
        "panel" => OwnText.Get("#PERI_act_deploy_panel"),
        "antenna" => OwnText.Get("#PERI_act_deploy_antenna"),
        "radiator" => OwnText.Get("#PERI_act_deploy_radiator"),
        "leg" => OwnText.Get("#PERI_act_deploy_leg"),
        "gear" => OwnText.Get("#PERI_act_deploy_gear"),
        _ => OwnText.Get("#PERI_act_deploy_drill"),
    };

    /// <summary>The label of a retract action on a deployable of the given kind.</summary>
    public static string Retract(string noun) => noun switch
    {
        "panel" => OwnText.Get("#PERI_act_retract_panel"),
        "antenna" => OwnText.Get("#PERI_act_retract_antenna"),
        "radiator" => OwnText.Get("#PERI_act_retract_radiator"),
        "leg" => OwnText.Get("#PERI_act_retract_leg"),
        "gear" => OwnText.Get("#PERI_act_retract_gear"),
        _ => OwnText.Get("#PERI_act_retract_drill"),
    };
}
