// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1496: a compound part (fuel duct, strut) is recognised by its linked-mesh module, the stock one or the one a part-replacement mod swaps in, with the mod's transform names.</summary>
public class ModdedCompoundPartTests
{
    private const string Stock = """
        PART
        {
            name = fuelLine
            module = CompoundPart
            node_attach = 0, 0, 0, 1, 0, 0
            MODULE
            {
                name = CModuleLinkedMesh
                lineObjName = obj_line
                mainAnchorName = obj_mainAnchor
                targetAnchorName = obj_targetAnchor
                anchorCapName = obj_anchorCap
                targetCapName = obj_targetCap
            }
            MODULE
            {
                name = CModuleFuelLine
            }
        }
        """;

    private const string Patched = """
        PART
        {
            name = fuelLine
            module = CompoundPart
            node_attach = 0, 0, 0, 1, 0, 0
            MODULE
            {
                name = ModuleRestockLinkedMesh
                lineObjName = line
                mainAnchorName = pipe_main_anchor
                targetAnchorName = pipe_target_anchor
                anchorCapName = pipe_main_cap
                targetCapName = pipe_target_cap
                stretchAxis = x
            }
            MODULE
            {
                name = CModuleFuelLine
            }
        }
        """;

    private const string Plain = """
        PART
        {
            name = plain
            MODULE
            {
                name = ModuleEngines
            }
        }
        """;

    private static PartDefinition One(string text) => PartCatalogue.FromText(text).Parts[0];

    [Theory]
    [InlineData(Stock, "obj_line", "obj_targetAnchor")]
    [InlineData(Patched, "line", "pipe_target_anchor")]
    public void Recognised_by_module_with_its_own_transform_names(string text, string line, string target)
    {
        var def = One(text);
        Assert.True(LinkedMeshData.HasLinkedMesh(def));
        Assert.True(EditorCompoundLink.IsCompound(def));
        Assert.True(PartStagingEligibility.IsCompoundPart(def));
        Assert.True(LinkedMeshData.TryParse(def, out var spec));
        Assert.Equal(line, spec.LineName);
        Assert.Equal(target, spec.TargetAnchorName);
    }

    [Fact]
    public void A_part_with_no_linked_mesh_module_is_not_compound() => Assert.False(EditorCompoundLink.IsCompound(One(Plain)));
}
