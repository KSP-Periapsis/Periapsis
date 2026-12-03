// shaderprobe -- instrument for the compiled-shader question (doc 27). Takes the install root as an argument;
// never hardcodes it. Every mode prints denominators.
//
//   shaderprobe <install> bundles              type tables of every GameData bundle, Shader-bearing ones flagged
//   shaderprobe <install> tree <bundle> <cls>  dump one class's type tree from a bundle
//   shaderprobe <install> roundtrip            read+rewrite every object in every bundle; byte-compare
//   shaderprobe <install> oracle [<bundle>]    parse every player-file Shader with a bundle's Shader type tree
//   shaderprobe <install> synth <out> [<bundle>] [filter]   write a loadable bundle of player-file shaders
using System.Text;

static class Program
{
    public const int ShaderClass = 48, AssetBundleClass = 142;

    static int Main(string[] args)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        if (args.Length < 2) { Console.Error.WriteLine("usage: shaderprobe <install-root> <mode> ..."); return 2; }
        string root = args[0];
        SFileReader.Common = CommonStrings.Load(root);
        switch (args[1])
        {
            case "bundles": Modes.Bundles(root); break;
            case "versions": Census.Versions(root); break;
            case "meta": Census.Meta(root, args.Length > 2 ? args[2] : "-"); break;
            case "extract": Census.Extract(root, args[2], args[3]); break;
            case "tree": Modes.Tree(root, args[2], int.Parse(args[3]), args.Length > 4 ? int.Parse(args[4]) : 99); break;
            case "roundtrip": Modes.RoundTrip(root); break;
            case "oracle": Modes.Oracle(root, args.Length > 2 ? args[2] : null); break;
            case "bundleshaders": Modes.BundleShaders(root, args[2]); break;
            case "props": Modes.Props(root, args[2]); break;
            case "detail": Modes.Detail(root, args[2]); break;
            case "synth": Synth.Run(root, args[2], args.Length > 3 ? args[3] : null, args.Length > 4 ? args[4] : null); break;
            default: Console.Error.WriteLine($"unknown mode {args[1]}"); return 2;
        }
        return 0;
    }

    public static IEnumerable<string> BundleFiles(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "GameData"), "*", SearchOption.AllDirectories)
                 .Where(UnityFS.IsUnityFS).OrderBy(x => x, StringComparer.Ordinal);

    public static IEnumerable<string> PlayerFiles(string root)
    {
        var d = Path.Combine(root, "KSP_x64_Data");
        return Directory.EnumerateFiles(d).Where(f =>
        {
            var n = Path.GetFileName(f);
            return n.EndsWith(".assets") || n.StartsWith("level") && !n.Contains('.') || n == "globalgamemanagers";
        }).OrderBy(x => x, StringComparer.Ordinal);
    }

    public static IEnumerable<(string bundle, FsNode node, SFile file)> BundleSFiles(string root, string? suffix = null)
    {
        foreach (var bf in BundleFiles(root))
        {
            if (suffix != null && !bf.Replace('\\', '/').EndsWith(suffix)) continue;
            FsBundle fb;
            try { fb = UnityFS.Read(bf); }
            catch (Exception e) { Console.WriteLine($"  !! {Rel(root, bf)}: {e.Message}"); continue; }
            foreach (var n in fb.Nodes)
            {
                if (n.Path.EndsWith(".resS") || n.Path.EndsWith(".resource")) continue;
                SFile sf;
                try { sf = SFileReader.Read(n.Data, n.Path); }
                catch (Exception e) { Console.WriteLine($"  !! {Rel(root, bf)}:{n.Path}: {e.Message}"); continue; }
                yield return (bf, n, sf);
            }
        }
    }

    public static string Rel(string root, string p) => Path.GetRelativePath(root, p).Replace('\\', '/');
}
