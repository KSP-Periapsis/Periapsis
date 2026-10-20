// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Messages;

/// <summary>
/// The words of the messages the session posts (plan 364), in one place so a test can hold each to a hand-written text and a head never composes its own. A date is the
/// universal time as <c>Presentation.TrackingStationModel.FormatUniversalTime</c> writes it.
/// </summary>
public static class MessageTexts
{
    /// <summary>"Name", "Name and Other" or "A, B and C".</summary>
    public static string Names(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1],
    };

    private static string IsAre(IReadOnlyList<string> names) => names.Count == 1 ? "is" : "are";

    /// <summary>The title of a recovered vessel.</summary>
    public static string RecoveredTitle(string vessel) => "Recovered: " + vessel;

    /// <summary>The body of a recovered vessel: who came home.</summary>
    public static string RecoveredBody(string vessel, IReadOnlyList<string> crew) => crew.Count == 0
        ? vessel + " was recovered at the space centre. Nobody was aboard."
        : vessel + " was recovered at the space centre. " + Names(crew) + " " + IsAre(crew) + " back in the roster.";

    /// <summary>The title of a terminated vessel.</summary>
    public static string TerminatedTitle(string vessel) => "Terminated: " + vessel;

    /// <summary>The body of a terminated vessel: what became of the crew, by the game's mode (<paramref name="returnDate"/> is the date a missing person is back).</summary>
    public static string TerminatedBody(string vessel, IReadOnlyList<string> crew, bool crewReturnedAtOnce, string returnDate) => crew.Count == 0
        ? vessel + " was terminated in the tracking station. Nobody was aboard."
        : crewReturnedAtOnce
            ? vessel + " was terminated in the tracking station. " + Names(crew) + " " + IsAre(crew) + " back in the roster."
            : vessel + " was terminated in the tracking station. " + Names(crew) + " " + IsAre(crew) + (returnDate.Length == 0 ? " missing and do not return." : " missing, back in the roster on " + returnDate + ".");

    /// <summary>The title of a vessel that was destroyed or removed while nobody controlled it.</summary>
    public static string LostTitle(string vessel) => "Lost: " + vessel;

    /// <summary>The body for a vessel that reached the ground inside the loaded area at <paramref name="speedMetresPerSecond"/>, while unattended.</summary>
    public static string HitGroundBody(string vessel, double speedMetresPerSecond) =>
        vessel + " hit the ground at " + speedMetresPerSecond.ToString("F0", CultureInfo.InvariantCulture) + " m/s while unattended and was destroyed.";

    /// <summary>The body for a vessel that nobody controlled and whose path ended in the ground once it was out of the loaded area.</summary>
    public static string CameDownBody(string vessel, bool throughAtmosphere) => throughAtmosphere
        ? vessel + " came down through the atmosphere while unattended and was destroyed at the ground."
        : vessel + " came down while unattended and was destroyed at the ground.";

    /// <summary>Plan 369: the title when an air-breathing engine flames out in thin air, or relights.</summary>
    public static string JetFlameoutTitle(string vessel, bool flamedOut) =>
        (flamedOut ? "Flame-out: " : "Relit: ") + vessel;

    /// <summary>Plan 369: the body of a flame-out (the air is too thin) or a relight (it is thick enough again).</summary>
    public static string JetFlameoutBody(string vessel, bool flamedOut) => flamedOut
        ? "A jet engine of " + vessel + " flamed out: the air is too thin. It relights by itself when the air thickens."
        : "A jet engine of " + vessel + " relit: the air is thick enough again.";

    /// <summary>The title of a crash of the controlled vessel.</summary>
    public static string CrashedTitle(string vessel) => "Destroyed: " + vessel;

    /// <summary>The body of a crash of the controlled vessel.</summary>
    public static string CrashedBody(string vessel) => vessel + " was destroyed.";

    /// <summary>The title of crew lost with a vessel or a part.</summary>
    public static string CrewLostTitle(IReadOnlyList<string> crew, string vessel) => "Crew lost: " + Names(crew) + (vessel.Length > 0 ? " (" + vessel + ")" : "");

    /// <summary>The body of crew lost: sandbox returns them at once, career and science send them missing until <paramref name="returnDate"/>.</summary>
    public static string CrewLostBody(IReadOnlyList<string> crew, string vessel, bool returnedAtOnce, string returnDate)
    {
        var lost = Names(crew) + (crew.Count == 1 ? " was" : " were") + " lost" + (vessel.Length > 0 ? " with " + vessel : "") + ".";
        return returnedAtOnce
            ? lost + " Back in the roster at once."
            : returnDate.Length == 0 ? lost + " Missing, and they do not return." : lost + " Missing until " + returnDate + ".";
    }

    /// <summary>The title of people who are back in the roster.</summary>
    public static string CrewBackTitle(IReadOnlyList<string> crew) => "Back in the roster: " + Names(crew);

    /// <summary>The body of people who are back in the roster.</summary>
    public static string CrewBackBody(IReadOnlyList<string> crew) => Names(crew) + " " + IsAre(crew) + " available for a flight again.";
}
