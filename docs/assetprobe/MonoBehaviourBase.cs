// MonoBehaviour's own base-class fields (Component -> Behaviour -> MonoBehaviour), public Unity engine
// layout, NOT the game's own script data. Sourced from AssetStudio (github.com/aelurum/AssetStudio),
// Component.cs/Behaviour.cs/MonoBehaviour.cs -- same provenance category as every other Unity-engine-owned
// layout in this tool (doc 14 SS7.3/SS7.5). Needed before any game-authored MonoBehaviour's OWN fields
// (CelestialBody, PQS -- doc 14 SS7.6) can be located: this base contributes a fixed 28 bytes plus a
// variable-length name, and everything after ParseEnd is the game's own compiled script data.
using System.Text;

class MonoBehaviourBaseInfo
{
    public ComponentRef GameObject = new();
    public byte Enabled;
    public ComponentRef Script = new();
    public string Name = "";
    public long ParseEnd = -1;
    public string? Error;
}

static class MonoBehaviourBaseParser
{
    static void Align(LE r)
    {
        int rem = r.P % 4;
        if (rem != 0) r.P += 4 - rem;
    }

    static string? ReadAlignedString(LE r, int limit)
    {
        if (!r.Can(4)) return null;
        int len = r.I32();
        if (len < 0 || len > 1024 || r.P + len > limit) return null;
        var s = Encoding.ASCII.GetString(r.B, r.P, len);
        r.P += len;
        Align(r);
        return s;
    }

    public static MonoBehaviourBaseInfo Parse(byte[] b, long objStart, long objEnd)
    {
        var m = new MonoBehaviourBaseInfo();
        try
        {
            var r = new LE(b, (int)objStart);
            if (!r.Can(12)) { m.Error = "gameObject"; return m; }
            m.GameObject = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
            if (!r.Can(1)) { m.Error = "enabled"; return m; }
            m.Enabled = r.U8();
            Align(r);
            if (!r.Can(12)) { m.Error = "script"; return m; }
            m.Script = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
            var name = ReadAlignedString(r, (int)objEnd);
            if (name == null) { m.Error = "name"; return m; }
            m.Name = name;
            m.ParseEnd = r.P;
        }
        catch (System.Exception ex) { m.Error = ex.GetType().Name; }
        return m;
    }
}

static class MonoBehaviourBaseMode
{
    // Corpus-wide validation across EVERY MonoBehaviour (classId==114), not just CelestialBody/PQS --
    // the acceptance bar is the whole corpus (05/04), not just the two scriptIds this step cares about.
    public static void Run(string[] files)
    {
        int total = 0, parseOk = 0, gameObjectResolves = 0, enabledPlausible = 0, nameEmpty = 0;
        int gameObjectExternal = 0, gameObjectNull = 0, gameObjectResolvesButWrongClass = 0;
        var wrongClassExamples = new System.Collections.Generic.List<string>();
        var errors = new System.Collections.Generic.Dictionary<string,int>();
        var nonEmptyNameExamples = new System.Collections.Generic.List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 114) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                total++;
                var m = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (m.Error != null)
                {
                    errors[m.Error] = errors.TryGetValue(m.Error, out var ec) ? ec + 1 : 1;
                    continue;
                }
                parseOk++;
                if (m.GameObject.FileId == 0 && byPathId.TryGetValue(m.GameObject.PathId, out var goObj))
                {
                    gameObjectResolves++;
                    bool isActuallyGameObject = goObj.TypeId >= 0 && goObj.TypeId < pf.Types.Count && pf.Types[goObj.TypeId].ClassId == 1;
                    if (!isActuallyGameObject)
                    {
                        gameObjectResolvesButWrongClass++;
                        if (wrongClassExamples.Count < 10)
                            wrongClassExamples.Add($"{Path.GetFileName(f)}: pathId={o.PathId} scriptId={(pf.Types[o.TypeId].ScriptId != null ? BitConverter.ToString(pf.Types[o.TypeId].ScriptId!).Replace("-","") : "?")} m_GameObject.PathId={m.GameObject.PathId} resolvedClassId={(goObj.TypeId>=0 && goObj.TypeId<pf.Types.Count ? pf.Types[goObj.TypeId].ClassId : -1)}");
                    }
                }
                else if (m.GameObject.FileId != 0) gameObjectExternal++;
                else if (m.GameObject.PathId == 0) gameObjectNull++;
                if (m.Enabled == 0 || m.Enabled == 1) enabledPlausible++;
                if (m.Name.Length == 0) nameEmpty++;
                else if (nonEmptyNameExamples.Count < 15)
                    nonEmptyNameExamples.Add($"{Path.GetFileName(f)}: pathId={o.PathId} name=\"{m.Name}\" goFileId={m.GameObject.FileId} goPathId={m.GameObject.PathId}");
            }
        }
        Console.WriteLine($"MonoBehaviour objects found: {total}");
        Console.WriteLine($"  parsed without structural error : {parseOk} of {total}");
        Console.WriteLine($"  m_GameObject resolves to a real in-file object : {gameObjectResolves} of {parseOk}");
        Console.WriteLine($"  m_GameObject is an external (cross-file) reference : {gameObjectExternal} of {parseOk}");
        Console.WriteLine($"  m_GameObject is null (fileId==0, pathId==0 -- ScriptableObject, not GameObject-attached) : {gameObjectNull} of {parseOk}");
        Console.WriteLine($"  m_GameObject resolves but referenced object is NOT classId==1 (GameObject) : {gameObjectResolvesButWrongClass} of {gameObjectResolves}");
        if (wrongClassExamples.Count > 0) { Console.WriteLine("\nwrong-class examples:"); foreach (var e in wrongClassExamples) Console.WriteLine($"   {e}"); }
        Console.WriteLine($"  m_Enabled is 0 or 1 : {enabledPlausible} of {parseOk}");
        Console.WriteLine($"  m_Name is empty : {nameEmpty} of {parseOk}");
        if (nonEmptyNameExamples.Count > 0) { Console.WriteLine("\nnon-empty-name examples:"); foreach (var e in nonEmptyNameExamples) Console.WriteLine($"   {e}"); }
        if (errors.Count > 0)
        {
            Console.WriteLine("\nstructural parse errors:");
            foreach (var kv in errors.OrderByDescending(x => x.Value)) Console.WriteLine($"   {kv.Key} x{kv.Value}");
        }
    }

    // Print the base-field decode plus the byte offset where custom data begins, for every instance of a
    // given scriptId -- the entry point for isolating a game-authored MonoBehaviour's own fields.
    public static void ScriptIdBases(string[] files, string scriptIdHex)
    {
        var target = System.Convert.FromHexString(scriptIdHex);
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var m = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (m.Error != null) { Console.WriteLine($"{Path.GetFileName(f)}: pathId={o.PathId} ERROR={m.Error}"); continue; }
                long customStart = m.ParseEnd;
                int customLen = (int)(objEnd - customStart);
                Console.WriteLine($"{Path.GetFileName(f)}: pathId={o.PathId} byteSize={o.ByteSize} enabled={m.Enabled} name=\"{m.Name}\" customDataStart=+{customStart - objStart} customDataLen={customLen}");
            }
        }
    }
}
