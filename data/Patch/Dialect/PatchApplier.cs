// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Periapsis.Data.Config;
using Periapsis.Data.Content;

namespace Periapsis.Data.Patch.Dialect;

/// <summary>
/// Plan 660 (phase 5 of plan 623): applies the supported constructs of the patch dialect (docs/40 §8) to a <see cref="ConfigDatabase"/>'s parsed files, in pass order
/// (docs/40 §10). The statements themselves stay in their files (the database still counts them); the nodes they target are edited in place, deleted, copied or
/// created. Unsupported constructs skip just the node or value that uses them and are listed in the <see cref="PatchReport"/> with file and line; nothing throws.
/// </summary>
public static class PatchApplier
{
    /// <summary>Applies every patch statement of <paramref name="files"/> (path order) with the mods of <paramref name="gameDataRoot"/> present.</summary>
    public static PatchReport Apply(IReadOnlyList<ConfigDbFile> files, string gameDataRoot)
    {
        Guard.ThrowIfNull(files);
        Guard.ThrowIfNull(gameDataRoot);
        return new Run(files, gameDataRoot).Execute();
    }

    private sealed class Entry
    {
        public Entry(ConfigNode node, ConfigDbFile file)
        {
            Node = node;
            File = file;
        }

        public ConfigNode Node { get; }
        public ConfigDbFile File { get; }
        public bool Removed { get; set; }
    }

    private sealed class Stmt
    {
        public Stmt(DialectNode node, ConfigDbFile file, int fileIndex, int order)
        {
            Node = node;
            File = file;
            FileIndex = fileIndex;
            Order = order;
        }

        public DialectNode Node { get; }
        public ConfigDbFile File { get; }
        public int FileIndex { get; }
        public int Order { get; }
    }

    private sealed class Run
    {
        private readonly IReadOnlyList<ConfigDbFile> _files;
        private readonly string _root;
        private readonly PatchReport _report = new();
        private readonly HashSet<string> _present = new(StringComparer.Ordinal);
        private readonly HashSet<string> _urls = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Entry>> _index = new(StringComparer.Ordinal);
        private readonly List<ConfigNode> _chain = new();
        private List<Stmt> _statements = new();
        private bool _modsRead;
        private ConfigDbFile _stmtFile = null!;

        public Run(IReadOnlyList<ConfigDbFile> files, string root)
        {
            _files = files;
            _root = root;
        }

        public PatchReport Execute()
        {
            var sw = Stopwatch.StartNew();
            var statements = Collect();
            _statements = statements;
            _report.Statements = statements.Count;

            var plain = statements.Where(s => s.Node.Op == DialectOp.Add).ToList();
            var patches = statements.Where(s => s.Node.Op != DialectOp.Add).ToList();
            foreach (var s in plain)
                Guarded(s, () => ApplyPlainGated(s));
            CleanPlainNeeds();

            foreach (var s in patches.OrderBy(StageGroup).ThenBy(StageMod, StringComparer.Ordinal).ThenBy(StageSub).ThenBy(s => s.FileIndex).ThenBy(s => s.Order))
                Guarded(s, () => RunTop(s));
            sw.Stop();
            if (_modsRead)
                _report.ModsPresent = _present.OrderBy(p => p, StringComparer.Ordinal).ToList();
            _report.ElapsedMs = sw.Elapsed.TotalMilliseconds;
            return _report;
        }

        // ------------------------------------------------------------ collecting

        private List<Stmt> Collect()
        {
            var list = new List<Stmt>();
            for (var i = 0; i < _files.Count; i++)
            {
                var f = _files[i];
                if (!f.Parsed)
                    continue;
                var order = 0;
                foreach (var node in f.File!.Nodes)
                {
                    var name = node.Name;
                    if (name.Length == 0)
                        continue;
                    if ("@+$-!%&|#".IndexOf(name[0]) < 0 && name.IndexOf(':') < 0)
                        continue;
                    if (!DialectParser.IsStatementName(name))
                        continue;
                    list.Add(new Stmt(DialectParser.ParseNode(node, topLevel: true), f, i, order++));
                }
            }
            return list;
        }

