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
    IReadOnlyList<FlagChange>? FlagChanges = null,
    double InternalHeatKw = 0.0)
{
    /// <summary>A step that does nothing.</summary>
    public static ModuleStepOutput None => default;
}

/// <summary>One readout of a module for the part window (plan 1395): a stable <paramref name="Name"/>, a <paramref name="Label"/> and the value as text.</summary>
public readonly record struct ModuleField(string Name, string Label, string Value);

/// <summary>One action of a module (plan 1395): a stable id and the label the part window shows.</summary>
public readonly record struct ModuleAction(string Id, string Label);

/// <summary>A change of a numeric setting of a module (plan 1398): <paramref name="Key"/> is the module node's setting key, <paramref name="Value"/> the new value. The vessel keeps it in the part's saved module node.</summary>
public readonly record struct SettingChange(string Key, double Value);

/// <summary>
/// How a module's setting changes one engine module of its part (plan 1398): <paramref name="EngineIndex"/> counts the part's <c>ModuleEngines</c>/<c>ModuleEnginesFX</c> nodes in file order (a multi-mode engine's modes).
/// A null number leaves the engine's own value. <paramref name="AtmosphereKeys"/> replaces the whole <c>atmosphereCurve</c> (time, Isp); when null only the vacuum key is replaced by <paramref name="VacuumIsp"/>.
/// <paramref name="EcRateAtFull"/> is the electric charge per second at full flow (the stock engine path then draws EC in proportion to the flow).
/// </summary>
public readonly record struct EngineTuning(int EngineIndex, double? MaxThrustKn, double? VacuumIsp, double? EcRateAtFull, IReadOnlyList<(double Time, double Isp)>? AtmosphereKeys = null);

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

    /// <summary>Plan 1440: the capacity of the vessel's electric charge pool (0 when the session gives none): a reactor's automatic throttle follows how much of it is empty.</summary>
    double PoolCapacity => 0.0;

    /// <summary>The value of this module's switch <paramref name="flag"/> (false when never set).</summary>
    bool Flag(string flag);

    /// <summary>Plan 1398: the saved value of this module's numeric setting <paramref name="key"/> on the part, or null when the part never set it (the module node's own default then stands).</summary>
    double? Setting(string key) => null;

    /// <summary>Plan 1402: where the vessel is for a scanner (body, altitude, sunlit, the body's coverage of a scan-type set); null when the session gives none (a test, a landed vessel, no body).</summary>
    ScanReadout? Scan => null;

    /// <summary>Plan 1464: a value the session keeps for this module only while the game runs (not saved), set by <see cref="IModuleBehaviour.InvokeRuntime"/> (a hover controller's target climb rate); null when never set.</summary>
    double? RuntimeValue(string key) => null;

    /// <summary>Plan 1431: what the vessel's heat loops did for this part in the last step (null before the first step or when the session has no loops).</summary>
    Periapsis.Data.Parts.Modules.HeatLoops.HeatPartReadout? Heat => null;

    /// <summary>Plan 1431: the state the heat devices keep between steps (a sink's stored heat), shared by the session; null in a test that gives none.</summary>
    IDictionary<string, double>? HeatState => null;

    /// <summary>Plan 1445: true while the session steps a vessel for time it was not simulated (the catch-up of a background vessel): the published capacitor recharges then without drawing charge, when the pool is at least a quarter full.</summary>
    bool IsCatchUp => false;

    /// <summary>Plan 1445: what an antenna feed part sees in front of it (its reflector and the range it adds); null when the session gives none or the part is no feed.</summary>
    AntennaFeedReadout? Feed => null;

    /// <summary>Plan 1431: the part's <c>maxTemp</c> in K (0 when unknown): the loop through it overheats above it.</summary>
    double PartMaxTemperature => 0.0;
}

