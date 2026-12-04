// NFSCareer (02/12/2026) - Need-for-Speed style career (ScriptHookVDotNet 3).
//  Career garage + dealer at Premium Deluxe Motorsport (gold garage icon on the map).
//  Stop on the gold marker, press E (keyboard) or D-pad right (controller): the garage opens.
//    left / right : MY CARS / DEALER      up / down : choose      Enter (A) : take out / buy      Backspace (B) : close
//  First visit: pick a free starter car. Then buy cars with your money; the best ones unlock with street reputation
//  (the REP earned by winning street races, read from scripts\StreetRaceChallenge.ini).
//  Prices come from the car's real performance (top speed + acceleration), list in scripts\NFSCareer_catalog.txt.
//  Your career car keeps its tuning: every upgrade done in Los Santos Customs / Benny's is saved (scripts\NFSCareer_garage.txt).
//  A wrecked or lost career car comes back repaired from the garage.
//  Tuning shops get their own map icon ([Shops] in scripts\NFSCareer.ini).
// Delete this file to remove it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;

public class NFSCareer : Script
{

    // money of the story character; the custom hero (Online body, NewHero.cs) uses the wallet of the character he came from
    static int cashOrigin = 1, cashOriginAt = -1;
    // NewHero's hero: the game refuses SPx_TOTAL_CASH writes on the Online body, his money lives in scripts\HeroCash.txt
    static bool HeroBody { get { int h = Game.Player.Character.Model.Hash; return h == Game.GenerateHash("mp_m_freemode_01") || h == Game.GenerateHash("mp_f_freemode_01"); } }
    static int HeroCash
    {
        get { try { return int.Parse(System.IO.File.ReadAllText(@"scripts\HeroCash.txt").Trim()); } catch { return 0; } }
        set { System.IO.File.WriteAllText(@"scripts\HeroCash.txt", Math.Max(0, value).ToString()); }
    }
    static int CashSlot()
    {
        int h = Game.Player.Character.Model.Hash;
        if (h == unchecked((int)PedHash.Michael)) return 0;
        if (h == unchecked((int)PedHash.Franklin)) return 1;
        if (h == unchecked((int)PedHash.Trevor)) return 2;
        if (Game.GameTime >= cashOriginAt)
        {
            cashOriginAt = Game.GameTime + 5000;
            try { cashOrigin = ScriptSettings.Load(@"scripts\NewHero.ini").GetValue("Hero", "Origin", 1); } catch { cashOrigin = 1; }
        }
        return cashOrigin;
    }
    static int Cash
    {
        get { if (HeroBody) return HeroCash; var o = new OutputArgument(); Function.Call(Hash.STAT_GET_INT, Game.GenerateHash($"SP{CashSlot()}_TOTAL_CASH"), o, -1); return o.GetResult<int>(); }
        set { if (HeroBody) HeroCash = value; else Function.Call(Hash.STAT_SET_INT, Game.GenerateHash($"SP{CashSlot()}_TOTAL_CASH"), value, true); }
    }
    static readonly Vector3 GaragePos = new Vector3(-14.1f, -1082.1f, 26.7f);   // Premium Deluxe Motorsport, car park behind (checked in game 02/12)
    const float GarageHeading = 70f;

    // Japanese cars first, then the rest. Models missing from the game are skipped.
    // Left out on purpose: models suspected in the GTA5.exe+0x9452DA crash (kept out of traffic on 30/11) and amg1a (undefined mod kit).
    static readonly string[] Catalog =
    {
        "ae86", "na6", "honcrx91", "fk2", "tuscani", "prelude26", "eclipse", "eclipsegt06", "is300", "celgt4", "sublegbc5",
        "nis13", "fd2", "evo10", "gcwrxsti", "a80", "bnr32", "skyline", "2000gtr", "2015gtr", "nznismo24", "adgr20", "filthynsx", "26grgt",
        "futo", "futo2", "sultan", "sultanrs", "elegy", "elegy2", "jester", "jester4", "zr350", "remus", "euros", "calico", "comet6",
        "cypher", "growler", "vectre", "rt3000", "kuruma", "dominator7", "previon", "tailgater2",
        "mk1vr6", "m3e30", "m2f22", "00m5", "cobaltss", "12camarozl1", "srt8f", "audquattros", "rs4avant", "r8ppi", "911turbos",
        "718caymans", "astdb12", "vanquish01", "f12ber", "gtc4", "lhuracant", "c8z06", "project8", "fordgt05", "devel", "saleen",
        "viperwb", "exigev6", "frs2", "fsf90xx", "lp670sv", "rmodlp570", "huayra14", "mclarenf1", "p1", "tw_p918s15", "fenzo1",
        "veneno", "chiron", "divo", "banshee", "comet2", "italigto", "zentorno", "t20", "krieger", "emerus",
        "silvias15", "gxap3", "nisz33", "rx7tunable", "evo9", "20supra"
    };
    static readonly string[] Starters = { "ae86", "na6", "honcrx91", "futo" };
    static readonly int[] RankAt = { 0, 300, 800, 1500, 2500, 4000, 6000, 9000, 13000 };
    static readonly string[] RankName = { "Inconnu", "Amateur", "Habitué", "Pilote de rue", "Confirmé", "Pro", "Star du bitume", "Légende", "Roi de la rue" };