        /// <summary>Reads the mod names once, when the first gate needs them (a stock install with no statement never pays for it).</summary>
        private void EnsureMods()
        {
            if (_modsRead)
                return;
            _modsRead = true;
            void Add(string name)
            {
                var n = Norm(name);
                if (n.Length > 0)
                    _present.Add(n);
            }

            void AddDll(string dll)
            {
                var name = Path.GetFileNameWithoutExtension(dll);
                Add(name);
                var stripped = name;
                while (true)
                {
                    var cut = Regex.Replace(stripped, @"\.\d+$", "");
                    if (cut == stripped)
                        break;
                    stripped = cut;
                    Add(stripped);
                }
            }

            try
            {
                if (Directory.Exists(_root))
                {
                    foreach (var file in Directory.EnumerateFiles(_root, "*.dll", SearchOption.TopDirectoryOnly))
                        AddDll(file);
                    foreach (var dir in Directory.EnumerateDirectories(_root))
                    {
                        var folder = new DirectoryInfo(dir).Name;
                        Add(folder);
                        // The stock folders hold thousands of model and texture files and no plugin; do not walk them.
                        if (string.Equals(folder, "Squad", StringComparison.OrdinalIgnoreCase) || string.Equals(folder, "SquadExpansion", StringComparison.OrdinalIgnoreCase))
                            continue;
                        foreach (var dll in Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories))
                            AddDll(dll);
                    }
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            foreach (var s in _statements)
                if (s.Node.Pass == DialectPass.For)
                    foreach (var m in s.Node.PassMods)
                        Add(m);
        }

        private static string Norm(string name) => name.Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant();

        // ------------------------------------------------------------ gates and passes

        private bool Present(string term)
        {
            EnsureMods();
            var t = term.Trim();
            if (t.Contains('/', StringComparison.Ordinal))
            {
                if (Directory.Exists(Path.Combine(_root, t)))
                    return true;
                if (_urls.Count == 0)
                    foreach (var f in _files)
                        _urls.Add(Path.ChangeExtension(f.RelativePath, null) ?? f.RelativePath);
                return _urls.Contains(t);
            }
            return _present.Contains(Norm(t));
        }

        private bool NeedsOk(DialectNeeds needs)
        {
            foreach (var alt in needs.Alternatives)
            {
                var ok = true;
                foreach (var term in alt)
                {
                    if (Present(term.Name) == term.Negated)
                    {
                        ok = false;
                        break;
                    }
                }
                if (ok)
                    return true;
            }
            return needs.Alternatives.Count == 0;
        }

        private static int StageGroup(Stmt s) => s.Node.Pass switch
        {
            DialectPass.First => 0,
            DialectPass.Default => 1,
            DialectPass.Before or DialectPass.For or DialectPass.After => 2,
            DialectPass.Last => 3,
            _ => 4,
        };

        private static string StageMod(Stmt s) => s.Node.Pass is DialectPass.Before or DialectPass.For or DialectPass.After or DialectPass.Last
            ? (s.Node.PassMods.Count > 0 ? Norm(s.Node.PassMods[0]) : "")
            : "";

        private static int StageSub(Stmt s) => s.Node.Pass switch
        {
            DialectPass.Before => 0,
            DialectPass.For => 1,
            _ => 2,
        };

        private bool PassOpen(DialectNode n) =>
            n.Pass is not (DialectPass.Before or DialectPass.After or DialectPass.Last) || n.PassMods.Count == 0 || Present(n.PassMods[0]);

        // ------------------------------------------------------------ reporting

        private void Guarded(Stmt s, Action action)
        {
            _stmtFile = s.File;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _report.Skips.Add(new PatchSkip(s.File.RelativePath, s.Node.Line, "Error:" + ex.GetType().Name, s.Node.Header + " " + ex.Message, unexplained: true));
                _report.StatementsSkipped++;
            }
        }

