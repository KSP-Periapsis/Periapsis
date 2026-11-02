// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1415: the <c>WaypointGenerator</c> behaviour of Contract Configurator. Keys, defaults and node shapes are from the wiki page
/// https://github.com/jrossignol/ContractConfigurator/wiki/WaypointGenerator-Behaviour (read 2026-11-02, [P]): <c>WAYPOINT</c> (fixed <c>latitude</c>, <c>longitude</c>, <c>altitude</c> = height above the terrain, 0 = on the ground),
/// <c>RANDOM_WAYPOINT</c> (<c>count</c>, <c>waterAllowed</c> default true, <c>forceEquatorial</c>), <c>RANDOM_WAYPOINT_NEAR</c> (<c>nearIndex</c> counts every generated waypoint, <c>chained</c>, <c>minDistance</c> default 0, <c>maxDistance</c>)
/// and <c>PQS_CITY</c> (<c>pqsCity</c>). A waypoint's altitude is kept above sea level (terrain plus the height asked for). Chosen here [H]: a <c>pqsOffset</c> is not applied (the waypoint stands at the city's own place; the offsets in the
/// packs are a few hundred metres), a random altitude with none given is the ground, a missing name is "Waypoint", and a random placement retries up to 60 times to avoid water when it is not allowed.
/// </summary>
public sealed partial class ConfigContractEvaluator
{
    private static readonly string[] WaypointNodes = { "WAYPOINT", "RANDOM_WAYPOINT", "RANDOM_WAYPOINT_NEAR", "PQS_CITY" };

    /// <summary>The behaviours of the type <paramref name="type"/> of the contract and its groups, in file order (the contract first).</summary>
    public IEnumerable<ConfigContractNode> BehavioursOf(string type) =>
        new[] { Contract }.Concat(Set.GroupChain(Contract)).SelectMany(t => t.Root.Of(ConfigNodeKind.Behaviour)).Where(b => b.Type == type);

    /// <summary>Every waypoint of the contract in order: those of each <c>WaypointGenerator</c> (what <c>VisitWaypoint index</c> counts by).</summary>
    public List<WaypointValue> AllWaypoints() =>
        BehavioursOf("WaypointGenerator").SelectMany(b => WaypointsOf(b)).ToList();

    /// <summary>The waypoints of the generator named <paramref name="name"/> (<c>@WaypointGenerator.Waypoints()</c>).</summary>
    public IReadOnlyList<object> WaypointsOf(string name) =>
        BehavioursOf("WaypointGenerator").Where(b => b.Name == name).SelectMany(b => WaypointsOf(b)).Cast<object>().ToList();

    /// <summary>The waypoints a generator makes: made once, remembered with the contract's other values.</summary>
    public List<WaypointValue> WaypointsOf(ConfigContractNode behaviour)
    {
        var id = (behaviour, "$waypoints");
        if (_memo.TryGetValue(id, out var done) && done is List<object?> saved)
            return saved.OfType<WaypointValue>().ToList();
        var made = new List<WaypointValue>();
        foreach (var node in behaviour.Children.Where(c => WaypointNodes.Contains(c.NodeName)))
            Generate(node, made);
        _memo[id] = made.Cast<object?>().ToList();
        return made;
    }

    private object? Key(ConfigContractNode node, string key) => node.Entry(key) is { } e ? Evaluate(node, e) : null;

    private double Num(ConfigContractNode node, string key, double fallback) => Key(node, key) is { } v ? ExprValues.ToDouble(v) : fallback;

    private bool Flag(ConfigContractNode node, string key, bool fallback) => Key(node, key) is { } v ? ExprValues.ToBool(v) : fallback;

