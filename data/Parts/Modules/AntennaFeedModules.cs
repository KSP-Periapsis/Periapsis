// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// What an antenna feed finds in front of it, as the session works it out for the part window (plan 1445): <paramref name="BonusMetres"/> the range the reflector adds (reflector's
/// <c>AddedRange</c> times the feed's <c>FeedScale</c>), <paramref name="ReflectorTitle"/> the part it uses, <paramref name="EffectivenessPercent"/> the feed's <c>FeedScale</c> as a percent.
/// <paramref name="BonusMetres"/> is 0 and <paramref name="ReflectorTitle"/> null when no extended reflector is in line.
/// </summary>
public sealed record AntennaFeedReadout(double BonusMetres, string? ReflectorTitle, double EffectivenessPercent);

/// <summary>
/// The Near Future Exploration antenna feed family (plan 1445, <b>[P]</b>). Source of the rules: the mod's published code (MIT), read as text on 2026-11-03, no binary opened:
/// https://github.com/post-kerbin-mining-corporation/NearFutureExploration/blob/master/Source/ModuleAntennaFeed.cs, <c>ModuleDataTransmitterFeedable.cs</c>, <c>ModuleDeployableReflector.cs</c>.
/// <list type="bullet">
/// <item><c>ModuleDataTransmitterFeedeable</c> is a <c>ModuleDataTransmitter</c> whose power can be raised at run time (it adds only the saved power field): mapped to the stock transmitter, same keys.</item>
/// <item><c>ModuleDeployableReflector</c> is a deployable part (an extend/retract animation) with an <c>AddedRange</c> (default 1 000 000 m) and the dish colliders named by <c>DishColliderName</c>; it
/// adds its range only while extended: mapped to the stock deployable antenna (same keys), whose extended state the feed reads.</item>
/// <item><c>ModuleAntennaFeed</c>: every fifth physics step, when the feed part is not deployable or is extended, a ray is cast from <c>RayDistance</c> (default 500 m) in front of the feed point
/// (the transform <c>FeedTransformName</c>'s position and forward, else <c>FeedOffset</c> and <c>FeedVector</c> in part axes) back toward it; among the hits that are not on the feed's own body the one
/// nearest the feed counts, and when it is a dish collider of an extended reflector the transmitter's power becomes <c>base + AddedRange x FeedScale</c> (otherwise the base power).
/// The power also feeds the unloaded-vessel link (<c>savedAntennaPower</c>). The geometry is <c>AntennaFeedGeometry</c> (sim).</item>
/// </list>
/// </summary>
public static class AntennaFeedModules
{
    /// <summary>The definitions registered by <see cref="ModuleBehaviourRegistry"/>.</summary>
    public static IReadOnlyList<ModuleBehaviourDefinition> All { get; } = new ModuleBehaviourDefinition[] { new FeedeableTransmitter(), new DeployableReflector(), new AntennaFeed() };

    /// <summary>The feed module's name.</summary>
    public const string FeedModuleName = "ModuleAntennaFeed";

    /// <summary>The reflector module's name.</summary>
    public const string ReflectorModuleName = "ModuleDeployableReflector";

    /// <summary>Published defaults.</summary>
    public const double DefaultRayDistance = 500.0, DefaultAddedRange = 1000000.0, DefaultFeedScale = 1.0;

    /// <summary>A copy of <paramref name="module"/> under another module name (the other keys and child nodes as they are).</summary>
    internal static ConfigNode Renamed(ConfigNode module, string name)
    {
        var copy = new ConfigNode("MODULE") { SourceFile = module.SourceFile };
        copy.Add(new ConfigPair("name", name));
        foreach (var child in module.Children)
            if (!(child is ConfigPair p && string.Equals(p.Key, "name", StringComparison.Ordinal)))
                copy.Add(child);
        return copy;
    }

    /// <summary>Added range of a reflector module node (metres), the published default when unset.</summary>
    public static double AddedRangeOf(ConfigNode module) => ModuleBehaviourRegistry.Number(module, "AddedRange", DefaultAddedRange);

    /// <summary>Feed scale of a feed module node, the published default when unset.</summary>
    public static double FeedScaleOf(ConfigNode module) => ModuleBehaviourRegistry.Number(module, "FeedScale", DefaultFeedScale);

    /// <summary>Ray length of a feed module node, the published default when unset.</summary>
    public static double RayDistanceOf(ConfigNode module) => ModuleBehaviourRegistry.Number(module, "RayDistance", DefaultRayDistance);

    /// <summary>The range bonus of a feed that sees an extended reflector: <c>AddedRange x FeedScale</c> (published rule).</summary>
    public static double Bonus(double addedRange, double feedScale) => addedRange * feedScale;

    private sealed class FeedeableTransmitter : ModuleBehaviourDefinition
    {
        public override string Name => "ModuleDataTransmitterFeedeable";

        public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module) => new[] { Renamed(module, "ModuleDataTransmitter") };
    }

    private sealed class DeployableReflector : ModuleBehaviourDefinition
    {
        public override string Name => ReflectorModuleName;

        public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module) => new[] { Renamed(module, "ModuleDeployableAntenna") };
    }

    private sealed class AntennaFeed : ModuleBehaviourDefinition
    {
        public override string Name => FeedModuleName;

        public override IModuleBehaviour? Create(ConfigNode module) => new Instance(FeedScaleOf(module));

        private sealed class Instance : IModuleBehaviour
        {
            private readonly double _scale;

            public Instance(double scale) => _scale = scale;

            public string ModuleName => FeedModuleName;
            public IReadOnlyList<ModuleAction> Actions => Array.Empty<ModuleAction>();
            public ModuleStepOutput Step(IModuleStepContext context) => ModuleStepOutput.None;
            public IReadOnlyList<FlagChange> Invoke(string actionId, IModuleStepContext context) => Array.Empty<FlagChange>();

            public IReadOnlyList<ModuleField> Fields(IModuleStepContext c)
            {
                var fields = new List<ModuleField> { new("Effectiveness", "Feed effectiveness", (_scale * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %") };
                if (c.Feed is { ReflectorTitle: { } title } feed)
                {
                    fields.Add(new ModuleField("ReflectorBuff", "Reflector buff", feed.BonusMetres.ToString("0", CultureInfo.InvariantCulture) + " m"));
                    fields.Add(new ModuleField("ReflectorName", "Using reflector", title));
                }
                return fields;
            }
        }
    }
}