    class Owned { public string Model; public string Mods = ""; public string Plate = ""; }
    class Offer { public string Model, Name; public int Price, Rank, Kmh; public float Acc; }

    readonly List<Owned> cars = new List<Owned>();
    List<Offer> shop;
    int active = -1, nextSave, nextShopScan = 10000;
    Vehicle activeCar;
    Blip garageBlip, carBlip;
    string GarageFile => Path.Combine(BaseDirectory, "NFSCareer_garage.txt");

    public NFSCareer()
    {
        LoadGarage();
        Tick += OnTick;
        Aborted += (s, e) => { if (garageBlip != null && garageBlip.Exists()) garageBlip.Delete(); if (carBlip != null && carBlip.Exists()) carBlip.Delete(); };
    }

    // ---------- save file: one car per line  model|plate|mods ----------
    void LoadGarage()
    {
        cars.Clear();
        if (!File.Exists(GarageFile)) return;
        foreach (string line in File.ReadAllLines(GarageFile))
        {
            string[] p = line.Split('|');
            if (p.Length >= 3 && p[0].Length > 0) cars.Add(new Owned { Model = p[0], Plate = p[1], Mods = p[2] });
        }
    }

    void SaveGarage() => File.WriteAllLines(GarageFile, cars.Select(c => $"{c.Model}|{c.Plate}|{c.Mods}"));

    // ---------- tuning snapshot ----------
    static int Out(Action<OutputArgument> call) { var o = new OutputArgument(); call(o); return o.GetResult<int>(); }

