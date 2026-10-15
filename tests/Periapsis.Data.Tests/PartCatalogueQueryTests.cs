// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 274: the catalogue panel's category, search and order rules, on parts written inline.</summary>
public class PartCatalogueQueryTests
{
    private static PartDefinition Part(string name, string? category, string? title = null) =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n{(category is null ? "" : $" category = {category}\n")}{(title is null ? "" : $" title = {title}\n")}}}\n");

    private static string Display(PartDefinition p) => p.Title ?? p.Name;

    [Fact]
    public void A_part_is_listed_under_its_category_and_Propulsion_folds_into_FuelTank()
    {
        Assert.Equal("Engine", PartCatalogueQuery.CategoryOf(Part("a", "Engine")));
        Assert.Equal("FuelTank", PartCatalogueQuery.CategoryOf(Part("b", "FuelTank")));
        Assert.Equal("FuelTank", PartCatalogueQuery.CategoryOf(Part("c", "Propulsion")));
    }

    [Fact]
    public void A_part_with_no_or_an_unknown_category_goes_to_Other()
    {
        Assert.Equal("Other", PartCatalogueQuery.CategoryOf(Part("a", null)));
        Assert.Equal("Other", PartCatalogueQuery.CategoryOf(Part("b", "Mystery")));
        Assert.Equal("Other", PartCatalogueQuery.CategoryOf(Part("c", "engine"))); // category keys are exact
    }

    [Fact]
    public void Categories_with_parts_come_in_the_fixed_order_with_Other_last()
    {
        var parts = new[] { Part("x", "Control"), Part("y", null), Part("z", "Aero"), Part("w", "Pods"), Part("v", "Engine") };
        Assert.Equal(new[] { "Aero", "Engine", "Pods", "Control", "Other" }, PartCatalogueQuery.CategoriesWithParts(parts));
        Assert.Equal(15, PartCatalogueQuery.FixedCategories.Count);
    }

    [Fact]
    public void Parts_in_a_category_are_sorted_by_display_name_ignoring_case_then_by_part_name()
    {
        var parts = new[]
        {
            Part("p3", "Engine", "bravo"), Part("p1", "Engine", "Alpha"), Part("p2", "Engine", "alpha"), Part("p4", "Aero", "Zulu"),
        };
        var groups = PartCatalogueQuery.GroupByCategory(parts, Display);
        Assert.Equal(new[] { "p1", "p2", "p3" }, groups["Engine"].Select(p => p.Name));
        Assert.Equal(new[] { "p4" }, groups["Aero"].Select(p => p.Name));
        // The order does not depend on the input's.
        var reversed = PartCatalogueQuery.GroupByCategory(parts.Reverse(), Display);
        Assert.Equal(groups["Engine"].Select(p => p.Name), reversed["Engine"].Select(p => p.Name));
    }

    [Fact]
    public void Search_needs_every_term_in_the_name_title_or_category_and_can_be_limited_to_a_category()
    {
        var parts = new[]
        {
            Part("liquidEngine", "Engine", "Reliant Engine"), Part("solidBooster", "Engine", "Flea Booster"),
            Part("fuelTank", "FuelTank", "FL-T400 Tank"), Part("mk1pod", "Pods", "Command Pod"),
        };
        Assert.Equal(new[] { "liquidEngine" }, PartCatalogueQuery.Filter(parts, Display, "reliant").Select(p => p.Name));
        Assert.Equal(new[] { "solidBooster" }, PartCatalogueQuery.Filter(parts, Display, "booster engine").Select(p => p.Name));
        Assert.Equal(new[] { "fuelTank" }, PartCatalogueQuery.Filter(parts, Display, "FUELTANK").Select(p => p.Name));
        Assert.Equal(4, PartCatalogueQuery.Filter(parts, Display, "  ").Count);
        Assert.Equal(2, PartCatalogueQuery.Filter(parts, Display, null, "Engine").Count);
        Assert.Empty(PartCatalogueQuery.Filter(parts, Display, "reliant", "Pods"));
        Assert.Empty(PartCatalogueQuery.Filter(parts, Display, "nothing like it"));
    }
}
