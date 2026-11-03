// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>Plan 1441: one vessel a <c>SpawnVessel</c> behaviour put in the world: the <c>name</c> the contract's other nodes call it by and the vessel's key.</summary>
public sealed class ConfigSpawnedVessel
{
    [JsonProperty("name")]
    public string Name { get; set; } = "";

    [JsonProperty("key")]
    public string Key { get; set; } = "";
}

/// <summary>
/// Plan 1441: the <c>SpawnVessel</c> behaviour of Contract Configurator. Keys, defaults and the node shapes are from the wiki page
/// https://github.com/jrossignol/ContractConfigurator/wiki/SpawnVessel-Behaviour (read 2026-11-03, [P]): each <c>VESSEL</c> child has <c>craftURL</c> (a <c>.craft</c> relative to <c>GameData</c>), <c>name</c> (default the craft's own
/// name; the contract's other nodes refer to the vessel by it), <c>vesselType</c> (default Ship), <c>owned</c> (default false), <c>targetBody</c> (default the contract's body), and an <c>ORBIT</c> node
/// (<c>SMA ECC INC LPE LAN MNA EPH REF</c>) or a place on the ground (<c>lat</c>, <c>lon</c> or a <c>pqsCity</c>, <c>alt</c>, <c>height</c>). Chosen here [H]: the vessel is made when the contract is accepted whatever
/// <c>deferVesselCreation</c> says (an offer that is never accepted leaves nothing in the world); it goes again when the contract ends; <c>CREW</c> and <c>flagURL</c>, <c>craftPart</c>, <c>pqsOffset</c> and the heading,
/// pitch and roll are not read. A vessel of type <c>Unknown</c> is not a candidate of a <c>VesselParameterGroup</c> and is not counted as one's own, as for any object that is not a craft the player flies.
/// </summary>
public static class ConfigVessels
{
    /// <summary>The <c>VESSEL</c> nodes of the contract's <c>SpawnVessel</c> behaviours.</summary>
    public static IEnumerable<ConfigContractNode> Nodes(ConfigRun run) =>
        ConfigKerbals.Behaviours(run, "SpawnVessel").SelectMany(b => b.Children.Where(c => c.NodeName == "VESSEL"));

    /// <summary>What one <c>VESSEL</c> node asks for; throws <see cref="Expressions.ExprException"/> when it names no craft.</summary>
    public static ContractVesselSpec SpecOf(ConfigRun run, ConfigContractNode node)
    {
        var url = run.String(node, "craftURL") ?? throw new Expressions.ExprException("a VESSEL needs a craftURL");
        var name = run.String(node, "name") is { Length: > 0 } n ? n : System.IO.Path.GetFileNameWithoutExtension(url);
        ContractVesselOrbit? orbit = null;
        if (node.Children.FirstOrDefault(c => c.NodeName == "ORBIT") is { } o)
        {
            orbit = new ContractVesselOrbit(
                run.Number(o, "SMA", 0.0), run.Number(o, "ECC", 0.0), run.Number(o, "INC", 0.0), run.Number(o, "LPE", 0.0), run.Number(o, "LAN", 0.0), run.Number(o, "MNA", 0.0), run.Number(o, "EPH", 0.0),
                (int)run.Number(o, "REF", 0.0));
        }
        // an orbit names its body by REF unless targetBody overrides it; a place on the ground without either is on the contract's body
        var body = run.String(node, "targetBody") ?? (orbit is null ? run.ContractBody : null);
        double? lat = node.Has("lat") ? run.Number(node, "lat", 0.0) : null;
        double? lon = node.Has("lon") ? run.Number(node, "lon", 0.0) : null;
        if (orbit is null && lat is null && run.String(node, "pqsCity") is { Length: > 0 } city)
        {
            var place = run.World.CityLocation?.Invoke(body ?? "", city) ?? throw new Expressions.ExprException($"no place called '{city}'");
            lat = place.Latitude;
            lon = place.Longitude;
        }
        return new ContractVesselSpec(name, url, run.String(node, "vesselType") ?? "Ship", run.Flag(node, "owned", false), body, orbit, lat, lon,
            node.Has("alt") ? run.Number(node, "alt", 0.0) : null, run.Number(node, "height", 0.0));
    }

    /// <summary>
    /// Makes the contract's vessels (at the accept): the host places each one, the contract remembers its key and the book defines its name for the parameters that name it. Returns why not, or null.
    /// </summary>
    public static string? Spawn(ConfigRun run, IContractHost? host)
    {
        var data = run.Data;
        if (data.Vessels is not null)
            return null;
        var specs = Nodes(run).Select(n => SpecOf(run, n)).ToList();
        if (specs.Count == 0)
            return null;
        if (host is null)
            return "The contract's vessels cannot be placed.";
        var made = new List<ConfigSpawnedVessel>();
        foreach (var spec in specs)
        {
            var key = host.SpawnContractVessel(spec);
            if (key is null)
            {
                foreach (var done in made)
                    host.RemoveContractVessel(done.Key);
                return $"The vessel '{spec.Name}' cannot be placed.";
            }
            made.Add(new ConfigSpawnedVessel { Name = spec.Name, Key = key });
        }
        foreach (var vessel in made)
            run.Book.Defined[vessel.Name] = vessel.Key;
        data.Vessels = made;
        return null;
    }

    /// <summary>The contract is over (any way): its vessels go out of the world and the names it defined are free.</summary>
    public static void Finish(ConfigContractData data, ContractBook book, IContractHost? host)
    {
        if (data.Vessels is not { Count: > 0 } vessels)
            return;
        foreach (var vessel in vessels)
        {
            host?.RemoveContractVessel(vessel.Key);
            if (book.Defined.TryGetValue(vessel.Name, out var key) && key == vessel.Key)
                book.Defined.Remove(vessel.Name);
        }
        data.Vessels = new List<ConfigSpawnedVessel>();
    }

    /// <summary>The key of the vessel the contract's <c>SpawnVessel</c> made under <paramref name="name"/>, or null.</summary>
    public static string? KeyOf(ConfigContractData data, string name) => data.Vessels?.FirstOrDefault(v => v.Name == name)?.Key;
}
