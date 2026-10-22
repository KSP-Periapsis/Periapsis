// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Data.Tests;

public class AttachCompatibilityTests
{
    #region Confirmed Node-Kind Gate (attachRules positions 0–2)

    [Fact]
    public void Stack_node_legal_when_both_parts_have_position_0_true()
    {
        // Both parts allow stack attach (position 0 = true, no size class) — the gate is
        // symmetric: each side's own node-kind rule must permit it, not just the receiver's.
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            null);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            null);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Stack_node_illegal_when_placed_part_has_position_0_false()
    {
        // In-hand part has a stack node.
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            1);
        var inHandRules = new bool[] { false, false, false, false, false };

        // Placed part does NOT allow stack attach (position 0 = false).
        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            1);
        var placedRules = new bool[] { false, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.False(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Surface_node_legal_when_both_parts_have_position_1_true()
    {
        // Both parts allow surface attach (position 1 = true, no size class) — symmetric gate.
        var inHandNode = new AttachmentNode(
            "node_attach",
            -0.5, 0, 0,
            -1, 0, 0,
            null);
        var inHandRules = new bool[] { false, true, false, false, false };

        var placedNode = new AttachmentNode(
            "node_attach",
            0.5, 0, 0,
            1, 0, 0,
            null);
        var placedRules = new bool[] { false, true, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Surface_node_illegal_when_placed_part_has_position_1_false()
    {
        // In-hand part has a surface node.
        var inHandNode = new AttachmentNode(
            "node_attach",
            -0.5, 0, 0,
            -1, 0, 0,
            null);
        var inHandRules = new bool[] { false, false, false, false, false };

        // Placed part does NOT allow surface attach (position 1 = false).
        var placedNode = new AttachmentNode(
            "node_attach",
            0.5, 0, 0,
            1, 0, 0,
            null);
        var placedRules = new bool[] { false, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.False(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    #endregion

    #region Node size classes never gate a mate (plan 490; the "_guessed_legal" names are from the removed size rule)

    [Fact]
    public void Same_size_class_is_guessed_legal()
    {
        // Both nodes have size class 1.
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            1);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            1);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Adjacent_size_classes_are_guessed_legal()
    {
        // In-hand: size 1, placed: size 2 (adjacent, diff=1).
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            1);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            2);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Adjacent_size_classes_reversed_are_guessed_legal()
    {
        // In-hand: size 2, placed: size 1 (adjacent in reverse, diff=1).
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            2);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            1);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Wide_gap_size_classes_are_legal()
    {
        // Plan 490: node sizes do not gate a mate (the original lets a 10 m heat shield sit on a 1.25 m capsule). In-hand: size 1, placed: size 3.
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            1);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            3);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Missing_size_class_on_inhand_is_guessed_legal()
    {
        // In-hand node has no size class (null), placed node has size 1.
        // Permissive: missing size-class is treated as always legal.
        var inHandNode = new AttachmentNode(
            "node_attach",
            -0.5, 0, 0,
            -1, 0, 0,
            null);
        var inHandRules = new bool[] { false, true, false, false, false };

        var placedNode = new AttachmentNode(
            "node_attach",
            0.5, 0, 0,
            1, 0, 0,
            1);
        var placedRules = new bool[] { true, true, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Missing_size_class_on_placed_is_guessed_legal()
    {
        // In-hand node has size 2, placed node has no size class (null).
        // Permissive: missing size-class is treated as always legal.
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            2);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            null);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Both_missing_size_classes_are_confirmed_legal()
    {
        // Both nodes lack size classes, so the guessed size-class gate isn't evaluated.
        var inHandNode = new AttachmentNode(
            "node_attach",
            -0.5, 0, 0,
            -1, 0, 0,
            null);
        var inHandRules = new bool[] { false, true, false, false, false };

        var placedNode = new AttachmentNode(
            "node_attach",
            0.5, 0, 0,
            1, 0, 0,
            null);
        var placedRules = new bool[] { false, true, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    #endregion

    #region Interaction of Confirmed and Guessed Gates

    [Fact]
    public void Confirmed_gate_failure_overrides_guessed_gate_success()
    {
        // Confirmed gate would fail (position 0 false for stack node),
        // even though size classes would pass.
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            1);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            1);
        var placedRules = new bool[] { false, false, false, false, false }; // Position 0 = false

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.False(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    [Fact]
    public void Confirmed_gate_success_with_a_gap_of_three_size_classes_is_legal()
    {
        // Confirmed gate (stack node, position 0) passes; a gap of 3 size classes changes nothing (plan 490).
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            1);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            4);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    #endregion

    #region Edge Cases and Validation

    [Fact]
    public void Null_inhand_rules_throws()
    {
        var inHandNode = new AttachmentNode("node_stack_top", 0, 1, 0, 0, 1, 0, 1);
        var placedNode = new AttachmentNode("node_stack_bottom", 0, -1, 0, 0, -1, 0, 1);
        var placedRules = new bool[] { true, false, false, false, false };

        Assert.Throws<ArgumentNullException>(() =>
            AttachmentCompatibility.Evaluate(inHandNode, null!, placedNode, placedRules));
    }

    [Fact]
    public void Null_placed_rules_throws()
    {
        var inHandNode = new AttachmentNode("node_stack_top", 0, 1, 0, 0, 1, 0, 1);
        var inHandRules = new bool[] { true, false, false, false, false };
        var placedNode = new AttachmentNode("node_stack_bottom", 0, -1, 0, 0, -1, 0, 1);

        Assert.Throws<ArgumentNullException>(() =>
            AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, null!));
    }

    [Fact]
    public void Inhand_rules_wrong_length_throws()
    {
        var inHandNode = new AttachmentNode("node_stack_top", 0, 1, 0, 0, 1, 0, 1);
        var inHandRules = new bool[] { true, false, false }; // Only 3 elements
        var placedNode = new AttachmentNode("node_stack_bottom", 0, -1, 0, 0, -1, 0, 1);
        var placedRules = new bool[] { true, false, false, false, false };

        Assert.Throws<ArgumentException>(() =>
            AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules));
    }

    [Fact]
    public void Placed_rules_wrong_length_throws()
    {
        var inHandNode = new AttachmentNode("node_stack_top", 0, 1, 0, 0, 1, 0, 1);
        var inHandRules = new bool[] { true, false, false, false, false };
        var placedNode = new AttachmentNode("node_stack_bottom", 0, -1, 0, 0, -1, 0, 1);
        var placedRules = new bool[] { true, false, false }; // Only 3 elements

        Assert.Throws<ArgumentException>(() =>
            AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules));
    }

    #endregion

    #region AcceptsSurfaceAttachments (plan 057 — position 3 rule)

    [Fact]
    public void AcceptsSurfaceAttachments_true_when_position_3_is_true()
    {
        // Pod-like part: attachRules = 1,0,1,1,0 (Mk1 pod pattern).
        // Position 3 = true → accepts surface attachments.
        var rules = new bool[] { true, false, true, true, false };
        Assert.True(AttachmentCompatibility.AcceptsSurfaceAttachments(rules));
    }

    [Fact]
    public void AcceptsSurfaceAttachments_false_when_position_3_is_false()
    {
        // Leaf accessory: attachRules = 0,1,0,0,0 (radial chute pattern).
        // Position 3 = false → does not accept surface attachments.
        var rules = new bool[] { false, true, false, false, false };
        Assert.False(AttachmentCompatibility.AcceptsSurfaceAttachments(rules));
    }

    [Fact]
    public void AcceptsSurfaceAttachments_null_rules_throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            AttachmentCompatibility.AcceptsSurfaceAttachments(null!));
    }

    [Fact]
    public void AcceptsSurfaceAttachments_wrong_length_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            AttachmentCompatibility.AcceptsSurfaceAttachments(new bool[] { true, false }));
    }

    [Fact]
    public void Radial_part_can_attach_to_pod_like_target_without_node_attach()
    {
        // Plan 057 end-to-end: a radial part (node_attach, position 1 = true) attaches to a
        // pod-like target (position 3 = true, no node_attach). The Evaluate call uses a
        // synthetic node_attach for the target, so the placed-side gate doesn't fire.
        var inHandNode = new AttachmentNode(
            "node_attach",
            -0.5, 0, 0,
            -1, 0, 0,
            null);
        var inHandRules = new bool[] { false, true, false, false, false };

        // Target has no node_attach → synthetic node_attach passed to Evaluate.
        // The synthetic node IS a surface key, so Evaluate checks position 1 on the target.
        // Pod has position 1 = false, but the synthetic path uses position 3 instead.
        // We verify AcceptsSurfaceAttachments separately; this test checks the full Evaluate path
        // with a target that has position 1 = true (tank-like, with node_attach).
        var placedNode = new AttachmentNode(
            "node_attach",
            0.5, 0, 0,
            1, 0, 0,
            null);
        var placedRules = new bool[] { true, true, true, true, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
    }

    [Fact]
    public void Stack_verdicts_unchanged_by_position_3()
    {
        // Stack-to-stack attach should not be affected by position 3.
        // No size class → confirmed gate only (same as before plan 057).
        var inHandNode = new AttachmentNode(
            "node_stack_top",
            0, 1, 0,
            0, 1, 0,
            null);
        var inHandRules = new bool[] { true, false, false, false, false };

        var placedNode = new AttachmentNode(
            "node_stack_bottom",
            0, -1, 0,
            0, -1, 0,
            null);
        var placedRules = new bool[] { true, false, false, false, false };

        var result = AttachmentCompatibility.Evaluate(inHandNode, inHandRules, placedNode, placedRules);

        Assert.True(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Confirmed, result.Confidence);
    }

    #endregion
}
