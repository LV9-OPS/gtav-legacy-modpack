// bakestickers: turns the stickers placed in game (scripts\Stickers.txt) into props that follow the real car body.
// For each sticker: the car's high-detail mesh (painted parts only) is clipped by the sticker's box, the cut triangles
// get the sticker texture by planar projection, one ydr per car bone (so a door sticker opens with the door).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;
using SharpDX;

static class Bake
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly float[] Sizes = { 0.20f, 0.45f, 0.90f };   // same widths as build.ps1 (_s, _m, _l)
    const float DepthIn = 0.18f, DepthOut = 0.10f;              // box depth around the placement point (into / out of the body)
    const float Lift = 0.003f;                                  // baked surface sits 3 mm above the paint (no z-fighting)

    struct V { public Vector3 L; public Vector3 N; }            // L = sticker-local position, N = vehicle-space normal

    // bakestickers <game> <Stickers.txt> <StickerList.txt> <outRpfDir> <outXmlDir> <archetypes.xml> <StickerBaked.txt>
    public static int Run(string[] a)
    {
        string game = a[1], rpfDir = a[4], xmlDir = a[5];
        Directory.CreateDirectory(rpfDir); Directory.CreateDirectory(xmlDir);
        var aspect = File.ReadAllLines(a[3]).Select(l => l.Split('|')).Where(p => p.Length == 3)
                         .ToDictionary(p => p[0], p => float.Parse(p[2], Inv) / float.Parse(p[1], Inv));
        var lines = File.Exists(a[2]) ? File.ReadAllLines(a[2]).Select(l => l.Trim()).Where(l => l.Length > 0).Distinct().ToList() : new List<string>();
        var arch = new StringBuilder(); var map = new List<string>();
        if (lines.Count == 0) { File.WriteAllText(a[6], ""); File.WriteAllLines(a[7], map); Console.WriteLine("OK 0 sticker"); return 0; }

        GTA5Keys.LoadFromPath(game, false, null);
        var gfc = new GameFileCache(2L << 30, 3600, game, false, "zzz_all", true, "Installers;_CommonRedist;Backups");
        gfc.LoadVehicles = false; gfc.LoadPeds = false; gfc.LoadAudio = false; gfc.LoadArchetypes = false;
        gfc.Init(s => { }, e => { });
        var paint = new HashSet<uint>();
        foreach (var k in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9" })
            foreach (var s in new[] { "", "_enveff", "_lvr", "_emissive", "_enveff_emissive", "_damage", "_lvr_emissive" })
                paint.Add(JenkHash.GenHash("vehicle_paint" + k + s));
        var cars = new Dictionary<uint, YftFile>();
        int done = 0, failed = 0;

        foreach (var line in lines)
        {
            var f = line.Split('|');
            if (f.Length != 10 || !aspect.ContainsKey(f[2])) { Console.WriteLine("SKIP bad line: " + line); failed++; continue; }
            uint model = unchecked((uint)int.Parse(f[0], Inv));
            int size = Math.Clamp(int.Parse(f[3], Inv), 0, Sizes.Length - 1);
            float hw = Sizes[size] / 2, hh = hw * aspect[f[2]];
            var C = new Vector3(F(f[4]), F(f[5]), F(f[6]));
            float rx = MathUtil.DegreesToRadians(F(f[7])), ry = MathUtil.DegreesToRadians(F(f[8])), rz = MathUtil.DegreesToRadians(F(f[9]));
            // same rotation as ATTACH_ENTITY_TO_ENTITY order 2 = Rz * Rx * Ry (checked against StickerEditor's basis -> euler formula)
            var X = Col(0, rx, ry, rz); var Y = Col(1, rx, ry, rz); var Z = Col(2, rx, ry, rz);

            if (!cars.TryGetValue(model, out var yft)) { yft = LoadCar(gfc, model); cars[model] = yft; }
            var drw = yft?.Fragment?.Drawable;
            if (drw == null) { Console.WriteLine($"SKIP car model {model} not found: {line}"); failed++; continue; }
            var bones = drw.Skeleton?.Bones?.Items;
            var models = drw.DrawableModels?.High ?? drw.DrawableModels?.Med;

            var groups = new Dictionary<int, List<V[]>>();   // bone index -> clipped polygons
            foreach (var m in models ?? new DrawableModel[0])
            {
                // rigid model: vertices in its bone's frame. Skinned model (doors, bonnet... on many cars): vertices in car space, bone per vertex
                bool skin = m.HasSkin != 0;
                int bi = skin ? 0 : m.BoneIndex;
                Matrix B = (!skin && bones != null && bi < bones.Length) ? bones[bi].AbsTransform : Matrix.Identity;
                foreach (var g in m.Geometries ?? new DrawableGeometry[0])
                {
                    if (g.Shader == null || !paint.Contains(g.Shader.Name.Hash)) continue;
                    var vd = g.VertexData; var idx = g.IndexBuffer?.Indices; if (vd?.Info == null || idx == null) continue;
                    var nt = vd.Info.GetComponentType(3);
                    var P = new V[vd.VertexCount]; var vb = new int[vd.VertexCount];
                    if (skin)
                        for (int i = 0; i < vb.Length; i++)
                        {
                            Color w = vd.GetColour(i, 1), ix = vd.GetUByte4(i, 2);   // strongest blend weight -> its bone
                            int k = w.R >= w.G && w.R >= w.B && w.R >= w.A ? ix.R : w.G >= w.B && w.G >= w.A ? ix.G : w.B >= w.A ? ix.B : ix.A;
                            vb[i] = g.BoneIds != null && k < g.BoneIds.Length ? g.BoneIds[k] : k;
                        }
                    else for (int i = 0; i < vb.Length; i++) vb[i] = bi;
                    for (int i = 0; i < P.Length; i++)
                    {
                        var p = Vector3.TransformCoordinate(vd.GetVector3(i, 0), B) - C;
                        var n = nt == VertexComponentType.Float3 ? vd.GetVector3(i, 3) : nt == VertexComponentType.RGBA8SNorm ? (Vector3)vd.GetRGBA8SNorm(i, 3) : -Y;
                        n = Vector3.Normalize(Vector3.TransformNormal(n, B));
                        P[i] = new V { L = new Vector3(Vector3.Dot(p, X), Vector3.Dot(p, Y), Vector3.Dot(p, Z)), N = n };
                    }
                    for (int t = 0; t + 2 < idx.Length; t += 3)
                    {
                        V a0 = P[idx[t]], a1 = P[idx[t + 1]], a2 = P[idx[t + 2]];
                        if (Vector3.Dot(a0.N + a1.N + a2.N, Y) > -0.75f) continue;   // must face the sticker (outward = -Y)
                        var poly = new List<V> { a0, a1, a2 };
                        poly = Clip(poly, 0, -hw, +1); poly = Clip(poly, 0, hw, -1);
                        poly = Clip(poly, 2, -hh, +1); poly = Clip(poly, 2, hh, -1);
                        poly = Clip(poly, 1, -DepthOut, +1); poly = Clip(poly, 1, DepthIn, -1);
                        if (poly.Count < 3) continue;
                        int tb = vb[idx[t]];
                        if (!groups.TryGetValue(tb, out var gl)) groups[tb] = gl = new List<V[]>();
                        gl.Add(poly.ToArray());
                    }
                }
            }
            if (groups.Count == 0) { Console.WriteLine("SKIP no painted body under the sticker: " + line); failed++; continue; }

            string key = Fnv(line).ToString("x8"); int gi = 0;
            foreach (var kv in groups)
            {
                string name = $"stkb_{key}_{gi++}";
                Matrix B = (bones != null && kv.Key < bones.Length) ? bones[kv.Key].AbsTransform : Matrix.Identity;
                Matrix Binv = Matrix.Invert(B);
                string boneName = bones != null && kv.Key < bones.Length ? bones[kv.Key].Name : "chassis";
                var verts = new List<string>(); var tris = new List<int>();
                Vector3 mn = new Vector3(float.MaxValue), mx = new Vector3(float.MinValue);
                foreach (var poly in kv.Value)
                {
                    int b0 = verts.Count;
                    foreach (var v in poly)
                    {
                        var world = C + X * v.L.X + Y * v.L.Y + Z * v.L.Z + v.N * Lift;   // vehicle space
                        var p = Vector3.TransformCoordinate(world, Binv);
                        var n = Vector3.Normalize(Vector3.TransformNormal(v.N, Binv));
                        float u = 0.5f + v.L.X / (2 * hw), w = 0.5f - v.L.Z / (2 * hh);
                        verts.Add($"{S(p.X)} {S(p.Y)} {S(p.Z)}   {S(n.X)} {S(n.Y)} {S(n.Z)}   255 255 255 255   {S(u)} {S(w)}");
                        mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
                    }
                    for (int k = 1; k + 1 < poly.Length; k++) { tris.Add(b0); tris.Add(b0 + k); tris.Add(b0 + k + 1); }
                }
                if (verts.Count > 65000) { Console.WriteLine("SKIP too many vertices: " + line); continue; }
                var ctr = (mn + mx) / 2; float rad = (mx - mn).Length() / 2;
                string xml = Ydr(name, "stk_" + f[2], mn, mx, ctr, rad, verts, tris);
                string xf = Path.Combine(xmlDir, name + ".ydr.xml"); File.WriteAllText(xf, xml);
                var doc = new System.Xml.XmlDocument(); doc.LoadXml(xml);
                var data = XmlMeta.GetData(doc, MetaFormat.Ydr, xmlDir) ?? throw new Exception("ydr build failed: " + name);
                File.WriteAllBytes(Path.Combine(rpfDir, name + ".ydr"), data);
                arch.Append($@"  <Item type=""CBaseArchetypeDef"">
   <lodDist value=""80"" /><flags value=""0"" /><specialAttribute value=""0"" />
   <bbMin x=""{S(mn.X)}"" y=""{S(mn.Y)}"" z=""{S(mn.Z)}"" /><bbMax x=""{S(mx.X)}"" y=""{S(mx.Y)}"" z=""{S(mx.Z)}"" />
   <bsCentre x=""{S(ctr.X)}"" y=""{S(ctr.Y)}"" z=""{S(ctr.Z)}"" /><bsRadius value=""{S(rad)}"" /><hdTextureDist value=""20"" />
   <name>{name}</name><textureDictionary>stickers_txd</textureDictionary><clipDictionary /><drawableDictionary /><physicsDictionary />
   <assetType>ASSET_TYPE_DRAWABLE</assetType><assetName>{name}</assetName><extensions />
  </Item>
");
                map.Add($"{line}\t{name}\t{boneName}");
                Console.WriteLine($"baked {name} bone={boneName} tris={tris.Count / 3}");
            }
            done++;
        }
        File.WriteAllText(a[6], arch.ToString());
        File.WriteAllLines(a[7], map);
        Console.WriteLine($"OK {done} baked, {failed} skipped");
        return 0;
    }

    static YftFile LoadCar(GameFileCache gfc, uint model)
    {
        var e = gfc.GetYftEntry(model);
        if (e == null) return null;
        var hi = gfc.GetYftEntry(JenkHash.GenHash(Path.GetFileNameWithoutExtension(e.Name).ToLowerInvariant() + "_hi"));   // high-detail body when the car has one
        try { return gfc.RpfMan.GetFile<YftFile>(hi ?? e); } catch { return hi != null ? gfc.RpfMan.GetFile<YftFile>(e) : null; }
    }

    // keeps the part of the polygon where sign * (coord[axis] - d) >= 0
    static List<V> Clip(List<V> poly, int axis, float d, int sign)
    {
        var o = new List<V>(poly.Count + 2);
        for (int i = 0; i < poly.Count; i++)
        {
            V p = poly[i], q = poly[(i + 1) % poly.Count];
            float dp = sign * (Get(p.L, axis) - d), dq = sign * (Get(q.L, axis) - d);
            if (dp >= 0) o.Add(p);
            if ((dp >= 0) != (dq >= 0))
            {
                float t = dp / (dp - dq);
                o.Add(new V { L = Vector3.Lerp(p.L, q.L, t), N = Vector3.Normalize(Vector3.Lerp(p.N, q.N, t)) });
            }
        }
        return o;
    }
    static float Get(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    // column c (image of local axis c) of M = Rz * Rx * Ry, written out so it cannot mix with SharpDX's row-vector matrices
    static Vector3 Col(int c, float rx, float ry, float rz)
    {
        float sa = (float)Math.Sin(rx), ca = (float)Math.Cos(rx), sb = (float)Math.Sin(ry), cb = (float)Math.Cos(ry), sc = (float)Math.Sin(rz), cc = (float)Math.Cos(rz);
        // M = Rz * Rx * Ry with column vectors
        switch (c)
        {
            case 0: return new Vector3(cc * cb - sc * sa * sb, sc * cb + cc * sa * sb, -ca * sb);
            case 1: return new Vector3(-sc * ca, cc * ca, sa);
            default: return new Vector3(cc * sb + sc * sa * cb, sc * sb - cc * sa * cb, ca * cb);
        }
    }

    static float F(string s) => float.Parse(s, Inv);
    static string S(float v) => v.ToString("0.######", Inv);
    static uint Fnv(string s) { uint h = 2166136261; foreach (var b in Encoding.UTF8.GetBytes(s)) { h ^= b; h *= 16777619; } return h; }

    static string Ydr(string name, string tex, Vector3 mn, Vector3 mx, Vector3 c, float r, List<string> verts, List<int> tris)
    {
        var ib = new StringBuilder();
        for (int i = 0; i < tris.Count; i++) ib.Append(i % 24 == 0 ? "\n       " : " ").Append(tris[i]);
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<Drawable>
 <Name>{name}.#dr</Name>
 <BoundingSphereCenter x=""{S(c.X)}"" y=""{S(c.Y)}"" z=""{S(c.Z)}"" />
 <BoundingSphereRadius value=""{S(r)}"" />
 <BoundingBoxMin x=""{S(mn.X)}"" y=""{S(mn.Y)}"" z=""{S(mn.Z)}"" />
 <BoundingBoxMax x=""{S(mx.X)}"" y=""{S(mx.Y)}"" z=""{S(mx.Z)}"" />
 <LodDistHigh value=""80"" />
 <LodDistMed value=""80"" />
 <LodDistLow value=""80"" />
 <LodDistVlow value=""80"" />
 <FlagsHigh value=""4"" />
 <FlagsMed value=""0"" />
 <FlagsLow value=""0"" />
 <FlagsVlow value=""0"" />
 <ShaderGroup>
  <Shaders>
   <Item>
    <Name>default</Name>
    <FileName>alpha.sps</FileName>
    <RenderBucket value=""1"" />
    <Parameters>
     <Item name=""DiffuseSampler"" type=""Texture"">
      <Name>{tex}</Name>
     </Item>
     <Item name=""matMaterialColorScale"" type=""Vector"" x=""1"" y=""0"" z=""0"" w=""1"" />
     <Item name=""HardAlphaBlend"" type=""Vector"" x=""1"" y=""0"" z=""0"" w=""0"" />
     <Item name=""useTessellation"" type=""Vector"" x=""0"" y=""0"" z=""0"" w=""0"" />
     <Item name=""wetnessMultiplier"" type=""Vector"" x=""1"" y=""0"" z=""0"" w=""0"" />
     <Item name=""globalAnimUV1"" type=""Vector"" x=""0"" y=""1"" z=""0"" w=""0"" />
     <Item name=""globalAnimUV0"" type=""Vector"" x=""1"" y=""0"" z=""0"" w=""0"" />
    </Parameters>
   </Item>
  </Shaders>
 </ShaderGroup>
 <DrawableModelsHigh>
  <Item>
   <RenderMask value=""255"" />
   <Flags value=""0"" />
   <HasSkin value=""0"" />
   <BoneIndex value=""0"" />
   <Unknown1 value=""0"" />
   <Geometries>
    <Item>
     <ShaderIndex value=""0"" />
     <BoundingBoxMin x=""{S(mn.X)}"" y=""{S(mn.Y)}"" z=""{S(mn.Z)}"" w=""{S(mn.X)}"" />
     <BoundingBoxMax x=""{S(mx.X)}"" y=""{S(mx.Y)}"" z=""{S(mx.Z)}"" w=""{S(mx.X)}"" />
     <VertexBuffer>
      <Flags value=""0"" />
      <Layout type=""GTAV1"">
       <Position />
       <Normal />
       <Colour0 />
       <TexCoord0 />
      </Layout>
      <Data>
       {string.Join("\n       ", verts)}
      </Data>
     </VertexBuffer>
     <IndexBuffer>
      <Data>{ib}
      </Data>
     </IndexBuffer>
    </Item>
   </Geometries>
  </Item>
 </DrawableModelsHigh>
 <Lights />
</Drawable>
";
    }
}