        private void ReportIssues(DialectItem item)
        {
            _report.ItemsSkipped++;
            foreach (var issue in item.Issues)
                _report.Skips.Add(new PatchSkip(_stmtFile.RelativePath, issue.Line, "Unsupported:" + issue.Construct, issue.Text, unexplained: false));
        }

        private void NotApplied(DialectItem item, string what, string text)
        {
            _report.ItemsSkipped++;
            _report.Skips.Add(new PatchSkip(_stmtFile.RelativePath, item.Line, "NotApplied:" + what, text, unexplained: false));
        }

        // ------------------------------------------------------------ the node index

        private List<Entry> Entries(string type)
        {
            if (_index.TryGetValue(type, out var list))
                return list;
            list = new List<Entry>();
            foreach (var f in _files)
            {
                if (!f.Parsed)
                    continue;
                foreach (var node in f.File!.Nodes)
                    if (string.Equals(node.Name.Trim(), type, StringComparison.Ordinal))
                        list.Add(new Entry(node, f));
            }
            _index[type] = list;
            return list;
        }

        private static string? NameOf(ConfigNode node)
        {
            foreach (var child in node.Children)
                if (child is ConfigPair p && p.Key == "name")
                    return p.Value;
            return null;
        }

        private static bool NameMatches(DialectNamePattern? pattern, ConfigNode node)
        {
            if (pattern is null)
                return true;
            var name = NameOf(node);
            if (name is null)
                return false;
            return NameMatchesText(pattern.Alternatives, name);
        }

        private static bool NameMatchesText(IReadOnlyList<string> alternatives, string name)
        {
            foreach (var alt in alternatives)
                if (Wildcard(alt, name))
                    return true;
            return false;
        }

        private static bool Wildcard(string pattern, string text)
        {
            if (pattern.IndexOfAny(new[] { '*', '?' }) < 0)
                return string.Equals(pattern, text, StringComparison.Ordinal);
            int p = 0, t = 0, star = -1, mark = 0;
            while (t < text.Length)
            {
                if (p < pattern.Length && (pattern[p] == '?' || pattern[p] == text[t]) && pattern[p] != '*')
                {
                    p++;
                    t++;
                }
                else if (p < pattern.Length && pattern[p] == '*')
                {
                    star = p++;
                    mark = t;
                }
                else if (star >= 0)
                {
                    p = star + 1;
                    t = ++mark;
                }
                else
                {
                    return false;
                }
            }
            while (p < pattern.Length && pattern[p] == '*')
                p++;
            return p == pattern.Length;
        }

        private static bool HasMatches(ConfigNode node, DialectHas has)
        {
            foreach (var alt in has.Alternatives)
            {
                var all = true;
                foreach (var clause in alt)
                {
                    if (!Clause(node, clause))
                    {
                        all = false;
                        break;
                    }
                }
                if (all)
                    return true;
            }
            return has.Alternatives.Count == 0;
        }

        private static bool Clause(ConfigNode node, DialectHasClause c)
        {
            switch (c.Kind)
            {
                case DialectHasKind.Node:
                case DialectHasKind.NoNode:
                {
                    var found = false;
                    foreach (var child in node.Nodes)
                    {
                        if (!string.Equals(child.Name.Trim(), c.Name, StringComparison.Ordinal))
                            continue;
                        if (c.Bracket is not null)
                        {
                            var n = NameOf(child);
                            if (n is null || !NameMatchesText(c.Bracket.Split(',', '|').Select(a => a.Trim()).ToList(), n))
                                continue;
                        }
                        if (c.Nested is not null && !HasMatches(child, c.Nested))
                            continue;
                        found = true;
                        break;
                    }
                    return c.Kind == DialectHasKind.Node ? found : !found;
                }
                default:
                {
                    var found = false;
                    foreach (var pair in node.Pairs)
                    {
                        if (!string.Equals(pair.Key, c.Name, StringComparison.Ordinal))
                            continue;
                        if (c.Compare == DialectHasCompare.Exists || (c.Bracket is not null && Wildcard(c.Bracket.Trim(), pair.Value)))
                        {
                            found = true;
                            break;
                        }
                    }
                    return c.Kind == DialectHasKind.Value ? found : !found;
                }
            }
        }

