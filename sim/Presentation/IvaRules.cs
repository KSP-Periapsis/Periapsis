// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

/// <summary>One seat a first-person view can be taken in (plan 403): the part, the seat's index in the part's interior, and the person who sits there.</summary>
public readonly record struct IvaSeatRef(string PartInstanceId, string PartName, int SeatIndex, string PersonName);

/// <summary>
/// Who sits where in the controlled vessel's interiors (plan 403). The people of a part are seated in the order the part's crew list has them, in the interior's seats in file order; a
/// part that holds more people than its interior has seats seats the first ones. Parts are taken in assembly order (root first), the order the crew panel lists.
/// </summary>
public static class IvaSeating
{
    /// <param name="parts">The vessel's parts in assembly order: instance id and part name.</param>
    /// <param name="crewByPart">Who is aboard, by part instance id.</param>
    /// <param name="seatsOf">How many seats the part's interior has; 0 for a part with no interior.</param>
    public static IReadOnlyList<IvaSeatRef> Occupied(IReadOnlyList<(string PartInstanceId, string PartName)> parts, IReadOnlyDictionary<string, IReadOnlyList<string>>? crewByPart, Func<string, int> seatsOf)
    {
        var seats = new List<IvaSeatRef>();
        if (crewByPart is null)
            return seats;
        foreach (var (id, name) in parts)
        {
            if (!crewByPart.TryGetValue(id, out var people) || people.Count == 0)
                continue;
            var capacity = seatsOf(name);
            for (var i = 0; i < people.Count && i < capacity; i++)
                seats.Add(new IvaSeatRef(id, name, i, people[i]));
        }
        return seats;
    }

    /// <summary>The index of the seat a person sits in within <paramref name="seats"/>, or -1.</summary>
    public static int IndexOf(IReadOnlyList<IvaSeatRef> seats, string personName)
    {
        for (var i = 0; i < seats.Count; i++)
        {
            if (string.Equals(seats[i].PersonName, personName, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }
}

/// <summary>
/// The camera key's cycle (plan 403; the original's C key steps its camera modes, this head has two views of it): the external view, then first person in each occupied seat in turn
/// (<see cref="IvaSeating"/> order), then the external view again.
/// </summary>
public static class IvaCycle
{
    /// <summary>The external view.</summary>
    public const int External = -1;

    /// <summary>The view after <paramref name="current"/> (<see cref="External"/> or a seat's index) with <paramref name="seatCount"/> seats to see through.</summary>
    public static int Next(int current, int seatCount)
    {
        if (seatCount <= 0)
            return External;
        var next = current + 1;
        return next >= seatCount ? External : next;
    }

    /// <summary>The seat to stay in after the occupied seats changed (a person left, the vessel was staged): the same person's seat, else the external view.</summary>
    public static int Keep(IReadOnlyList<IvaSeatRef> seats, string? personName)
    {
        if (seats.Count == 0)
            return External;
        if (personName is not null)
        {
            var i = IvaSeating.IndexOf(seats, personName);
            if (i >= 0)
                return i;
        }
        return External;
    }
}

/// <summary>
/// The first-person head's turn and zoom (plan 403). <b>[H]</b>, our choice: the original's limits are not in any data file read here. The head turns about the seat's up and across it,
/// within <see cref="YawLimitDegrees"/> and <see cref="PitchLimitDegrees"/> of the way the person faces (a person cannot turn through the seat back), at
/// <see cref="DegreesPerPixel"/>; the field of view is <see cref="DefaultFovDegrees"/>, zoomed by the wheel between <see cref="MinFovDegrees"/> and <see cref="MaxFovDegrees"/>.
/// </summary>
public static class IvaLookRules
{
    public const double YawLimitDegrees = 150.0;
    public const double PitchLimitDegrees = 80.0;
    public const double DegreesPerPixel = 0.12;
    public const double DefaultFovDegrees = 60.0;
    public const double MinFovDegrees = 25.0;
    public const double MaxFovDegrees = 80.0;

    /// <summary>Yaw (positive to the person's left) and pitch (positive up) after a mouse move of <paramref name="dxPixels"/> right and <paramref name="dyPixels"/> down.</summary>
    public static (double Yaw, double Pitch) Turn(double yawDegrees, double pitchDegrees, double dxPixels, double dyPixels)
    {
        var yaw = System.Math.Clamp(yawDegrees - dxPixels * DegreesPerPixel, -YawLimitDegrees, YawLimitDegrees);
        var pitch = System.Math.Clamp(pitchDegrees - dyPixels * DegreesPerPixel, -PitchLimitDegrees, PitchLimitDegrees);
        return (yaw, pitch);
    }

    /// <summary>The field of view after a wheel step (<paramref name="steps"/> positive zooms in), by tenths.</summary>
    public static double Zoom(double fovDegrees, int steps) => System.Math.Clamp(fovDegrees * System.Math.Pow(0.9, steps), MinFovDegrees, MaxFovDegrees);
}
