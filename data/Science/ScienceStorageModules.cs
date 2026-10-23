// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Science;

/// <summary>
/// The part-side config of one <c>ModuleScienceContainer</c> (plan 405, <c>docs/33</c> section 9). Keys the module does not carry read as
/// their absent value.
/// </summary>
/// <param name="ModuleIndex">Position among the part's <c>ModuleScienceContainer</c> modules.</param>
/// <param name="ReviewActionName"><c>reviewActionName</c> (a localization key).</param>
/// <param name="StoreActionName"><c>storeActionName</c> (a localization key).</param>
/// <param name="CollectActionName"><c>collectActionName</c> (a localization key).</param>
/// <param name="EvaOnlyStorage"><c>evaOnlyStorage</c>: only a person outside can put data in (16 of 16 containers of the install).</param>
/// <param name="StorageRange"><c>storageRange</c>: how close a person outside must be, metres (0 when absent).</param>
/// <param name="AllowRepeatedSubjects"><c>allowRepeatedSubjects</c>: the container may hold two results of one subject.</param>
/// <param name="CanBeTransferredToInVessel"><c>canBeTransferredToInVessel</c>: another part of the vessel may send data here.</param>
/// <param name="CanTransferInVessel"><c>canTransferInVessel</c>: this container may send its data to another part of the vessel.</param>
/// <param name="ShowStatus"><c>showStatus</c>: only the experiment storage unit states it (1 of 16 containers of the install); plan 569 offers "Collect All" on it alone.</param>
public sealed record ScienceContainerModule(
    int ModuleIndex,
    string? ReviewActionName,
    string? StoreActionName,
    string? CollectActionName,
    bool EvaOnlyStorage,
    double StorageRange,
    bool AllowRepeatedSubjects,
    bool CanBeTransferredToInVessel,
    bool CanTransferInVessel,
    bool ShowStatus = false);

/// <summary>
/// The part-side config of one <c>ModuleDataTransmitter</c> (plan 405, <c>docs/33</c> section 10): an antenna's packet size, interval and
/// charge cost. Range and power (<c>antennaPower</c>, <c>optimumRange</c>) are read for the comm network and not used here.
/// </summary>
/// <param name="ModuleIndex">Position among the part's <c>ModuleDataTransmitter</c> modules.</param>
/// <param name="AntennaType">The <c>antennaType</c> text (<c>INTERNAL</c>, <c>DIRECT</c>, <c>RELAY</c> ...).</param>
/// <param name="PacketIntervalSeconds"><c>packetInterval</c>: seconds between packets.</param>
/// <param name="PacketSizeMits"><c>packetSize</c>: Mits of data in one packet.</param>
/// <param name="PacketResourceCost"><c>packetResourceCost</c>: units of <paramref name="RequiredResource"/> per packet.</param>
/// <param name="RequiredResource"><c>requiredResource</c> (the charge).</param>
/// <param name="AntennaPower"><c>antennaPower</c> (comm network).</param>
/// <param name="OptimumRange"><c>optimumRange</c> (comm network).</param>
/// <param name="Combinable"><c>antennaCombinable</c> as stated, or null when the module does not carry the key (commnet step 01: 11 of 49 blocks state it).</param>
/// <param name="CombinableExponent"><c>antennaCombinableExponent</c> as stated, or null when absent (1 of 49 blocks states it).</param>
/// <param name="PacketFloor"><c>packetFloor</c> as stated, or null when absent (38 of 49).</param>
/// <param name="PacketCeiling"><c>packetCeiling</c> as stated, or null when absent (38 of 49).</param>
/// <param name="DeployFxModule"><c>DeployFxModules</c>: the index of the part's deploy module, or null when absent.</param>
public sealed record DataTransmitterModule(
    int ModuleIndex,
    string AntennaType,
    double PacketIntervalSeconds,
    double PacketSizeMits,
    double PacketResourceCost,
    string RequiredResource,
    double AntennaPower,
    double OptimumRange,
    bool? Combinable = null,
    double? CombinableExponent = null,
    double? PacketFloor = null,
    double? PacketCeiling = null,
    int? DeployFxModule = null)
{
    /// <summary>Mits per second at full rate, 0 for an interval of 0.</summary>
    public double MitsPerSecond => PacketIntervalSeconds > 0 ? PacketSizeMits / PacketIntervalSeconds : 0.0;

    /// <summary>Charge per Mit sent (0 for an empty packet).</summary>
    public double ResourcePerMit => PacketSizeMits > 0 ? PacketResourceCost / PacketSizeMits : 0.0;
}

