// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Contracts;

/// <summary>
/// What a part's modules say it can do, for the station and outpost contracts (plan 426): the install's three phrases are "has an antenna", "has a docking port" and "can generate power". Read from the part's
/// <c>MODULE</c> nodes by name (<c>ModuleDataTransmitter</c> and its relay-antenna variant, <c>ModuleDockingNode</c>, <c>ModuleGenerator</c> and <c>ModuleDeployableSolarPanel</c>); <c>[H]</c> which modules the
/// original counts.
/// </summary>
public static class ContractModules
{
    private static readonly string[] AntennaModules = { "ModuleDataTransmitter", "ModuleRTAntenna" };

    private static readonly string[] DockingModules = { "ModuleDockingNode" };

    private static readonly string[] PowerModules = { "ModuleGenerator", "ModuleDeployableSolarPanel" };

    private static readonly string[] MotorModules = { "ModuleWheelMotor" };

    /// <summary>True when the part has a module called <paramref name="module"/>.</summary>
    public static bool Has(PartDefinition part, string module)
    {
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0].Trim(), module, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool HasAny(PartDefinition part, string[] modules)
    {
        foreach (var module in modules)
        {
            if (Has(part, module))
                return true;
        }
        return false;
    }

    /// <summary>The <see cref="ContractCapabilities"/> the part gives a vessel.</summary>
    public static IEnumerable<string> CapabilitiesOf(PartDefinition part)
    {
        if (HasAny(part, AntennaModules))
            yield return ContractCapabilities.Antenna;
        if (HasAny(part, DockingModules))
            yield return ContractCapabilities.DockingPort;
        if (HasAny(part, PowerModules))
            yield return ContractCapabilities.Power;
        // Plan 783: a motorized wheel (four stock wheels carry ModuleWheelMotor), what makes an outpost mobile.
        if (HasAny(part, MotorModules))
            yield return ContractCapabilities.Motorized;
    }
}