        private static List<T> Pick<T>(List<T> matches, DialectSelector sel, bool allByDefault)
        {
            if (matches.Count == 0 || sel.IndexAll)
                return matches;
            if (sel.Index is int n)
            {
                var i = n < 0 ? matches.Count + n : n;
                i = Math.Clamp(i, 0, matches.Count - 1);
                return new List<T> { matches[i] };
            }
            return allByDefault ? matches : new List<T> { matches[0] };
        }

        // ------------------------------------------------------------ top-level statements

        private void ApplyPlainGated(Stmt s)
        {
            // A plain top-level node with a directive (PART:NEEDS[X] { ... }): the node when its gate is open, nothing when closed.
            var n = s.Node;
            var elements = s.File.File!.Elements;
            var position = elements.FindIndex(e => e is ConfigNode c && c.Line == n.Line && c.Name.Trim() == n.Header);
            if (position < 0)
                return;
            if (n.Issues.Count > 0)
            {
                _stmtFile = s.File;
                ReportIssues(n);
                _report.StatementsSkipped++;
                return;
            }
            if ((n.Needs is not null && !NeedsOk(n.Needs)) || !PassOpen(n))
            {
                elements.RemoveAt(position);
                _report.GateClosed++;
                return;
            }
            var node = Create(n.Target.Type, n, s.File.RelativePath, withName: false);
            node.Line = n.Line;
            elements[position] = node;
            _report.Executed++;
            Bump("Plain");
        }

        private void RunTop(Stmt s)
        {
            var n = s.Node;
            if ((n.Needs is not null && !NeedsOk(n.Needs)) || !PassOpen(n))
            {
                _report.GateClosed++;
                return;
            }
            if (n.Issues.Count > 0)
            {
                ReportIssues(n);
                _report.ItemsSkipped--;
                _report.StatementsSkipped++;
                return;
            }
            var sel = n.Target;
            var type = sel.Type;
            var matches = Entries(type)
                .Where(e => !e.Removed && NameMatches(sel.Name, e.Node) && (sel.Has is null || HasMatches(e.Node, sel.Has)))
                .ToList();
            var targets = Pick(matches, sel, allByDefault: true);
            _report.Executed++;
            Bump(PassName(n));
            switch (n.Op)
            {
                case DialectOp.Edit:
                    foreach (var e in targets)
                        ApplyBody(e.Node, n.Children);
                    break;
                case DialectOp.DeleteBang:
                case DialectOp.DeleteMinus:
                    foreach (var e in targets)
                    {
                        e.Removed = true;
                        e.File.File!.Elements.Remove(e.Node);
                    }
                    break;
                case DialectOp.CopyPlus:
                case DialectOp.CopyDollar:
                    foreach (var e in targets)
                    {
                        var copy = CloneDeep(e.Node, e.File.RelativePath);
                        ApplyBody(copy, n.Children);
                        var elements = e.File.File!.Elements;
                        elements.Insert(elements.IndexOf(e.Node) + 1, copy);
                        var list = Entries(type);
                        list.Insert(list.IndexOf(e) + 1, new Entry(copy, e.File));
                    }
                    break;
                case DialectOp.EditOrCreate:
                    if (targets.Count > 0)
                    {
                        foreach (var e in targets)
                            ApplyBody(e.Node, n.Children);
                    }
                    else
                    {
                        CreateTop(s, type);
                    }
                    break;
                case DialectOp.CreateIfAbsent:
                    if (targets.Count == 0)
                        CreateTop(s, type);
                    break;
            }
            _report.NodesChanged += n.Op is DialectOp.CreateIfAbsent ? (targets.Count == 0 ? 1 : 0) : Math.Max(targets.Count, n.Op == DialectOp.EditOrCreate ? 1 : 0);
            if (targets.Count == 0 && n.Op is not (DialectOp.EditOrCreate or DialectOp.CreateIfAbsent))
            {
                _report.ZeroMatch++;
                if (_report.ZeroMatchList.Count < 500)
                    _report.ZeroMatchList.Add($"{s.File.RelativePath}:{n.Line} {n.Header}");
            }
        }