/// <summary>The part-side config of one <c>ModuleScienceLab</c> (plan 405, <c>docs/33</c> section 11).</summary>
/// <param name="ContainerModuleIndex"><c>containerModuleIndex</c>: which of the part's modules holds the lab's data.</param>
/// <param name="DataStorage"><c>dataStorage</c>: Mits the lab can hold.</param>
/// <param name="CrewsRequired"><c>crewsRequired</c>: people that must be in the part for it to work.</param>
/// <param name="CanResetConnectedModules"><c>canResetConnectedModules</c>.</param>
/// <param name="CanResetNearbyModules"><c>canResetNearbyModules</c>.</param>
/// <param name="InteractionRange"><c>interactionRange</c>, metres.</param>
/// <param name="SurfaceBonus"><c>SurfaceBonus</c>.</param>
/// <param name="ContextBonus"><c>ContextBonus</c>.</param>
/// <param name="HomeworldMultiplier"><c>homeworldMultiplier</c>.</param>
/// <param name="ChargePerSecond">The <c>RESOURCE_PROCESS</c> amount of <c>ElectricCharge</c> (0 when absent).</param>
public sealed record ScienceLabModule(
    int ContainerModuleIndex,
    double DataStorage,
    int CrewsRequired,
    bool CanResetConnectedModules,
    bool CanResetNearbyModules,
    double InteractionRange,
    double SurfaceBonus,
    double ContextBonus,
    double HomeworldMultiplier,
    double ChargePerSecond);

/// <summary>The part-side config of one <c>ModuleScienceConverter</c> (plan 405, <c>docs/33</c> section 11).</summary>
/// <param name="DataProcessingMultiplier"><c>dataProcessingMultiplier</c>.</param>
/// <param name="ScientistBonus"><c>scientistBonus</c>: per scientist.</param>
/// <param name="ResearchTime"><c>researchTime</c>: larger is slower.</param>
/// <param name="ScienceMultiplier"><c>scienceMultiplier</c>: how much science a unit of data turns into.</param>
/// <param name="ScienceCap"><c>scienceCap</c>: the most science the converter holds before it must be sent.</param>
/// <param name="PowerRequirement"><c>powerRequirement</c>: charge per second while researching.</param>
/// <param name="ConverterName">The localization key of <c>ConverterName</c>.</param>
/// <param name="StartActionName"><c>StartActionName</c>.</param>
/// <param name="StopActionName"><c>StopActionName</c>.</param>
public sealed record ScienceConverterModule(
    double DataProcessingMultiplier,
    double ScientistBonus,
    double ResearchTime,
    double ScienceMultiplier,
    double ScienceCap,
    double PowerRequirement,
    string? ConverterName,
    string? StartActionName,
    string? StopActionName);

/// <summary>Reads the data-holding and data-moving modules of parts (plan 405, <c>docs/33</c> sections 9 to 11).</summary>
public static class ScienceStorageModules
{
    public const string ContainerModuleName = "ModuleScienceContainer";
    public const string TransmitterModuleName = "ModuleDataTransmitter";
    public const string LabModuleName = "ModuleScienceLab";
    public const string ConverterModuleName = "ModuleScienceConverter";

    /// <summary>The container modules of a part, in module order.</summary>
    public static IReadOnlyList<ScienceContainerModule> ReadContainers(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var list = new List<ScienceContainerModule>();
        foreach (var node in ModulesNamed(part, ContainerModuleName))
        {
            var r = new Reader(node);
            list.Add(new ScienceContainerModule(
                list.Count, r.Str("reviewActionName"), r.Str("storeActionName"), r.Str("collectActionName"),
                r.Flag("evaOnlyStorage"), r.Num("storageRange"), r.Flag("allowRepeatedSubjects"),
                r.Flag("canBeTransferredToInVessel"), r.Flag("canTransferInVessel"), r.Flag("showStatus")));
        }
        return list;
    }

