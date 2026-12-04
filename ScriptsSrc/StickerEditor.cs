// StickerEditor (02/12/2026): stickers stuck anywhere on a car.
//  On foot next to a car: * (key left of Enter on AZERTY, \ on QWERTY, Keys.Oem5) or LB + D-pad right (controller) opens the editor, aim the camera at the body:
//  the sticker previews where you look.
//    Left / Right : design     Up / Down : size     Z / X (LB / RB) : rotate     Enter (A) : stick
//    Backspace (X) : remove the sticker you aim at     * (B) : close   (² = TrainerV door key; Home = Rockstar overlay; F1/F2 = R* Editor; F5 = ImmersiveSantos; F8/F9/F11 = ImmersiveHUD; End / Delete / Insert / PageUp / PageDown = TrainerV or ImmersiveHUD)
//  Saved per car (model + plate) in scripts\Stickers.txt, put back on the car whenever it is near.
//  Models come from the "stickers" dlcpack (Tools\stickers\build.ps1), design list in scripts\StickerList.txt.
//  A new sticker is a flat preview. "Stickers - cuire.cmd" (game closed) bakes it onto the real body mesh: scripts\StickerBaked.txt
//  lists the baked props (exact Stickers.txt line -> model -> car bone), used instead of the flat one when present.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;

public class StickerEditor : Script
{
    class St { public string Design; public int Size; public Vector3 Off, Rot; }
    static readonly string[] SizeName = { "s", "m", "l" }, SizeLabel = { "petit", "moyen", "grand" };
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const int MaxPerCar = 40;
    readonly List<string> designs = new List<string>();
    readonly Dictionary<string, List<St>> saved = new Dictionary<string, List<St>>();   // key = model hash|plate
    readonly Dictionary<int, List<Prop>> shown = new Dictionary<int, List<Prop>>();      // vehicle handle -> its sticker props
    readonly Dictionary<string, List<(string model, string bone)>> baked = new Dictionary<string, List<(string, string)>>();
    readonly string listFile, saveFile;
    bool bakeHintShown;
    bool open, kb; Vehicle target; Prop preview; string previewModel; int design, size = 1, nextScan; float roll;
    readonly HashSet<Keys> down = new HashSet<Keys>();

    public StickerEditor()
    {
        listFile = Path.Combine(BaseDirectory, "StickerList.txt");
        saveFile = Path.Combine(BaseDirectory, "Stickers.txt");
        if (File.Exists(listFile))
            foreach (var l in File.ReadAllLines(listFile)) { var n = l.Split('|')[0].Trim(); if (n.Length > 0) designs.Add(n); }
        Load();
        string bakedFile = Path.Combine(BaseDirectory, "StickerBaked.txt");
        if (File.Exists(bakedFile))
            foreach (var l in File.ReadAllLines(bakedFile))
            {
                var f = l.Split('\t');
                if (f.Length != 3) continue;
                if (!baked.TryGetValue(f[0], out var parts)) baked[f[0]] = parts = new List<(string, string)>();
                parts.Add((f[1], f[2]));
            }
        Tick += OnTick;
        Aborted += (s, e) => { DropPreview(); foreach (var l in shown.Values) foreach (var p in l) if (p.Exists()) p.Delete(); };
    }

