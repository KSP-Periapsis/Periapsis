// Instrument only (plan 1394). Census of the Contract Configurator packs of a modded install copy: parse, node kinds, parameter / requirement / behaviour / data
// types, expression features, and how many contracts each feature blocks.
//   dotnet run --project docs/analysis-tools/installprobes -- <install-root> contract-census [<out-tsv>]
// The optional TSV gets one row per contract: pack, name, group, then its feature ids (the input for ranking by hand or by the "tiers" table below).
using System.Text;
using System.Text.RegularExpressions;
using Periapsis.Data.Config;
using Periapsis.Data.Content;

static class ContractCensus
{
    static readonly string[] ContractKinds = { "PARAMETER", "REQUIREMENT", "BEHAVIOUR", "DATA", "ITERATOR" };
    static readonly Regex Method = new(@"\.([A-Za-z_]\w*)\(", RegexOptions.Compiled);
    static readonly Regex Free = new(@"(?<![\w.@])([A-Z]\w*)\(", RegexOptions.Compiled);
    static readonly Regex Ref = new(@"@(\.\./|/)?(?:([A-Za-z_][\w]*):)?([A-Za-z_]\w*)", RegexOptions.Compiled);
    static readonly HashSet<string> Prose = new(StringComparer.Ordinal)
    {
        "title", "description", "genericTitle", "genericDescription", "synopsis", "completedMessage", "failedMessage", "notes", "tip", "message", "hint", "text",
        "preDescription", "failureMessage", "completionMessage", "agent", "displayName", "tooltip", "name",
    };

    static string PackOf(string rel)
    {
        var s = rel.Split('/');
        if (s.Length > 2 && s[0] == "ContractPacks") return s[1] == "Spacetux" && s.Length > 3 ? s[1] + "/" + s[2] : s[1];
        if (s.Length >= 2 && s[0] == "ContractPacks") return s[1].Replace(".cfg", "");
        return s[0];
    }

    static bool IsPackFile(string rel) => rel.StartsWith("ContractPacks/", StringComparison.Ordinal) || rel.StartsWith("ContractConfigurator/", StringComparison.Ordinal);

    sealed class Contract
    {
        public string Pack = "", Name = "", Group = "", File = "";
        public HashSet<string> Features = new(StringComparer.Ordinal);
        public Dictionary<string, int> Counts = new(StringComparer.Ordinal);
        public int Nodes;
    }

    static void Walk(ConfigNode node, Contract c, string path)
    {
        foreach (var p in node.Pairs)
            Value(p.Key, p.Value, c, node.Name);
        foreach (var n in node.Nodes)
        {
            c.Nodes++;
            var type = n.GetValues("type").FirstOrDefault()?.Trim() ?? "";
            switch (n.Name)
            {
                case "PARAMETER": Add(c, "PARAM:" + type); break;
                case "REQUIREMENT": Add(c, "REQ:" + type); break;
                case "BEHAVIOUR": Add(c, "BEH:" + type); break;
                case "DATA": Add(c, "DATA:" + (type == "" ? "(untyped)" : type)); break;
                case "ITERATOR": Add(c, "ITER:" + type); break;
                default: Add(c, "NODE:" + n.Name + " in " + node.Name); break;
            }
            // keys per kind
            if (ContractKinds.Contains(n.Name))
                foreach (var k in n.Pairs.Select(p => p.Key).Distinct())
                    if (k != "type" && n.Name != "DATA") Add(c, $"KEY:{n.Name}:{type}.{k}");
            Walk(n, c, path + "/" + n.Name);
        }
    }

    static void Add(Contract c, string f) { c.Features.Add(f); c.Counts[f] = c.Counts.GetValueOrDefault(f) + 1; }

    static void Value(string key, string v, Contract c, string owner)
    {
        if (v.Length == 0) return;
        if (owner == "CONTRACT_TYPE" || owner == "CONTRACT_GROUP") Add(c, "TOPKEY:" + key);
        bool prose = Prose.Contains(key);
        foreach (Match m in Method.Matches(v))
            if (!prose || v.Contains('@')) Add(c, "METH:" + m.Groups[1].Value);
        if (!prose)
            foreach (Match m in Free.Matches(v)) Add(c, "FN:" + m.Groups[1].Value);
        if (v.Contains("=>")) Add(c, "OP:lambda");
        if (!prose)
        {
            if (Regex.IsMatch(v, @"\?[^?]*:")) Add(c, "OP:ternary");
            if (v.Contains("&&")) Add(c, "OP:&&");
            if (v.Contains("||")) Add(c, "OP:||");
            if (Regex.IsMatch(v, @"[<>]=?|==|!=")) Add(c, "OP:compare");
            if (Regex.IsMatch(v, @"^\s*\[.*\]\s*$")) Add(c, "OP:list-literal");
            if (Regex.IsMatch(v, @"\d\s*[*/%]\s*[\d@(A-Z]")) Add(c, "OP:mul/div/mod");
        }
        foreach (Match m in Ref.Matches(v))
        {
            var g = m.Groups[1].Value;
            Add(c, g == "/" ? "REF:@/x" : g == "../" ? "REF:@../x" : m.Groups[2].Success ? "REF:@Group:x" : "REF:@x");
        }
    }

