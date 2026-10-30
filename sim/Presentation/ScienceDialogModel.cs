// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>Why the science dialog was opened (plan 405).</summary>
public enum ScienceDialogMode
{
    /// <summary>An experiment just ran: the dialog shows its result.</summary>
    Result,

    /// <summary>The player asked to look at what a part holds.</summary>
    Review,
}

/// <summary>
/// A request to show the science dialog (plan 405): which part and which of its holdings. <see cref="Module"/> is the experiment module's index, or
/// <see cref="ContainerModule"/> for the part's container. The head shows <see cref="DemoFreePlaySession.BuildScienceDialog"/> and runs a click through
/// <see cref="DemoFreePlaySession.ExecuteScienceDialogAction"/>.
/// </summary>
public sealed record ScienceDialogRequest(int VesselIndex, string VesselName, string PartId, int Module, ScienceDialogMode Mode)
{
    /// <summary>The <see cref="Module"/> value that means the part's container.</summary>
    public const int ContainerModule = -1;
}

/// <summary>One button of a dialog entry: the id a click passes back, its text, whether it works now and, when not, why.</summary>
public readonly record struct ScienceDialogButton(string Id, string Label, bool Enabled, string? Reason)
{
    /// <summary>Keep the data where it is (closes the dialog).</summary>
    public const string Keep = "keep";

    /// <summary>Send the data through an antenna.</summary>
    public const string Transmit = "transmit";

    /// <summary>Reset the experiment (throws the result away and makes it ready).</summary>
    public const string Reset = "reset";

    /// <summary>Throw a stored result away.</summary>
    public const string Discard = "discard";

    /// <summary>File the result into a lab.</summary>
    public const string Lab = "lab";

    /// <summary>A person outside takes the result into their own container.</summary>
    public const string Take = "take";

    /// <summary>Prefix: <c>xfer:&lt;partId&gt;</c> moves the result into another container of the vessel.</summary>
    public const string TransferPrefix = "xfer:";

    /// <summary>The button text: the label, with the reason in brackets while disabled.</summary>
    public string Text => Enabled || string.IsNullOrEmpty(Reason) ? Label : Label + " (" + Reason + ")";
}

/// <summary>One result in the dialog (plan 405): its texts and its buttons.</summary>
/// <param name="Module">The module index of the holder (<see cref="ScienceDialogRequest.ContainerModule"/> for a container).</param>
/// <param name="DataIndex">The result's index in its holder (0 for an experiment module).</param>
/// <param name="Title">The experiment title.</param>
/// <param name="SubjectLine">Body, situation and biome in words.</param>
/// <param name="ResultText">The result text (the install's, resolved).</param>
/// <param name="DataLine">The data amount and, for a lab-boosted result, the boost.</param>
/// <param name="ValueLine">The estimated value (<c>[P]</c>, step 06 owns the real one).</param>
/// <param name="Buttons">The buttons that apply, in order.</param>
/// <param name="TransmitEfficiency">Plan 770: "Transmits: 50 %", the share of the science a transmission keeps.</param>
/// <param name="TransmitWarning">Plan 770: the orange line when a transmission will not pay in full ("Transmitting gives only 1.2 of 2.4 science"), else empty.</param>
public sealed record ScienceDialogEntry(
    int Module,
    int DataIndex,
    string Title,
    string SubjectLine,
    string ResultText,
    string DataLine,
    string ValueLine,
    IReadOnlyList<ScienceDialogButton> Buttons,
    string TransmitEfficiency = "",
    string TransmitWarning = "");

/// <summary>What the science dialog shows (plan 405): built from the session, drawn by the head.</summary>
/// <param name="Title">The window title.</param>
/// <param name="PartTitle">The part the data is in.</param>
/// <param name="Entries">The results, in order; empty when the holder has none now.</param>
/// <param name="Footer">A dim line (the holder's total and capacity), or empty.</param>
public sealed record ScienceDialogModel(string Title, string PartTitle, IReadOnlyList<ScienceDialogEntry> Entries, string Footer);
