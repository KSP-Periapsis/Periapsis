// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>The saved state of one node of a configured contract's parameter tree (plan 1399).</summary>
public sealed class ConfigNodeState
{
    [JsonProperty("state")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ParameterState State { get; set; }

    /// <summary>The vessels (by key; <c>*</c> for none in particular) a node that keeps its result (<c>disableOnStateChange</c>, an event) has been met by.</summary>
    [JsonProperty("done", NullValueHandling = NullValueHandling.Ignore)]
    public List<string>? Done { get; set; }

    /// <summary>A <c>VesselParameterGroup</c>'s vessel.</summary>
    [JsonProperty("tracked", NullValueHandling = NullValueHandling.Ignore)]
    public string? Tracked { get; set; }

    /// <summary>The time a timer (a group's <c>duration</c>, a <c>Duration</c> parameter) runs out; null while it has not started.</summary>
    [JsonProperty("until", NullValueHandling = NullValueHandling.Ignore)]
    public double? Until { get; set; }

    public bool IsDone(string key) => Done is not null && Done.Contains(key, StringComparer.Ordinal);

    public void MarkDone(string key)
    {
        Done ??= new List<string>();
        if (!Done.Contains(key, StringComparer.Ordinal))
            Done.Add(key);
    }
}

/// <summary>
/// Plan 1399: what a Contract Configurator contract keeps in the save. <see cref="Values"/> are the contract's values as they were when the offer was made (every <c>DATA</c> value, key and reward, encoded by
/// <see cref="ConfigValueCodec"/>): a random pick or a chosen vessel is fixed for the contract's life [H, plan 1394]. <see cref="Nodes"/> is the state of the parameter tree by node path.
/// </summary>
public sealed class ConfigContractData
{
    /// <summary>The <c>name</c> of the <c>CONTRACT_TYPE</c> (the config set is read again from the install on load).</summary>
    [JsonProperty("type")]
    public string TypeName { get; set; } = "";

    [JsonProperty("values")]
    public Dictionary<string, JToken?> Values { get; set; } = new(StringComparer.Ordinal);

    [JsonProperty("nodes")]
    public Dictionary<string, ConfigNodeState> Nodes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The groups the contract type belongs to (nearest first), for the <c>GROUP</c> scopes of a uniqueness check and a <c>CompleteContract</c> that names a group.</summary>
    [JsonProperty("groups")]
    public List<string> Groups { get; set; } = new();

    /// <summary>The vessels that existed when the contract was accepted (a <c>NewVessel</c> is never one of them).</summary>
    [JsonProperty("existing")]
    public List<string> Existing { get; set; } = new();

    /// <summary>Dockings since the accept, as <c>a|b</c> vessel keys.</summary>
    [JsonProperty("docked")]
    public List<string> Docked { get; set; } = new();

    /// <summary>The paths of the tree's nodes in the order of the contract's rows.</summary>
    [JsonProperty("rows")]
    public List<string> Rows { get; set; } = new();

    /// <summary>The behaviour triggers that have fired (<c>CONTRACT_OFFERED</c>, <c>PARAMETER_COMPLETED:name</c>, ...), so each runs once.</summary>
    [JsonProperty("fired")]
    public List<string> Fired { get; set; } = new();

    public ConfigNodeState Node(string path)
    {
        if (!Nodes.TryGetValue(path, out var s))
            Nodes[path] = s = new ConfigNodeState();
        return s;
    }
}
