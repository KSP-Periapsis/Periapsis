// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

namespace Periapsis.Sim.Contracts.Config;

/// <summary>One part of a story dialog: a run of text, an image from the install, an animated adviser, a crew portrait or a line break.</summary>
public enum DialogBlockKind
{
    Text,
    Image,
    Instructor,
    Kerbal,
    Break,
}

/// <summary>
/// One block of a dialog. <see cref="Text"/> is the words (Text), the path relative to the install's GameData (Image) or empty; <see cref="Name"/> the adviser's asset name (Instructor) or the person's name (Kerbal);
/// <see cref="Caption"/> the name shown under a portrait or image; <see cref="Animation"/> the adviser's animation; <see cref="Color"/> the HTML colour of the text or caption.
/// </summary>
public sealed record DialogBlock(DialogBlockKind Kind, string Text = "", string Name = "", string Caption = "", string Animation = "", string Color = "", int FontSize = 20, string Gender = "");

/// <summary>Plan 1417: a story dialog a configured contract shows (see <see cref="ConfigDialogs"/>): the title, where on the screen and how wide, and its blocks in file order.</summary>
public sealed record ContractDialog(string ContractTitle, string Title, string TitleColor, string Position, double Width, IReadOnlyList<DialogBlock> Blocks);

/// <summary>
/// Plan 1417: the <c>DialogBox</c> behaviour of Contract Configurator. Keys, defaults and node shapes are from the wiki page
/// https://github.com/jrossignol/ContractConfigurator/wiki/DialogBox-Behaviour (read 2026-11-02, [P]): each <c>DIALOG_BOX</c> child has a <c>condition</c> (<c>CONTRACT_ACCEPTED</c>, <c>CONTRACT_SUCCESS</c>,
/// <c>CONTRACT_FAILED</c>, <c>VESSEL_PRELAUNCH</c>, <c>PARAMETER_COMPLETED</c>, <c>PARAMETER_FAILED</c>; the last two with the <c>parameter</c> name), an optional <c>title</c>, <c>position</c> (LEFT default, CENTER, RIGHT),
/// <c>width</c> (0 to 1, default 0.8) and <c>titleColor</c>, and the nodes <c>TEXT</c> (<c>text</c>, <c>fontSize</c> 20, <c>textColor</c>), <c>IMAGE</c> (<c>url</c>, <c>characterName</c>, <c>textColor</c>),
/// <c>INSTRUCTOR</c> (<c>name</c>, <c>animation</c>, <c>showName</c>, <c>characterName</c>, <c>textColor</c>), <c>KERBAL</c> (<c>characterName</c>, <c>crewIndex</c>, <c>excludeName</c>, <c>gender</c>, <c>showName</c>,
/// <c>textColor</c>) and <c>BREAK</c>. Boxes of one condition show one after another in file order. No DLL was opened. A mistake in a file (a missing key, an unknown condition, instructor, animation or node) is a
/// validator problem and the dialog is not shown; nothing is tolerated.
/// [H] <c>VESSEL_PRELAUNCH</c> is read but never fires (the game has no pre-launch moment a contract can see); a <c>KERBAL</c> with no <c>characterName</c> shows a generic portrait.
/// </summary>
public static class ConfigDialogs
{
    public static readonly IReadOnlySet<string> Conditions = new HashSet<string>(StringComparer.Ordinal)
    {
        "CONTRACT_ACCEPTED", "CONTRACT_SUCCESS", "CONTRACT_FAILED", "VESSEL_PRELAUNCH", "PARAMETER_COMPLETED", "PARAMETER_FAILED",
    };

    public static readonly IReadOnlySet<string> Instructors = new HashSet<string>(StringComparer.Ordinal)
    {
        "Instructor_Gene", "Instructor_Wernher", "Strategy_Mortimer", "Strategy_PRGuy", "Strategy_ScienceGuy", "Strategy_MechanicGuy",
    };

