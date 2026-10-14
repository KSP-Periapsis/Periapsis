// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>
/// Confidence classification for an attachment legality verdict.
/// </summary>
public enum AttachmentConfidence
{
    /// <summary>Legality was decided purely by the node-kind gate (attachRules positions 0–2),
    /// which correlates ≥96% with node presence (docs/01 §9 item 2).</summary>
    Confirmed,

    /// <summary>Legality also depended on the size-class compatibility gate or attachRules positions 3–4,
    /// neither of which is yet behaviourally confirmed (docs/01 §9 items 1–2, Q-01-01/Q-01-02).
    /// This is a documented temporary rule; a future plan will replace it once observed.</summary>
    Guessed,
}

/// <summary>
/// Result of evaluating whether two attachment nodes may legally mate.
/// </summary>
public readonly record struct AttachmentCompatibility(
    bool IsLegal,
    AttachmentConfidence Confidence)
{
    /// <summary>
    /// Evaluate whether an in-hand node may attach to a placed node.
    /// </summary>
    /// <param name="inHandNode">Attachment node from the part being placed.</param>
    /// <param name="inHandAttachRules">AttachRules from the in-hand part (5-element array).</param>
    /// <param name="placedNode">Attachment node from the already-placed part.</param>
    /// <param name="placedAttachRules">AttachRules from the placed part (5-element array).</param>
    /// <returns>A verdict and confidence tag.</returns>
    public static AttachmentCompatibility Evaluate(
        AttachmentNode inHandNode,
        bool[] inHandAttachRules,
        AttachmentNode placedNode,
        bool[] placedAttachRules)
    {
        if (inHandAttachRules == null)
            throw new ArgumentNullException(nameof(inHandAttachRules));
        if (placedAttachRules == null)
            throw new ArgumentNullException(nameof(placedAttachRules));
        if (inHandAttachRules.Length != 5)
            throw new ArgumentException("inHandAttachRules must be exactly 5 elements", nameof(inHandAttachRules));
        if (placedAttachRules.Length != 5)
            throw new ArgumentException("placedAttachRules must be exactly 5 elements", nameof(placedAttachRules));

        // Node-kind gate (confirmed): attachRules positions 0–2 correlate ≥96% with node presence.
        // Position 0 gates stack nodes (node_stack_*), position 1 gates surface nodes (node_attach).
        // Position 2 also gates stack nodes but sometimes disagrees with position 0.
        // An attachment mates one node from each part, so both parts' own rule must permit that
        // node kind — not just the receiving side's. docs/01 §9 has not resolved which of
        // positions 0/2 is the "outgoing" vs "incoming" half of the stack gate (they disagree on
        // 35/544 parts), so this checks the same position index on both parts rather than
        // guessing an asymmetric mapping that isn't yet evidenced.
        var inHandIsStackNode = inHandNode.Key.StartsWith("node_stack_", StringComparison.Ordinal);
        var inHandIsSurfaceNode = string.Equals(inHandNode.Key, "node_attach", StringComparison.Ordinal);
        var placedIsStackNode = placedNode.Key.StartsWith("node_stack_", StringComparison.Ordinal);
        var placedIsSurfaceNode = string.Equals(placedNode.Key, "node_attach", StringComparison.Ordinal);

        var confirmedLegal = true;
        if (inHandIsStackNode)
            confirmedLegal &= inHandAttachRules[0]; // primary stack gate, 99.5% correlation
        else if (inHandIsSurfaceNode)
            confirmedLegal &= inHandAttachRules[1]; // surface gate, 96.2% correlation

        if (placedIsStackNode)
            confirmedLegal &= placedAttachRules[0];
        else if (placedIsSurfaceNode)
            confirmedLegal &= placedAttachRules[1];

        if (!confirmedLegal)
            return new AttachmentCompatibility(IsLegal: false, AttachmentConfidence.Confirmed);

        // At this point, the node-kind gate (confirmed) passed. Now check the guessed gate.
        // Guessed gate: size-class compatibility + positions 3–4 (no correlation found yet).
        // Source: docs/01 §9 items 1–2 (Q-01-01, Q-01-02).

        var inHandSizeClass = inHandNode.SizeClass;
        var placedSizeClass = placedNode.SizeClass;

        // Determine if the guessed gate needs to be evaluated.
        // The guessed gate is needed if either node has a size class.
        var hasAnySize = inHandSizeClass != null || placedSizeClass != null;

        if (!hasAnySize)
        {
            // Neither node has a size class, so the guessed gate doesn't restrict anything.
            // Positions 3–4 also have no correlation, defaulting permissive.
            // The verdict rests purely on the confirmed gate.
            return new AttachmentCompatibility(IsLegal: true, AttachmentConfidence.Confirmed);
        }

        // Size-class compatibility rule (temporary, docs/01 §9 item 1, Q-01-01):
        // Same size-class: always legal.
        // Adjacent size-classes: legal.
        // Anything wider: not legal.
        // Missing size-class on either side: treated permissively.
        var sizeClassLegal = EvaluateSizeClassCompatibility(inHandSizeClass, placedSizeClass);

        // Positions 3–4 have no correlation found (docs/01 §9 item 2, Q-01-02).
        // Default to permissive (assume legal) when no data is available.
        // In a future plan, these will be replaced once behavioural observation (Q-01-02) is run.
        var positionsLegal = true; // Permissive default for positions 3–4.

        var guessedLegal = sizeClassLegal && positionsLegal;
        return new AttachmentCompatibility(
            IsLegal: guessedLegal,
            AttachmentConfidence.Guessed);
    }

    /// <summary>
    /// Whether a part accepts surface attachments on its collider.
    /// Based on attachRules position 3: 149/565 five-value attachRules in the install have
    /// position 3 = false (almost all leaf accessories: antennas, lights, sensors, RCS blocks,
    /// solar panels, radial chutes, engines, fuel lines, struts, docking ports). Pods, tanks
    /// and structural parts carry 1. Position 3 = "accepts surface attachments" at [H]
    /// (category pattern, not behaviourally confirmed; Q-01-02 will settle it).
    /// </summary>
    public static bool AcceptsSurfaceAttachments(bool[] attachRules)
    {
        if (attachRules == null)
            throw new ArgumentNullException(nameof(attachRules));
        if (attachRules.Length != 5)
            throw new ArgumentException("attachRules must be exactly 5 elements", nameof(attachRules));
        return attachRules[3];
    }

    private static bool EvaluateSizeClassCompatibility(int? inHandSize, int? placedSize)
    {
        // Missing size-class on either side: treat permissively (always legal).
        if (inHandSize == null || placedSize == null)
            return true;

        var sizeDiff = System.Math.Abs(inHandSize.Value - placedSize.Value);
        return sizeDiff <= 1; // Same (diff=0) or adjacent (diff=1) are legal; wider gaps are not.
    }
}
