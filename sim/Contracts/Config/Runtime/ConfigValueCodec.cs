// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json.Linq;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1399: saves a value of the expression language as JSON and reads it back against a <see cref="ConfigWorld"/>. Numbers, text and flags are themselves, a list is an array, and an object of the game
/// (a body, a vessel, a part, a kerbal) is <c>{"$":"body","v":"Mun"}</c>: its name or key, looked up again in the world at load. A vessel that is gone reads back as null.
/// </summary>
public static class ConfigValueCodec
{
    public static JToken? Encode(object? v)
    {
        switch (v)
        {
            case null:
                return null;
            case double d:
                return new JValue(d);
            case int i:
                return new JValue((double)i);
            case bool b:
                return new JValue(b);
            case string s:
                return new JValue(s);
            case BareWord w:
                return Tag("bare", w.Text);
            case EnumValue e:
                return new JObject { ["$"] = "enum", ["t"] = e.Type, ["v"] = e.Name };
            case ContractBodyInfo body:
                return Tag("body", body.Name);
            case VesselObservation vessel:
                return new JObject { ["$"] = "vessel", ["v"] = vessel.Key, ["n"] = vessel.Name };
            case KerbalValue k:
                return new JObject { ["$"] = "kerbal", ["v"] = k.Name, ["trait"] = k.Trait, ["level"] = k.ExperienceLevel, ["gender"] = k.Gender, ["kind"] = k.Type, ["xp"] = k.Experience };
            case PartValue p:
                return new JObject { ["$"] = "part", ["v"] = p.Name, ["title"] = p.Title, ["cost"] = p.Cost, ["mass"] = p.MassTonnes, ["crew"] = p.CrewCapacity, ["unlocked"] = p.Unlocked, ["cat"] = p.Category };
            case ExperimentValue x:
                return new JObject { ["$"] = "experiment", ["v"] = x.Id, ["title"] = x.Title };
            case BiomeValue bi:
                return new JObject { ["$"] = "biome", ["body"] = bi.Body, ["v"] = bi.Name, ["display"] = bi.DisplayName, ["ksc"] = bi.IsKsc };
            case LocationValue l:
                return new JObject { ["$"] = "location", ["body"] = l.Body, ["lat"] = l.Latitude, ["lon"] = l.Longitude };
            case WaypointValue w2:
                return new JObject { ["$"] = "waypoint", ["v"] = w2.Name, ["body"] = w2.Body, ["lat"] = w2.Latitude, ["lon"] = w2.Longitude, ["alt"] = w2.Altitude };
            case OrbitValue o:
                return new JObject { ["$"] = "orbit", ["ap"] = o.Apoapsis, ["pe"] = o.Periapsis, ["inc"] = o.Inclination, ["ecc"] = o.Eccentricity, ["body"] = o.Body };
            case DurationValue t:
                return new JObject { ["$"] = "duration", ["v"] = t.Seconds };
            case ResearchSubjectOption s:
                return Tag("subject", s.SubjectId);
            case NodeRefValue n:
                return new JObject { ["$"] = "node", ["kind"] = n.Kind, ["v"] = n.Name, ["t"] = n.Type };
            case System.Collections.IEnumerable list:
                return new JArray(list.Cast<object?>().Select(Encode).Select(t2 => t2 ?? JValue.CreateNull()));
            default:
                return new JValue(v.ToString());
        }
    }

    private static JObject Tag(string tag, string value) => new() { ["$"] = tag, ["v"] = value };

    public static object? Decode(JToken? token, ConfigWorld world)
    {
        switch (token)
        {
            case null:
                return null;
            case JArray array:
                return array.Select(t => Decode(t, world)).ToList();
            case JObject o:
                return DecodeObject(o, world);
            case JValue { Type: JTokenType.Null }:
                return null;
            case JValue v:
                return v.Type switch
                {
                    JTokenType.Boolean => (bool)v,
                    JTokenType.Integer or JTokenType.Float => (double)v,
                    _ => (string?)v,
                };
        }
        return null;
    }

    private static object? DecodeObject(JObject o, ConfigWorld world)
    {
        var name = (string?)o["v"] ?? "";
        switch ((string?)o["$"])
        {
            case "bare":
                return new BareWord(name);
            case "enum":
                return new EnumValue((string?)o["t"] ?? "", name);
            case "body":
                return world.Body(name);
            case "vessel":
                return world.Vessels.FirstOrDefault(v => v.Key == name) ?? world.Vessels.FirstOrDefault(v => v.Name == (string?)o["n"]);
            case "kerbal":
                return new KerbalValue(name, (string?)o["trait"] ?? "", (int?)o["level"] ?? 0, (string?)o["gender"] ?? "", (string?)o["kind"] ?? "", (double?)o["xp"] ?? 0);
            case "part":
                return world.Parts.FirstOrDefault(p => p.Name == name)
                    ?? new PartValue(name, (string?)o["title"] ?? name, (double?)o["cost"] ?? 0, (double?)o["mass"] ?? 0, (int?)o["crew"] ?? 0, (bool?)o["unlocked"] ?? false, (string?)o["cat"] ?? "None");
            case "experiment":
                return world.Experiments.FirstOrDefault(e => e.Id == name) ?? new ExperimentValue(name, (string?)o["title"] ?? name);
            case "biome":
                return new BiomeValue((string?)o["body"] ?? "", name, (string?)o["display"] ?? name, (bool?)o["ksc"] ?? false);
            case "location":
                return new LocationValue((string?)o["body"] ?? "", (double?)o["lat"] ?? 0, (double?)o["lon"] ?? 0);
            case "waypoint":
                return new WaypointValue(name, (string?)o["body"] ?? "", (double?)o["lat"] ?? 0, (double?)o["lon"] ?? 0, (double?)o["alt"] ?? 0);
            case "orbit":
                return new OrbitValue((double?)o["ap"] ?? 0, (double?)o["pe"] ?? 0, (double?)o["inc"] ?? 0, (double?)o["ecc"] ?? 0, (string?)o["body"]);
            case "duration":
                return new DurationValue((double?)o["v"] ?? 0);
            case "subject":
                return world.Subjects.FirstOrDefault(s => s.SubjectId == name);
            case "node":
                return new NodeRefValue((string?)o["kind"] ?? "", name, (string?)o["t"] ?? "");
        }
        return null;
    }
}
