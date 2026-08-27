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

    #region Guessed Size-Class Gate (docs/01 §9 items 1–2, Q-01-01/Q-01-02)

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
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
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
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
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
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
    }

    [Fact]
    public void Wide_gap_size_classes_are_guessed_illegal()
    {
        // In-hand: size 1, placed: size 3 (gap of 2, wider than 1).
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

        Assert.False(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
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
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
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
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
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
    public void Confirmed_gate_success_plus_guessed_gate_failure_yields_guessed_illegal()
    {
        // Confirmed gate (stack node, position 0) passes.
        // Guessed gate (size class) fails (gap of 3).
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

        Assert.False(result.IsLegal);
        Assert.Equal(AttachmentConfidence.Guessed, result.Confidence);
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
}