        private void CreateTop(Stmt s, string type)
        {
            var node = Create(type, s.Node, s.File.RelativePath, withName: true);
            s.File.File!.Elements.Add(node);
            Entries(type).Add(new Entry(node, s.File));
        }

        private static string PassName(DialectNode n) => n.Pass switch
        {
            DialectPass.First => "FIRST",
            DialectPass.Before => "BEFORE",
            DialectPass.For => "FOR",
            DialectPass.After => "AFTER",
            DialectPass.Last => "LAST",
            DialectPass.Final => "FINAL",
            _ => "Default",
        };

        private void Bump(string pass) => _report.ByPass[pass] = _report.ByPass.GetValueOrDefault(pass) + 1;

        // ------------------------------------------------------------ bodies

        private ConfigNode Create(string type, DialectNode statement, string source, bool withName)
        {
            var node = new ConfigNode(type) { Line = statement.Line, SourceFile = source };
            var sel = statement.Target;
            if (withName && sel.Name is { HasWildcard: false, Negated: false } nm && nm.Alternatives.Count == 1)
                node.Add(new ConfigPair("name", nm.Alternatives[0]));
            ApplyBody(node, statement.Children);
            return node;
        }

        private void ApplyBody(ConfigNode target, IReadOnlyList<DialectItem> items)
        {
            // The chain of nodes from the top-level node down to 'target': what '..' in a variable reference walks up.
            _chain.Add(target);
            try
            {
                foreach (var item in items)
                {
                    if (item.Needs is not null && !NeedsOk(item.Needs))
                        continue;
                    if (item.Issues.Count > 0)
                    {
                        ReportIssues(item);
                        continue;
                    }
                    if (item is DialectValue v)
                        ApplyValue(target, v);
                    else if (item is DialectNode c)
                        ApplyChild(target, c);
                }
            }
            finally
            {
                _chain.RemoveAt(_chain.Count - 1);
            }
        }

        // ------------------------------------------------------------ variable references (#$path$)

        private string? ResolveReferences(DialectValue v)
        {
            var text = v.Value;
            foreach (var reference in v.References)
            {
                var resolved = Resolve(reference.Path);
                if (resolved is null)
                    return null;
                text = text.Replace("#$" + reference.Raw + "$", resolved, StringComparison.Ordinal);
            }
            return text;
        }

