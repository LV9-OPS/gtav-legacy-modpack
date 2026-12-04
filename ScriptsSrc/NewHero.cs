// NewHero (02/12/2026) - a 4th playable character, made like a GTA Online character (ScriptHookVDotNet 3).
//  F6 (keyboard) or LB + D-pad left (controller) opens the character menu.
//    up / down : line      left / right : change (hold Sprint / A for big steps)      Enter (A) : action      Backspace (B) : close and save
//  "Incarner" switches between your story character and the new hero (Online body: mp_m/mp_f_freemode_01).
//  Everything is editable like in Online: sex, mother, father, resemblance, skin, 20 face sliders, hair + colours, eyebrows,
//  beard, ageing, make-up, lipstick, eyes, every clothing slot and accessories. Saved in scripts\NewHero.ini.
//  The hero has his own wallet, scripts\HeroCash.txt (5 000 $ at the start): the game refuses every SPx_TOTAL_CASH write while the
//  player is on the Online body, so the hero's money lives in that file (read / written by the other scripts, shown by ImmersiveHUD). The story character's cash ([Hero] StoryCash) is given back on return. Keeps your weapons.
//  Los Santos Customs only serves Michael, Franklin and Trevor: near one, the hero borrows his story character's body
//  (paid from the hero's wallet) and gets his look back 60 m away.
//  While playing the hero the character wheel is off. Story missions need Michael, Franklin or Trevor: switch back first.
// Delete this file to remove it (play once as a story character before, so the save is not left on the Online body).
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;

public class NewHero : Script
{
    static readonly int MaleHash = Game.GenerateHash("mp_m_freemode_01"), FemaleHash = Game.GenerateHash("mp_f_freemode_01");
    static readonly PedHash[] Story = { PedHash.Michael, PedHash.Franklin, PedHash.Trevor };
    static readonly string[] StoryName = { "Michael", "Franklin", "Trevor" };
    static readonly string[] Features = { "Nez : largeur", "Nez : hauteur", "Nez : longueur", "Nez : arête", "Nez : pointe", "Nez : déviation",
        "Sourcils : hauteur", "Sourcils : profondeur", "Pommettes : hauteur", "Pommettes : largeur", "Joues : volume", "Yeux : ouverture",
        "Lèvres : épaisseur", "Mâchoire : largeur", "Mâchoire : forme", "Menton : hauteur", "Menton : longueur", "Menton : largeur",
        "Menton : fossette", "Cou : épaisseur" };
    // head overlays shown in the menu: index, label, colour type (0 none, 1 hair, 2 make-up)
    static readonly (int idx, string name, int col)[] Overlays = { (1, "Barbe", 1), (2, "Sourcils", 1), (3, "Âge / rides", 0), (0, "Imperfections", 0),
        (6, "Teint", 0), (7, "Coups de soleil", 0), (9, "Grains de beauté", 0), (4, "Maquillage", 2), (5, "Blush", 2), (8, "Rouge à lèvres", 2), (10, "Poils du torse", 1) };
    static readonly (int comp, string name)[] Clothes = { (11, "Haut"), (8, "Sous-haut"), (3, "Bras / gants"), (4, "Bas"), (6, "Chaussures"),
        (7, "Accessoire (cou)"), (5, "Sac"), (9, "Gilet"), (10, "Écusson"), (1, "Masque") };
    static readonly (int prop, string name)[] Props = { (0, "Chapeau"), (1, "Lunettes"), (2, "Oreilles"), (6, "Montre"), (7, "Bracelet") };

    readonly Dictionary<string, int> look = new Dictionary<string, int>();
    class Row { public string Name; public Func<string> Value; public Action<int> Change; public Action Press; public bool Face; }