    static string Key(Vehicle v) => v.Model.Hash + "|" + Function.Call<string>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT, v).Trim();
    static string ModelName(St s) => $"stk_{s.Design}_{SizeName[s.Size]}";

    void Load()
    {
        if (!File.Exists(saveFile)) return;
        foreach (var l in File.ReadAllLines(saveFile))
        {
            var f = l.Split('|');
            if (f.Length != 10) continue;
            try
            {
                float F(int i) => float.Parse(f[i], Inv);
                var s = new St { Design = f[2], Size = int.Parse(f[3]), Off = new Vector3(F(4), F(5), F(6)), Rot = new Vector3(F(7), F(8), F(9)) };
                string k = f[0] + "|" + f[1];
                if (!saved.ContainsKey(k)) saved[k] = new List<St>();
                saved[k].Add(s);
            }
            catch { }
        }
    }

    // the saved line is also the key of the baked props (GtaTex bakestickers reads the same text)
    static string LineOf(string k, St s)
    {
        string N(float v) => v.ToString("0.####", Inv);
        return $"{k}|{s.Design}|{s.Size}|{N(s.Off.X)}|{N(s.Off.Y)}|{N(s.Off.Z)}|{N(s.Rot.X)}|{N(s.Rot.Y)}|{N(s.Rot.Z)}";
    }

    void Save()
    {
        try
        {
            File.WriteAllLines(saveFile, saved.SelectMany(kv => kv.Value.Select(s => LineOf(kv.Key, s))));
        }
        catch (Exception ex) { GTA.UI.Notification.Show("Stickers : sauvegarde impossible (" + ex.Message + ")"); }
    }

    static Prop Spawn(string model, Vector3 at)
    {
        var m = new Model(model);
        if (!m.IsInCdImage || !m.Request(2000)) return null;
        var p = World.CreateProp(m, at, false, false);
        m.MarkAsNoLongerNeeded();
        if (p == null) return null;
        p.IsCollisionEnabled = false;
        return p;
    }

    static void Attach(Prop p, Vehicle v, Vector3 off, Vector3 rot) =>
        Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, p, v, 0, off.X, off.Y, off.Z, rot.X, rot.Y, rot.Z, false, false, false, false, 2, true, 0);

    void Decorate(Vehicle v, string k)
    {
        var list = new List<Prop>();
        foreach (var s in saved[k])
        {
            // baked: one prop per car bone, vertices already in that bone's frame -> zero offset
            if (baked.TryGetValue(LineOf(k, s), out var parts) && parts.All(t => new Model(t.model).IsInCdImage))
                foreach (var (model, bone) in parts)
                {
                    var b = Spawn(model, v.Position + Vector3.WorldUp * 3f);
                    if (b == null) continue;
                    int bi = Math.Max(0, Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, bone));
                    Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, b, v, bi, 0f, 0f, 0f, 0f, 0f, 0f, false, false, false, false, 2, true, 0);
                    list.Add(b);
                }
            else { var p = Spawn(ModelName(s), v.Position + Vector3.WorldUp * 3f); if (p != null) { Attach(p, v, s.Off, s.Rot); list.Add(p); } }
        }
        shown[v.Handle] = list;
    }

    void Undecorate(int handle)
    {
        if (!shown.TryGetValue(handle, out var list)) return;
        foreach (var p in list) if (p.Exists()) p.Delete();
        shown.Remove(handle);
    }

    // put saved stickers on nearby cars, remove them from cars that left
    void Scan()
    {
        var me = Game.Player.Character;
        foreach (var h in shown.Keys.ToList())
        {
            var v = Entity.FromHandle(h) as Vehicle;
            if (v == null || !v.Exists() || v.Position.DistanceTo(me.Position) > 150f) Undecorate(h);
        }
        foreach (var v in World.GetNearbyVehicles(me.Position, 90f))
            if (!shown.ContainsKey(v.Handle) && saved.ContainsKey(Key(v))) Decorate(v, Key(v));
    }

    // raycast from the camera to the target car: sticker offset / rotation in the car's frame (attach order 2: R = Rz * Rx * Ry)
    bool Aim(out Vector3 off, out Vector3 rot)
    {
        off = rot = Vector3.Zero;
        Vector3 from = GameplayCamera.Position, dir = GameplayCamera.Direction;
        var r = World.Raycast(from, from + dir * 15f, IntersectFlags.Everything, Game.Player.Character);
        if (!r.DidHit || r.HitEntity == null || r.HitEntity.Handle != target.Handle) return false;
        var n = r.SurfaceNormal.Normalized;
        var pos = r.HitPosition + n * 0.012f;             // just above the collision surface
        off = target.GetPositionOffset(pos);
        var Y = -(target.GetPositionOffset(pos + n) - off).Normalized;   // the quad faces -Y: -Y = surface normal
        var up = Math.Abs(Y.Z) > 0.9f ? Vector3.RelativeFront : Vector3.RelativeTop;   // roof / hood: top of the sticker to the car front
        var X = Vector3.Cross(Y, up).Normalized;
        var Z = Vector3.Cross(X, Y).Normalized;
        if (roll != 0f)
        {
            float c = (float)Math.Cos(roll * Math.PI / 180), s = (float)Math.Sin(roll * Math.PI / 180);
            var X2 = X * c + Z * s; Z = Z * c - X * s; X = X2;
        }
        const double D = 180 / Math.PI;
        rot = new Vector3((float)(Math.Asin(Math.Max(-1f, Math.Min(1f, Y.Z))) * D), (float)(Math.Atan2(-X.Z, Z.Z) * D), (float)(Math.Atan2(-Y.X, Y.Y) * D));
        return true;
    }

    void DropPreview() { if (preview != null && preview.Exists()) preview.Delete(); preview = null; previewModel = null; }

    bool Edge(Keys k) { bool now = Game.IsKeyPressed(k), was = down.Contains(k); if (now) down.Add(k); else down.Remove(k); return now && !was; }
    static bool Pressed(int c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, c);
    static bool Held(int c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, c);
    bool Hit(int control, Keys k) => kb ? Edge(k) : Pressed(control);

    void OnTick(object sender, EventArgs e)
    {
        if (Game.GameTime >= nextScan) { nextScan = Game.GameTime + 2000; Scan(); }
        var me = Game.Player.Character;
        kb = Function.Call<bool>((Hash)0xA571D46727E2B718, 2);   // IS_USING_KEYBOARD_AND_MOUSE
        if (!open)
        {
            bool want = Edge(Keys.Oem5) || (Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, 205) && Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, 175));
            if (Equals(AppDomain.CurrentDomain.GetData("Atelier.Stickers"), true)) { AppDomain.CurrentDomain.SetData("Atelier.Stickers", null); want = true; }   // Atelier menu (J)
            if (!want || me.IsInVehicle()) return;
            if (designs.Count == 0) { GTA.UI.Notification.Show("Stickers : scripts\\StickerList.txt absent ou vide."); return; }
            target = World.GetClosestVehicle(me.Position, 7f);
            if (target == null) { GTA.UI.Notification.Show("Stickers : approche-toi d'une voiture (moins de 7 m)."); return; }
            open = true; roll = 0f;
            return;
        }

        foreach (int c in new[] { 22, 24, 25, 27, 37, 44, 45, 140, 141, 142, 143, 172, 173, 174, 175, 176, 177, 199, 200, 201, 202, 203, 205, 206, 257, 263, 264 })
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
        if (!target.Exists() || me.IsInVehicle() || me.Position.DistanceTo(target.Position) > 15f || (kb ? Edge(Keys.Oem5) : Pressed(202)))
        { open = false; DropPreview(); return; }

        if (Hit(174, Keys.Left)) design = (design + designs.Count - 1) % designs.Count;
        if (Hit(175, Keys.Right)) design = (design + 1) % designs.Count;
        if (Hit(172, Keys.Up)) size = Math.Min(2, size + 1);
        if (Hit(173, Keys.Down)) size = Math.Max(0, size - 1);
        if (kb ? Game.IsKeyPressed(Keys.Z) : Held(205)) roll -= 2f;
        if (kb ? Game.IsKeyPressed(Keys.X) : Held(206)) roll += 2f;
        roll = (roll % 360f + 360f) % 360f;

        var cur = new St { Design = designs[design], Size = size };
        string model = ModelName(cur), k = Key(target);
        if (previewModel != model) { DropPreview(); preview = Spawn(model, target.Position + Vector3.WorldUp * 3f); previewModel = model; if (preview != null) preview.Opacity = 170; }
        bool aiming = Aim(out var off, out var rot);
        if (preview != null && preview.Exists())
        {
            preview.IsVisible = aiming;
            if (aiming) Attach(preview, target, off, rot);
        }

        int count = saved.TryGetValue(k, out var mine) ? mine.Count : 0;
        if (aiming && (kb ? Edge(Keys.Enter) : Pressed(201)))
        {
            if (count >= MaxPerCar) GTA.UI.Notification.Show($"Stickers : {MaxPerCar} maximum par voiture.");
            else
            {
                cur.Off = off; cur.Rot = rot;
                if (!saved.ContainsKey(k)) saved[k] = new List<St>();
                saved[k].Add(cur);
                if (!shown.ContainsKey(target.Handle)) shown[target.Handle] = new List<Prop>();
                var p = Spawn(model, target.Position + Vector3.WorldUp * 3f);
                if (p != null) { Attach(p, target, off, rot); shown[target.Handle].Add(p); }
                Save();
                if (!bakeHintShown) { bakeHintShown = true; GTA.UI.Notification.Show("Sticker posé (aperçu plat). Pour qu'il épouse la carrosserie : quitte le jeu et lance ~y~Stickers - cuire.cmd~s~ (dossier du jeu)."); }
            }
        }
        if (kb ? Edge(Keys.Back) : Pressed(203))
        {
            // remove the saved sticker closest to where you aim (or the last one if you aim at nothing)
            if (count > 0)
            {
                int i = aiming ? mine.Select((s, j) => (d: s.Off.DistanceTo(off), j)).OrderBy(t => t.d).First().j : count - 1;
                if (!aiming || mine[i].Off.DistanceTo(off) < 0.6f)
                {
                    mine.RemoveAt(i);
                    if (mine.Count == 0) saved.Remove(k);
                    Undecorate(target.Handle);
                    if (saved.ContainsKey(k)) Decorate(target, k);
                    Save();
                }
            }
        }

        string pad = kb ? "~INPUT_CELLPHONE_LEFT~ ~INPUT_CELLPHONE_RIGHT~ choix   ~INPUT_CELLPHONE_UP~ ~INPUT_CELLPHONE_DOWN~ taille   Z / X rotation~n~Entrée : coller   Retour arrière : retirer   * : fermer"
                        : "~INPUT_FRONTEND_LEFT~ ~INPUT_FRONTEND_RIGHT~ choix   ~INPUT_FRONTEND_UP~ ~INPUT_FRONTEND_DOWN~ taille   ~INPUT_FRONTEND_LB~ ~INPUT_FRONTEND_RB~ rotation~n~~INPUT_FRONTEND_ACCEPT~ coller   ~INPUT_FRONTEND_X~ retirer   ~INPUT_FRONTEND_CANCEL~ fermer";
        GTA.UI.Screen.ShowHelpTextThisFrame($"Sticker {design + 1}/{designs.Count} : {designs[design].ToUpperInvariant()} ({SizeLabel[size]})   {count} sur la voiture~n~{(aiming ? "" : "Vise la carrosserie.~n~")}{pad}", false);
    }
}