    private void Generate(ConfigContractNode node, List<WaypointValue> made)
    {
        var body = ExprValues.Text(Key(node, "targetBody") ?? Value("targetBody"));
        if (body.Length == 0)
            return; // no body chosen (the contract's target is empty in this world): nothing to place; a reader of the list then fails on its own
        var info = World.Body(body) ?? throw new ExprException($"waypoint on unknown body '{body}'");
        var name = Key(node, "name") is { } n ? ExprValues.Text(n) : "Waypoint";
        var clustered = Flag(node, "clustered", false);
        string NameAt(int index) => clustered ? name + " " + Roman(index + 1) : name;
        double Ground(double lat, double lon) => System.Math.Max(0.0, World.TerrainHeight?.Invoke(body, lat, lon) ?? 0.0);
        var height = Num(node, "altitude", 0.0);
        switch (node.NodeName)
        {
            case "WAYPOINT":
            {
                var lat = Num(node, "latitude", double.NaN);
                var lon = Num(node, "longitude", double.NaN);
                if (double.IsNaN(lat) || double.IsNaN(lon))
                    throw new ExprException("a WAYPOINT needs latitude and longitude");
                lon = WrapLongitude(lon);
                made.Add(new WaypointValue(NameAt(made.Count), body, lat, lon, Ground(lat, lon) + height));
                break;
            }
            case "PQS_CITY":
            {
                var city = Key(node, "pqsCity") is { } c ? ExprValues.Text(c) : throw new ExprException("a PQS_CITY needs a pqsCity");
                var place = World.CityLocation?.Invoke(body, city) ?? throw new ExprException($"no place called '{city}' on {body}");
                made.Add(new WaypointValue(NameAt(made.Count), body, place.Latitude, WrapLongitude(place.Longitude), Ground(place.Latitude, place.Longitude)));
                break;
            }
            case "RANDOM_WAYPOINT":
            {
                var count = (int)Num(node, "count", 1.0);
                for (var i = 0; i < count; i++)
                {
                    var (lat, lon) = Place(body, Flag(node, "waterAllowed", true), () =>
                    {
                        var latitude = Flag(node, "forceEquatorial", false) ? 0.0 : System.Math.Asin(2.0 * World.Random.NextDouble() - 1.0) * 180.0 / System.Math.PI;
                        return (latitude, World.Random.NextDouble() * 360.0 - 180.0);
                    });
                    made.Add(new WaypointValue(NameAt(made.Count), body, lat, lon, Ground(lat, lon) + height));
                }
                break;
            }
            case "RANDOM_WAYPOINT_NEAR":
            {
                var index = (int)Num(node, "nearIndex", -1.0);
                if (index < 0 || index >= made.Count)
                    throw new ExprException($"nearIndex {index} is not a waypoint made before this node");
                var reference = made[index];
                var min = Num(node, "minDistance", 0.0);
                var max = Num(node, "maxDistance", double.NaN);
                if (double.IsNaN(max))
                    throw new ExprException("a RANDOM_WAYPOINT_NEAR needs a maxDistance");
                var chained = Flag(node, "chained", false);
                var count = (int)Num(node, "count", 1.0);
                for (var i = 0; i < count; i++)
                {
                    var from = reference;
                    var (lat, lon) = Place(body, Flag(node, "waterAllowed", true), () => Toward(from, info.Radius, min + (max - min) * World.Random.NextDouble(), World.Random.NextDouble() * 2.0 * System.Math.PI));
                    var next = new WaypointValue(NameAt(made.Count), body, lat, lon, Ground(lat, lon) + height);
                    made.Add(next);
                    if (chained)
                        reference = next;
                }
                break;
            }
        }
    }

    private (double Lat, double Lon) Place(string body, bool waterAllowed, Func<(double Lat, double Lon)> pick)
    {
        var spot = pick();
        for (var i = 0; i < 60 && !waterAllowed && World.TerrainHeight?.Invoke(body, spot.Lat, spot.Lon) is <= 0.0; i++)
            spot = pick();
        return (spot.Lat, WrapLongitude(spot.Lon));
    }

    /// <summary>The point <paramref name="distance"/> metres from <paramref name="from"/> on a bearing (radians), on a sphere of the body's radius.</summary>
    public static (double Lat, double Lon) Toward(WaypointValue from, double radius, double distance, double bearing)
    {
        var d = distance / radius;
        var lat1 = from.Latitude * System.Math.PI / 180.0;
        var lon1 = from.Longitude * System.Math.PI / 180.0;
        var lat2 = System.Math.Asin(System.Math.Clamp(System.Math.Sin(lat1) * System.Math.Cos(d) + System.Math.Cos(lat1) * System.Math.Sin(d) * System.Math.Cos(bearing), -1.0, 1.0));
        var lon2 = lon1 + System.Math.Atan2(System.Math.Sin(bearing) * System.Math.Sin(d) * System.Math.Cos(lat1), System.Math.Cos(d) - System.Math.Sin(lat1) * System.Math.Sin(lat2));
        return (lat2 * 180.0 / System.Math.PI, lon2 * 180.0 / System.Math.PI);
    }

    /// <summary>Longitude in [-180, 180).</summary>
    public static double WrapLongitude(double lon)
    {
        lon %= 360.0;
        return lon >= 180.0 ? lon - 360.0 : lon < -180.0 ? lon + 360.0 : lon;
    }

    /// <summary>The distance along the ground between two places on a sphere, metres.</summary>
    public static double GroundDistance(double lat1, double lon1, double lat2, double lon2, double radius)
    {
        var p1 = lat1 * System.Math.PI / 180.0;
        var p2 = lat2 * System.Math.PI / 180.0;
        var dl = (lon2 - lon1) * System.Math.PI / 180.0;
        var c = System.Math.Sin(p1) * System.Math.Sin(p2) + System.Math.Cos(p1) * System.Math.Cos(p2) * System.Math.Cos(dl);
        return System.Math.Acos(System.Math.Clamp(c, -1.0, 1.0)) * radius;
    }

    private static string Roman(int n)
    {
        var s = "";
        foreach (var (v, r) in new (int, string)[] { (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
        {
            while (n >= v)
            {
                s += r;
                n -= v;
            }
        }
        return s;
    }
}