    public static readonly IReadOnlySet<string> Animations = new HashSet<string>(StringComparer.Ordinal)
    {
        "idle", "idle_lookAround", "idle_sigh", "idle_wonder", "true_thumbUp", "true_thumbsUp", "true_nodA", "true_nodB", "true_smileA", "true_smileB",
        "false_disappointed", "false_disagreeA", "false_disagreeB", "false_disagreeC", "false_sadA",
    };

    private static readonly string[] BoxKeys = { "title", "condition", "parameter", "position", "width", "height", "titleColor" };

    private static readonly Dictionary<string, string[]> BlockKeys = new(StringComparer.Ordinal)
    {
        ["TEXT"] = new[] { "text", "fontSize", "textColor" },
        ["IMAGE"] = new[] { "url", "characterName", "textColor" },
        ["INSTRUCTOR"] = new[] { "name", "showName", "characterName", "textColor", "animation" },
        ["KERBAL"] = new[] { "characterName", "crewIndex", "excludeName", "gender", "showName", "textColor" },
        ["BREAK"] = Array.Empty<string>(),
    };

    private static readonly string[] Positions = { "LEFT", "CENTER", "RIGHT" };

    /// <summary>The <c>DIALOG_BOX</c> nodes of a <c>DialogBox</c> behaviour.</summary>
    public static IEnumerable<ConfigContractNode> Boxes(ConfigContractNode behaviour) => behaviour.Children.Where(c => c.NodeName == "DIALOG_BOX");

    /// <summary>What is wrong with a <c>DialogBox</c> behaviour's file text: (line, what) pairs, empty when it reads cleanly.</summary>
    public static List<(int Line, string Detail)> Check(ConfigContractNode behaviour)
    {
        var problems = new List<(int, string)>();
        foreach (var other in behaviour.Children.Where(c => c.NodeName != "DIALOG_BOX" && c.Kind == ConfigNodeKind.Other))
            problems.Add((other.Line, "DialogBox/" + other.NodeName));
        foreach (var box in Boxes(behaviour))
            problems.AddRange(CheckBox(box));
        return problems;
    }

