// GtaTex: find the texture dictionaries (YTD) used around a map position, export them to DDS,
// and write upscaled DDS back into the YTDs inside the game's mods folder. Uses CodeWalker.Core.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using SharpDX;

static class P
{
    static GameFileCache InitCache(string game)
    {
        GTA5Keys.LoadFromPath(game, false, null);
        var gfc = new GameFileCache(2L << 30, 3600, game, false, "zzz_all", true, "Installers;_CommonRedist;Backups");
        gfc.LoadVehicles = false; gfc.LoadPeds = false; gfc.LoadAudio = false;
        gfc.Init(s => { }, e => Console.Error.WriteLine("ERR " + e));
        return gfc;
    }

    static bool Near(Vector3 min, Vector3 max, Vector3 p, float r) =>
        p.X >= min.X - r && p.X <= max.X + r && p.Y >= min.Y - r && p.Y <= max.Y + r && p.Z >= min.Z - r && p.Z <= max.Z + r;

    // scan <game> <x> <y> <z> <radius> <out.tsv>
    static void Scan(string[] a)
    {
        var gfc = InitCache(a[1]);
        var p = new Vector3(float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4]));
        float r = float.Parse(a[5]);
        var archs = new Dictionary<uint, int>();
        int loaded = 0;
        foreach (var kv in gfc.YmapDict)
        {
            var node = gfc.GetMapNode(kv.Key);
            if (node != null && !Near(node.entitiesExtentsMin, node.entitiesExtentsMax, p, r)) continue;
            YmapFile y;
            try { y = gfc.RpfMan.GetFile<YmapFile>(kv.Value); } catch { continue; }
            if (y?.AllEntities == null) continue;
            loaded++;
            foreach (var e in y.AllEntities)
                if (Vector3.Distance(e.Position, p) <= r)
                    archs[e._CEntityDef.archetypeName] = archs.TryGetValue(e._CEntityDef.archetypeName, out var n) ? n + 1 : 1;
        }
        var txds = new Dictionary<uint, string>(); // ytd hash -> reason
        void AddTxd(uint h, string why)
        {
            if (h == 0 || txds.ContainsKey(h)) return;
            txds[h] = why;
            AddTxd(gfc.TryGetHDTextureHash(h), "hd of " + why);
            AddTxd(gfc.TryGetParentYtdHash(h), "parent of " + why);
        }
        foreach (var h in archs.Keys)
        {
            var arch = gfc.GetArchetype(h);
            if (arch != null) AddTxd(arch.TextureDict.Hash, arch.Name);
        }
        using var w = new StreamWriter(a[6]);
        w.WriteLine("ytd_path\tbytes\ttex_count\tmax_dim\treason\ttextures");
        foreach (var kv in txds)
        {
            if (!gfc.YtdDict.TryGetValue(kv.Key, out var ent)) continue;
            YtdFile ytd;
            try { ytd = gfc.RpfMan.GetFile<YtdFile>(ent); } catch { continue; }
            var tex = ytd?.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
            int maxd = tex.Length == 0 ? 0 : tex.Max(t => Math.Max(t.Width, t.Height));
            w.WriteLine($"{ent.Path}\t{ent.FileSize}\t{tex.Length}\t{maxd}\t{kv.Value}\t" +
                string.Join(";", tex.Select(t => $"{t.Name}:{t.Width}x{t.Height}:{t.Format}:{t.Levels}")));
        }
        Console.WriteLine($"ymaps loaded {loaded}, archetypes {archs.Count}, ytds {txds.Count} -> {a[6]}");
    }

    // export <game> <list.txt of ytd paths> <outdir>
    static void Export(string[] a)
    {
        var gfc = InitCache(a[1]);
        foreach (var path in File.ReadAllLines(a[2]).Where(l => l.Trim().Length > 0))
        {
            var ytd = gfc.RpfMan.GetFile<YtdFile>(path.Trim());
            if (ytd?.TextureDict?.Textures?.data_items == null) { Console.WriteLine("SKIP " + path); continue; }
            var dir = Path.Combine(a[3], Path.GetFileNameWithoutExtension(path.Trim()));
            Directory.CreateDirectory(dir);
            foreach (var t in ytd.TextureDict.Textures.data_items)
                File.WriteAllBytes(Path.Combine(dir, t.Name + ".dds"), DDSIO.GetDDSFile(t));
            Console.WriteLine($"OK {path} {ytd.TextureDict.Textures.data_items.Length}");
        }
    }

    // import <game> <list.txt of ytd paths> <origdir> <hddir>
    // Writes YTDs with the upscaled textures into <game>\mods\<root>.rpf (the mods copy must already exist).
    // Only textures whose HD .dds differs from the exported original are replaced.
    static void Import(string[] a)
    {
        GTA5Keys.LoadFromPath(a[1], false, null);
        var roots = new Dictionary<string, RpfFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in File.ReadAllLines(a[2]).Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            var rootName = path.Substring(0, path.IndexOf('\\'));
            if (!roots.TryGetValue(rootName, out var root))
            {
                var modPath = Path.Combine(a[1], "mods", rootName);
                if (!File.Exists(modPath)) throw new Exception("missing mods copy: " + modPath);
                root = new RpfFile(modPath, rootName);
                root.ScanStructure(s => { }, e => Console.Error.WriteLine("ERR " + e));
                roots[rootName] = root;
            }
            var rpfPath = path.Substring(0, path.LastIndexOf('\\')).ToLowerInvariant();
            var fileName = path.Substring(path.LastIndexOf('\\') + 1);
            var rpf = rpfPath == rootName.ToLowerInvariant() ? root : FindRpf(root, rpfPath);
            var entry = rpf?.Root.Files.FirstOrDefault(f => f.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
            if (entry == null) { Console.WriteLine("NOTFOUND " + path); continue; }
            var ytd = new YtdFile();
            ytd.Load(rpf.ExtractFile(entry), entry);
            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var list = new List<Texture>(); int replaced = 0;
            foreach (var t in ytd.TextureDict.Textures.data_items)
            {
                var hd = Path.Combine(a[4], baseName, t.Name + ".dds");
                var orig = Path.Combine(a[3], baseName, t.Name + ".dds");
                if (File.Exists(hd) && File.Exists(orig) && new FileInfo(hd).Length != new FileInfo(orig).Length)
                {
                    var nt = DDSIO.GetTexture(File.ReadAllBytes(hd));
                    nt.Name = t.Name; nt.NameHash = t.NameHash; nt.Usage = t.Usage; nt.UsageFlags = t.UsageFlags; nt.Unknown_32h = t.Unknown_32h;
                    list.Add(nt); replaced++;
                }
                else list.Add(t);
            }
            if (replaced == 0) { Console.WriteLine("UNCHANGED " + path); continue; }
            ytd.TextureDict.BuildFromTextureList(list);
            // NG re-encryption tables are not available: switch this rpf and its parents to OPEN (loaded via OpenIV.asi)
            RpfFile.EnsureValidEncryption(rpf, f => true, false);
            RpfFile.CreateFile(rpf.Root, fileName, ytd.Save(), true);
            Console.WriteLine($"OK {path} replaced {replaced}/{list.Count}");
        }
    }

    // hdd <game> <x> <y> <z> <radius> : hdTextureDist / lodDist stats of archetypes placed near a point
    static void Hdd(string[] a)
    {
        var gfc = InitCache(a[1]);
        var p = new Vector3(float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4]));
        float r = float.Parse(a[5]);
        var hd = new List<float>(); var lod = new List<float>(); var seen = new HashSet<uint>();
        var srcs = new Dictionary<string, int>(); // where the archetypes still below their lodDist come from
        foreach (var kv in gfc.YmapDict)
        {
            var node = gfc.GetMapNode(kv.Key);
            if (node != null && !Near(node.entitiesExtentsMin, node.entitiesExtentsMax, p, r)) continue;
            YmapFile y; try { y = gfc.RpfMan.GetFile<YmapFile>(kv.Value); } catch { continue; }
            if (y?.AllEntities == null) continue;
            foreach (var e in y.AllEntities)
            {
                if (Vector3.Distance(e.Position, p) > r || !seen.Add(e._CEntityDef.archetypeName)) continue;
                var arch = gfc.GetArchetype(e._CEntityDef.archetypeName);
                if (arch == null) continue;
                hd.Add(arch._BaseArchetypeDef.hdTextureDist); lod.Add(arch._BaseArchetypeDef.lodDist);
                if (arch._BaseArchetypeDef.hdTextureDist < arch._BaseArchetypeDef.lodDist)
                {
                    var src = arch.Ytyp?.RpfFileEntry?.Path ?? "?";
                    src = string.Join("\\", src.Split('\\').Take(src.StartsWith("mods") || src.StartsWith("update") ? 6 : 1));
                    srcs[src] = srcs.TryGetValue(src, out var c) ? c + 1 : 1;
                }
            }
        }
        foreach (var kv in srcs.OrderByDescending(k => k.Value).Take(15)) Console.WriteLine($"  {kv.Value,4}  {kv.Key}");
        string S(List<float> l) { l.Sort(); return l.Count == 0 ? "-" : $"min {l[0]:0} p25 {l[l.Count / 4]:0} median {l[l.Count / 2]:0} p75 {l[l.Count * 3 / 4]:0} max {l[^1]:0}"; }
        Console.WriteLine($"archetypes {hd.Count}\nhdTextureDist {S(hd)}\nlodDist       {S(lod)}");
    }

    // hdpatch <game> <factor> <dry|write> : raise hdTextureDist (= distance at which +hi textures load)
    // to min(lodDist, hd*factor) in every meta-format ytyp of the base x64*.rpf. dry reads the originals;
    // write edits <game>\mods\x64*.rpf copies (must exist). Skips ytyps with interiors (MLO) or PSO format.
    static void HdPatch(string[] a)
    {
        GTA5Keys.LoadFromPath(a[1], false, null);
        float factor = float.Parse(a[2]); bool write = a[3] == "write";
        // a[4]: optional list file of rpf paths relative to the game folder (e.g. update\x64\dlcpacks\patchday2ng\dlc.rpf);
        // default = every x64*.rpf at the root. Dry reads the mods copy if present, else the original.
        var rels = a.Length > 4 && File.Exists(a[4]) ? File.ReadAllLines(a[4]).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray()
                 : Directory.GetFiles(a[1], "x64*.rpf").Select(Path.GetFileName).OrderBy(f => f).ToArray();
        var excl = a.Length > 4 && !File.Exists(a[4]) ? a[4].Split(',') : Array.Empty<string>();
        foreach (var rel in rels)
        {
            var name = rel;
            if (excl.Contains(name, StringComparer.OrdinalIgnoreCase)) continue; // excluded roots
            var modPath = Path.Combine(a[1], "mods", rel);
            var path = write || File.Exists(modPath) ? modPath : Path.Combine(a[1], rel);
            if (!File.Exists(path)) { Console.WriteLine($"{name}: no mods copy"); continue; }
            var root = new RpfFile(path, Path.GetFileName(rel));
            root.ScanStructure(s => { }, e => { });
            int files = 0, changed = 0, archs = 0, skipped = 0;
            var stack = new Stack<RpfFile>(); stack.Push(root);
            while (stack.Count > 0)
            {
                var rpf = stack.Pop();
                if (rpf.Children != null) foreach (var c in rpf.Children) stack.Push(c);
                foreach (var ent in rpf.AllEntries.OfType<RpfFileEntry>().Where(e => e.Name.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    if (ent.Parent?.File != rpf) continue; // entries of nested rpfs are handled by their own rpf
                    files++;
                    var y = new YtypFile();
                    try { y.Load(rpf.ExtractFile(ent), ent); } catch { skipped++; continue; }
                    if (y.Meta == null) { skipped++; continue; } // PSO ytyp: left alone
                    // Edit hdTextureDist (offset 84) in place in the raw CBaseArchetypeDef (144 B) / CTimeArchetypeDef (160 B)
                    // structs, then write the Meta back unchanged otherwise. (YtypFile.Save() rebuilds the file and drops
                    // data such as dependencies: that crashed the game on 30/11.)
                    int n = 0;
                    foreach (var b in y.Meta.DataBlocks.Data)
                    {
                        int sz = b.StructureNameHash == MetaName.CBaseArchetypeDef ? 144 : b.StructureNameHash == MetaName.CTimeArchetypeDef ? 160 : 0;
                        if (sz == 0 || b.Data == null) continue;
                        for (int o = 0; o + sz <= b.Data.Length; o += sz)
                        {
                            float lod = BitConverter.ToSingle(b.Data, o + 8), hd = BitConverter.ToSingle(b.Data, o + 84);
                            float nv = Math.Min(lod, hd * factor);
                            if (nv > hd && nv < 20000) { BitConverter.GetBytes(nv).CopyTo(b.Data, o + 84); n++; }
                        }
                    }
                    if (n == 0) continue;
                    changed++; archs += n;
                    if (write)
                    {
                        int before = y.AllArchetypes?.Length ?? 0, deps = y.CMapTypes.dependencies.Count1;
                        RpfFile.EnsureValidEncryption(rpf, f => true, false);
                        var ne = RpfFile.CreateFile(rpf.Root, ent.Name, ResourceBuilder.Build(y.Meta, 2), true);
                        var chk = new YtypFile(); chk.Load(rpf.ExtractFile(ne), ne); // self-check: same content after the write
                        if ((chk.AllArchetypes?.Length ?? 0) != before || chk.CMapTypes.dependencies.Count1 != deps)
                            Console.WriteLine($"WARN {rpf.Path}\\{ent.Name}: archetypes {before}->{chk.AllArchetypes?.Length}, deps {deps}->{chk.CMapTypes.dependencies.Count1}");
                    }
                }
            }
            Console.WriteLine($"{name}: ytyp {files}, patched {changed} ({archs} archetypes), skipped {skipped}");
        }
    }

    // diag <game> <x> <y> <z> <radius> : per entity near a point, check that archetype, model and texture
    // dictionary exist in the loaded game index, and report the texture sizes actually stored.
    static void Diag(string[] a)
    {
        var gfc = InitCache(a[1]);
        var p = new Vector3(float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4]));
        float r = float.Parse(a[5]);
        var seen = new HashSet<uint>();
        foreach (var kv in gfc.YmapDict)
        {
            var node = gfc.GetMapNode(kv.Key);
            if (node != null && !Near(node.entitiesExtentsMin, node.entitiesExtentsMax, p, r)) continue;
            YmapFile y; try { y = gfc.RpfMan.GetFile<YmapFile>(kv.Value); } catch { continue; }
            if (y?.AllEntities == null) continue;
            foreach (var e in y.AllEntities)
            {
                float d = Vector3.Distance(e.Position, p);
                var an = e._CEntityDef.archetypeName;
                if (d > r || !seen.Add(an)) continue;
                var arch = gfc.GetArchetype(an);
                string name = arch?.Name ?? $"0x{an.Hash:X8}";
                if (arch == null) { Console.WriteLine($"{d,5:0}m {name}: ARCHETYPE MISSING (ymap {kv.Value.Path})"); continue; }
                uint dd = arch.DrawableDict.Hash;
                bool model = gfc.YdrDict.ContainsKey(an) || gfc.YftDict.ContainsKey(an) || (dd != 0 && gfc.YddDict.ContainsKey(dd));
                uint td = arch.TextureDict.Hash;
                string tex = "no txd";
                if (td != 0)
                {
                    if (!gfc.YtdDict.TryGetValue(td, out var te)) tex = $"TXD MISSING {arch.TextureDict}";
                    else
                    {
                        try
                        {
                            var ytd = gfc.RpfMan.GetFile<YtdFile>(te);
                            var t = ytd?.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
                            tex = $"{te.Path} ({t.Length} tex, max {(t.Length == 0 ? 0 : t.Max(x => Math.Max(x.Width, x.Height)))})";
                        }
                        catch (Exception ex) { tex = $"TXD UNREADABLE {te.Path}: {ex.Message}"; }
                    }
                }
                var lod = e._CEntityDef.lodLevel;
                if (!model || tex.Contains("MISSING") || tex.Contains("UNREADABLE") || d < 40)
                    Console.WriteLine($"{d,5:0}m {name} [{lod}] model:{(model ? "ok" : "MISSING")} hd {arch._BaseArchetypeDef.hdTextureDist:0}/lod {arch._BaseArchetypeDef.lodDist:0} | {tex}");
            }
        }
    }

    // get <game> <path inside game, e.g. update\update.rpf\common\data\dispatch.meta> <out file> (mods-aware read)
    static void Get(string[] a)
    {
        GTA5Keys.LoadFromPath(a[1], false, null);
        var rm = new RpfManager { EnableMods = !(a.Length > 4 && a[4] == "vanilla") }; // "vanilla": ignore the mods folder
        rm.Init(a[1], false, s => { }, e => { });
        var e = rm.GetEntry(a[2]) as RpfFileEntry ?? FindInModsRoot(a[1], a[2]) ?? throw new Exception("not found: " + a[2]);
        var data = e.File.ExtractFile(e);
        if (e is RpfResourceFileEntry re) data = ResourceBuilder.AddResourceHeader(re, ResourceBuilder.Compress(data)); // standalone RSC7 file
        File.WriteAllBytes(a[3], data);
        Console.WriteLine($"OK {e.Path} -> {a[3]} ({data.Length} bytes)");
    }

    // files that exist only in the mods folder (e.g. a new add-on dlcpack) are not in RpfManager's index: open directly
    static RpfFileEntry FindInModsRoot(string game, string path)
    {
        var parts = path.Split('\\');
        int i = Array.FindIndex(parts, p => p.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
        if (i < 0) return null;
        var rootRel = string.Join("\\", parts.Take(i + 1));
        var file = Path.Combine(game, "mods", rootRel);
        if (!File.Exists(file)) return null;
        var root = new RpfFile(file, rootRel); root.ScanStructure(s => { }, e => { });
        var st = new Stack<RpfFile>(); st.Push(root);
        while (st.Count > 0)
        {
            var r = st.Pop();
            var hit = r.AllEntries.OfType<RpfFileEntry>().FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
            if (r.Children != null) foreach (var c in r.Children) st.Push(c);
        }
        return null;
    }

    // put <game> <path inside mods copy, e.g. update\update.rpf\common\data\dispatch.meta> <in file>
    static void Put(string[] a)
    {
        GTA5Keys.LoadFromPath(a[1], false, null);
        var parts = a[2].Split('\\');
        int i = Array.FindIndex(parts, p => p.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase));
        var rootRel = string.Join("\\", parts.Take(i + 1));
        var root = new RpfFile(Path.Combine(a[1], "mods", rootRel), rootRel);
        root.ScanStructure(s => { }, e => { });
        var dirPath = string.Join("\\", parts.Take(parts.Length - 1)).ToLowerInvariant();
        var all = new List<RpfFile>(); var st = new Stack<RpfFile>(); st.Push(root);
        while (st.Count > 0) { var r = st.Pop(); all.Add(r); if (r.Children != null) foreach (var c in r.Children) st.Push(c); }
        var dir = all.SelectMany(r => r.AllEntries.OfType<RpfDirectoryEntry>()).FirstOrDefault(d => d.Path.Equals(dirPath, StringComparison.OrdinalIgnoreCase))
                  ?? all.FirstOrDefault(r => r.Path.Equals(dirPath, StringComparison.OrdinalIgnoreCase))?.Root  // target dir is a nested rpf's root
                  ?? throw new Exception("dir not found: " + dirPath);
        RpfFile.EnsureValidEncryption(dir.File, f => true, false);
        if (Directory.Exists(a[3]))   // put <game> <rpfdir>\* <localdir> [pattern] : every matching file of the folder into that rpf dir
        {
            int n = 0;
            foreach (var f in Directory.GetFiles(a[3], a.Length > 4 ? a[4] : "*").OrderBy(f => f))
            {
                RpfFile.CreateFile(dir, Path.GetFileName(f), File.ReadAllBytes(f), true);
                n++;
            }
            Console.WriteLine($"OK {n} files from {a[3]} -> mods\\{dirPath}");
            return;
        }
        RpfFile.CreateFile(dir, parts[^1], File.ReadAllBytes(a[3]), true);
        Console.WriteLine($"OK {a[3]} -> mods\\{a[2]}");
    }

    static YtdFile LoadYtdFile(string path)
    {
        var data = File.ReadAllBytes(path);
        var ytd = new YtdFile();
        RpfFile.LoadResourceFile(ytd, data, 13);
        return ytd;
    }

    // ytdmerge <base.ytd> <overlay.ytd> <vanilla.ytd> <out.ytd> : start from base, take from overlay every
    // texture that differs from vanilla (or is new). Used to combine two mods that both replace one ytd.
    static void YtdMerge(string[] a)
    {
        var b = LoadYtdFile(a[1]); var o = LoadYtdFile(a[2]); var v = LoadYtdFile(a[3]);
        string Sig(Texture t) => t == null ? "" : $"{t.Width}x{t.Height}:{t.Format}:{Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(DDSIO.GetDDSFile(t)))}";
        var vd = v.TextureDict.Textures.data_items.ToDictionary(t => t.NameHash, Sig);
        var list = b.TextureDict.Textures.data_items.ToDictionary(t => t.NameHash);
        int taken = 0;
        foreach (var t in o.TextureDict.Textures.data_items)
            if (!vd.TryGetValue(t.NameHash, out var vs) || vs != Sig(t)) { list[t.NameHash] = t; taken++; Console.WriteLine("  from overlay: " + t.Name); }
        b.TextureDict.BuildFromTextureList(list.Values.ToList());
        File.WriteAllBytes(a[4], b.Save());
        Console.WriteLine($"merged: base {b.TextureDict.Textures.data_items.Length - 0} textures, {taken} taken from overlay -> {a[4]}");
    }

    static RpfFile FindRpf(RpfFile r, string path)
    {
        if (r.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) return r;
        if (r.Children == null) return null;
        foreach (var c in r.Children) { var f = FindRpf(c, path); if (f != null) return f; }
        return null;
    }

    static int Main(string[] a)
    {
        switch (a.Length > 0 ? a[0] : "")
        {
            case "scan": Scan(a); return 0;
            case "export": Export(a); return 0;
            case "import": Import(a); return 0;
            case "hdd": Hdd(a); return 0;
            case "hdpatch": HdPatch(a); return 0;
            case "diag": Diag(a); return 0;
            case "ymaps": // ymaps <game> x y z r : which ymaps (and from which archive) place entities near a point
                {
                    var gfc = InitCache(a[1]);
                    var p = new Vector3(float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4])); float r = float.Parse(a[5]);
                    foreach (var kv in gfc.YmapDict)
                    {
                        var node = gfc.GetMapNode(kv.Key);
                        if (node != null && !Near(node.entitiesExtentsMin, node.entitiesExtentsMax, p, r)) continue;
                        YmapFile y; try { y = gfc.RpfMan.GetFile<YmapFile>(kv.Value); } catch (Exception ex) { Console.WriteLine($"UNREADABLE {kv.Value.Path}: {ex.Message}"); continue; }
                        int n = y?.AllEntities?.Count(e => Vector3.Distance(e.Position, p) <= r) ?? 0;
                        int miss = y?.AllEntities?.Count(e => Vector3.Distance(e.Position, p) <= r && gfc.GetArchetype(e._CEntityDef.archetypeName) == null) ?? 0;
                        if (n > 0) Console.WriteLine($"{n,4} ent ({miss} no archetype)  {kv.Value.Path}");
                    }
                    return 0;
                }
            case "ymapents": // ymapents <game> <pathRegex> : entity count + most used archetypes of each loaded ymap whose path matches
                {
                    var gfc = InitCache(a[1]);
                    var rx = new System.Text.RegularExpressions.Regex(a[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    foreach (var kv in gfc.YmapDict.Where(k => rx.IsMatch(k.Value.Path)).OrderBy(k => k.Value.Path))
                    {
                        YmapFile y; try { y = gfc.RpfMan.GetFile<YmapFile>(kv.Value); } catch { continue; }
                        var ents = y?.AllEntities ?? new YmapEntityDef[0];
                        var top = ents.GroupBy(e => JenkIndex.GetString(e._CEntityDef.archetypeName) ?? e._CEntityDef.archetypeName.ToString())
                                      .OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key}x{g.Count()}");
                        Console.WriteLine($"{ents.Length,5} ent  {System.IO.Path.GetFileName(kv.Value.Path),-28} {string.Join(" ", top)}");
                    }
                    return 0;
                }
            case "ymapempty": // ymapempty <in.ymap> <out.ymap> : same ymap with no entities (removes a mod's prop layer without touching its archive list)
                {
                    var y = new YmapFile();
                    RpfFile.LoadResourceFile(y, File.ReadAllBytes(a[1]), 2);
                    int n = y.AllEntities?.Length ?? 0;
                    foreach (var e in (y.AllEntities ?? new YmapEntityDef[0]).ToArray()) y.RemoveEntity(e);
                    y.CalcFlags(); y.CalcExtents();
                    File.WriteAllBytes(a[2], y.Save());
                    var check = new YmapFile(); RpfFile.LoadResourceFile(check, File.ReadAllBytes(a[2]), 2);
                    Console.WriteLine($"{Path.GetFileName(a[1])}: {n} -> {check.AllEntities?.Length ?? 0} entities");
                    return 0;
                }
            case "mlo": // mlo <game> x y z r <regex> : world positions of MLO interior entities (archetype name matches regex) near a point
                {
                    var gfc = InitCache(a[1]);
                    var p = new Vector3(float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4])); float r = float.Parse(a[5]);
                    var rx = new System.Text.RegularExpressions.Regex(a[6], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    foreach (var kv in gfc.YmapDict)
                    {
                        var node = gfc.GetMapNode(kv.Key);
                        if (node != null && !Near(node.entitiesExtentsMin, node.entitiesExtentsMax, p, r)) continue;
                        YmapFile y; try { y = gfc.RpfMan.GetFile<YmapFile>(kv.Value); } catch { continue; }
                        if (y?.AllEntities == null) continue;
                        foreach (var e in y.AllEntities.Where(e => e.IsMlo && Vector3.Distance(e.Position, p) <= r))
                        {
                            if (!(gfc.GetArchetype(e._CEntityDef.archetypeName) is MloArchetype mlo) || mlo.entities == null) continue;
                            Console.WriteLine($"MLO {mlo.Name} at {e.Position} from {kv.Value.Path}");
                            for (int i = 0; i < mlo.entities.Length; i++)
                            {
                                var ce = mlo.entities[i]._Data;
                                string name = JenkIndex.GetString(ce.archetypeName) ?? ce.archetypeName.ToString();
                                if (!rx.IsMatch(name)) continue;
                                var w = e.Position + Vector3.Transform(ce.position, e.Orientation);   // same as CodeWalker's MLO child placement
                                string room = mlo.rooms?.FirstOrDefault(rm => rm.AttachedObjects != null && rm.AttachedObjects.Contains((uint)i))?.RoomName ?? "?";
                                Console.WriteLine($"  {name,-28} {w.X:0.00} {w.Y:0.00} {w.Z:0.00}  room={room}");
                            }
                        }
                    }
                    return 0;
                }
            case "vehlist": // vehlist <game> <regex> : model names of all loaded vehicles matching regex
                {
                    GTA5Keys.LoadFromPath(a[1], false, null);
                    var gfc = new GameFileCache(2L << 30, 3600, a[1], false, "zzz_all", true, "Installers;_CommonRedist;Backups");
                    gfc.LoadPeds = false; gfc.LoadAudio = false; gfc.LoadArchetypes = false;
                    gfc.Init(s => { }, e => { });
                    var rx = new System.Text.RegularExpressions.Regex(a[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (a.Length > 3 && a[3] == "class") // one "name,vehicleClass" per line
                        foreach (var v in gfc.VehiclesInitDict.Values.Where(v => v.modelName != null && rx.IsMatch(v.modelName)).GroupBy(v => v.modelName.ToLowerInvariant()).Select(g => g.Last()))
                            Console.WriteLine($"{v.modelName},{v.vehicleClass}");
                    else
                        Console.WriteLine(string.Join(", ", gfc.VehiclesInitDict.Values.Select(v => v.modelName).Where(n => n != null && rx.IsMatch(n)).Distinct().OrderBy(n => n)));
                    return 0;
                }
            case "flatydr": // flatydr <game> <nameRegex> : small vanilla ydr with few vertices (flat decal templates)
                {
                    GTA5Keys.LoadFromPath(a[1], false, null);
                    var rm = new RpfManager { EnableMods = false }; rm.Init(a[1], false, s => { }, e => { });
                    var rx = new System.Text.RegularExpressions.Regex(a[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    foreach (var e in rm.AllRpfs.SelectMany(r => r.AllEntries).OfType<RpfResourceFileEntry>()
                                 .Where(e => e.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) && rx.IsMatch(e.Name) && e.FileSize < 40000))
                    {
                        YdrFile y; try { y = rm.GetFile<YdrFile>(e); } catch { continue; }
                        var geos = y?.Drawable?.DrawableModels?.High?.SelectMany(m => m.Geometries ?? new DrawableGeometry[0]).ToArray();
                        if (geos == null || geos.Length != 1) continue;
                        var g = geos[0]; int nv = (int)(g.VerticesCount);
                        if (nv > 8) continue;
                        Console.WriteLine($"{nv,3}v {g.Shader?.Name.ToString(),-24} {e.Path}");
                    }
                    return 0;
                }
            case "ydr2xml": // ydr2xml <game> <path> <outdir> : CodeWalker XML (+ textures) of one ydr
                {
                    GTA5Keys.LoadFromPath(a[1], false, null);
                    var rm = new RpfManager { EnableMods = false }; rm.Init(a[1], false, s => { }, e => { });
                    var e = rm.GetEntry(a[2]) as RpfFileEntry ?? throw new Exception("not found");
                    var y = rm.GetFile<YdrFile>(e); Directory.CreateDirectory(a[3]);
                    File.WriteAllText(Path.Combine(a[3], Path.GetFileNameWithoutExtension(e.Name) + ".ydr.xml"), YdrXml.GetXml(y, a[3]));
                    Console.WriteLine("OK"); return 0;
                }
            case "xml2bin": // xml2bin <in.xml> <out> <Ydr|Ytd|RSC|PSO> : CodeWalker XML -> game file (dds read from the xml's folder)
                {
                    var doc = new System.Xml.XmlDocument(); doc.Load(a[1]);
                    var data = XmlMeta.GetData(doc, Enum.Parse<MetaFormat>(a[3]), Path.GetDirectoryName(Path.GetFullPath(a[1])))
                               ?? throw new Exception("conversion failed: " + a[1]);
                    File.WriteAllBytes(a[2], data); Console.WriteLine($"OK {a[2]} ({data.Length} bytes)"); return 0;
                }
            case "rpfinfo": // rpfinfo <game> <file.rpf> : entries of a standalone rpf + content check of ytd / ydr / ytyp
                {
                    GTA5Keys.LoadFromPath(a[1], false, null);
                    var root = new RpfFile(Path.GetFullPath(a[2]), Path.GetFileName(a[2])); root.ScanStructure(s => { }, e => Console.WriteLine("ERR " + e));
                    var st = new Stack<RpfFile>(); st.Push(root);
                    while (st.Count > 0)
                    {
                        var r = st.Pop();
                        foreach (var e in r.AllEntries.OfType<RpfFileEntry>())
                        {
                            string info = "";
                            try
                            {
                                var data = r.ExtractFile(e);
                                if (e.Name.EndsWith(".ytd")) { var y = new YtdFile(); y.Load(data, e); info = $"{y.TextureDict?.Textures?.Count} tex, first {y.TextureDict?.Textures?.data_items?[0]?.Name} {y.TextureDict?.Textures?.data_items?[0]?.Width}x{y.TextureDict?.Textures?.data_items?[0]?.Height} {y.TextureDict?.Textures?.data_items?[0]?.Format}"; }
                                else if (e.Name.EndsWith(".ydr")) { var y = new YdrFile(); y.Load(data, e); var sh = y.Drawable?.ShaderGroup?.Shaders?.data_items?[0]; info = $"{sh?.Name} tex={(sh?.ParametersList?.Parameters?.FirstOrDefault(p => p.Data is TextureBase)?.Data as TextureBase)?.Name} r={y.Drawable?.BoundingSphereRadius:0.000}"; }
                                else if (e.Name.EndsWith(".ytyp")) { var y = new YtypFile(); y.Load(data, e); info = $"{y.AllArchetypes?.Length} archetypes, first {y.AllArchetypes?[0]?.Name} txd={y.AllArchetypes?[0]?._BaseArchetypeDef.textureDictionary}"; }
                            }
                            catch (Exception ex) { info = "LOAD FAILED " + ex.Message; }
                            Console.WriteLine($"{e.Path} {e.FileSize} {info}");
                        }
                        if (r.Children != null) foreach (var c in r.Children) st.Push(c);
                    }
                    return 0;
                }
            case "mkrpf": // mkrpf <srcFolder> <outDir> <name.rpf> : new OPEN rpf mirroring the folder; sub-folders named *.rpf become nested rpfs
                {
                    var root = RpfFile.CreateNew(a[2], a[3]);
                    void Fill(RpfDirectoryEntry dir, string src)
                    {
                        foreach (var f in Directory.GetFiles(src)) RpfFile.CreateFile(dir, Path.GetFileName(f), File.ReadAllBytes(f));
                        foreach (var d in Directory.GetDirectories(src))
                        {
                            var n = Path.GetFileName(d);
                            if (n.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)) Fill(RpfFile.CreateNew(dir, n).Root, d);
                            else Fill(RpfFile.CreateDirectory(dir, n), d);
                        }
                    }
                    Fill(root.Root, a[1]);
                    Console.WriteLine("OK " + Path.Combine(a[2], a[3])); return 0;
                }
            case "get": Get(a); return 0;
            case "put": Put(a); return 0;
            case "ytdmerge": YtdMerge(a); return 0;
            case "bakestickers": return Bake.Run(a); // bakestickers <game> <Stickers.txt> <StickerList.txt> <outRpfDir> <outXmlDir> <archetypes.xml> <StickerBaked.txt>
            default: Console.WriteLine("usage: scan|export ..."); return 1;
        }
    }
}