    public NewHero()
    {
        LoadLook();
        Tick += OnTick;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.F6 && !e.Shift && !e.Control) wantMenu = true; };
        Aborted += (s, e) => EndCam();
    }

    bool wantMenu, autoChecked, inMenu;
    int Get(string k, int def = 0) => look.TryGetValue(k, out int v) ? v : def;
    void Set(string k, int v) => look[k] = v;
    bool Female => Get("Gender") == 1;
    static bool IsHeroModel(Ped p) => p.Model.Hash == MaleHash || p.Model.Hash == FemaleHash;
    static int StoryIndex(Ped p) { for (int i = 0; i < 3; i++) if (p.Model.Hash == (int)Story[i]) return i; return -1; }
    string HeroName => Settings.GetValue("Hero", "Name", "Nouveau héros");

    // ---------- save ----------
    void LoadLook(bool fresh = false)   // fresh: default look (character reset)
    {
        look.Clear();
        int V(string k, int def) => fresh ? def : Settings.GetValue("Look", k, def);
        foreach (string k in new[] { "Gender", "Mother", "Father", "ShapeMix", "SkinMix", "Eye", "Hair", "HairTex", "HairCol", "HairHi" })
            look[k] = V(k, k == "ShapeMix" || k == "SkinMix" ? 50 : k == "Father" ? 21 : 0);
        for (int i = 0; i < 20; i++) look["F" + i] = V("F" + i, 0);
        foreach (var o in Overlays) { look["O" + o.idx] = V("O" + o.idx, -1); look["OC" + o.idx] = V("OC" + o.idx, 0); }
        foreach (var c in Clothes) { look["C" + c.comp] = V("C" + c.comp, -1); look["T" + c.comp] = V("T" + c.comp, 0); }
        foreach (var p in Props) { look["P" + p.prop] = V("P" + p.prop, -1); look["PT" + p.prop] = V("PT" + p.prop, 0); }
    }

    void SaveLook()
    {
        foreach (var kv in look) Settings.SetValue("Look", kv.Key, kv.Value);
        Settings.Save();
    }

    // ---------- appearance ----------
    void ApplyLook(Ped p)
    {
        Function.Call(Hash.SET_PED_HEAD_BLEND_DATA, p, Get("Mother"), Get("Father"), 0, Get("Mother"), Get("Father"), 0,
            Get("ShapeMix") / 100f, Get("SkinMix") / 100f, 0f, false);
        for (int i = 0; i < 20; i++) Function.Call(Hash.SET_PED_MICRO_MORPH, p, i, Get("F" + i) / 100f);
        foreach (var o in Overlays)
        {
            int v = Get("O" + o.idx);
            Function.Call(Hash.SET_PED_HEAD_OVERLAY, p, o.idx, v < 0 ? 255 : v, 1f);
            if (o.col > 0) Function.Call(Hash.SET_PED_HEAD_OVERLAY_TINT, p, o.idx, o.col, Get("OC" + o.idx), Get("OC" + o.idx));
        }
        Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, 2, Get("Hair"), Get("HairTex"), 0);
        Function.Call(Hash.SET_PED_HAIR_TINT, p, Get("HairCol"), Get("HairHi"));
        Function.Call(Hash.SET_HEAD_BLEND_EYE_COLOR, p, Get("Eye"));
        foreach (var c in Clothes)
        {
            int d = Get("C" + c.comp);
            if (d >= 0) Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, c.comp, d, Get("T" + c.comp), 0);
        }
        foreach (var pr in Props)
        {
            int d = Get("P" + pr.prop);
            if (d < 0) Function.Call(Hash.CLEAR_PED_PROP, p, pr.prop, 0);
            else Function.Call(Hash.SET_PED_PROP_INDEX, p, pr.prop, d, Get("PT" + pr.prop), true, 0);
        }
    }

    // first time on a body: a plain outfit (jeans, t-shirt, trainers) instead of the naked default
    void StarterOutfit()
    {
        if (Get("C11") >= 0) return;
        bool f = Female;
        Set("C11", f ? 0 : 0); Set("C8", f ? 14 : 15); Set("C3", f ? 0 : 0); Set("C4", f ? 0 : 0); Set("C6", f ? 1 : 1);
        Set("Hair", f ? 4 : 2); Set("O2", 1); Set("O1", f ? -1 : 10);
    }

    // ---------- wallet ----------
    // the game shows / spends the story character's cash stat (the Online body stays "Franklin" etc. for the game)
    static int CashHash(int story) => Game.GenerateHash($"SP{story}_TOTAL_CASH");
    static int GetCash(int story) { OutputArgument o = new OutputArgument(); Function.Call(Hash.STAT_GET_INT, CashHash(story), o, -1); return o.GetResult<int>(); }
    static void SetCash(int story, int v) => Function.Call(Hash.STAT_SET_INT, CashHash(story), Math.Max(0, v), true);

    const string WalletFile = @"scripts\HeroCash.txt";
    static bool HasWallet => System.IO.File.Exists(WalletFile);
    static int HeroCash
    {
        get { try { return int.Parse(System.IO.File.ReadAllText(WalletFile).Trim()); } catch { return 0; } }
        set { System.IO.File.WriteAllText(WalletFile, Math.Max(0, value).ToString()); }
    }

    // reading works on any body; SetCash only on a story body (keeps the story HUD on the hero's money while he wears it)
    void WalletToHero(int origin)
    {
        bool swapped = Settings.GetValue("Hero", "Swapped", false);
        if (!swapped) Settings.SetValue("Hero", "StoryCash", GetCash(origin));
        // first run of the file version: the stat holds the hero's money of the old version, unless the save was loaded
        // with the story character's money in it (stat == StoryCash)
        if (!HasWallet) { int cur = GetCash(origin); HeroCash = swapped && cur != Settings.GetValue("Hero", "StoryCash", -1) ? cur : Settings.GetValue("Hero", "Cash", 5000); }
        SetCash(origin, HeroCash);
        Settings.SetValue("Hero", "Swapped", true);
    }

    // call on the story body (after SetModel), else the write is refused
    void WalletToStory(int origin)
    {
        if (!Settings.GetValue("Hero", "Swapped", false)) return;
        SetCash(origin, Settings.GetValue("Hero", "StoryCash", GetCash(origin)));
        Settings.SetValue("Hero", "Swapped", false);
    }

    // ---------- switching ----------
    static List<(uint w, int ammo)> TakeWeapons(Ped p)
    {
        var list = new List<(uint, int)>();
        foreach (WeaponHash w in Enum.GetValues(typeof(WeaponHash)))
            if (w != WeaponHash.Unarmed && Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, p, (uint)w, false))
                list.Add(((uint)w, Function.Call<int>(Hash.GET_AMMO_IN_PED_WEAPON, p, (uint)w)));
        return list;
    }
    static void GiveWeapons(Ped p, List<(uint w, int ammo)> list)
    {
        foreach (var (w, ammo) in list) Function.Call(Hash.GIVE_WEAPON_TO_PED, p, w, Math.Max(ammo, 0), false, false);
    }

    void SetModel(int hash)
    {
        var m = new Model(hash);
        if (!m.Request(5000)) { GTA.UI.Notification.Show("~r~Personnage~s~ : modèle introuvable."); return; }
        Ped before = Game.Player.Character;
        int health = before.Health, armor = before.Armor;
        var weapons = TakeWeapons(before);
        Function.Call(Hash.SET_PLAYER_MODEL, Game.Player, hash);
        m.MarkAsNoLongerNeeded();
        Ped p = Game.Player.Character;
        Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p);
        GiveWeapons(p, weapons);
        p.Health = Math.Max(health, 150); p.Armor = armor;
    }

    void BecomeHero()
    {
        Ped me = Game.Player.Character;
        int origin = StoryIndex(me);
        if (origin < 0 || me.IsInVehicle() && me.CurrentVehicle.Driver != me) { GTA.UI.Notification.Show("~y~Personnage~s~ : seulement depuis Michael, Franklin ou Trevor."); return; }
        // the story character's own clothes, to give them back later
        for (int c = 0; c < 12; c++) { Settings.SetValue("Story" + origin, "D" + c, Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me, c)); Settings.SetValue("Story" + origin, "X" + c, Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, me, c)); }
        Settings.SetValue("Hero", "Origin", origin);
        Settings.SetValue("Hero", "Active", true);
        lscBody = false;
        WalletToHero(origin);
        Settings.Save();
        Vehicle car = me.IsInVehicle() ? me.CurrentVehicle : null;
        SetModel(Female ? FemaleHash : MaleHash);
        StarterOutfit();
        ApplyLook(Game.Player.Character);
        if (car != null && car.Exists()) Game.Player.Character.SetIntoVehicle(car, VehicleSeat.Driver);
        GTA.UI.Screen.ShowSubtitle($"~y~{HeroName.ToUpperInvariant()}", 3000);
        GTA.UI.Notification.Show($"~y~{HeroName}~s~ : nouvelle histoire, son propre argent : ~g~{HeroCash:N0} $~s~ ({StoryName[origin]} garde le sien). F6 / LB + gauche : personnalisation.");
    }

    void BackToStory()
    {
        int origin = Settings.GetValue("Hero", "Origin", 1);
        if (lscBody) HeroCash = GetCash(origin);   // LSC body spent from the stat
        lscBody = false;
        Vehicle car = Game.Player.Character.IsInVehicle() ? Game.Player.Character.CurrentVehicle : null;
        SetModel((int)Story[origin]);
        WalletToStory(origin);
        Ped p = Game.Player.Character;
        for (int c = 0; c < 12; c++)
        {
            int d = Settings.GetValue("Story" + origin, "D" + c, -1);
            if (d >= 0) Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, c, d, Settings.GetValue("Story" + origin, "X" + c, 0), 0);
        }
        if (car != null && car.Exists()) p.SetIntoVehicle(car, VehicleSeat.Driver);
        Settings.SetValue("Hero", "Active", false);
        Settings.Save();
        GTA.UI.Notification.Show($"~y~Personnage~s~ : retour à {StoryName[origin]}.");
    }

    // ---------- Los Santos Customs ----------
    // LSC blips (sprite 72) read in game: LSIA, La Mesa, Burton, Paleto Bay, Route 68
    static readonly Vector2[] Lsc = { new Vector2(-1147, -1992), new Vector2(725, -1089), new Vector2(-355, -135), new Vector2(113, 6624), new Vector2(1175, 2644) };
    bool lscBody;   // hero currently wears his story body for LSC
    static float LscDist(Ped p) { float d = float.MaxValue; foreach (var c in Lsc) d = Math.Min(d, new Vector2(p.Position.X, p.Position.Y).DistanceTo(c)); return d; }

    void StoryBody(int origin)
    {
        Vehicle car = Game.Player.Character.IsInVehicle() ? Game.Player.Character.CurrentVehicle : null;
        SetModel((int)Story[origin]);
        Ped p = Game.Player.Character;
        for (int c = 0; c < 12; c++)
        {
            int d = Settings.GetValue("Story" + origin, "D" + c, -1);
            if (d >= 0) Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, c, d, Settings.GetValue("Story" + origin, "X" + c, 0), 0);
        }
        if (car != null && car.Exists()) p.SetIntoVehicle(car, VehicleSeat.Driver);
    }

    void CheckLsc(Ped me)
    {
        if (!Settings.GetValue("Hero", "Active", false) || Game.IsMissionActive) return;
        if (!lscBody && IsHeroModel(me) && me.IsInVehicle() && me.CurrentVehicle.Driver == me && LscDist(me) < 40f)
        {
            int origin = Settings.GetValue("Hero", "Origin", 1);
            StoryBody(origin);
            SetCash(origin, HeroCash);   // LSC spends the hero's money from the stat
            lscBody = true;
        }
        else if (lscBody && StoryIndex(me) >= 0 && LscDist(me) > 60f && !Function.Call<bool>(Hash.IS_CUTSCENE_PLAYING))
        {
            HeroCash = GetCash(Settings.GetValue("Hero", "Origin", 1));   // what is left after LSC
            Vehicle car = me.IsInVehicle() ? me.CurrentVehicle : null;
            SetModel(Female ? FemaleHash : MaleHash);
            ApplyLook(Game.Player.Character);
            if (car != null && car.Exists()) Game.Player.Character.SetIntoVehicle(car, VehicleSeat.Driver);
            lscBody = false;
        }
    }

    // ---------- reset (asked by the Atelier menu after 2 x left + the hero's name typed) ----------
    void ResetHero(Ped me)
    {
        int origin = Settings.GetValue("Hero", "Origin", 1);
        if (IsHeroModel(me) || lscBody) BackToStory();
        else if (StoryIndex(me) >= 0) WalletToStory(origin);   // story money back if it was still swapped
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        try { System.IO.File.Copy(@"scripts\NewHero.ini", $@"scripts\NewHero_supprime_{stamp}.ini"); } catch { }
        try { if (HasWallet) System.IO.File.Move(WalletFile, $@"scripts\HeroCash_supprime_{stamp}.txt"); } catch { }
        Settings.SetValue("Hero", "Name", "Nouveau héros");
        Settings.SetValue("Hero", "Active", false);
        Settings.SetValue("Hero", "Swapped", false);
        Settings.SetValue("Hero", "Cash", 5000);
        LoadLook(true);
        SaveLook();
        GTA.UI.Notification.Show($"~y~Personnage~s~ supprimé : nouveau personnage par défaut (5 000 $). Copie : scripts\\NewHero_supprime_{stamp}.ini");
    }

    // ---------- main loop ----------
    void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (Equals(AppDomain.CurrentDomain.GetData("NewHero.Reset"), true)) { AppDomain.CurrentDomain.SetData("NewHero.Reset", null); ResetHero(me); }
        if (!autoChecked && Game.GameTime > 8000 && !Game.IsLoading && me.Exists() && me.IsAlive)
        {
            autoChecked = true;
            if (Settings.GetValue("Hero", "Active", false))
            {
                if (IsHeroModel(me)) { WalletToHero(Settings.GetValue("Hero", "Origin", 1)); Settings.Save(); ApplyLook(me); }   // scripts reloaded while playing the hero
                else if (StoryIndex(me) >= 0) BecomeHero();   // game loaded on a story character
            }
        }
        if (autoChecked) CheckLsc(me);
        if (IsHeroModel(me) || lscBody) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 19, true);   // no character wheel on the Online body
        bool pad = Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, 205) && Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, 174);
        if (!(wantMenu || pad)) return;
        wantMenu = false;
        if (Game.IsMissionActive || Game.Player.WantedLevel > 0) { GTA.UI.Notification.Show("~y~Personnage~s~ : pas pendant une mission ou une poursuite."); return; }
        Menu();
    }

    // ---------- menu ----------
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
    bool kb;    // keyboard in use: read the key queue only; controller: game controls only
    readonly HashSet<Keys> down = new HashSet<Keys>();
    bool Edge(Keys k) { bool now = Game.IsKeyPressed(k); bool was = down.Contains(k); if (now) down.Add(k); else down.Remove(k); return now && !was; }
    bool Hit(int control, Keys k) => kb ? Edge(k) : Pressed(control);
    static int Wrap(int v, int min, int max) => max < min ? min : v < min ? max : v > max ? min : v;

    Row Slider(string name, string key, int min, int max, bool face = true, Action after = null) => new Row
    {
        Name = name, Face = face, Value = () => Get(key) < 0 && min < 0 ? "aucun" : $"{Get(key)} / {max}",
        Change = d => { Set(key, Wrap(Get(key) + d, min, max)); after?.Invoke(); ApplyLook(Game.Player.Character); }
    };

    List<Row> BuildRows()
    {
        Ped p = Game.Player.Character;
        var rows = new List<Row>();
        bool hero = IsHeroModel(p);
        rows.Add(new Row { Name = hero ? $"Incarner : {HeroName}  >  revenir à {StoryName[Settings.GetValue("Hero", "Origin", 1)]}" : $"Incarner le nouveau héros ({HeroName})", Value = () => "ENTRÉE", Press = () => { if (hero) BackToStory(); else BecomeHero(); } });
        rows.Add(new Row { Name = "Prénom", Value = () => HeroName, Press = AskName });
        if (!hero) return rows;
        rows.Add(new Row { Name = "Sexe", Value = () => Female ? "Femme" : "Homme", Change = d => { Set("Gender", 1 - Get("Gender")); Set("C11", -1); SetModel(Female ? FemaleHash : MaleHash); StarterOutfit(); ApplyLook(Game.Player.Character); } });
        rows.Add(Slider("Mère", "Mother", 0, 45));
        rows.Add(Slider("Père", "Father", 0, 45));
        rows.Add(new Row { Name = "Ressemblance (mère > père)", Face = true, Value = () => $"{Get("ShapeMix")} %", Change = d => { Set("ShapeMix", Math.Max(0, Math.Min(100, Get("ShapeMix") + d * 5))); ApplyLook(Game.Player.Character); } });
        rows.Add(new Row { Name = "Couleur de peau (mère > père)", Face = true, Value = () => $"{Get("SkinMix")} %", Change = d => { Set("SkinMix", Math.Max(0, Math.Min(100, Get("SkinMix") + d * 5))); ApplyLook(Game.Player.Character); } });
        for (int i = 0; i < 20; i++)
        {
            string k = "F" + i;
            rows.Add(new Row { Name = Features[i], Face = true, Value = () => $"{Get(k)}", Change = d => { Set(k, Math.Max(-100, Math.Min(100, Get(k) + d * 10))); ApplyLook(Game.Player.Character); } });
        }
        int hairs = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, p, 2) - 1, colours = Function.Call<int>(Hash.GET_NUM_PED_HAIR_TINTS) - 1;
        rows.Add(Slider("Coiffure", "Hair", 0, hairs, true, () => Set("HairTex", 0)));
        rows.Add(Slider("Couleur des cheveux", "HairCol", 0, colours));
        rows.Add(Slider("Mèches", "HairHi", 0, colours));
        rows.Add(Slider("Couleur des yeux", "Eye", 0, 31));
        foreach (var o in Overlays)
        {
            int max = Function.Call<int>(Hash.GET_PED_HEAD_OVERLAY_NUM, o.idx) - 1;
            rows.Add(Slider(o.name, "O" + o.idx, -1, max));
            if (o.col > 0) rows.Add(Slider(o.name + " : couleur", "OC" + o.idx, 0, o.col == 1 ? colours : Function.Call<int>(Hash.GET_NUM_PED_MAKEUP_TINTS) - 1));
        }
        foreach (var c in Clothes)
        {
            int comp = c.comp;
            int maxD = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, p, comp) - 1;
            rows.Add(new Row { Name = c.name, Value = () => $"{Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, Game.Player.Character, comp)} / {maxD}", Change = d =>
            {
                int cur = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, Game.Player.Character, comp);
                Set("C" + comp, Wrap(cur + d, 0, maxD)); Set("T" + comp, 0); ApplyLook(Game.Player.Character);
            } });
            rows.Add(new Row { Name = c.name + " : variante", Value = () => $"{Get("T" + comp)}", Change = d =>
            {
                Ped q = Game.Player.Character;
                int dr = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, q, comp);
                int maxT = Function.Call<int>(Hash.GET_NUMBER_OF_PED_TEXTURE_VARIATIONS, q, comp, dr) - 1;
                Set("C" + comp, dr); Set("T" + comp, Wrap(Get("T" + comp) + d, 0, maxT)); ApplyLook(q);
            } });
        }
        foreach (var pr in Props)
        {
            int prop = pr.prop;
            int maxD = Function.Call<int>(Hash.GET_NUMBER_OF_PED_PROP_DRAWABLE_VARIATIONS, p, prop) - 1;
            rows.Add(Slider(pr.name, "P" + prop, -1, maxD, false, () => Set("PT" + prop, 0)));
            rows.Add(new Row { Name = pr.name + " : variante", Value = () => $"{Get("PT" + prop)}", Change = d =>
            {
                int dr = Get("P" + prop); if (dr < 0) return;
                int maxT = Function.Call<int>(Hash.GET_NUMBER_OF_PED_PROP_TEXTURE_VARIATIONS, Game.Player.Character, prop, dr) - 1;
                Set("PT" + prop, Wrap(Get("PT" + prop) + d, 0, maxT)); ApplyLook(Game.Player.Character);
            } });
        }
        return rows;
    }

    void AskName()
    {
        Function.Call(Hash.DISPLAY_ONSCREEN_KEYBOARD, 0, "FMMC_KEY_TIP8", "", HeroName, "", "", "", 20);
        while (Function.Call<int>(Hash.UPDATE_ONSCREEN_KEYBOARD) == 0) Wait(0);
        if (Function.Call<int>(Hash.UPDATE_ONSCREEN_KEYBOARD) != 1) return;
        string s = Function.Call<string>(Hash.GET_ONSCREEN_KEYBOARD_RESULT);
        if (!string.IsNullOrWhiteSpace(s)) { Settings.SetValue("Hero", "Name", s.Trim()); Settings.Save(); }
    }

    Camera cam;
    float menuHeading;
    int nextLook;
    void FocusCam(bool face)
    {
        Ped p = Game.Player.Character;
        if (p.IsInVehicle()) { EndCam(); return; }
        p.Heading = menuHeading;   // keeps facing the camera
        double h = menuHeading * Math.PI / 180.0;
        Vector3 fwd = new Vector3((float)-Math.Sin(h), (float)Math.Cos(h), 0f);
        Vector3 at = face ? p.Bones[Bone.SkelHead].Position : p.Position + new Vector3(0, 0, -0.1f);
        Vector3 from = at + fwd * (face ? 0.9f : 2.6f) + new Vector3(0, 0, face ? 0.05f : 0.3f);
        if (Game.GameTime >= nextLook) { nextLook = Game.GameTime + 2000; Function.Call(Hash.TASK_LOOK_AT_COORD, p, from.X, from.Y, from.Z, 2500, 0, 2); }
        if (cam == null) { cam = World.CreateCamera(from, Vector3.Zero, 45f); World.RenderingCamera = cam; }
        cam.Position = from;
        cam.PointAt(at);
    }
    void EndCam()
    {
        if (cam == null) return;
        World.RenderingCamera = null;
        cam.Delete();
        cam = null;
    }

    void Menu()
    {
        int sel = 0, top = 0;
        Ped me = Game.Player.Character;
        bool frozen = !me.IsInVehicle();
        inMenu = true; down.Clear();
        menuHeading = me.Heading;
        if (frozen) { me.Task.ClearAll(); Function.Call(Hash.FREEZE_ENTITY_POSITION, me, true); }
        try
        {
            Wait(0);
            while (true)
            {
                Wait(0);
                List<Row> rows = BuildRows();
                if (sel >= rows.Count) sel = rows.Count - 1;
                foreach (int c in new[] { 0, 1, 2, 19, 21, 22, 24, 25, 27, 37, 44, 51, 71, 72, 75, 85, 81, 82, 140, 141, 142, 172, 173, 174, 175, 176, 177, 199, 200, 201, 202, 205, 206 })
                    Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
                kb = Function.Call<bool>((Hash)0xA571D46727E2B718, 2);   // IS_USING_KEYBOARD_AND_MOUSE
                if (kb ? Edge(Keys.Back) | Edge(Keys.Escape) : Pressed(177) || Pressed(202)) break;
                if (Hit(172, Keys.Up)) sel = (sel + rows.Count - 1) % rows.Count;
                if (Hit(173, Keys.Down)) sel = (sel + 1) % rows.Count;
                bool big = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 21) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 205);
                Row r = rows[sel];
                if (r.Change != null && Hit(174, Keys.Left)) r.Change(big ? -5 : -1);
                if (r.Change != null && Hit(175, Keys.Right)) r.Change(big ? 5 : 1);
                if (r.Press != null && (kb ? Edge(Keys.Enter) : Pressed(201) || Pressed(176))) { r.Press(); me = Game.Player.Character; if (frozen) Function.Call(Hash.FREEZE_ENTITY_POSITION, me, true); continue; }
                if (IsHeroModel(Game.Player.Character)) FocusCam(r.Face); else EndCam();

                if (sel < top) top = sel;
                if (sel >= top + 14) top = sel - 13;
                const float x = 0.17f, w = 0.30f;
                Function.Call(Hash.DRAW_RECT, x, 0.50f, w, 0.70f, 8, 8, 12, 210, false);
                Function.Call(Hash.DRAW_RECT, x, 0.153f, w, 0.004f, 255, 190, 40, 255, false);
                Text("PERSONNAGE", x, 0.16f, 0.6f, 255, 190, 40, true);
                for (int i = top; i < Math.Min(rows.Count, top + 14); i++)
                {
                    float y = 0.21f + (i - top) * 0.034f;
                    if (i == sel) Function.Call(Hash.DRAW_RECT, x, y + 0.016f, w - 0.01f, 0.032f, 255, 190, 40, 70, false);
                    Text(rows[i].Name, x - w / 2 + 0.01f, y, 0.34f, 255, 255, 255);
                    Text(rows[i].Change != null ? $"< {rows[i].Value()} >" : rows[i].Value(), x + w / 2 - 0.075f, y, 0.34f, 255, 210, 90);
                }
                Text($"{sel + 1} / {rows.Count}", x, 0.70f, 0.3f, 180, 180, 180, true);
                Text("HAUT / BAS : ligne     GAUCHE / DROITE : changer (Maj ou LB : x5)", x, 0.73f, 0.28f, 220, 220, 220, true);
                Text("ENTRÉE (A) : valider     RETOUR (B) : fermer et sauvegarder", x, 0.75f, 0.28f, 220, 220, 220, true);
            }
        }
        finally
        {
            EndCam();
            Function.Call(Hash.FREEZE_ENTITY_POSITION, Game.Player.Character, false);
            SaveLook();
        }
    }
}
