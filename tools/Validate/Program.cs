// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.Json;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Texture;
// MuMeshExtractor / MeshObjExport

namespace Periapsis.Validate;

/// <summary>
/// Validation harness CLI aligned with docs/13 (ci-minimal and text formats).
/// Always takes --root; never hardcodes an install path.
/// </summary>
public static class Program
{
    private const int ExitOk = 0;
    private const int ExitFail = 1;
    private const int ExitUsage = 2;
    private const int ExitInternal = 3;

    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine(ex.Message);
            PrintUsage();
            return ExitUsage;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"internal error: {ex.Message}");
            return ExitInternal;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0 || args.Contains("-h") || args.Contains("--help"))
        {
            PrintUsage();
            return args.Length == 0 ? ExitUsage : ExitOk;
        }

        string? root = null;
        var profile = "ci-minimal";
        var formats = new List<string>();
        string? mode = null;
        var json = false;
        var strict = false;
        var allowResidual = false;
        int? maxErrors = null;
        string? muPath = null;
        string? outDir = null;

        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            switch (a)
            {
                case "--root":
                    root = RequireValue(args, ref i, a);
                    break;
                case "--profile":
                    profile = RequireValue(args, ref i, a);
                    break;
                case "--format":
                    formats.AddRange(RequireValue(args, ref i, a)
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    break;
                case "--mode":
                    // Alias used by instructions.md for focused modules (e.g. tex-ref, mu).
                    mode = RequireValue(args, ref i, a);
                    break;
                case "--mu":
                    muPath = RequireValue(args, ref i, a);
                    break;
                case "--out":
                    outDir = RequireValue(args, ref i, a);
                    break;
                case "--json":
                    json = true;
                    break;
                case "--strict":
                    strict = true;
                    break;
                case "--allow-residual":
                    // Exit 0 when mu failures ⊆ allowlists/mu-residual.txt (docs/02 §8.9).
                    allowResidual = true;
                    break;
                case "--max-errors":
                    if (!int.TryParse(RequireValue(args, ref i, a), out var n) || n < 0)
                    {
                        Console.Error.WriteLine("--max-errors must be a non-negative integer.");
                        return ExitUsage;
                    }
                    maxErrors = n;
                    break;
                default:
                    Console.Error.WriteLine($"Unknown argument: {a}");
                    PrintUsage();
                    return ExitUsage;
            }
        }

        // Single-file OBJ export does not require --root.
        if (string.Equals(mode, "mu-obj", StringComparison.OrdinalIgnoreCase))
            return RunMuObjExport(muPath, outDir);

        if (string.IsNullOrWhiteSpace(root))
        {
            Console.Error.WriteLine("Missing required --root <path>.");
            PrintUsage();
            return ExitUsage;
        }

        root = Path.GetFullPath(root);
        if (!Directory.Exists(root))
        {
            Console.Error.WriteLine($"--root path does not exist or is not a directory: {root}");
            return ExitUsage;
        }

        // Resolve whether root is install root or GameData itself.
        var installRoot = root;
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData))
        {
            // Allow --root pointing directly at GameData.
            if (string.Equals(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                    "GameData", StringComparison.OrdinalIgnoreCase))
            {
                gameData = root;
                installRoot = Directory.GetParent(root)?.FullName ?? root;
            }
            else
            {
                Console.Error.WriteLine(
                    $"Neither GameData nor a GameData-named directory found under --root: {root}");
                return ExitUsage;
            }
        }

        if (!string.IsNullOrWhiteSpace(mode))
        {
            var m = mode.Trim().ToLowerInvariant();
            if (m is "tex-ref" or "texref" or "texture-ref")
                formats = new List<string> { "tex-ref" };
            else if (m is "mu" or "model")
                formats = new List<string> { "mu" };
            else if (m is "mu-mesh" or "mumesh")
                formats = new List<string> { "mu-mesh" };
            else if (m is "parts" or "part")
                formats = new List<string> { "parts" };
            else if (m is "cfg" or "craft" or "sfs" or "loadmeta" or "write-rt" or "all")
            {
                if (m == "all")
                    formats = new List<string>(); // fall through to profile/all below
                else
                    formats = new List<string> { m };
            }
            else
            {
                Console.Error.WriteLine($"Unknown --mode: {mode}");
                PrintUsage();
                return ExitUsage;
            }
        }

        var enabled = ResolveFormats(profile, formats);
        if (enabled.Count == 0)
        {
            Console.Error.WriteLine("No formats selected.");
            return ExitUsage;
        }

        var reports = new List<FormatReport>();
        TextureRefReport? texRefDetail = null;
        MuModuleReport? muDetail = null;
        MuMeshModuleReport? muMeshDetail = null;
        PartsModuleReport? partsDetail = null;
        CraftModuleReport? craftDetail = null;

        foreach (var fmt in enabled)
        {
            reports.Add(fmt switch
            {
                "cfg" => ValidateGlob(installRoot, gameData, "cfg",
                    Directory.EnumerateFiles(gameData, "*.cfg", SearchOption.AllDirectories),
                    maxErrors),
                "craft" => RunCraftModule(installRoot, maxErrors, out craftDetail),
                "parts" => RunPartsModule(installRoot, gameData, maxErrors, out partsDetail),
                "sfs" => ValidateSfs(installRoot, maxErrors),
                "loadmeta" => ValidateGlob(installRoot, installRoot, "loadmeta",
                    Directory.EnumerateFiles(installRoot, "*.loadmeta", SearchOption.AllDirectories),
                    maxErrors),
                "write-rt" => RunWriteRoundTripModule(),
                "tex-ref" => RunTexRefModule(installRoot, gameData, out texRefDetail),
                "mu" => RunMuModule(installRoot, gameData, allowResidual, out muDetail),
                "mu-mesh" => RunMuMeshModule(installRoot, gameData, allowResidual, maxErrors, out muMeshDetail),
                _ => new FormatReport(fmt, 0, 0, 0, 0, new List<FailureEntry>())
                {
                    Skipped = true,
                    SkipReason = "format module not implemented in this harness build",
                },
            });
        }

        var ok = reports.All(r => r.IsPass(strict));

        if (json)
            PrintJson(installRoot, profile, ok, reports, texRefDetail, muDetail, craftDetail, partsDetail, muMeshDetail);
        else
            PrintHuman(installRoot, profile, ok, reports, texRefDetail, muDetail, craftDetail, partsDetail, muMeshDetail);

        return ok ? ExitOk : ExitFail;
    }

    private static int RunMuObjExport(string? muPath, string? outDir)
    {
        if (string.IsNullOrWhiteSpace(muPath) || string.IsNullOrWhiteSpace(outDir))
        {
            Console.Error.WriteLine("--mode mu-obj requires --mu <file.mu> and --out <dir>.");
            return ExitUsage;
        }

        muPath = Path.GetFullPath(muPath);
        if (!File.Exists(muPath))
        {
            Console.Error.WriteLine($"--mu file not found: {muPath}");
            return ExitUsage;
        }

        outDir = Path.GetFullPath(outDir);
        try
        {
            var extract = MuMeshExtractor.ExtractFile(muPath);
            var paths = MeshObjExport.WriteModel(extract, outDir);
            Console.WriteLine($"mu-obj     {muPath}");
            Console.WriteLine($"             meshes: {extract.Meshes.Count}, verts: {extract.TotalVertices}, indices: {extract.TotalIndices}");
            Console.WriteLine($"             wrote {paths.Count} file(s) under {outDir}");
            foreach (var p in paths.Take(20))
                Console.WriteLine($"               {p}");
            return ExitOk;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"mu-obj failed: {ex.Message}");
            return ExitFail;
        }
    }

    /// <summary>
    /// Walk GameData/**/*.mu and run <see cref="MuMeshExtractor"/>. Failures on residual allowlist
    /// (same as --mode mu) are allowed when --allow-residual is set.
    /// </summary>
    private static FormatReport RunMuMeshModule(
        string installRoot,
        string gameData,
        bool allowResidual,
        int? maxErrors,
        out MuMeshModuleReport detail)
    {
        var files = Directory.Exists(gameData)
            ? Directory.EnumerateFiles(gameData, "*.mu", SearchOption.AllDirectories)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : new List<string>();

        var allowlist = LoadMuResidualAllowlist();
        var failures = new List<FailureEntry>();
        var pass = 0;
        var allowlisted = 0;
        var unexpected = 0;
        long totalMeshes = 0;
        long totalVerts = 0;

        foreach (var path in files)
        {
            if (maxErrors is int max && unexpected >= max)
                break;

            var rel = Rel(installRoot, path);
            try
            {
                var extract = MuMeshExtractor.ExtractFile(path);
                pass++;
                totalMeshes += extract.Meshes.Count;
                totalVerts += extract.TotalVertices;
            }
            catch (Exception ex)
            {
                var onAllow = IsOnMuAllowlist(rel, allowlist);
                if (onAllow)
                    allowlisted++;
                else
                    unexpected++;
                failures.Add(new FailureEntry(rel, ex.Message) { Allowlisted = onAllow });
            }
        }

        detail = new MuMeshModuleReport(
            files.Count, pass, failures.Count, allowlisted, unexpected,
            totalMeshes, totalVerts, failures, allowResidual);

        var reportOk = allowResidual ? unexpected == 0 : failures.Count == 0;
        return new FormatReport("mu-mesh", files.Count, pass, failures.Count, allowlisted, failures)
        {
            ForcePass = reportOk,
        };
    }

    /// <summary>
    /// Parse every <c>*.craft</c> under install with <see cref="CraftDocument"/> (not raw config only).
    /// Exit bar: fail == 0.
    /// </summary>
    private static FormatReport RunCraftModule(string installRoot, int? maxErrors, out CraftModuleReport detail)
    {
        var failures = new List<FailureEntry>();
        var pass = 0;
        var fail = 0;
        var totalParts = 0;
        var fileCount = 0;

        foreach (var path in CraftCorpus.EnumerateCraftFiles(installRoot))
        {
            fileCount++;
            if (maxErrors is int max && fail >= max)
                continue;

            var rel = Rel(installRoot, path);
            try
            {
                var craft = CraftDocument.Parse(File.ReadAllText(path));
                pass++;
                totalParts += craft.Parts.Count;
            }
            catch (Exception ex)
            {
                fail++;
                failures.Add(new FailureEntry(rel, ex.Message));
            }
        }

        detail = new CraftModuleReport(fileCount, pass, fail, totalParts, failures);
        return new FormatReport("craft", fileCount, pass, fail, 0, failures);
    }

    /// <summary>
    /// Walk GameData/**/*.cfg for PART definitions. Isolates per-file errors (bad cfg does not abort).
    /// Pass bar: zero file-level parse errors (definitions without name are skipped silently).
    /// </summary>
    private static FormatReport RunPartsModule(
        string installRoot,
        string gameData,
        int? maxErrors,
        out PartsModuleReport detail)
    {
        var (catalogue, errors) = PartCatalogue.FromDirectory(gameData);
        if (maxErrors is int max && errors.Count > max)
            errors = errors.Take(max).ToList();

        var failures = errors
            .Select(e => new FailureEntry(Rel(installRoot, e.Path), e.Message))
            .ToList();

        var cfgCount = Directory.Exists(gameData)
            ? Directory.EnumerateFiles(gameData, "*.cfg", SearchOption.AllDirectories).Count()
            : 0;

        detail = new PartsModuleReport(cfgCount, catalogue.Parts.Count, errors.Count, failures);
        // Total = cfg files walked; pass = cfgs without error; fail = error files
        var fail = errors.Count;
        var pass = Math.Max(0, cfgCount - fail);
        return new FormatReport("parts", cfgCount, pass, fail, 0, failures);
    }

    private static List<string> ResolveFormats(string profile, List<string> explicitFormats)
    {
        if (explicitFormats.Count > 0)
            return explicitFormats.Select(f => f.ToLowerInvariant()).Distinct().ToList();

        return profile.ToLowerInvariant() switch
        {
            "ci-minimal" => new List<string> { "cfg", "craft" },
            "ci-data" => new List<string> { "cfg", "craft", "sfs", "loadmeta", "tex-ref", "mu" },
            "nightly-full" => new List<string> { "cfg", "craft", "sfs", "loadmeta", "write-rt", "tex-ref", "mu" },
            "all" => new List<string> { "cfg", "craft", "sfs", "loadmeta", "write-rt", "tex-ref", "mu" },
            "text" => new List<string> { "cfg", "craft", "sfs", "loadmeta" },
            "m1-gate" => new List<string> { "cfg", "tex-ref", "mu" },
            _ => new List<string> { "cfg", "craft" },
        };
    }

    private static FormatReport RunMuModule(
        string installRoot,
        string gameData,
        bool allowResidual,
        out MuModuleReport detail)
    {
        var files = Directory.EnumerateFiles(gameData, "*.mu", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var allowlist = LoadMuResidualAllowlist();
        var failures = new List<FailureEntry>();
        var allowlisted = 0;
        var unexpected = 0;
        var objectTotal = 0;
        var meshTotal = 0;
        var pass = 0;

        foreach (var path in files)
        {
            var rel = Rel(installRoot, path);
            MuParseResult result;
            try
            {
                result = MuReader.ReadFile(path);
            }
            catch (Exception ex)
            {
                unexpected++;
                failures.Add(new FailureEntry(rel, $"exception: {ex.Message}"));
                continue;
            }

            if (result.ByteExact)
            {
                pass++;
                objectTotal += result.ObjectCount;
                meshTotal += result.MeshCount;
                continue;
            }

            var reason = result.Error ?? "parse failed";
            if (result.Unconsumed > 0 && reason.IndexOf("unconsumed", StringComparison.OrdinalIgnoreCase) < 0)
                reason = $"{reason}; unconsumed {result.Unconsumed} bytes at 0x{result.BytesConsumed:X}";

            var onAllowlist = IsOnMuAllowlist(rel, allowlist);
            if (onAllowlist)
                allowlisted++;
            else
                unexpected++;

            failures.Add(new FailureEntry(rel, reason) { Allowlisted = onAllowlist });
        }

        detail = new MuModuleReport(
            files.Count,
            pass,
            failures.Count,
            allowlisted,
            unexpected,
            objectTotal,
            meshTotal,
            failures,
            allowResidual);

        // Strict mu: fail==0. With --allow-residual: unexpected==0 (failures ⊆ allowlist).
        var reportOk = allowResidual ? unexpected == 0 : failures.Count == 0;
        var report = new FormatReport("mu", files.Count, pass, failures.Count, allowlisted, failures)
        {
            ForcePass = reportOk,
        };
        return report;
    }

    private static HashSet<string> LoadMuResidualAllowlist()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Search near the assembly and common repo layouts.
        // Prefer repo root allowlists/ when run from Periapsis/ or tools/Validate bin.
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "allowlists", "mu-residual.txt"),
            Path.Combine(AppContext.BaseDirectory, "allowlists", "mu-residual.txt"),
            // bin/Debug/net8.0 → tools/Validate → Periapsis/
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "allowlists", "mu-residual.txt"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "allowlists", "mu-residual.txt"),
        };

        foreach (var c in candidates)
        {
            try
            {
                var full = Path.GetFullPath(c);
                if (!File.Exists(full)) continue;
                foreach (var line in File.ReadAllLines(full))
                {
                    var t = line.Trim();
                    if (t.Length == 0 || t.StartsWith('#') || t.StartsWith("//"))
                        continue;
                    // Normalise to forward slashes; allow GameData/ prefix optional.
                    t = t.Replace('\\', '/');
                    set.Add(t);
                    if (t.StartsWith("GameData/", StringComparison.OrdinalIgnoreCase))
                        set.Add(t["GameData/".Length..]);
                    else
                        set.Add("GameData/" + t);
                }
                break;
            }
            catch
            {
                // try next
            }
        }

        return set;
    }

    private static bool IsOnMuAllowlist(string relativePath, HashSet<string> allowlist)
    {
        if (allowlist.Count == 0) return false;
        var n = relativePath.Replace('\\', '/');
        if (allowlist.Contains(n)) return true;
        // Match on filename or trailing path segment.
        foreach (var a in allowlist)
        {
            if (n.EndsWith(a, StringComparison.OrdinalIgnoreCase)) return true;
            if (a.EndsWith(n, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static FormatReport RunTexRefModule(
        string installRoot,
        string gameData,
        out TextureRefReport detail)
    {
        detail = TextureRefValidator.Validate(installRoot, gameData);
        var failures = new List<FailureEntry>();
        foreach (var s in detail.UnresolvedSamples)
            failures.Add(new FailureEntry(s, "unresolved texture reference"));
        foreach (var s in detail.ExtractFailureSamples)
            failures.Add(new FailureEntry(s, "mu texture-table extract failed"));

        // Total/pass/fail framed as references resolved.
        var total = detail.TotalReferences;
        var pass = detail.ResolvedTotal;
        var fail = detail.Unresolved + detail.MuExtractFailures;
        // If extract failures exist with zero refs found, still fail.
        if (detail.MuExtractFailures > 0 && total == 0)
        {
            total = detail.MuFileCount;
            pass = detail.MuFilesWithTable;
            fail = detail.MuExtractFailures;
        }

        return new FormatReport("tex-ref", total, pass, fail, detail.AmbiguousStems.Count, failures);
    }

    private static FormatReport ValidateGlob(
        string rootForRelative,
        string _searchHint,
        string formatName,
        IEnumerable<string> files,
        int? maxErrors)
    {
        var list = files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        var pass = 0;
        var fail = 0;
        var warn = 0;
        var failures = new List<FailureEntry>();

        foreach (var path in list)
        {
            if (maxErrors is int max && fail >= max)
                break;

            ConfigParseResult result;
            try
            {
                result = ConfigParser.ParseFile(path);
            }
            catch (Exception ex)
            {
                fail++;
                failures.Add(new FailureEntry(Rel(rootForRelative, path), $"exception: {ex.Message}"));
                continue;
            }

            var rel = Rel(rootForRelative, path);
            if (result.Success)
            {
                pass++;
                if (result.HasWarnings)
                    warn++;
            }
            else
            {
                fail++;
                var reason = result.Diagnostics.Count > 0
                    ? string.Join(" | ", result.Diagnostics.Select(d => d.ToString()))
                    : "parse failed";
                failures.Add(new FailureEntry(rel, reason));
            }
        }

        return new FormatReport(formatName, list.Count, pass, fail, warn, failures);
    }

    private static FormatReport ValidateSfs(string installRoot, int? maxErrors)
    {
        var savesDir = Path.Combine(installRoot, "saves");
        if (!Directory.Exists(savesDir))
        {
            return new FormatReport("sfs", 0, 0, 0, 0, new List<FailureEntry>())
            {
                Skipped = true,
                SkipReason = "saves/ directory not present under --root",
            };
        }

        var list = Directory.EnumerateFiles(savesDir, "*.sfs", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var pass = 0;
        var fail = 0;
        var warn = 0;
        var failures = new List<FailureEntry>();

        foreach (var path in list)
        {
            if (maxErrors is int max && fail >= max)
                break;

            ConfigParseResult result;
            try
            {
                result = ConfigParser.ParseFile(path);
            }
            catch (Exception ex)
            {
                fail++;
                failures.Add(new FailureEntry(Rel(installRoot, path), $"exception: {ex.Message}"));
                continue;
            }

            var rel = Rel(installRoot, path);
            // docs/01 §10.2: surplus '}' is warn/pass, not fail.
            if (result.Success)
            {
                pass++;
                if (result.HasWarnings)
                    warn++;
            }
            else
            {
                fail++;
                var reason = string.Join(" | ", result.Diagnostics.Select(d => d.ToString()));
                failures.Add(new FailureEntry(rel, reason));
            }
        }

        return new FormatReport("sfs", list.Count, pass, fail, warn, failures);
    }

    private static FormatReport RunWriteRoundTripModule()
    {
        // Synthetic W2–W7 checks (also covered by unit tests).
        var failures = new List<FailureEntry>();
        var total = 0;
        var pass = 0;

        void Check(string id, Func<bool> test)
        {
            total++;
            try
            {
                if (test())
                    pass++;
                else
                    failures.Add(new FailureEntry(id, "assertion failed"));
            }
            catch (Exception ex)
            {
                failures.Add(new FailureEntry(id, ex.Message));
            }
        }

        Check("W2", () =>
        {
            var file = SampleTree();
            var written = ConfigWriter.WriteToString(file);
            var r = ConfigParser.Parse(written);
            return r.Success && ConfigTreeEquality.Equals(file, r.File);
        });

        Check("W3", () =>
        {
            var orbit = new ConfigNode("ORBIT", new ConfigElement[]
            {
                new ConfigPair("SMA", "700000"),
                new ConfigPair("ECC", "0"),
                new ConfigPair("INC", "0"),
                new ConfigPair("LPE", "0"),
                new ConfigPair("LAN", "0"),
                new ConfigPair("MNA", "0"),
                new ConfigPair("EPH", "0"),
                new ConfigPair("REF", "1"),
            });
            var file = new ConfigFile(new ConfigElement[] { orbit });
            var r = ConfigParser.Parse(ConfigWriter.WriteToString(file));
            return r.Success && ConfigTreeEquality.Equals(file, r.File);
        });

        Check("W4", () =>
        {
            var file = new ConfigFile(new ConfigElement[] { new ConfigPair("landedAt", "") });
            var r = ConfigParser.Parse(ConfigWriter.WriteToString(file));
            return r.Success && Assert.IsTypePairEmpty(r.File!);
        });

        Check("W5", () =>
        {
            var file = new ConfigFile(new ConfigElement[]
            {
                new ConfigPair("link", "a"),
                new ConfigPair("link", "b"),
                new ConfigPair("link", "c"),
            });
            var r = ConfigParser.Parse(ConfigWriter.WriteToString(file));
            return r.Success && r.File!.Pairs.Select(p => p.Value).SequenceEqual(new[] { "a", "b", "c" });
        });

        Check("W6", () =>
        {
            ConfigElement inner = new ConfigPair("k", "v");
            for (var i = 0; i < 9; i++)
                inner = new ConfigNode($"D{i}", new[] { inner });
            var file = new ConfigFile(new[] { inner });
            var r = ConfigParser.Parse(ConfigWriter.WriteToString(file));
            return r.Success && ConfigTreeEquality.Equals(file, r.File);
        });

        Check("W7", () =>
        {
            var written = ConfigWriter.WriteToString(SampleTree());
            return written.Count(c => c == '{') == written.Count(c => c == '}');
        });

        return new FormatReport("write-rt", total, pass, total - pass, 0, failures);
    }

    private static ConfigFile SampleTree() =>
        new(new ConfigElement[]
        {
            new ConfigPair("ship", "x"),
            new ConfigNode("PART", new ConfigElement[]
            {
                new ConfigPair("part", "a_0"),
                new ConfigPair("link", "b_1"),
            }),
        });

    private static string Rel(string root, string path)
    {
        var full = Path.GetFullPath(path);
        var fullRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            return full[fullRoot.Length..].Replace('\\', '/');
        return full.Replace('\\', '/');
    }

    private static string RequireValue(string[] args, ref int i, string flag)
    {
        if (i + 1 >= args.Length)
            throw new UsageException($"{flag} requires a value.");
        return args[++i];
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            Periapsis validation harness (docs/13)

            Usage:
              dotnet run --project tools/Validate -- --root <install-or-GameData> [options]

            Options:
              --root <path>         Reference install root or GameData directory (required)
              --profile <name>      ci-minimal (default), ci-data, nightly-full, text, all, m1-gate
              --format <list>       Comma list: cfg,craft,sfs,loadmeta,write-rt,tex-ref,mu,mu-mesh,parts
              --mode <name>         Focused module: craft, parts, cfg, tex-ref, mu, mu-mesh, mu-obj, …
              --mu <file.mu>        With --mode mu-obj: input model
              --out <dir>           With --mode mu-obj: output directory for .obj
              --allow-residual      For mu/mu-mesh: exit 0 when failures ⊆ allowlists/mu-residual.txt
              --json                Emit JSON summary to stdout
              --strict              Treat zero-file classes as failure
              --max-errors <n>      Stop a class after n failures
              -h, --help            Show this help

            Exit codes: 0 ok, 1 bar failed, 2 usage, 3 internal.

            Craft documents (docs/01 §12.6):
              dotnet run --project tools/Validate -- --root "<install>" --mode craft

            Part catalogue (GameData PART nodes):
              dotnet run --project tools/Validate -- --root "<install>" --mode parts

            Profiles for Round 3 (mu):
              --mode mu                   Exit 0 only if every .mu is byte-exact (fail==0).
              --mode mu --allow-residual  Exit 0 when failures ⊆ documented residual allowlist.
              --mode mu-mesh              Neutral mesh extract over GameData/**/*.mu (totals verts/meshes).
              --mode mu-mesh --allow-residual  Same residual allowlist as --mode mu.

            OBJ export (single file; --root not required):
              --mode mu-obj --mu path/to/file.mu --out dir/

            Texture references (docs/03):
              --mode tex-ref   Walk GameData/**/*.mu, resolve every texture ref, exit 0 iff unresolved=0.
            """);
    }

    private static void PrintHuman(
        string root,
        string profile,
        bool ok,
        List<FormatReport> reports,
        TextureRefReport? texRef,
        MuModuleReport? mu,
        CraftModuleReport? craft,
        PartsModuleReport? parts,
        MuMeshModuleReport? muMesh)
    {
        Console.WriteLine($"root: {root}");
        Console.WriteLine($"profile: {profile}");
        Console.WriteLine();

        foreach (var r in reports)
        {
            if (r.Skipped)
            {
                Console.WriteLine($"{r.Name,-10} SKIP ({r.SkipReason})");
                continue;
            }

            if (r.Name == "tex-ref" && texRef is not null)
            {
                PrintTexRefHuman(texRef);
                continue;
            }

            if (r.Name == "mu" && mu is not null)
            {
                PrintMuHuman(mu);
                continue;
            }

            if (r.Name == "mu-mesh" && muMesh is not null)
            {
                var status = muMesh.IsPass ? "pass" : "FAIL";
                Console.WriteLine($"mu-mesh    {muMesh.Pass}/{muMesh.Total} extract {status}");
                Console.WriteLine($"             meshes (pass files): {muMesh.TotalMeshes}");
                Console.WriteLine($"             verts  (pass files): {muMesh.TotalVertices}");
                Console.WriteLine($"             unexpected fails:    {muMesh.UnexpectedFail}");
                Console.WriteLine($"             allowlisted fails:   {muMesh.AllowlistedFail}");
                foreach (var f in muMesh.Failures.Take(20))
                {
                    var mark = f.Allowlisted ? "residual" : "FAIL";
                    Console.WriteLine($"               [{mark}] {f.Path}: {f.Reason}");
                }

                if (muMesh.Failures.Count > 20)
                    Console.WriteLine($"             ... and {muMesh.Failures.Count - 20} more");
                continue;
            }

            if (r.Name == "craft" && craft is not null)
            {
                var status = craft.Fail == 0 ? "pass" : "FAIL";
                Console.WriteLine($"craft      {craft.Pass}/{craft.Total} {status}");
                Console.WriteLine($"             total parts (pass files): {craft.TotalParts}");
                foreach (var f in craft.Failures.Take(20))
                    Console.WriteLine($"             FAIL {f.Path}: {f.Reason}");
                if (craft.Failures.Count > 20)
                    Console.WriteLine($"             ... and {craft.Failures.Count - 20} more");
                continue;
            }

            if (r.Name == "parts" && parts is not null)
            {
                var status = parts.FileErrors == 0 ? "pass" : "FAIL";
                Console.WriteLine($"parts      {parts.PartDefinitions} PART defs from {parts.CfgFiles} cfg ({status})");
                Console.WriteLine($"             cfg file errors: {parts.FileErrors}");
                foreach (var f in parts.Failures.Take(20))
                    Console.WriteLine($"             FAIL {f.Path}: {f.Reason}");
                if (parts.Failures.Count > 20)
                    Console.WriteLine($"             ... and {parts.Failures.Count - 20} more");
                continue;
            }

            var statusLine = r.Fail == 0 ? "pass" : "FAIL";
            var warnPart = r.Warn > 0 ? $", {r.Warn} warn" : "";
            Console.WriteLine($"{r.Name,-10} {r.Pass}/{r.Total} {statusLine}{warnPart}");
            foreach (var f in r.Failures.Take(20))
                Console.WriteLine($"             FAIL {f.Path}: {f.Reason}");
            if (r.Failures.Count > 20)
                Console.WriteLine($"             ... and {r.Failures.Count - 20} more");
        }

        Console.WriteLine();
        Console.WriteLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
    }

    private static void PrintMuHuman(MuModuleReport m)
    {
        var status = m.IsPass ? "pass" : "FAIL";
        var allowPart = m.AllowlistedFail > 0
            ? $", {m.AllowlistedFail} allowlisted residual"
            : "";
        Console.WriteLine($"mu         {m.Pass}/{m.Total} byte-exact {status}{allowPart}");
        Console.WriteLine($"             objects (pass files): {m.ObjectCount}");
        Console.WriteLine($"             meshes  (pass files): {m.MeshCount}");
        Console.WriteLine($"             unexpected fails:     {m.UnexpectedFail}");
        Console.WriteLine($"             allow-residual mode:  {m.AllowResidual}");

        if (m.Failures.Count > 0)
        {
            Console.WriteLine("             failures:");
            foreach (var f in m.Failures)
            {
                var mark = f.Allowlisted ? "residual" : "FAIL";
                Console.WriteLine($"               [{mark}] {f.Path}: {f.Reason}");
            }
        }
    }

    private static void PrintTexRefHuman(TextureRefReport t)
    {
        var status = t.IsPass ? "pass" : "FAIL";
        Console.WriteLine($"tex-ref    {t.ResolvedTotal}/{t.TotalReferences} resolved {status}");
        Console.WriteLine($"             .mu files:          {t.MuFileCount}");
        Console.WriteLine($"             tables extracted:   {t.MuFilesWithTable} (file-level {t.MuFilesViaFileLevel}, eof-scan {t.MuFilesViaEofScan}, no-table {t.MuFilesWithNoTable})");
        Console.WriteLine($"             extract failures:   {t.MuExtractFailures}");
        Console.WriteLine($"             total references:   {t.TotalReferences}");
        Console.WriteLine($"             literal path:       {t.ResolvedLiteral}");
        Console.WriteLine($"             extension subst.:   {t.ResolvedExtensionSubstituted}");
        Console.WriteLine($"             unresolved:         {t.Unresolved}");

        if (t.SubstitutionCounts.Count > 0)
        {
            Console.WriteLine("             substitutions:");
            foreach (var kv in t.SubstitutionCounts.OrderByDescending(x => x.Value))
                Console.WriteLine($"               {kv.Value,5}  {kv.Key}");
        }

        if (t.AmbiguousStems.Count > 0)
        {
            Console.WriteLine($"             ambiguous stems:  {t.AmbiguousStems.Count}");
            foreach (var a in t.AmbiguousStems.Take(10))
                Console.WriteLine($"               {a.Directory}/{a.Stem}  [{string.Join(", ", a.Extensions)}]");
        }

        if (t.UnresolvedSamples.Count > 0)
        {
            Console.WriteLine("             unresolved samples:");
            foreach (var s in t.UnresolvedSamples)
                Console.WriteLine($"               {s}");
        }

        if (t.ExtractFailureSamples.Count > 0)
        {
            Console.WriteLine("             extract failure samples:");
            foreach (var s in t.ExtractFailureSamples)
                Console.WriteLine($"               {s}");
        }
    }

    private static void PrintJson(
        string root,
        string profile,
        bool ok,
        List<FormatReport> reports,
        TextureRefReport? texRef,
        MuModuleReport? mu,
        CraftModuleReport? craft,
        PartsModuleReport? parts,
        MuMeshModuleReport? muMesh)
    {
        var formats = new Dictionary<string, object>();
        foreach (var r in reports)
        {
            if (r.Name == "mu-mesh" && muMesh is not null)
            {
                formats[r.Name] = new Dictionary<string, object?>
                {
                    ["total"] = muMesh.Total,
                    ["pass"] = muMesh.Pass,
                    ["fail"] = muMesh.Fail,
                    ["allowlisted_fail"] = muMesh.AllowlistedFail,
                    ["unexpected_fail"] = muMesh.UnexpectedFail,
                    ["totalMeshes"] = muMesh.TotalMeshes,
                    ["totalVertices"] = muMesh.TotalVertices,
                    ["allow_residual"] = muMesh.AllowResidual,
                    ["failures"] = muMesh.Failures.Select(f => new
                    {
                        path = f.Path,
                        reason = f.Reason,
                        allowlisted = f.Allowlisted,
                    }).ToList(),
                };
                continue;
            }

            if (r.Name == "craft" && craft is not null)
            {
                formats[r.Name] = new Dictionary<string, object?>
                {
                    ["total"] = craft.Total,
                    ["pass"] = craft.Pass,
                    ["fail"] = craft.Fail,
                    ["totalParts"] = craft.TotalParts,
                    ["failures"] = craft.Failures.Select(f => new { path = f.Path, reason = f.Reason }).ToList(),
                };
                continue;
            }

            if (r.Name == "parts" && parts is not null)
            {
                formats[r.Name] = new Dictionary<string, object?>
                {
                    ["cfgFiles"] = parts.CfgFiles,
                    ["partDefinitions"] = parts.PartDefinitions,
                    ["fileErrors"] = parts.FileErrors,
                    ["failures"] = parts.Failures.Select(f => new { path = f.Path, reason = f.Reason }).ToList(),
                };
                continue;
            }

            if (r.Name == "tex-ref" && texRef is not null)
            {
                formats[r.Name] = new Dictionary<string, object?>
                {
                    ["total"] = texRef.TotalReferences,
                    ["pass"] = texRef.ResolvedTotal,
                    ["fail"] = texRef.Unresolved,
                    ["warn"] = texRef.AmbiguousStems.Count,
                    ["resolvedLiteral"] = texRef.ResolvedLiteral,
                    ["resolvedExtensionSubstituted"] = texRef.ResolvedExtensionSubstituted,
                    ["unresolved"] = texRef.Unresolved,
                    ["muFiles"] = texRef.MuFileCount,
                    ["muTablesExtracted"] = texRef.MuFilesWithTable,
                    ["muExtractFailures"] = texRef.MuExtractFailures,
                    ["muViaFileLevel"] = texRef.MuFilesViaFileLevel,
                    ["muViaEofScan"] = texRef.MuFilesViaEofScan,
                    ["muNoTable"] = texRef.MuFilesWithNoTable,
                    ["substitutions"] = texRef.SubstitutionCounts,
                    ["ambiguousStems"] = texRef.AmbiguousStems.Select(a => new
                    {
                        directory = a.Directory,
                        stem = a.Stem,
                        extensions = a.Extensions,
                    }).ToList(),
                    ["unresolvedSamples"] = texRef.UnresolvedSamples,
                    ["extractFailureSamples"] = texRef.ExtractFailureSamples,
                };
                continue;
            }

            if (r.Name == "mu" && mu is not null)
            {
                formats[r.Name] = new Dictionary<string, object?>
                {
                    ["total"] = mu.Total,
                    ["pass"] = mu.Pass,
                    ["fail"] = mu.Fail,
                    ["allowlisted_fail"] = mu.AllowlistedFail,
                    ["unexpected_fail"] = mu.UnexpectedFail,
                    ["objects"] = mu.ObjectCount,
                    ["meshes"] = mu.MeshCount,
                    ["allow_residual"] = mu.AllowResidual,
                    ["failures"] = mu.Failures.Select(f => new
                    {
                        path = f.Path,
                        reason = f.Reason,
                        allowlisted = f.Allowlisted,
                    }).ToList(),
                };
                continue;
            }

            formats[r.Name] = new Dictionary<string, object?>
            {
                ["total"] = r.Total,
                ["pass"] = r.Pass,
                ["fail"] = r.Fail,
                ["warn"] = r.Warn,
                ["skipped"] = r.Skipped,
                ["skipReason"] = r.SkipReason,
                ["failures"] = r.Failures.Select(f => new { path = f.Path, reason = f.Reason }).ToList(),
            };
        }

        var payload = new
        {
            root,
            profile,
            ok,
            formats,
        };

        var opts = new JsonSerializerOptions { WriteIndented = true };
        Console.WriteLine(JsonSerializer.Serialize(payload, opts));
    }

    private sealed class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    private sealed class FormatReport
    {
        public FormatReport(string name, int total, int pass, int fail, int warn, List<FailureEntry> failures)
        {
            Name = name;
            Total = total;
            Pass = pass;
            Fail = fail;
            Warn = warn;
            Failures = failures;
        }

        public string Name { get; }
        public int Total { get; }
        public int Pass { get; }
        public int Fail { get; }
        public int Warn { get; }
        public List<FailureEntry> Failures { get; }
        public bool Skipped { get; init; }
        public string? SkipReason { get; init; }
        /// <summary>When set, overrides Fail-based pass logic (used by mu --allow-residual).</summary>
        public bool? ForcePass { get; init; }

        public bool IsPass(bool strict)
        {
            if (ForcePass is bool fp)
                return fp;
            if (Skipped)
                return !strict; // absent optional dirs are ok unless strict
            if (Fail > 0) return false;
            if (strict && Total == 0) return false;
            return true;
        }
    }

    private sealed class FailureEntry
    {
        public FailureEntry(string path, string reason)
        {
            Path = path;
            Reason = reason;
        }

        public string Path { get; }
        public string Reason { get; }
        public bool Allowlisted { get; init; }
    }

    private sealed class MuModuleReport
    {
        public MuModuleReport(
            int total,
            int pass,
            int fail,
            int allowlistedFail,
            int unexpectedFail,
            int objectCount,
            int meshCount,
            List<FailureEntry> failures,
            bool allowResidual)
        {
            Total = total;
            Pass = pass;
            Fail = fail;
            AllowlistedFail = allowlistedFail;
            UnexpectedFail = unexpectedFail;
            ObjectCount = objectCount;
            MeshCount = meshCount;
            Failures = failures;
            AllowResidual = allowResidual;
        }

        public int Total { get; }
        public int Pass { get; }
        public int Fail { get; }
        public int AllowlistedFail { get; }
        public int UnexpectedFail { get; }
        public int ObjectCount { get; }
        public int MeshCount { get; }
        public List<FailureEntry> Failures { get; }
        public bool AllowResidual { get; }

        public bool IsPass => AllowResidual ? UnexpectedFail == 0 : Fail == 0;
    }

    private sealed class MuMeshModuleReport
    {
        public MuMeshModuleReport(
            int total,
            int pass,
            int fail,
            int allowlistedFail,
            int unexpectedFail,
            long totalMeshes,
            long totalVertices,
            List<FailureEntry> failures,
            bool allowResidual)
        {
            Total = total;
            Pass = pass;
            Fail = fail;
            AllowlistedFail = allowlistedFail;
            UnexpectedFail = unexpectedFail;
            TotalMeshes = totalMeshes;
            TotalVertices = totalVertices;
            Failures = failures;
            AllowResidual = allowResidual;
        }

        public int Total { get; }
        public int Pass { get; }
        public int Fail { get; }
        public int AllowlistedFail { get; }
        public int UnexpectedFail { get; }
        public long TotalMeshes { get; }
        public long TotalVertices { get; }
        public List<FailureEntry> Failures { get; }
        public bool AllowResidual { get; }
        public bool IsPass => AllowResidual ? UnexpectedFail == 0 : Fail == 0;
    }

    private sealed class CraftModuleReport
    {
        public CraftModuleReport(int total, int pass, int fail, int totalParts, List<FailureEntry> failures)
        {
            Total = total;
            Pass = pass;
            Fail = fail;
            TotalParts = totalParts;
            Failures = failures;
        }

        public int Total { get; }
        public int Pass { get; }
        public int Fail { get; }
        public int TotalParts { get; }
        public List<FailureEntry> Failures { get; }
    }

    private sealed class PartsModuleReport
    {
        public PartsModuleReport(int cfgFiles, int partDefinitions, int fileErrors, List<FailureEntry> failures)
        {
            CfgFiles = cfgFiles;
            PartDefinitions = partDefinitions;
            FileErrors = fileErrors;
            Failures = failures;
        }

        public int CfgFiles { get; }
        public int PartDefinitions { get; }
        public int FileErrors { get; }
        public List<FailureEntry> Failures { get; }
    }

    /// <summary>Tiny helpers used only by write-rt module.</summary>
    private static class Assert
    {
        public static bool IsTypePairEmpty(ConfigFile file) =>
            file.Elements.Count == 1
            && file.Elements[0] is ConfigPair p
            && p.Key == "landedAt"
            && p.Value == "";
    }
}
