// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Crew;

/// <summary>
/// A person's flight log and career log (plan 408, career step 11), kept in the roster entry's own child nodes with the keys of the reference saves: <c>FLIGHT_LOG</c> (the flight in
/// progress) and <c>CAREER_LOG</c> (every flight recovered), each a <c>flight = N</c> pair followed by one <c>N = Event,Body</c> pair per entry. Recovery moves the flight log into the career
/// log, adds <c>N = Recover</c> and starts flight N+1. The nodes live in <see cref="CrewMember.Preserved"/>, so saving and loading a roster keeps them without a format of our own.
/// </summary>
public static class CrewFlightLog
{
    public const string FlightNode = "FLIGHT_LOG";
    public const string CareerNode = "CAREER_LOG";
    public const string FlightKey = "flight";

    /// <summary>The entries of one log node (empty when the member has none) and the node's own <c>flight</c> number.</summary>
    public static (int Flight, IReadOnlyList<FlightLogEntry> Entries) Read(CrewMember member, string nodeName)
    {
        var node = member.NodeOf(nodeName);
        var flight = 0;
        var entries = new List<FlightLogEntry>();
        if (node is null)
            return (flight, entries);
        foreach (var pair in node.Pairs)
        {
            if (string.Equals(pair.Key, FlightKey, StringComparison.Ordinal))
                int.TryParse(pair.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out flight);
            else if (CrewExperienceRules.TryParseValue(pair.Key, pair.Value, out var entry))
                entries.Add(entry);
        }
        return (flight, entries);
    }

    /// <summary>The career log's entries.</summary>
    public static IReadOnlyList<FlightLogEntry> Career(CrewMember member) => Read(member, CareerNode).Entries;

    /// <summary>The flight in progress's entries.</summary>
    public static IReadOnlyList<FlightLogEntry> Current(CrewMember member) => Read(member, FlightNode).Entries;

    /// <summary>The number the next recovered flight gets (the flight log's own number).</summary>
    public static int FlightNumber(CrewMember member) => Read(member, FlightNode).Flight;

    private static ConfigNode Build(string name, int flight, IEnumerable<FlightLogEntry> entries)
    {
        var node = new ConfigNode(name);
        node.Add(new ConfigPair(FlightKey, flight.ToString(CultureInfo.InvariantCulture)));
        foreach (var e in entries)
            node.Add(new ConfigPair(e.Flight.ToString(CultureInfo.InvariantCulture), e.ValueText));
        return node;
    }

    /// <summary>True when the flight in progress already holds this event at this body (a log holds each once).</summary>
    public static bool Has(CrewMember member, string flightEvent, string? body)
    {
        foreach (var e in Current(member))
        {
            if (e.Event == flightEvent && e.Body == body)
                return true;
        }
        return false;
    }

    /// <summary>The member with <paramref name="flightEvent"/> at <paramref name="body"/> added to the flight in progress; unchanged when it is there already.</summary>
    public static CrewMember Record(CrewMember member, string flightEvent, string? body)
    {
        if (Has(member, flightEvent, body))
            return member;
        var (flight, entries) = Read(member, FlightNode);
        var list = new List<FlightLogEntry>(entries) { new(flight, flightEvent, body) };
        return member.WithNode(Build(FlightNode, flight, list));
    }

    /// <summary>
    /// Recovery: the flight in progress goes into the career log, followed by <c>Recover</c>, and the next flight starts. Returns the member unchanged when they have no log node and
    /// nothing was recorded (a recovery still counts as a flight, so a log with only <c>Recover</c> is written).
    /// </summary>
    public static CrewMember Commit(CrewMember member)
    {
        var (flight, current) = Read(member, FlightNode);
        var (careerFlight, career) = Read(member, CareerNode);
        var merged = new List<FlightLogEntry>(career);
        merged.AddRange(current);
        merged.Add(new FlightLogEntry(flight, FlightEvents.Recover, null));
        var next = flight + 1;
        return member.WithNode(Build(CareerNode, System.Math.Max(next, careerFlight), merged)).WithNode(Build(FlightNode, next, System.Array.Empty<FlightLogEntry>()));
    }
}