    /// <summary>The antenna modules of a part, in module order.</summary>
    public static IReadOnlyList<DataTransmitterModule> ReadTransmitters(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var list = new List<DataTransmitterModule>();
        foreach (var node in ModulesNamed(part, TransmitterModuleName))
        {
            var r = new Reader(node);
            list.Add(new DataTransmitterModule(
                list.Count, r.Str("antennaType") ?? "", r.Num("packetInterval"), r.Num("packetSize"), r.Num("packetResourceCost"),
                r.Str("requiredResource") ?? "ElectricCharge", r.Num("antennaPower"), r.Num("optimumRange"),
                r.OptFlag("antennaCombinable"), r.OptNum("antennaCombinableExponent"), r.OptNum("packetFloor"), r.OptNum("packetCeiling"),
                r.OptNum("DeployFxModules") is { } fx ? (int)fx : null));
        }
        return list;
    }

    /// <summary>The keys a <c>ModuleDataTransmitter</c> block may carry and this reader consumes (commnet step 01: the 13 keys the install's 49 blocks use).</summary>
    public static readonly IReadOnlyList<string> KnownTransmitterKeys = new[]
    {
        "name", "antennaType", "packetInterval", "packetSize", "packetResourceCost", "requiredResource", "antennaPower", "optimumRange",
        "antennaCombinable", "antennaCombinableExponent", "packetFloor", "packetCeiling", "DeployFxModules",
    };

    /// <summary>
    /// Every key (and child node name, shown as <c>NODE:name</c>) of a part's <c>ModuleDataTransmitter</c> blocks that <see cref="ReadTransmitters"/> does not consume: the census's
    /// "zero unconsumed keys" check (commnet step 01).
    /// </summary>
    public static IReadOnlyList<string> UnreadTransmitterKeys(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var unread = new List<string>();
        foreach (var node in ModulesNamed(part, TransmitterModuleName))
        {
            foreach (var pair in node.Pairs)
                if (!KnownTransmitterKeys.Contains(pair.Key))
                    unread.Add(pair.Key);
            foreach (var child in node.Nodes)
                unread.Add("NODE:" + child.Name);
        }
        return unread;
    }

    /// <summary>The lab module of a part, or null.</summary>
    public static ScienceLabModule? ReadLab(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in ModulesNamed(part, LabModuleName))
        {
            var r = new Reader(node);
            var charge = 0.0;
            foreach (var child in node.Nodes)
            {
                if (!string.Equals(child.Name, "RESOURCE_PROCESS", StringComparison.Ordinal))
                    continue;
                var cr = new Reader(child);
                if (string.Equals(cr.Str("name"), "ElectricCharge", StringComparison.Ordinal))
                    charge += cr.Num("amount");
            }
            return new ScienceLabModule(
                (int)r.Num("containerModuleIndex"), r.Num("dataStorage"), (int)r.Num("crewsRequired"),
                r.Flag("canResetConnectedModules"), r.Flag("canResetNearbyModules"), r.Num("interactionRange"),
                r.Num("SurfaceBonus"), r.Num("ContextBonus"), r.Num("homeworldMultiplier"), charge);
        }
        return null;
    }

    /// <summary>The research converter module of a part, or null.</summary>
    public static ScienceConverterModule? ReadConverter(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in ModulesNamed(part, ConverterModuleName))
        {
            var r = new Reader(node);
            return new ScienceConverterModule(
                r.Num("dataProcessingMultiplier"), r.Num("scientistBonus"), r.Num("researchTime"), r.Num("scienceMultiplier"),
                r.Num("scienceCap"), r.Num("powerRequirement"), r.Str("ConverterName"), r.Str("StartActionName"), r.Str("StopActionName"));
        }
        return null;
    }

    private static IEnumerable<ConfigNode> ModulesNamed(PartDefinition part, string moduleName)
    {
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0].Trim(), moduleName, StringComparison.Ordinal))
                yield return node;
        }
    }

    private readonly struct Reader
    {
        private readonly ConfigNode _node;

        public Reader(ConfigNode node) => _node = node;

        public string? Str(string key) => _node.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;

        public bool Flag(string key) => Str(key) is { } t && bool.TryParse(t, out var b) && b;

        public double Num(string key) =>
            Str(key) is { } t && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v) ? v : 0.0;

        /// <summary>The number, or null when the key is absent or not a finite number.</summary>
        public double? OptNum(string key) =>
            Str(key) is { } t && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v) ? v : null;

        /// <summary>The flag, or null when the key is absent or not a boolean.</summary>
        public bool? OptFlag(string key) => Str(key) is { } t && bool.TryParse(t, out var b) ? b : null;
    }
}