        /// <summary>The value a <c>#$a/b/key$</c> path names, read from the tree as it is now; null when a step does not exist (docs/40 §4).</summary>
        private string? Resolve(IReadOnlyList<string> steps)
        {
            var path = new List<ConfigNode>(_chain);
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i].Trim();
                var last = i == steps.Count - 1;
                if (step == "..")
                {
                    if (path.Count < 2)
                        return null;
                    path.RemoveAt(path.Count - 1);
                    continue;
                }
                if (path.Count == 0)
                    return null;
                if (last)
                {
                    var comma = step.IndexOf(',');
                    var key = comma < 0 ? step : step[..comma].Trim();
                    var nth = 0;
                    if (comma >= 0 && !int.TryParse(step[(comma + 1)..].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out nth))
                        return null;
                    var values = path[^1].Pairs.Where(p => p.Key == key).Select(p => p.Value).ToList();
                    if (values.Count == 0)
                        return null;
                    if (nth < 0)
                        nth += values.Count;
                    return nth >= 0 && nth < values.Count ? values[nth] : null;
                }
                var absolute = i == 0 && step.StartsWith('@');
                var (type, names, index) = SplitStep(absolute ? step[1..] : step);
                if (type is null)
                    return null;
                if (absolute)
                {
                    var hits = Entries(type).Where(e => !e.Removed && Match(names, e.Node)).ToList();
                    if (hits.Count == 0)
                        return null;
                    path = new List<ConfigNode> { hits[Math.Clamp(index, 0, hits.Count - 1)].Node };
                    continue;
                }
                var children = path[^1].Nodes.Where(n => string.Equals(n.Name.Trim(), type, StringComparison.Ordinal) && Match(names, n)).ToList();
                if (children.Count == 0)
                    return null;
                path.Add(children[Math.Clamp(index < 0 ? children.Count + index : index, 0, children.Count - 1)]);
            }
            return null;
        }

        private static bool Match(IReadOnlyList<string>? names, ConfigNode node) => names is null || (NameOf(node) is { } n && NameMatchesText(names, n));

        private static (string? Type, IReadOnlyList<string>? Names, int Index) SplitStep(string step)
        {
            var i = 0;
            while (i < step.Length && step[i] != '[' && step[i] != ',')
                i++;
            var type = step[..i].Trim();
            if (type.Length == 0)
                return (null, null, 0);
            IReadOnlyList<string>? names = null;
            if (i < step.Length && step[i] == '[')
            {
                var close = step.IndexOf(']', i);
                if (close < 0)
                    return (null, null, 0);
                names = step[(i + 1)..close].Split('|').Select(a => a.Trim()).ToList();
                i = close + 1;
            }
            var index = 0;
            if (i < step.Length && step[i] == ',' && !int.TryParse(step[(i + 1)..].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out index))
                return (null, null, 0);
            return (type, names, index);
        }

        private void ApplyChild(ConfigNode target, DialectNode c)
        {
            var sel = c.Target;
            var matches = new List<ConfigNode>();
            if (c.Op != DialectOp.Add)
            {
                foreach (var child in target.Nodes)
                    if (string.Equals(child.Name.Trim(), sel.Type, StringComparison.Ordinal) && NameMatches(sel.Name, child) && (sel.Has is null || HasMatches(child, sel.Has)))
                        matches.Add(child);
                matches = Pick(matches, sel, allByDefault: false);
            }
            switch (c.Op)
            {
                case DialectOp.Add:
                    target.Add(Create(sel.Type, c, target.SourceFile ?? "", withName: false));
                    break;
                case DialectOp.Edit:
                    foreach (var m in matches)
                        ApplyBody(m, c.Children);
                    break;
                case DialectOp.DeleteBang:
                case DialectOp.DeleteMinus:
                    foreach (var m in matches)
                        target.Children.Remove(m);
                    break;
                case DialectOp.CopyPlus:
                case DialectOp.CopyDollar:
                    foreach (var m in matches.Take(1))
                    {
                        var copy = CloneDeep(m, target.SourceFile ?? "");
                        ApplyBody(copy, c.Children);
                        target.Add(copy);
                    }
                    break;
                case DialectOp.EditOrCreate:
                    if (matches.Count > 0)
                    {
                        foreach (var m in matches)
                            ApplyBody(m, c.Children);
                    }
                    else
                    {
                        target.Add(Create(sel.Type, c, target.SourceFile ?? "", withName: true));
                    }
                    break;
                case DialectOp.CreateIfAbsent:
                    if (matches.Count == 0)
                        target.Add(Create(sel.Type, c, target.SourceFile ?? "", withName: true));
                    break;
            }
        }

        private void ApplyValue(ConfigNode t, DialectValue v)
        {
            var op = v.Op;
            if (op is DialectOp.CopyPlus or DialectOp.CopyDollar)
            {
                NotApplied(v, "ValueCopy", v.RawKey + " = " + v.Value);
                return;
            }
            var value = v.Value;
            if (v.References.Count > 0 && op is not (DialectOp.DeleteBang or DialectOp.DeleteMinus))
            {
                var resolved = ResolveReferences(v);
                if (resolved is null)
                {
                    NotApplied(v, "ReferenceUnresolved", v.RawKey + " = " + v.Value);
                    return;
                }
                value = resolved;
            }
            if (op == DialectOp.Add)
            {
                if (v.Assign == DialectAssign.Set)
                {
                    t.Add(new ConfigPair(v.Name, value) { Line = v.Line });
                    return;
                }
                op = DialectOp.Edit;
            }

            var positions = new List<int>();
            for (var i = 0; i < t.Children.Count; i++)
                if (t.Children[i] is ConfigPair p && Wildcard(v.Name, p.Key))
                    positions.Add(i);

            if (op == DialectOp.CreateIfAbsent)
            {
                if (positions.Count == 0)
                    t.Add(new ConfigPair(v.Name, value) { Line = v.Line });
                return;
            }
            if (op == DialectOp.EditOrCreate && positions.Count == 0)
            {
                t.Add(new ConfigPair(v.Name, value) { Line = v.Line });
                return;
            }
            if (positions.Count == 0)
                return;

            var picked = new List<int>();
            if (v.IndexAll)
            {
                picked = positions;
            }
            else if (v.Index is int n)
            {
                var i = n < 0 ? positions.Count + n : n;
                picked.Add(positions[Math.Clamp(i, 0, positions.Count - 1)]);
            }
            else
            {
                picked = op is DialectOp.DeleteBang or DialectOp.DeleteMinus ? positions : new List<int> { positions[0] };
            }

            if (op is DialectOp.DeleteBang or DialectOp.DeleteMinus)
            {
                foreach (var i in picked.OrderByDescending(i => i))
                    t.Children.RemoveAt(i);
                return;
            }
            foreach (var i in picked)
            {
                var pair = (ConfigPair)t.Children[i];
                var next = Compute(pair.Value, v, value, out var why);
                if (next is null)
                {
                    NotApplied(v, why!, v.RawKey + " = " + v.Value + " (on '" + pair.Value + "')");
                    continue;
                }
                t.Children[i] = new ConfigPair(pair.Key, next) { Line = pair.Line };
            }
        }

        private static string? Compute(string old, DialectValue v, string value, out string? why)
        {
            why = null;
            if (v.ArrayIndex is null)
                return Scalar(old, v, value, out why);

            var spec = v.ArrayIndex;
            var comma = spec.IndexOf(',');
            var sep = ",";
            var number = spec;
            if (comma >= 0)
            {
                number = spec[..comma];
                sep = spec[(comma + 1)..];
                if (sep.Length == 0)
                    sep = ",";
            }
            if (!int.TryParse(number.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var k))
            {
                why = "ArrayIndexNotNumber";
                return null;
            }
            var pieces = old.Split(sep);
            if (k < 0)
                k += pieces.Length;
            if (k < 0 || k >= pieces.Length)
            {
                why = "ArrayIndexOutOfRange";
                return null;
            }
            var piece = pieces[k];
            var core = piece.Trim();
            var lead = piece[..(piece.Length - piece.TrimStart().Length)];
            var trail = piece[(piece.TrimEnd().Length)..];
            var replaced = Scalar(core, v, value, out why);
            if (replaced is null)
                return null;
            pieces[k] = lead + replaced + trail;
            return string.Join(sep, pieces);
        }

        private static string? Scalar(string old, DialectValue v, string value, out string? why)
        {
            why = null;
            switch (v.Assign)
            {
                case DialectAssign.Set:
                    return value;
                case DialectAssign.RegexReplace:
                    try
                    {
                        return Regex.Replace(old, v.RegexPattern ?? "", v.RegexReplacement ?? "");
                    }
                    catch (ArgumentException)
                    {
                        why = "BadRegex";
                        return null;
                    }
                case DialectAssign.Power:
                    why = "Power";
                    return null;
            }
            if (!double.TryParse(old.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ||
                !double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var b))
            {
                why = "NonNumericArithmetic";
                return null;
            }
            double r;
            switch (v.Assign)
            {
                case DialectAssign.Multiply: r = a * b; break;
                case DialectAssign.Divide: r = b == 0 ? double.NaN : a / b; break;
                case DialectAssign.Add: r = a + b; break;
                default: r = a - b; break;
            }
            if (double.IsNaN(r) || double.IsInfinity(r))
            {
                why = "ArithmeticResultNotFinite";
                return null;
            }
            return r.ToString(CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------ :NEEDS inside plain (non-patch) nodes

        private void CleanPlainNeeds()
        {
            foreach (var f in _files)
            {
                if (!f.Parsed || IsStockPath(f.RelativePath))
                    continue;
                foreach (var node in f.File!.Nodes)
                    CleanNode(node);
            }
        }

        private static bool IsStockPath(string relative)
        {
            var slash = relative.IndexOf('/');
            var first = slash < 0 ? relative : relative[..slash];
            return string.Equals(first, "Squad", StringComparison.OrdinalIgnoreCase) || string.Equals(first, "SquadExpansion", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasNeedsText(string text) => text.Contains(":NEEDS", StringComparison.OrdinalIgnoreCase);

        private void CleanNode(ConfigNode node)
        {
            for (var i = 0; i < node.Children.Count; i++)
            {
                var child = node.Children[i];
                if (child is ConfigPair pair)
                {
                    if (!HasNeedsText(pair.Key))
                        continue;
                    var needs = DialectParser.ParseValue(pair).Needs;
                    if (needs is null)
                        continue;
                    if (NeedsOk(needs))
                    {
                        node.Children[i] = new ConfigPair(Before(pair.Key), pair.Value) { Line = pair.Line };
                        _report.PlainNeedsKept++;
                    }
                    else
                    {
                        node.Children.RemoveAt(i--);
                        _report.PlainNeedsDropped++;
                    }
                }
                else if (child is ConfigNode sub)
                {
                    if (HasNeedsText(sub.Name))
                    {
                        var needs = DialectParser.ParseNode(new ConfigNode(sub.Name)).Needs;
                        if (needs is not null)
                        {
                            if (!NeedsOk(needs))
                            {
                                node.Children.RemoveAt(i--);
                                _report.PlainNeedsDropped++;
                                continue;
                            }
                            var renamed = new ConfigNode(Before(sub.Name), sub.Children) { Line = sub.Line, SourceFile = sub.SourceFile };
                            node.Children[i] = renamed;
                            sub = renamed;
                            _report.PlainNeedsKept++;
                        }
                    }
                    CleanNode(sub);
                }
            }
        }

        private static string Before(string text)
        {
            var colon = text.IndexOf(':');
            return (colon < 0 ? text : text[..colon]).Trim();
        }

        private static ConfigNode CloneDeep(ConfigNode node, string source)
        {
            var copy = new ConfigNode(node.Name) { Line = node.Line, SourceFile = source };
            foreach (var child in node.Children)
            {
                if (child is ConfigPair p)
                    copy.Add(new ConfigPair(p.Key, p.Value) { Line = p.Line });
                else if (child is ConfigNode n)
                    copy.Add(CloneDeep(n, source));
            }
            return copy;
        }
    }
}