    static string Snapshot(Vehicle v)
    {
        var s = new List<int>();
        Function.Call(Hash.SET_VEHICLE_MOD_KIT, v, 0);
        for (int i = 0; i < 50; i++) s.Add(Function.Call<int>(Hash.GET_VEHICLE_MOD, v, i));
        foreach (int t in new[] { 18, 20, 22 }) s.Add(Function.Call<bool>(Hash.IS_TOGGLE_MOD_ON, v, t) ? 1 : 0);
        OutputArgument a = new OutputArgument(), b = new OutputArgument(), c = new OutputArgument();
        Function.Call(Hash.GET_VEHICLE_COLOURS, v, a, b); s.Add(a.GetResult<int>()); s.Add(b.GetResult<int>());
        a = new OutputArgument(); b = new OutputArgument();
        Function.Call(Hash.GET_VEHICLE_EXTRA_COLOURS, v, a, b); s.Add(a.GetResult<int>()); s.Add(b.GetResult<int>());
        s.Add(Function.Call<int>(Hash.GET_VEHICLE_WHEEL_TYPE, v));
        s.Add(Function.Call<int>(Hash.GET_VEHICLE_WINDOW_TINT, v));
        s.Add(Function.Call<int>(Hash.GET_VEHICLE_LIVERY, v));
        s.Add(Function.Call<int>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT_INDEX, v));
        for (int n = 0; n < 4; n++) s.Add(Function.Call<bool>(Hash.GET_VEHICLE_NEON_ENABLED, v, n) ? 1 : 0);
        a = new OutputArgument(); b = new OutputArgument(); c = new OutputArgument();
        Function.Call(Hash.GET_VEHICLE_NEON_COLOUR, v, a, b, c); s.Add(a.GetResult<int>()); s.Add(b.GetResult<int>()); s.Add(c.GetResult<int>());
        a = new OutputArgument(); b = new OutputArgument(); c = new OutputArgument();
        Function.Call(Hash.GET_VEHICLE_TYRE_SMOKE_COLOR, v, a, b, c); s.Add(a.GetResult<int>()); s.Add(b.GetResult<int>()); s.Add(c.GetResult<int>());
        s.Add(Function.Call<bool>(Hash.GET_IS_VEHICLE_PRIMARY_COLOUR_CUSTOM, v) ? 1 : 0);
        a = new OutputArgument(); b = new OutputArgument(); c = new OutputArgument();
        Function.Call(Hash.GET_VEHICLE_CUSTOM_PRIMARY_COLOUR, v, a, b, c); s.Add(a.GetResult<int>()); s.Add(b.GetResult<int>()); s.Add(c.GetResult<int>());
        s.Add(Function.Call<bool>(Hash.GET_IS_VEHICLE_SECONDARY_COLOUR_CUSTOM, v) ? 1 : 0);
        a = new OutputArgument(); b = new OutputArgument(); c = new OutputArgument();
        Function.Call(Hash.GET_VEHICLE_CUSTOM_SECONDARY_COLOUR, v, a, b, c); s.Add(a.GetResult<int>()); s.Add(b.GetResult<int>()); s.Add(c.GetResult<int>());
        s.Add(Function.Call<bool>(Hash.GET_VEHICLE_MOD_VARIATION, v, 23) ? 1 : 0);
        return string.Join(",", s);
    }

    static void Apply(Vehicle v, string mods)
    {
        if (string.IsNullOrEmpty(mods)) return;
        int[] s;
        try { s = mods.Split(',').Select(int.Parse).ToArray(); } catch { return; }
        if (s.Length < 80) return;
        Function.Call(Hash.SET_VEHICLE_MOD_KIT, v, 0);
        Function.Call(Hash.SET_VEHICLE_WHEEL_TYPE, v, s[57]);
        for (int i = 0; i < 50; i++)
            if (s[i] >= 0 && (i < 17 || i > 22)) Function.Call(Hash.SET_VEHICLE_MOD, v, i, s[i], i == 23 && s[79] == 1);
        Function.Call(Hash.TOGGLE_VEHICLE_MOD, v, 18, s[50] == 1);
        Function.Call(Hash.TOGGLE_VEHICLE_MOD, v, 20, s[51] == 1);
        Function.Call(Hash.TOGGLE_VEHICLE_MOD, v, 22, s[52] == 1);
        Function.Call(Hash.SET_VEHICLE_COLOURS, v, s[53], s[54]);
        Function.Call(Hash.SET_VEHICLE_EXTRA_COLOURS, v, s[55], s[56]);
        Function.Call(Hash.SET_VEHICLE_WINDOW_TINT, v, s[58]);
        if (s[59] >= 0) Function.Call(Hash.SET_VEHICLE_LIVERY, v, s[59]);
        Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT_INDEX, v, s[60]);
        for (int n = 0; n < 4; n++) Function.Call(Hash.SET_VEHICLE_NEON_ENABLED, v, n, s[61 + n] == 1);
        Function.Call(Hash.SET_VEHICLE_NEON_COLOUR, v, s[65], s[66], s[67]);
        Function.Call(Hash.SET_VEHICLE_TYRE_SMOKE_COLOR, v, s[68], s[69], s[70]);
        if (s[71] == 1) Function.Call(Hash.SET_VEHICLE_CUSTOM_PRIMARY_COLOUR, v, s[72], s[73], s[74]);
        if (s[75] == 1) Function.Call(Hash.SET_VEHICLE_CUSTOM_SECONDARY_COLOUR, v, s[76], s[77], s[78]);
    }

    // ---------- reputation (written by StreetRaceChallenge) ----------
    int Rep()
    {
        try { return ScriptSettings.Load(Path.Combine(BaseDirectory, "StreetRaceChallenge.ini")).GetValue("Reputation", "Points", 0); }
        catch { return 0; }
    }
    static int RankOf(int points) { int r = 0; for (int i = 0; i < RankAt.Length; i++) if (points >= RankAt[i]) r = i; return r; }

    // ---------- catalog: price from real performance ----------
    static string CarName(int hash, string model)
    {
        string disp = Function.Call<string>(Hash.GET_DISPLAY_NAME_FROM_VEHICLE_MODEL, hash) ?? "";
        string name = disp != "" && Function.Call<bool>(Hash.DOES_TEXT_LABEL_EXIST, disp) ? Function.Call<string>(Hash.GET_FILENAME_FOR_AUDIO_CONVERSATION, disp) : "";
        string make = Function.Call<string>((Hash)0xF7AF4F159FF99F97, hash) ?? "";   // GET_MAKE_NAME_FROM_VEHICLE_MODEL
        if (make != "" && Function.Call<bool>(Hash.DOES_TEXT_LABEL_EXIST, make)) make = Function.Call<string>(Hash.GET_FILENAME_FOR_AUDIO_CONVERSATION, make);
        if (make == "CARNOTFOUND") make = "";
        if (name == "") name = disp != "" && disp != "CARNOTFOUND" ? disp : model.ToUpperInvariant();
        return make != "" && !name.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? make + " " + name : name;
    }

    // Tier = the reputation rank needed (0 Inconnu .. 8 Roi de la rue), set by hand: add-on handling files give unrealistic
    // top speeds (a Miata at 244 km/h), so performance only orders the cars inside their tier.
    static readonly string[][] Tiers =
    {
        new[] { "ae86", "na6", "honcrx91", "futo", "tuscani" },
        new[] { "futo2", "prelude26", "eclipse", "cobaltss", "mk1vr6", "sublegbc5", "kuruma", "previon", "remus" },
        new[] { "nis13", "fd2", "fk2", "eclipsegt06", "is300", "celgt4", "gcwrxsti", "sultan", "zr350", "calico", "rt3000", "euros", "00m5", "m3e30", "12camarozl1", "srt8f", "rs4avant", "2000gtr", "dominator7", "tailgater2", "vectre", "silvias15", "gxap3", "nisz33" },
        new[] { "bnr32", "skyline", "evo10", "a80", "nznismo24", "sultanrs", "elegy", "jester4", "cypher", "growler", "m2f22", "audquattros", "adgr20", "rx7tunable", "evo9" },
        new[] { "2015gtr", "elegy2", "jester", "comet2", "banshee", "718caymans", "astdb12", "vanquish01", "frs2", "exigev6", "20supra" },
        new[] { "911turbos", "filthynsx", "r8ppi", "c8z06", "gtc4", "f12ber", "viperwb", "italigto", "26grgt", "comet6", "fordgt05" },
        new[] { "lhuracant", "rmodlp570", "lp670sv", "fsf90xx", "mclarenf1", "saleen", "zentorno", "t20", "project8" },
        new[] { "p1", "tw_p918s15", "huayra14", "fenzo1", "krieger", "emerus", "devel" },
        new[] { "veneno", "chiron", "divo" },
    };
    static readonly int[] TierMin = { 8000, 15000, 30000, 60000, 120000, 250000, 450000, 700000, 1000000 };
    static readonly int[] TierMax = { 15000, 30000, 60000, 120000, 250000, 450000, 700000, 1000000, 2500000 };
    static int TierOf(string model) { for (int t = 0; t < Tiers.Length; t++) if (Tiers[t].Contains(model)) return t; return 2; }

    static Offer MakeOffer(string model, bool free)
    {
        var m = new Model(model);
        if (!m.IsInCdImage || !m.IsVehicle) return null;
        float speed = Function.Call<float>(Hash.GET_VEHICLE_MODEL_ESTIMATED_MAX_SPEED, m.Hash);
        float acc = Function.Call<float>(Hash.GET_VEHICLE_MODEL_ACCELERATION, m.Hash);
        int tier = TierOf(model);
        return new Offer { Model = model, Name = CarName(m.Hash, model), Price = free ? 0 : TierMin[tier], Rank = free ? 0 : tier, Kmh = (int)(speed * 3.6f), Acc = acc };
    }

    void BuildShop()
    {
        shop = Catalog.Distinct().Select(n => MakeOffer(n, false)).Where(o => o != null).ToList();
        foreach (var group in shop.GroupBy(o => o.Rank))   // inside a tier: price grows with performance
        {
            var ordered = group.OrderBy(o => o.Kmh + o.Acc * 150f).ToList();
            for (int i = 0; i < ordered.Count; i++)
            {
                double f = ordered.Count == 1 ? 0.5 : (double)i / (ordered.Count - 1);
                int p = (int)(TierMin[group.Key] + (TierMax[group.Key] - TierMin[group.Key]) * f * 0.9);
                ordered[i].Price = p >= 100000 ? p / 5000 * 5000 : p / 500 * 500;
            }
        }
        shop = shop.OrderBy(o => o.Price).ToList();
        try { File.WriteAllLines(Path.Combine(BaseDirectory, "NFSCareer_catalog.txt"), shop.Select(o => $"{o.Model,-14} {o.Price,9} $  rang {o.Rank}  {o.Kmh} km/h  acc {o.Acc:0.000}  {o.Name}")); } catch { }
    }

    // ---------- map: garage icon, tuning shop icons ----------
    void UpdateBlips()
    {
        if (garageBlip == null || !garageBlip.Exists())
        {
            garageBlip = World.CreateBlip(GaragePos);
            garageBlip.Sprite = (BlipSprite)357;   // garage
            garageBlip.Color = (BlipColor)46;      // gold
            garageBlip.Name = "Garage carrière";
            garageBlip.IsShortRange = false;
        }
        if (Game.GameTime < nextShopScan) return;
        nextShopScan = Game.GameTime + 5000;
        // Los Santos Customs (sprite 72): gold. Workshop mods' plain yellow dots (sprite 1, colour 66): a tools icon, gold.
        int lscSprite = Settings.GetValue("Shops", "Sprite", 72), colour = Settings.GetValue("Shops", "Colour", 46), dotSprite = Settings.GetValue("Shops", "DotSprite", 566);
        var found = new List<(int b, int sprite)>();
        foreach (int from in new[] { 72, 1 })
        {
            int b = Function.Call<int>(Hash.GET_FIRST_BLIP_INFO_ID, from);
            while (Function.Call<bool>(Hash.DOES_BLIP_EXIST, b))
            {
                if (from == 72 || Function.Call<int>(Hash.GET_BLIP_COLOUR, b) == 66) found.Add((b, from == 72 ? lscSprite : dotSprite));
                b = Function.Call<int>(Hash.GET_NEXT_BLIP_INFO_ID, from);
            }
        }
        foreach (var (b, sprite) in found)
        {
            if (Function.Call<int>(Hash.GET_BLIP_SPRITE, b) != sprite) Function.Call(Hash.SET_BLIP_SPRITE, b, sprite);
            Function.Call(Hash.SET_BLIP_COLOUR, b, colour);
        }
    }

    // ---------- main loop ----------
    void OnTick(object sender, EventArgs e)
    {
        UpdateBlips();
        Ped me = Game.Player.Character;
        TrackActiveCar(me);
        float d = me.Position.DistanceTo(GaragePos);
        if (d > 40f || Game.Player.WantedLevel > 0 || Game.IsMissionActive) return;
        World.DrawMarker(MarkerType.VerticalCylinder, GaragePos - new Vector3(0, 0, 1f), Vector3.Zero, Vector3.Zero, new Vector3(4f, 4f, 0.8f), System.Drawing.Color.FromArgb(120, 255, 190, 40));
        if (d > 3.5f || (me.IsInVehicle() && me.CurrentVehicle.Speed > 2f)) return;
        GTA.UI.Screen.ShowHelpTextThisFrame(cars.Count == 0 ? "~INPUT_CONTEXT~ Garage carrière : choisir ta voiture de départ" : "~INPUT_CONTEXT~ Garage carrière");
        if (Game.IsControlJustPressed(Control.Context)) Menu(me);
    }

    void TrackActiveCar(Ped me)
    {
        if (activeCar == null) return;
        if (!activeCar.Exists() || activeCar.IsDead)
        {
            GTA.UI.Notification.Show("~y~Carrière~s~ : ta voiture est hors service. Elle t'attend réparée au garage.");
            if (activeCar.Exists()) { activeCar.IsPersistent = false; activeCar.MarkAsNoLongerNeeded(); }
            activeCar = null;
            if (carBlip != null && carBlip.Exists()) carBlip.Delete();
            return;
        }
        bool inside = me.IsInVehicle() && me.CurrentVehicle.Handle == activeCar.Handle;
        if (inside && carBlip != null && carBlip.Exists()) carBlip.Delete();
        if (!inside && (carBlip == null || !carBlip.Exists())) { carBlip = activeCar.AddBlip(); carBlip.Sprite = (BlipSprite)225; carBlip.Color = (BlipColor)46; carBlip.Name = "Voiture de carrière"; }
        if (inside && Game.GameTime >= nextSave && active >= 0 && active < cars.Count)   // keeps every LS Customs upgrade
        {
            nextSave = Game.GameTime + 5000;
            string snap = Snapshot(activeCar), plate = Function.Call<string>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT, activeCar) ?? "";
            if (snap != cars[active].Mods || plate != cars[active].Plate) { cars[active].Mods = snap; cars[active].Plate = plate; SaveGarage(); }
        }
    }

    // ---------- garage menu ----------
    static void Text(string s, float x, float y, float scale, int r, int g, int b, bool centre = false)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0f, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, r, g, b, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, centre);
        Function.Call(Hash.SET_TEXT_DROP_SHADOW);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
    }
    static bool Pressed(int c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, c);

    void Menu(Ped me)
    {
        if (shop == null) BuildShop();
        int rep = Rep(), rank = RankOf(rep);
        bool starter = cars.Count == 0;
        List<Offer> starters = starter ? Starters.Select(n => MakeOffer(n, true)).Where(o => o != null).ToList() : null;
        int tab = starter ? 1 : 0, sel = 0, top = 0;
        Wait(0);
        while (true)
        {
            Wait(0);
            if (me.IsDead || me.Position.DistanceTo(GaragePos) > 8f) return;
            foreach (int c in new[] { 0, 1, 2, 24, 25, 27, 51, 71, 72, 75, 85, 81, 82, 172, 173, 174, 175, 176, 177, 199, 200, 201, 202 }) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
            if (Pressed(177) || Pressed(202)) return;
            if (!starter && (Pressed(174) || Pressed(175))) { tab = 1 - tab; sel = 0; top = 0; }
            int count = tab == 0 ? cars.Count : (starter ? starters.Count : shop.Count);
            if (count > 0)
            {
                if (Pressed(172)) sel = (sel + count - 1) % count;
                if (Pressed(173)) sel = (sel + 1) % count;
            }
            if (sel < top) top = sel;
            if (sel >= top + 10) top = sel - 9;

            // panel
            const float x = 0.30f, w = 0.36f;
            Function.Call(Hash.DRAW_RECT, x, 0.47f, w, 0.62f, 8, 8, 12, 215, false);
            Function.Call(Hash.DRAW_RECT, x, 0.163f, w, 0.004f, 255, 190, 40, 255, false);
            Text(starter ? "VOITURE DE DÉPART" : "GARAGE CARRIÈRE", x, 0.17f, 0.6f, 255, 190, 40, true);
            if (!starter)
            {
                Text(tab == 0 ? "> MES VOITURES <" : "MES VOITURES", x - 0.085f, 0.215f, 0.42f, tab == 0 ? 255 : 150, tab == 0 ? 255 : 150, tab == 0 ? 255 : 150, true);
                Text(tab == 1 ? "> CONCESSION <" : "CONCESSION", x + 0.085f, 0.215f, 0.42f, tab == 1 ? 255 : 150, tab == 1 ? 255 : 150, tab == 1 ? 255 : 150, true);
            }
            else Text("Choisis ta première voiture (gratuite). Gagne des courses pour la suite.", x, 0.215f, 0.32f, 230, 230, 230, true);
            Text($"{Cash:N0} $      Réputation : {RankName[rank]} ({rep:N0} REP)", x, 0.25f, 0.34f, 140, 255, 140, true);

            for (int i = top; i < Math.Min(count, top + 10); i++)
            {
                float y = 0.29f + (i - top) * 0.035f;
                if (i == sel) Function.Call(Hash.DRAW_RECT, x, y + 0.016f, w - 0.01f, 0.033f, 255, 190, 40, 70, false);
                if (tab == 0)
                {
                    var c = cars[i];
                    string name = CarName(Game.GenerateHash(c.Model), c.Model);
                    bool out_ = i == active && activeCar != null && activeCar.Exists();
                    Text(name + (out_ ? "   (sortie)" : ""), x - w / 2 + 0.01f, y, 0.38f, 255, 255, 255);
                }
                else
                {
                    var o = starter ? starters[i] : shop[i];
                    bool owned = cars.Any(c => c.Model == o.Model), locked = o.Rank > rank;
                    int r = locked ? 140 : 255, g = locked ? 140 : 255, b = locked ? 140 : 255;
                    Text(o.Name, x - w / 2 + 0.01f, y, 0.36f, r, g, b);
                    string right = owned ? "possédée" : starter ? "GRATUITE" : locked ? $"rang {RankName[o.Rank]}" : $"{o.Price:N0} $";
                    Text(right, x + w / 2 - 0.075f, y, 0.36f, owned ? 140 : locked ? 230 : 140, owned ? 200 : locked ? 120 : 255, owned ? 255 : locked ? 120 : 140);
                }
            }
            if (count == 0) Text(tab == 0 ? "Aucune voiture. Va dans CONCESSION." : "Aucune voiture disponible.", x, 0.32f, 0.38f, 200, 200, 200, true);
            if (tab == 1 && count > 0)
            {
                var o = starter ? starters[sel] : shop[sel];
                Text($"Vitesse max (jeu) : {o.Kmh} km/h     Accélération : {o.Acc * 100:0}", x, 0.655f, 0.34f, 255, 210, 90, true);
            }
            Text("HAUT / BAS : choisir     " + (starter ? "" : "GAUCHE / DROITE : onglet     ") + "ENTRÉE (A) : " + (tab == 0 ? "sortir" : "acheter") + "     RETOUR (B) : fermer", x, 0.73f, 0.29f, 220, 220, 220, true);

            if (count == 0 || !(Pressed(201) || Pressed(176))) continue;
            if (tab == 0) { TakeOut(me, sel); return; }
            var pick = starter ? starters[sel] : shop[sel];
            int have = cars.FindIndex(c => c.Model == pick.Model);
            if (have >= 0) { TakeOut(me, have); return; }
            if (pick.Rank > rank) { GTA.UI.Notification.Show($"~y~Concession~s~ : débloquée au rang ~p~{RankName[pick.Rank]}~s~ ({RankAt[pick.Rank]:N0} REP). Gagne des courses de rue."); continue; }
            if (Cash < pick.Price) { GTA.UI.Notification.Show($"~y~Concession~s~ : il te manque {pick.Price - Cash:N0} $."); continue; }
            Cash -= pick.Price;
            cars.Add(new Owned { Model = pick.Model });
            SaveGarage();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PROPERTY_PURCHASE", "HUD_AWARDS", true);
            GTA.UI.Notification.Show(starter ? $"~y~Carrière~s~ : {pick.Name}, c'est parti ! Défie des pilotes (double klaxon) pour gagner argent et réputation."
                                             : $"~y~Concession~s~ : {pick.Name} achetée {pick.Price:N0} $.");
            TakeOut(me, cars.Count - 1);
            return;
        }
    }

    void TakeOut(Ped me, int index)
    {
        var c = cars[index];
        if (activeCar != null && activeCar.Exists())
        {
            if (active >= 0 && active < cars.Count && !activeCar.IsDead) { cars[active].Mods = Snapshot(activeCar); SaveGarage(); }
            if (me.IsInVehicle() && me.CurrentVehicle.Handle == activeCar.Handle) me.Task.WarpOutOfVehicle(activeCar);
            activeCar.Delete();
        }
        if (carBlip != null && carBlip.Exists()) carBlip.Delete();
        var m = new Model(c.Model);
        if (!m.Request(5000)) { GTA.UI.Notification.Show($"~r~Carrière~s~ : modèle {c.Model} introuvable."); activeCar = null; return; }
        Vehicle old = me.IsInVehicle() ? me.CurrentVehicle : null;
        if (old != null) { me.Task.WarpOutOfVehicle(old); old.Position += old.RightVector * 6f; }
        Vehicle v = World.CreateVehicle(m, GaragePos, GarageHeading);
        m.MarkAsNoLongerNeeded();
        if (v == null) { activeCar = null; return; }
        v.IsPersistent = true;
        Apply(v, c.Mods);
        if (c.Plate != "") Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, v, c.Plate);
        v.PlaceOnGround();
        me.SetIntoVehicle(v, VehicleSeat.Driver);
        activeCar = v; active = index; nextSave = Game.GameTime + 5000;
        GTA.UI.Notification.Show("~y~Carrière~s~ : améliore-la chez Los Santos Customs ou Benny's : tout est gardé.");
    }
}
