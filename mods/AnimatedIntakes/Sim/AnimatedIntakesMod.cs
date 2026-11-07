// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.AnimatedIntakes;

/// <summary>Plan 1525 (ADR-019): the Animated Intakes mod's registration.</summary>
public sealed class AnimatedIntakesMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "Animated Intakes";

    /// <inheritdoc />
    public IReadOnlyList<ModuleBehaviourDefinition> Modules { get; } = new ModuleBehaviourDefinition[] { new AnimatedIntakeDefinition() };

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes { get; } = new Dictionary<string, ModuleDocNote>(StringComparer.Ordinal)
    {
        [AnimatedIntakeDefinition.ModuleName] = new("Near Future Aeronautics", "Accepted: the door clip follows the intake's off switch, which the intake here does not have, so the door stays open", "CloseAnimationName"),
    };
}

/// <summary>
/// Plan 1464: <c>AnimatedIntake</c> (the Near Future Aeronautics shock-cone intake), from https://github.com/ChrisAdderley/AnimatedIntakes (<c>AnimatedIntake.cs</c>, read as text, no binary opened; <b>[P]</b>): plays
/// <c>CloseAnimationName</c> forward when the part's intake is switched off and back when it is switched on again.
/// The intake here has no off switch (stock intakes carry none in this project), so the door clip stays at its start, the open door: the module is accepted and has nothing to follow. <b>[H]</b>: the
/// optional <c>LoopAnimationName</c> (a clip whose speed follows the throttle) is not shipped on any part and is not read.
/// </summary>
public sealed class AnimatedIntakeDefinition : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "AnimatedIntake";

    /// <inheritdoc />
    public override string Name => ModuleName;
}