    public static void Run(string root, string? tsv)
    {
        var gd = Path.Combine(root, "GameData");
        var db = ConfigDatabase.Build(gd);
        void P(string s = "") => Console.WriteLine(s);

        var files = db.Files.Where(f => IsPackFile(f.RelativePath)).ToList();
        P("== cfg parse (patched database; ContractPacks and ContractConfigurator)");
        foreach (var g in files.GroupBy(f => PackOf(f.RelativePath)).OrderBy(g => g.Key))
            P($"{g.Key}: {g.Count()} cfg, {g.Count(f => f.Parsed)} parsed, {g.Count(f => !f.Parsed)} failed");
        P($"TOTAL {files.Count} cfg, {files.Count(f => f.Parsed)} parsed");
        foreach (var f in files.Where(f => !f.Parsed)) P("  FAIL " + f.RelativePath + ": " + f.Error);
        P($"patch skips in these folders: {db.PatchReport.Skips.Count(s => IsPackFile(s.File))}; patch statements touching them: {db.PatchReport.Skips.Count}");

        P("== top-level node names in these folders (after patching)");
        foreach (var g in files.Where(f => f.Parsed).SelectMany(f => f.File!.Nodes).GroupBy(n => n.Name).OrderByDescending(g => g.Count()))
            P($"  {g.Key}: {g.Count()}");

        var groups = new Dictionary<string, Contract>(StringComparer.Ordinal);
        var contracts = new List<Contract>();
        foreach (var f in files.Where(f => f.Parsed))
            foreach (var n in f.File!.Nodes)
            {
                var nm = n.Name.Trim();
                if (nm != "CONTRACT_TYPE" && nm != "CONTRACT_GROUP") continue;
                var c = new Contract { Pack = PackOf(f.RelativePath), File = f.RelativePath, Name = n.GetValues("name").FirstOrDefault()?.Trim() ?? "(unnamed)", Group = n.GetValues("group").FirstOrDefault()?.Trim() ?? "" };
                Walk(n, c, nm);
                if (nm == "CONTRACT_GROUP") groups[c.Name] = c; else contracts.Add(c);
            }
        // a contract inherits the features of its group chain (a group's data, requirements and behaviours apply to every member)
        foreach (var c in contracts)
        {
            var seen = new HashSet<string>();
            var gname = c.Group;
            while (gname != "" && groups.TryGetValue(gname, out var g) && seen.Add(gname))
            {
                foreach (var f in g.Features.Where(f => !f.StartsWith("TOPKEY:", StringComparison.Ordinal))) c.Features.Add(f);
                gname = g.Group;
            }
        }
        P($"== contract types: {contracts.Count}, groups: {groups.Count}; distinct names {contracts.Select(c => c.Name).Distinct().Count()}");
        foreach (var g in contracts.GroupBy(c => c.Pack).OrderBy(g => g.Key)) P($"  {g.Key}: {g.Count()} types");
        foreach (var d in contracts.GroupBy(c => c.Name).Where(g => g.Count() > 1)) P("  duplicate name " + d.Key + " in " + string.Join(", ", d.Select(c => c.File)));
        P($"  CONTRACT_TYPE without a group: {contracts.Count(c => c.Group == "")}; with a group that is not defined: {contracts.Count(c => c.Group != "" && !groups.ContainsKey(c.Group))}");
        P($"  nodes per contract: min {contracts.Min(c => c.Nodes)}, median {contracts.OrderBy(c => c.Nodes).ElementAt(contracts.Count / 2).Nodes}, max {contracts.Max(c => c.Nodes)}");

        void Table(string title, string prefix, bool packs)
        {
            P($"== {title}");
            var rows = contracts.SelectMany(c => c.Features.Where(f => f.StartsWith(prefix, StringComparison.Ordinal)).Select(f => (f, c))).GroupBy(t => t.f)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal);
            foreach (var g in rows)
            {
                var nodes = g.Sum(t => t.c.Counts.GetValueOrDefault(g.Key));
                P($"  {g.Key[prefix.Length..],-44} contracts {g.Count(),4}  uses {nodes,5}  " + (packs ? string.Join(", ", g.GroupBy(t => t.c.Pack).Select(p => p.Key + " " + p.Count())) : ""));
            }
        }
        Table("PARAMETER types", "PARAM:", true);
        Table("REQUIREMENT types", "REQ:", true);
        Table("BEHAVIOUR types", "BEH:", true);
        Table("DATA types", "DATA:", true);
        Table("ITERATOR types", "ITER:", true);
        Table("other node kinds", "NODE:", true);
        Table("top-level keys of CONTRACT_TYPE / CONTRACT_GROUP", "TOPKEY:", false);
        Table("free functions", "FN:", false);
        Table("methods", "METH:", false);
        Table("operators and reference forms", "OP:", false);
        Table("reference forms", "REF:", false);

        P("== keys per parameter/requirement/behaviour type (contracts using the key)");
        foreach (var g in contracts.SelectMany(c => c.Features.Where(f => f.StartsWith("KEY:", StringComparison.Ordinal)).Select(f => (f, c))).GroupBy(t => t.f).OrderBy(g => g.Key, StringComparer.Ordinal))
            P($"  {g.Key[4..],-60} {g.Count()}");

        if (tsv != null)
        {
            var sb = new StringBuilder();
            foreach (var c in contracts.OrderBy(c => c.Pack).ThenBy(c => c.Name))
                sb.AppendLine(string.Join('\t', new[] { c.Pack, c.Name, c.Group }.Concat(c.Features.Where(f => !f.StartsWith("KEY:", StringComparison.Ordinal) && !f.StartsWith("TOPKEY:", StringComparison.Ordinal)).OrderBy(f => f, StringComparer.Ordinal))));
            File.WriteAllText(tsv, sb.ToString());
            P("wrote " + tsv);
        }
    }
}