    /// <summary>What is wrong with one <c>DIALOG_BOX</c>.</summary>
    public static List<(int Line, string Detail)> CheckBox(ConfigContractNode box)
    {
        var problems = new List<(int, string)>();
        {
            foreach (var e in box.Entries.Where(e => !BoxKeys.Contains(e.Key)))
                problems.Add((e.Line, "DIALOG_BOX." + e.Key));
            var condition = box.Value("condition");
            if (condition is null)
                problems.Add((box.Line, "DIALOG_BOX.condition missing"));
            else if (!Conditions.Contains(condition))
                problems.Add((box.Entry("condition")!.Line, "DIALOG_BOX.condition " + condition));
            else if (condition.StartsWith("PARAMETER_", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(box.Value("parameter")))
                problems.Add((box.Line, "DIALOG_BOX.parameter missing"));
            if (box.Value("position") is { } position && !Positions.Contains(position))
                problems.Add((box.Entry("position")!.Line, "DIALOG_BOX.position " + position));
            foreach (var block in box.Children)
            {
                if (!BlockKeys.TryGetValue(block.NodeName, out var keys))
                {
                    problems.Add((block.Line, "DIALOG_BOX/" + block.NodeName));
                    continue;
                }
                foreach (var e in block.Entries.Where(e => !keys.Contains(e.Key)))
                    problems.Add((e.Line, block.NodeName + "." + e.Key));
                if (block.NodeName == "TEXT" && !block.Has("text"))
                    problems.Add((block.Line, "TEXT.text missing"));
                if (block.NodeName == "IMAGE" && !block.Has("url"))
                    problems.Add((block.Line, "IMAGE.url missing"));
                if (block.NodeName == "INSTRUCTOR")
                {
                    var name = block.Value("name");
                    if (name is null)
                        problems.Add((block.Line, "INSTRUCTOR.name missing"));
                    else if (!Instructors.Contains(name))
                        problems.Add((block.Entry("name")!.Line, "INSTRUCTOR.name " + name));
                    if (block.Value("animation") is { } animation && !Animations.Contains(animation))
                        problems.Add((block.Entry("animation")!.Line, "INSTRUCTOR.animation " + animation));
                }
            }
        }
        return problems;
    }

    /// <summary>Every <c>DialogBox</c> behaviour of the contract and its groups.</summary>
    public static IEnumerable<ConfigContractNode> Behaviours(ConfigRun run) => ConfigKerbals.Behaviours(run, "DialogBox");

    /// <summary>
    /// The dialogs whose <c>condition</c> is <paramref name="condition"/> (and, for a parameter condition, whose <c>parameter</c> is <paramref name="parameter"/>), in file order, with the text worked out now.
    /// A box with a mistake in it (see <see cref="Check"/>) is left out.
    /// </summary>
    public static List<ContractDialog> Collect(ConfigRun run, string condition, string? parameter = null)
    {
        var result = new List<ContractDialog>();
        var title = run.Contract.TitleKey;
        foreach (var behaviour in Behaviours(run))
        {
            foreach (var box in Boxes(behaviour))
            {
                if (box.Value("condition") != condition || (parameter is not null && run.String(box, "parameter") != parameter))
                    continue;
                if (CheckBox(box).Count > 0)
                    continue;
                result.Add(Build(run, box));
            }
        }
        return result;
    }

    private static ContractDialog Build(ConfigRun run, ConfigContractNode box)
    {
        var blocks = new List<DialogBlock>();
        foreach (var node in box.Children)
        {
            var color = run.String(node, "textColor") ?? "";
            var showName = run.Flag(node, "showName", true);
            switch (node.NodeName)
            {
                case "TEXT":
                    blocks.Add(new DialogBlock(DialogBlockKind.Text, Text: (run.String(node, "text") ?? "").Replace("\\n", "\n"), Color: color.Length > 0 ? color : "#CCCCCC", FontSize: (int)run.Number(node, "fontSize", 20.0)));
                    break;
                case "IMAGE":
                    blocks.Add(new DialogBlock(DialogBlockKind.Image, Text: run.String(node, "url") ?? "", Caption: run.String(node, "characterName") ?? "", Color: color.Length > 0 ? color : "#BADA55"));
                    break;
                case "INSTRUCTOR":
                    var name = run.String(node, "name") ?? "";
                    blocks.Add(new DialogBlock(DialogBlockKind.Instructor, Name: name, Caption: showName ? run.String(node, "characterName") ?? InstructorName(name) : "", Animation: run.String(node, "animation") ?? "idle", Color: color.Length > 0 ? color : "#BADA55"));
                    break;
                case "KERBAL":
                    var who = run.String(node, "characterName") ?? "";
                    blocks.Add(new DialogBlock(DialogBlockKind.Kerbal, Name: who, Caption: showName ? who : "", Color: color.Length > 0 ? color : "#BADA55", Gender: run.String(node, "gender") ?? ""));
                    break;
                case "BREAK":
                    blocks.Add(new DialogBlock(DialogBlockKind.Break));
                    break;
            }
        }
        var width = run.Number(box, "width", 0.8);
        return new ContractDialog(run.Contract.TitleKey, run.String(box, "title") ?? "", run.String(box, "titleColor") ?? "#FFFFFF", run.String(box, "position") ?? "LEFT", System.Math.Clamp(width, 0.05, 1.0), blocks);
    }

    /// <summary>The name an adviser is shown under: the first names the wiki page gives the advisers (Walt, Linus, Gus) and the space-centre pair.</summary>
    public static string InstructorName(string asset) => asset switch
    {
        "Instructor_Gene" => "Gene",
        "Instructor_Wernher" => "Wernher",
        "Strategy_Mortimer" => "Mortimer",
        "Strategy_PRGuy" => "Walt",
        "Strategy_ScienceGuy" => "Linus",
        "Strategy_MechanicGuy" => "Gus",
        _ => asset,
    };
}
