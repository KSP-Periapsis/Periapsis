using Periapsis.Data.Config;
using Periapsis.Data.Patch;

namespace Periapsis.Data.Tests;

public class PatchEngineTests
{
    private const string BaseParts = """
        PART
        {
        	name = testPod
        	mass = 0.8
        	description = old
        }
        PART
        {
        	name = other
        	mass = 1
        }
        """;

    [Fact]
    public void Set_mass_on_named_part()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var patch = """
            @PATCH
            {
            	id = mass-up
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = testPod
            		op = set
            		key = mass
            		value = 1.25
            	}
            }
            """;

        var result = PatchEngine.Apply(baseTree, new[] { patch });
        Assert.Empty(result.Warnings);

        var pod = result.Tree.Nodes.First(n => n.GetValues("name").Contains("testPod"));
        Assert.Equal(new[] { "1.25" }, pod.GetValues("mass"));
        // other unchanged
        var other = result.Tree.Nodes.First(n => n.GetValues("name").Contains("other"));
        Assert.Equal("1", other.GetValues("mass")[0]);
    }

    [Fact]
    public void InsertPair_adds_category()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var patch = """
            @PATCH
            {
            	id = cat
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = testPod
            		op = insertPair
            		key = category
            		value = Pods
            	}
            }
            """;

        var result = PatchEngine.Apply(baseTree, new[] { patch });
        var pod = result.Tree.Nodes.First(n => n.GetValues("name").Contains("testPod"));
        Assert.Equal(new[] { "Pods" }, pod.GetValues("category"));
    }

    [Fact]
    public void DeletePair_removes_description()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var patch = """
            @PATCH
            {
            	id = nodesc
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = testPod
            		op = deletePair
            		key = description
            	}
            }
            """;

        var result = PatchEngine.Apply(baseTree, new[] { patch });
        var pod = result.Tree.Nodes.First(n => n.GetValues("name").Contains("testPod"));
        Assert.Empty(pod.GetValues("description"));
    }

    [Fact]
    public void DeleteNode_removes_part()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var patch = """
            @PATCH
            {
            	id = gone
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = other
            		op = deleteNode
            	}
            }
            """;

        var result = PatchEngine.Apply(baseTree, new[] { patch });
        Assert.Single(result.Tree.Nodes);
        Assert.Equal("testPod", result.Tree.Nodes.First().GetValues("name")[0]);
    }

    [Fact]
    public void Original_tree_unchanged_after_apply()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var before = ConfigWriter.WriteToString(baseTree);
        var patch = """
            @PATCH
            {
            	id = m
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = testPod
            		op = set
            		key = mass
            		value = 9
            	}
            }
            """;

        _ = PatchEngine.Apply(baseTree, new[] { patch });
        var after = ConfigWriter.WriteToString(baseTree);
        Assert.Equal(before, after);
        Assert.Equal("0.8", baseTree.Nodes.First().GetValues("mass")[0]);
    }

    [Fact]
    public void Zero_match_produces_warning()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var patch = """
            @PATCH
            {
            	id = miss
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = noSuchPart
            		op = set
            		key = mass
            		value = 1
            	}
            }
            """;

        var result = PatchEngine.Apply(baseTree, new[] { patch });
        Assert.NotEmpty(result.Warnings);
        Assert.Contains("zero matches", result.Warnings[0], StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, result.Tree.Nodes.Count());
    }

    [Fact]
    public void Two_patches_sequential()
    {
        var baseTree = ConfigParser.Parse(BaseParts).File!;
        var p1 = """
            @PATCH
            {
            	id = first
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = testPod
            		op = set
            		key = mass
            		value = 2
            	}
            }
            """;
        var p2 = """
            @PATCH
            {
            	id = second
            	EDIT
            	{
            		selectName = PART
            		whereKey = name
            		whereValue = testPod
            		op = set
            		key = mass
            		value = 3
            	}
            }
            """;

        var result = PatchEngine.Apply(baseTree, new[] { p1, p2 });
        var pod = result.Tree.Nodes.First(n => n.GetValues("name").Contains("testPod"));
        Assert.Equal("3", pod.GetValues("mass")[0]);
    }
}