/// <summary>
/// What an antenna feed finds in front of it, as the session works it out for the part window (plan 1445, moved to the core by plan 1533; the rule that fills it is a mod's, see <see cref="ModuleBehaviourDefinition.ReadsFeed"/>):
/// <paramref name="BonusMetres"/> the range the reflector adds, <paramref name="ReflectorTitle"/> the part it uses, <paramref name="EffectivenessPercent"/> the feed's scale as a percent.
/// <paramref name="BonusMetres"/> is 0 and <paramref name="ReflectorTitle"/> null when no extended reflector is in line.
/// </summary>
public sealed record AntennaFeedReadout(double BonusMetres, string? ReflectorTitle, double EffectivenessPercent);

/// <summary>Plan 1402: what a scanner's part-window readout needs of the vessel's place: the body's name, the altitude above the surface (metres), whether the ground below is sunlit, and the body's coverage (percent, 0 to 100) of a set of scan-type bits.</summary>
public sealed record ScanReadout(string BodyName, double Altitude, bool Sunlit, Func<int, double> CoveragePercent)
{
    /// <summary>Plan 1464: true while the vessel sits on the ground (a resource display reads the ground under it, so it is given a readout landed too).</summary>
    public bool Landed { get; init; }

    /// <summary>Plan 1464: whether the spot under the vessel is covered by any of a set of scan-type bits (null when the session gives none).</summary>
    public Func<int, bool>? CoveredHere { get; init; }

    /// <summary>Plan 1464: the abundance (0..1 of the resource's full scale) of a resource at the spot under the vessel (null when the session gives none).</summary>
    public Func<string, double>? AbundanceHere { get; init; }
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

    /// <summary>Plan 1398: the numeric setting changes an action makes (empty by default). The session writes them into the part's saved module node and rebuilds what depends on the part.</summary>
    IReadOnlyList<SettingChange> InvokeSetting(string actionId, IModuleStepContext context) => Array.Empty<SettingChange>();

    /// <summary>Plan 1464: the runtime values an action sets (empty by default): numbers the session keeps per part and module while the game runs, read back by <see cref="IModuleStepContext.RuntimeValue"/> and by the session's own rules.</summary>
    IReadOnlyList<SettingChange> InvokeRuntime(string actionId, IModuleStepContext context) => Array.Empty<SettingChange>();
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

    /// <summary>Plan 1464: like <see cref="Create(ConfigNode)"/> for a module that needs a sibling module of its part (a resource display reads its scanner's altitude limit); <paramref name="part"/> is the whole part node. Calls <see cref="Create(ConfigNode)"/> by default.</summary>
    public virtual IModuleBehaviour? Create(ConfigNode module, ConfigNode part) => Create(module);

    /// <summary>Plan 1464: the propeller or fan rotors this module spins (rotor transform, blurred swap, rates); empty by default. The sim works out each part's spool and the heads spin the transforms.</summary>
    public virtual IReadOnlyList<PropSpinSpec> PropSpins(ConfigNode module) => Array.Empty<PropSpinSpec>();

    /// <summary>Plan 1484: like <see cref="PropSpins(ConfigNode)"/> for a spinner that reads a sibling module of its part (a spinner that takes its rotor speed from the part's own engine); <paramref name="part"/> is the whole part node.</summary>
    public virtual IReadOnlyList<PropSpinSpec> PropSpins(ConfigNode module, ConfigNode part) => PropSpins(module);

    /// <summary>
    /// Plan 1398: the key of the module's numeric player setting (a slider position, 0 to 100), or null when the module has none. A module with a setting changes how the part's engine modules
    /// are tuned (<see cref="EngineTunings"/>) and keeps its saved value in the part's kept module node.
    /// </summary>
    public virtual string? SettingKey => null;

    /// <summary>The setting's default when the part never saved one (the module node's own key).</summary>
    public virtual double DefaultSetting(ConfigNode module) => 0.0;

    /// <summary>The smallest, largest and step of the setting.</summary>
    public virtual (double Min, double Max, double Step) SettingRange => (0.0, 100.0, 10.0);

