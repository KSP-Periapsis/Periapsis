// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts.Modules;

/// <summary>A change a module behaviour asks for on a resource tank the part itself owns (plan 1395): <paramref name="Delta"/> units, positive fills.</summary>
public readonly record struct ResourceChange(string Resource, double Delta);

/// <summary>A switch of a module behaviour (plan 1395): a named true/false the vessel keeps per part and module, written back through the vessel's switch map and so saved and partitioned with it.</summary>
public readonly record struct FlagChange(string Flag, bool Value);

/// <summary>What one step of a module behaviour asks of the vessel (plan 1395): electric charge made and taken (per second), and changes to its own tanks and switches.</summary>
public readonly record struct ModuleStepOutput(
    double EcGenerationRate = 0.0,
    double EcDrawRate = 0.0,
    IReadOnlyList<ResourceChange>? OwnResourceChanges = null,
    IReadOnlyList<FlagChange>? FlagChanges = null)
{
    /// <summary>A step that does nothing.</summary>
    public static ModuleStepOutput None => default;
}

/// <summary>One readout of a module for the part window (plan 1395): a stable <paramref name="Name"/>, a <paramref name="Label"/> and the value as text.</summary>
public readonly record struct ModuleField(string Name, string Label, string Value);

/// <summary>One action of a module (plan 1395): a stable id and the label the part window shows.</summary>
public readonly record struct ModuleAction(string Id, string Label);

/// <summary>
/// What a module behaviour may read of the vessel it sits on (plan 1395). Implemented by the session; plain numbers only, so a behaviour is testable without an engine.
/// </summary>
public interface IModuleStepContext
{
    /// <summary>Seconds of this step.</summary>
    double DeltaTime { get; }

    /// <summary>The part instance the behaviour belongs to.</summary>
    string PartInstanceId { get; }

    /// <summary>Units of <paramref name="resource"/> in the tanks this part owns (0 when it has none).</summary>
    double Amount(string resource);

    /// <summary>Capacity of <paramref name="resource"/> in the tanks this part owns.</summary>
    double Capacity(string resource);

    /// <summary>Units of electric charge in the vessel's pool right now.</summary>
    double PoolCharge { get; }

    /// <summary>The value of this module's switch <paramref name="flag"/> (false when never set).</summary>
    bool Flag(string flag);
}

/// <summary>
/// The behaviour of one plugin <c>MODULE</c> node of one part (plan 1395), built from the node's keys by a <see cref="ModuleBehaviourDefinition"/>. Immutable: all state lives in the vessel
/// (its tanks and its switch map), so staging, saving and merging need nothing from the behaviour.
/// </summary>
public interface IModuleBehaviour
{
    /// <summary>The module's <c>name</c>.</summary>
    string ModuleName { get; }

    /// <summary>The per-step hook: what the module makes, takes and changes this step. Called every electrical step of a vessel that carries the part.</summary>
    ModuleStepOutput Step(IModuleStepContext context);

    /// <summary>The readouts the part window shows for this module.</summary>
    IReadOnlyList<ModuleField> Fields(IModuleStepContext context);

    /// <summary>The actions the module offers.</summary>
    IReadOnlyList<ModuleAction> Actions { get; }

    /// <summary>Runs an action; returns the switch changes it makes (empty when it does nothing).</summary>
    IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context);
}

/// <summary>
/// How a plugin module name gets behaviour (plan 1395): one definition per module name, registered in <see cref="ModuleBehaviourRegistry"/>. Two ways, usable together:
/// <list type="bullet">
/// <item><see cref="StockEquivalents"/>: the module is the same thing as a stock module with other key names (a curved solar panel is a solar panel). The registry writes the stock node beside the plugin node
/// when a part definition is built, so every stock system (generation, deploy state, actions, staging, saves) treats the part as the stock thing and the stock code is not touched.</item>
/// <item><see cref="Create"/>: the module is its own rule (a capacitor), run each step through <see cref="IModuleBehaviour"/>.</item>
/// </list>
/// </summary>
public abstract class ModuleBehaviourDefinition
{
    /// <summary>The <c>MODULE name</c> this definition handles, matched byte for byte.</summary>
    public abstract string Name { get; }

    /// <summary>Stock <c>MODULE</c> nodes equivalent to <paramref name="module"/> (empty by default). Built from the module's keys as the definition holds them after patches and part switch data.</summary>
    public virtual IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module) => Array.Empty<ConfigNode>();

    /// <summary>The stepped behaviour of <paramref name="module"/>, or null when the module has none of its own.</summary>
    public virtual IModuleBehaviour? Create(ConfigNode module) => null;
}