    /// <summary>
    /// Plan 1403: the state-driven animations and colours this module adds to <paramref name="part"/> (the whole part node, so a driver can find the colour module it names): each is a
    /// <see cref="GlowDriverSpec"/> whose position follows part state (throttle, engine state, heat, a module's own state, the engine mode). Empty by default.
    /// </summary>
    public virtual IReadOnlyList<GlowDriverSpec> GlowDrivers(ConfigNode module, ConfigNode part) => Array.Empty<GlowDriverSpec>();

    /// <summary>
    /// Plan 1403: the animation position (0..1) the part's engines wait for after they are activated before they may fire (a deployable engine's shroud), or null when the module holds nothing.
    /// The sim integrates the position (<c>ModuleEngineDeploy</c>) and keeps the engines off until it has been reached.
    /// </summary>
    public virtual double? EngineHoldPosition(ConfigNode module) => null;

    /// <summary>Plan 1447: the look-at constraints this module adds (a transform aimed at another every frame); empty by default.</summary>
    public virtual IReadOnlyList<LookConstraintSpec> LookConstraints(ConfigNode module) => Array.Empty<LookConstraintSpec>();

    /// <summary>Plan 1525: the climb-rate hold this module is (a hover assist), or null (the default). The session drives the part's engine from it (see <see cref="ClimbHoldSpec"/>).</summary>
    public virtual ClimbHoldSpec? ClimbHold => null;

    /// <summary>Plan 1525: true when the module's part window reads the scan coverage under the vessel even when it is landed (a resource display reads the ground); false by default.</summary>
    public virtual bool ReadsScanWhenLanded => false;

    /// <summary>Plan 1532: true when the module's part window reads the scan coverage under the vessel while it is not landed (a scanner, a scan experiment); false by default. Scanners and scan experiments (<see cref="ScannerModuleDefinition"/>, <see cref="ScanScienceModuleDefinition"/>) say true.</summary>
    public virtual bool ReadsScanInFlight => false;

    /// <summary>Plan 1533: true when the module's part window reads what the part's antenna feed finds (<see cref="IModuleStepContext.Feed"/>, filled by the session from the mod's feed model); false by default.</summary>
    public virtual bool ReadsFeed => false;

    /// <summary>Plan 1533: true when the module is an engine of its own (a part with it is listed under Engine in the part catalogue); false by default. A module that writes a stock engine node needs no flag.</summary>
    public virtual bool IsEngine => false;

    /// <summary>Plan 1533: the stock deployable module (<c>ModuleDeployableSolarPanel</c>, <c>ModuleDeployableAntenna</c> or <c>ModuleDeployableRadiator</c>) this module deploys like (a dish reflector is an antenna), or null (the default). Craft files, saves, action lists and the part window then treat it as that module.</summary>
    public virtual string? DeploysLike => null;

    /// <summary>Plan 1533: the name of the model transforms whose forwards are the panel's faces (a curved solar panel's array), or null (the default). The output of a solar panel is then the mean of the sun cosines over them (see <see cref="PanelTransformFan"/>).</summary>
    public virtual string? PanelTransformName(ConfigNode module) => null;

    /// <summary>Plan 1534: the named model objects this module lets go of as a debris piece of their own when the part is staged or its jettison action is used (a reactor's aeroshell panels), or null (the default). See <see cref="ObjectJettisonSpec"/>.</summary>
    public virtual ObjectJettisonSpec? ObjectJettison(ConfigNode module) => null;

    /// <summary>Plan 1559: true when the module is switched on by its part's deploy animation: while the part is retracted it draws nothing, scans nothing and offers no action or readout. Only on a part that carries a module that <see cref="DrivesPartAnimation"/>. False by default.</summary>
    public virtual bool FollowsPartAnimation => false;

    /// <summary>Plan 1559: true when this module node is the part's deploy animation that the part's <see cref="FollowsPartAnimation"/> modules follow (the deployed state is the part's clip). False by default.</summary>
    public virtual bool DrivesPartAnimation(ConfigNode module) => false;

    /// <summary>The tunings of the part's engine modules at <paramref name="setting"/>; empty when the module does not change an engine.</summary>
    public virtual IReadOnlyList<EngineTuning> EngineTunings(ConfigNode module, double setting) => Array.Empty<EngineTuning>();
}
