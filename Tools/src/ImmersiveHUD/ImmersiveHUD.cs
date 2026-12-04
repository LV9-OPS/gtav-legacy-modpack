// ImmersiveHUD v2 (01/12/2026) - HUD for GTA V Legacy (ScriptHookVDotNet 3).
//  - thin frame circle hugging the round minimap (always on)
//  - health / armour / special-ability bars right of the minimap (always on)
//  - money (always on), restyled wanted stars with the police response level
//  - speedometer (km/h + gear) when driving, weapon + ammo when aiming/shooting,
//    street + zone for a few seconds when they change (replaces GTA's own texts)
// Layout is drawn in 1920x1080 units inside GTA's centered 16:9 HUD area (correct on 21:9 screens).
// F8: show/hide HUD. F9: edit mode (arrows move the circle, PageUp/PageDown resize, Enter saves to the ini).
using System;
using System.Windows.Forms;
using GTA;
using GTA.Native;

public class ImmersiveHUD : Script
{

    // money of the story character; the custom hero (Online body, NewHero.cs) uses the wallet of the character he came from
    static int cashOrigin = 1, cashOriginAt = -1;
    static int heroCash, heroCashAt;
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
        get
        {
            // NewHero's hero: the game refuses SPx_TOTAL_CASH writes on the Online body, his money lives in scripts\HeroCash.txt
            int h = Game.Player.Character.Model.Hash;
            if (h == Game.GenerateHash("mp_m_freemode_01") || h == Game.GenerateHash("mp_f_freemode_01"))
            {
                if (Game.GameTime >= heroCashAt) { heroCashAt = Game.GameTime + 500; try { heroCash = int.Parse(System.IO.File.ReadAllText(@"scripts\HeroCash.txt").Trim()); } catch { heroCash = 0; } }
                return heroCash;
            }
            var o = new OutputArgument(); Function.Call(Hash.STAT_GET_INT, Game.GenerateHash($"SP{CashSlot()}_TOTAL_CASH"), o, -1); return o.GetResult<int>();
        }
        set { Function.Call(Hash.STAT_SET_INT, Game.GenerateHash($"SP{CashSlot()}_TOTAL_CASH"), value, true); }
    }
    // ---- settings (scripts\ImmersiveHUD.ini) ----
    float ringX, ringY, ringR;          // minimap centre / radius in 1920x1080 units (measured in game 01/12: 124 / 979 / 107)
    bool kmh;
    float radarDist, radarDistVeh;
    bool enabled = true, edit;

    // ---- state ----
    float aSpeed, aWeapon, aStreet;
    int weaponUntil, streetUntil;
    float shownHealth = -1f, shownArmour = -1f;
    uint lastWeapon;
    string street = "", zone = "";
    int nextStreetCheck;
    int shownMoney = int.MinValue, moneyFlashUntil, moneyDelta;
    int lastVehHandle, vehNameUntil;
    float aVehName;
    string vehMake = "", vehModel = "", vehClass = "";

    static readonly string[] WantedLabel = { "", "INTERPELLATION", "POURSUITE", "FORCE AUTORISÉE", "FIB", "FIB + ARMÉE" };

    public ImmersiveHUD()
    {
        ringX = Settings.GetValue("Ring", "CenterX", 124f);
        ringY = Settings.GetValue("Ring", "CenterY", 979f);
        ringR = Settings.GetValue("Ring", "Radius", 107f);
        kmh = Settings.GetValue("General", "Kmh", true);
        radarDistVeh = Settings.GetValue("Radar", "DistanceInVehicle", 420f);   // in a vehicle (F11 menu adjusts both)
        speedZoom = Settings.GetValue("Radar", "ZoomOutWithSpeed", false);      // + up to 200 m more at high speed
        radarDist = Settings.GetValue("Radar", "DistanceOnFoot", 300f);   // radius on foot in metres (game default ~250; 450 = clearly wider)
        Tick += OnTick;
        KeyDown += OnKeyDown;
    }

    bool zoomEdit, speedZoom;

    void SaveZoom()
    {
        Settings.SetValue("Radar", "DistanceOnFoot", radarDist);
        Settings.SetValue("Radar", "DistanceInVehicle", radarDistVeh);
        Settings.SetValue("Radar", "ZoomOutWithSpeed", speedZoom);
        Settings.Save();
        GTA.UI.Notification.Show($"Minimap enregistrée : à pied {radarDist:0} m, en véhicule {radarDistVeh:0} m{(speedZoom ? " + vitesse" : "")}");
    }

    void ToggleZoomMenu()
    {
        zoomEdit = !zoomEdit; edit = false;
        if (!zoomEdit) SaveZoom();
        else GTA.UI.Notification.Show("Minimap : HAUT / BAS zoom, GAUCHE dézoom vitesse, ENTRÉE (A) enregistrer");
    }

    static bool JustPressed(int c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, c);

    // minimap zoom menu, read from game controls so keyboard arrows and the controller D-pad both work.
    // Open/close: F11 or End on the keyboard, LB + D-pad up on the controller.
    void ZoomMenuTick(Ped me)
    {
        if (!zoomEdit && Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, 205) && JustPressed(172)) { ToggleZoomMenu(); return; }
        if (!zoomEdit) return;
        foreach (int c in new[] { 27, 172, 173, 174, 175, 176, 177, 188, 187, 189, 190, 201, 202 }) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
        bool inVeh = me.IsInVehicle();
        float step = Game.IsKeyPressed(Keys.ShiftKey) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 205) ? 100f : 25f;   // Shift or LB = big steps
        if (JustPressed(172)) { if (inVeh) radarDistVeh = Math.Min(1500f, radarDistVeh + step); else radarDist = Math.Min(1500f, radarDist + step); }
        if (JustPressed(173)) { if (inVeh) radarDistVeh = Math.Max(100f, radarDistVeh - step); else radarDist = Math.Max(100f, radarDist - step); }
        if (JustPressed(174)) speedZoom = !speedZoom;
        if (JustPressed(176) || JustPressed(201) || JustPressed(177)) { zoomEdit = false; SaveZoom(); }
    }

    void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F8) { enabled = !enabled; GTA.UI.Notification.Show(enabled ? "HUD immersif activé" : "HUD immersif désactivé"); }
        else if (e.KeyCode == Keys.F9) { edit = !edit; zoomEdit = false; GTA.UI.Notification.Show(edit ? "Réglage cercle : flèches / PageUp-PageDown / Entrée" : "Réglage cercle terminé"); }
        else if (e.KeyCode == Keys.F11 || e.KeyCode == Keys.End) ToggleZoomMenu();   // the arrows / D-pad are read in OnTick (works on keyboard and controller)
        else if (edit)
        {
            float step = e.Shift ? 5f : 0.5f;
            switch (e.KeyCode)
            {
                case Keys.Left: ringX -= step; break;
                case Keys.Right: ringX += step; break;
                case Keys.Up: ringY -= step; break;
                case Keys.Down: ringY += step; break;
                case Keys.PageUp: ringR += step; break;
                case Keys.PageDown: ringR -= step; break;
                case Keys.Enter:
                    Settings.SetValue("Ring", "CenterX", ringX); Settings.SetValue("Ring", "CenterY", ringY); Settings.SetValue("Ring", "Radius", ringR);
                    Settings.Save(); GTA.UI.Notification.Show($"Cercle enregistré : {ringX:0.0} / {ringY:0.0} r {ringR:0.0}"); break;
            }
        }
    }

    // ---------- helpers ----------
    static float Frac
    {
        get { float a = Function.Call<float>(Hash.GET_ASPECT_RATIO, false); float f = (16f / 9f) / a; return f < 1f ? f : 1f; }
    }
    static float SafeX => (1f - Function.Call<float>(Hash.GET_SAFE_ZONE_SIZE)) * 1920f * 0.5f;
    static float SafeY => (1f - Function.Call<float>(Hash.GET_SAFE_ZONE_SIZE)) * 1080f * 0.5f;
    static float X(float px) { float f = Frac; return (1f - f) * 0.5f + px / 1920f * f; }
    static float Y(float py) => py / 1080f;
    static int A(float a) => (int)Math.Max(0, Math.Min(255, a));
    static float Approach(float v, float target, float speed) => v + (target - v) * Math.Min(1f, speed * Game.LastFrameTime);

    // rect by centre, in 1920x1080 units
    static void Rect(float x, float y, float w, float h, int r, int g, int b, int a)
        => Function.Call(Hash.DRAW_RECT, X(x), Y(y), w / 1920f * Frac, h / 1080f, r, g, b, a, false);

    // rect by left edge
    static void RectL(float left, float y, float w, float h, int r, int g, int b, int a)
    {
        if (w <= 0f || a <= 2) return;
        Rect(left + w / 2f, y, w, h, r, g, b, a);
    }

    // text: x,y in 1920x1080 units; justify 0 centre, 1 left, 2 right
    static void Text(string s, float x, float y, float scale, int font, int justify, int r, int g, int b, int a, bool shadow = true, bool outline = false)
    {
        if (a <= 2 || string.IsNullOrEmpty(s)) return;
        Function.Call(Hash.SET_TEXT_FONT, font);
        Function.Call(Hash.SET_TEXT_SCALE, 0f, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, r, g, b, a);
        Function.Call(Hash.SET_TEXT_JUSTIFICATION, justify);
        if (justify == 2) Function.Call(Hash.SET_TEXT_WRAP, 0f, X(x));
        if (shadow) Function.Call(Hash.SET_TEXT_DROP_SHADOW);
        if (outline) Function.Call(Hash.SET_TEXT_OUTLINE);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, justify == 2 ? 0f : X(x), Y(y), 0);
    }

    bool Hidden()
    {
        return Game.IsPaused || Game.IsCutsceneActive || !Game.Player.CanControlCharacter
            || Function.Call<bool>(Hash.IS_HUD_HIDDEN) || Function.Call<bool>(Hash.IS_PAUSE_MENU_ACTIVE)
            || Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT) || Function.Call<bool>(Hash.IS_RADAR_HIDDEN);
    }

    // ---------- main loop ----------
    void OnTick(object sender, EventArgs e)
    {
        if (zoomEdit || edit)   // arrow keys must not open the phone while a settings menu is open
            foreach (int c in new[] { 27, 172, 173, 174, 175, 176, 177 }) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
        if (!enabled) return;
        // GTA's own versions of what we draw
        foreach (int c in new[] { 1, 2, 3, 4, 6, 7, 8, 9, 13 })  // stars, weapon, cash, mp cash, vehicle, area, class, street, cash change
            Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, c);
        if (Hidden()) return;

        Ped me = Game.Player.Character;
        int now = Game.GameTime;
        ZoomMenuTick(me);
        Vehicle veh = me.IsInVehicle() ? me.CurrentVehicle : null;
        // slightly wider minimap on foot (in a vehicle the game already zooms out with speed)
        if (veh == null && radarDist > 0f) Function.Call(Hash.SET_RADAR_ZOOM_TO_DISTANCE, radarDist);
        else if (veh != null && radarDistVeh > 0f) Function.Call(Hash.SET_RADAR_ZOOM_TO_DISTANCE, radarDistVeh + (speedZoom ? Math.Min(200f, veh.Speed * 4f) : 0f));   // SET_RADAR_ZOOM zooms IN (tested 01/12)

        var w = me.Weapons.Current;
        uint wh = (uint)w.Hash;
        bool armed = w.Hash != WeaponHash.Unarmed;
        if (wh != lastWeapon) { if (armed) weaponUntil = now + 3000; lastWeapon = wh; }
        if (armed && (Game.Player.IsAiming || me.IsShooting || me.IsReloading)) weaponUntil = Math.Max(weaponUntil, now + 2500);

        if (now >= nextStreetCheck)
        {
            nextStreetCheck = now + 500;
            string s = World.GetStreetName(me.Position);
            string z = World.GetZoneLocalizedName(me.Position);
            if (!string.IsNullOrEmpty(s) && (s != street || z != zone)) { street = s; zone = z; streetUntil = now + 4500; }
        }

        int vh = veh != null ? veh.Handle : 0;
        if (vh != lastVehHandle) { lastVehHandle = vh; if (veh != null) { ReadVehicleNames(veh); vehNameUntil = now + 4500; } }
        aVehName = Approach(aVehName, veh != null && now < vehNameUntil ? 255f : 0f, now < vehNameUntil ? 5f : 2f);
        aSpeed = Approach(aSpeed, veh != null ? 255f : 0f, 6f);
        aWeapon = Approach(aWeapon, now < weaponUntil ? 255f : 0f, now < weaponUntil ? 10f : 3f);
        aStreet = Approach(aStreet, now < streetUntil ? 255f : 0f, now < streetUntil ? 4f : 2f);

        // GTA caps script draw rects per frame: bars and stars first, the circle (most rects) last
        float y = DrawMoney(now);
        y = DrawWanted(y, now);
        DrawBars(me);
        DrawSpeed(veh);
        DrawVehicleName();
        DrawWeapon(w, armed, y);
        DrawStreet();
        DrawFrame();
        if (zoomEdit)
            { Text($"MINIMAP {(veh != null ? "EN VÉHICULE" : "À PIED")} : {(veh != null ? radarDistVeh : radarDist):0} m      dézoom vitesse : {(speedZoom ? "OUI" : "NON")}", 960, 30, 0.45f, 4, 0, 120, 200, 255, 255);
              Text("HAUT / BAS zoom (Maj ou LB : x4)    GAUCHE vitesse oui/non    ENTRÉE (A) enregistrer", 960, 62, 0.36f, 4, 0, 220, 220, 220, 255); }
        if (edit) Text($"RÉGLAGE CERCLE  x {ringX:0.0}  y {ringY:0.0}  r {ringR:0.0}  (Maj = pas de 5)", 960, 40, 0.42f, 4, 0, 255, 220, 120, 255);
    }

    // ---------- elements ----------
    void DrawFrame()
    {
        float cx = ringX + SafeX, cy = ringY - SafeY;
        Arc(cx, cy, ringR + 3f, 1f, 6f, 8, 9, 11, 215, 220);       // dark frame (220 dots keep the rect budget low)
    }

    // smooth arc: small dots placed in real pixels so the circle stays round on any aspect ratio
    static void Arc(float cx, float cy, float radius, float pct, float thick, int r, int g, int b, int a, int n)
    {
        if (a <= 2 || pct <= 0f) return;
        var res = GTA.UI.Screen.Resolution;
        float sw = res.Width, sh = res.Height;
        float x0 = X(cx), y0 = Y(cy), rp = radius / 1080f * sh, t = thick / 1080f * sh;
        int m = (int)Math.Round(pct * n);
        for (int i = 0; i < m; i++)
        {
            double ang = (-90.0 + 360.0 * i / n) * Math.PI / 180.0;
            Function.Call(Hash.DRAW_RECT, x0 + (float)Math.Cos(ang) * rp / sw, y0 + (float)Math.Sin(ang) * rp / sh, t / sw, t / sh, r, g, b, a, false);
        }
    }

    void DrawBars(Ped me)
    {
        float h = Math.Max(0f, me.Health - 100f) / Math.Max(1f, me.MaxHealth - 100f);
        float maxAr = Game.Player.MaxArmor > 0 ? Game.Player.MaxArmor : 100f;
        float ar = Math.Min(1f, me.Armor / maxAr);
        if (shownHealth < 0f) { shownHealth = h; shownArmour = ar; }
        shownHealth = Approach(shownHealth, h, 6f);
        shownArmour = Approach(shownArmour, ar, 6f);

        // right of the whole minimap area (its blips reach ~45 units past the circle), so no map is covered
        float left = ringX + ringR + 70f + SafeX, width = 190f, bottom = ringY + 52f - SafeY;
        // health colour: green -> amber -> red, blinking under 25 %
        int r, g, b;
        if (shownHealth > 0.5f) { float t = (shownHealth - 0.5f) / 0.5f; r = (int)(240 - 170 * t); g = (int)(170 + 30 * t); b = (int)(60 + 30 * t); }
        else { float t = shownHealth / 0.5f; r = (int)(220 + 20 * t); g = (int)(50 + 120 * t); b = (int)(50 + 10 * t); }
        int ha = shownHealth < 0.25f && (Game.GameTime / 300) % 2 == 0 ? 150 : 255;

        Bar(left, bottom - 64f, width, shownHealth, r, g, b, ha, "SANTÉ", ((int)Math.Round(h * 100)).ToString());
        Bar(left, bottom - 32f, width, shownArmour, 80, 160, 235, 255, "ARMURE", ((int)Math.Round(ar * 100)).ToString());
        DrawSpecial(left, bottom, width);
    }

    static void Bar(float left, float y, float width, float pct, int r, int g, int b, int a, string label, string value)
    {
        Text(label, left, y - 24f, 0.30f, 4, 1, 220, 222, 226, 230);
        Text(value, left + width, y - 24f, 0.30f, 4, 2, 255, 255, 255, 230);
        RectL(left - 2f, y, width + 4f, 11f, 8, 9, 11, 200);                 // frame
        RectL(left, y, width, 7f, 40, 42, 46, 200);                           // trough
        RectL(left, y, width * Math.Max(0f, Math.Min(1f, pct)), 7f, r, g, b, a);
    }

    // The special-ability meter level has no getter native in GTA V Legacy (only "full" / "active"),
    // so the bar shows the real states: ready (full, glowing), active (pulsing), charging (dim).
    void DrawSpecial(float left, float y, float width)
    {
        Model m = Game.Player.Character.Model;
        string name; int r, g, b;
        if (m == PedHash.Michael) { name = "RALENTI — MICHAEL"; r = 101; g = 180; b = 212; }
        else if (m == PedHash.Franklin) { name = "CONDUITE — FRANKLIN"; r = 171; g = 237; b = 171; }
        else if (m == PedHash.Trevor) { name = "RAGE — TREVOR"; r = 255; g = 163; b = 87; }
        else return;   // other models have no special ability

        int p = Game.Player.Handle;
        bool active = Function.Call<bool>(Hash.IS_SPECIAL_ABILITY_ACTIVE, p, 0);
        bool full = Function.Call<bool>(Hash.IS_SPECIAL_ABILITY_METER_FULL, p, 0);
        string state; float pct; int a;
        if (active) { state = "ACTIVE"; pct = 1f; a = 170 + (int)(85 * Math.Abs(Math.Sin(Game.GameTime / 120.0))); }
        else if (full) { state = "PRÊTE"; pct = 1f; a = 255; }
        else { state = "EN CHARGE"; pct = 0.35f + 0.15f * (float)Math.Abs(Math.Sin(Game.GameTime / 900.0)); a = 110; }
        Bar(left, y, width, pct, r, g, b, a, name, state);
        if (full && !active) RectL(left, y, width, 2f, 255, 255, 255, 120);
    }

    float DrawMoney(int now)
    {
        int money = Cash;
        if (shownMoney == int.MinValue) shownMoney = money;
        if (money != shownMoney) { moneyDelta = money - shownMoney; moneyFlashUntil = now + 3000; shownMoney = money; }
        float right = 1920f - 70f - SafeX, top = 40f + SafeY;
        Text("$" + money.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), right, top, 0.62f, 7, 2, 114, 204, 114, 255, true, true);
        if (now < moneyFlashUntil)
        {
            bool up = moneyDelta > 0;
            Text((up ? "+$" : "-$") + Math.Abs(moneyDelta).ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                right, top + 40f, 0.42f, 7, 2, up ? 114 : 224, up ? 204 : 80, up ? 114 : 80, A((moneyFlashUntil - now) / 3000f * 255f), true, true);
            return top + 80f;
        }
        return top + 48f;
    }

    // restyled wanted stars: filled gold, empty grey; grey and blinking while the police search for you
    float DrawWanted(float top, int now)
    {
        int wl = Game.Player.WantedLevel;
        if (wl <= 0) return top;
        bool searching = Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player.Handle);
        bool blinkOff = searching && (now / 400) % 2 == 0;
        float right = 1920f - 70f - SafeX, size = 30f;
        for (int i = 0; i < 5; i++)
        {
            float cx = right - size / 2f - (4 - i) * (size + 6f);
            bool on = i < wl;
            if (on && !blinkOff) Star(cx, top + size / 2f, size, searching ? 190 : 255, searching ? 190 : 205, searching ? 190 : 70, 255);
            else Star(cx, top + size / 2f, size, 255, 255, 255, on ? 90 : 45);
        }
        string label = searching ? "RECHERCHE EN COURS" : WantedLabel[Math.Min(5, wl)];
        Text(label, right, top + size + 6f, 0.30f, 4, 2, wl >= 4 ? 235 : 230, wl >= 4 ? 90 : 230, wl >= 4 ? 80 : 230, 230);
        return top + size + 40f;
    }

    // five-point star filled with horizontal scanlines in real pixels (no texture needed, ~40 rects per star)
    static readonly float[] StarVx = new float[10], StarVy = new float[10];
    static void Star(float cx, float cy, float size, int r, int g, int b, int a)
    {
        var res = GTA.UI.Screen.Resolution;
        float sw = res.Width, sh = res.Height;
        float x0 = X(cx) * sw, y0 = Y(cy) * sh, ro = size / 2f / 1080f * sh, ri = ro * 0.42f;
        for (int k = 0; k < 10; k++)
        {
            double ang = (-90.0 + 36.0 * k) * Math.PI / 180.0;
            float rad = k % 2 == 0 ? ro : ri;
            StarVx[k] = (float)Math.Cos(ang) * rad; StarVy[k] = (float)Math.Sin(ang) * rad;
        }
        const float row = 2f;
        var xs = new float[10];
        for (float yy = -ro; yy <= ro; yy += row)
        {
            int n = 0;
            for (int k = 0; k < 10; k++)
            {
                float ax = StarVx[k], ay = StarVy[k], bx = StarVx[(k + 1) % 10], by = StarVy[(k + 1) % 10];
                if ((ay <= yy && by > yy) || (by <= yy && ay > yy)) xs[n++] = ax + (yy - ay) / (by - ay) * (bx - ax);
            }
            Array.Sort(xs, 0, n);
            for (int k = 0; k + 1 < n; k += 2)
            {
                float w = xs[k + 1] - xs[k];
                Function.Call(Hash.DRAW_RECT, (x0 + xs[k] + w / 2f) / sw, (y0 + yy) / sh, w / sw, (row + 0.6f) / sh, r, g, b, a, false);
            }
        }
    }

    void DrawSpeed(Vehicle veh)
    {
        if (aSpeed < 3f || veh == null) return;
        float v = veh.Speed * (kmh ? 3.6f : 2.23694f);
        int a = A(aSpeed);
        float right = 1920f - 70f - SafeX, bottom = 1080f - 60f - SafeY;
        Text(((int)Math.Round(v)).ToString(), right, bottom - 92f, 1.15f, 4, 2, 255, 255, 255, a);
        Text(kmh ? "KM/H" : "MPH", right, bottom - 30f, 0.38f, 4, 2, 200, 205, 210, A(aSpeed * 0.85f));
        int gear = veh.CurrentGear;
        string gs = veh.Speed < 0.5f ? "N" : (gear == 0 ? "R" : gear.ToString());
        Text(gs, right - 150f, bottom - 62f, 0.55f, 4, 2, 255, 196, 60, a);
        float rpm = Math.Max(0f, Math.Min(1f, veh.CurrentRPM));
        Rect(right - 75f, bottom + 2f, 150f, 4f, 15, 17, 20, A(aSpeed * 0.7f));
        float wFill = 150f * rpm;
        Rect(right - 150f + wFill / 2f, bottom + 2f, wFill, 4f, rpm > 0.9f ? 235 : 255, rpm > 0.9f ? 70 : 255, rpm > 0.9f ? 60 : 255, A(aSpeed * 0.9f));
    }

    // localized text of a GXT label, or "" when the label does not exist (many add-on cars have none)
    static string Label(string gxt)
    {
        if (string.IsNullOrEmpty(gxt) || !Function.Call<bool>(Hash.DOES_TEXT_LABEL_EXIST, gxt)) return "";
        return Function.Call<string>(Hash.GET_FILENAME_FOR_AUDIO_CONVERSATION, gxt) ?? "";
    }

    void ReadVehicleNames(Vehicle veh)
    {
        int model = veh.Model.Hash;
        string disp = Function.Call<string>(Hash.GET_DISPLAY_NAME_FROM_VEHICLE_MODEL, model) ?? "";
        vehModel = Label(disp);
        if (vehModel == "") vehModel = disp == "CARNOTFOUND" ? "" : disp;
        string make = Function.Call<string>((Hash)0xF7AF4F159FF99F97, model) ?? "";   // GET_MAKE_NAME_FROM_VEHICLE_MODEL
        vehMake = Label(make);
        if (vehMake == "" && make != "CARNOTFOUND") vehMake = make;
        vehClass = Label("VEH_CLASS_" + (int)veh.ClassType);
        // add-on packs often repeat the brand in the model name ("BMW M3" + "BMW"): drop the duplicate
        if (vehMake != "" && vehModel.StartsWith(vehMake, StringComparison.OrdinalIgnoreCase)) vehModel = vehModel.Substring(vehMake.Length).Trim();
    }

    // brand / model / class above the speedometer for a few seconds after getting in (replaces GTA's own)
    void DrawVehicleName()
    {
        if (aVehName < 3f) return;
        int a = A(aVehName);
        float right = 1920f - 70f - SafeX, bottom = 1080f - 60f - SafeY - 150f;
        Text(vehMake.ToUpperInvariant(), right, bottom - 78f, 0.36f, 4, 2, 255, 196, 60, a);
        Text(vehModel, right, bottom - 56f, 0.70f, 4, 2, 255, 255, 255, a);
        Text(vehClass.ToUpperInvariant(), right, bottom, 0.30f, 4, 2, 190, 195, 200, A(aVehName * 0.85f));
        Rect(right - 60f, bottom - 6f, 120f, 2f, 255, 196, 60, A(aVehName * 0.8f));
    }

    void DrawWeapon(Weapon w, bool armed, float top)
    {
        if (aWeapon < 3f || !armed) return;
        int a = A(aWeapon);
        float right = 1920f - 70f - SafeX;
        Text(w.LocalizedName?.ToUpperInvariant(), right, top, 0.45f, 4, 2, 235, 235, 235, a);
        if (w.MaxAmmoInClip > 1 || w.Ammo > 1)
        {
            int clip = w.AmmoInClip, total = Math.Max(0, w.Ammo - w.AmmoInClip);
            Text($"{clip}", right - 70f, top + 34f, 0.75f, 4, 2, 255, 255, 255, a);
            Text($"/ {total}", right, top + 46f, 0.45f, 4, 2, 190, 195, 200, A(aWeapon * 0.85f));
        }
    }

    void DrawStreet()
    {
        if (aStreet < 3f) return;
        float left = ringX + ringR + 70f + SafeX, bottom = ringY - 52f - SafeY - 70f;
        Text(street, left, bottom - 34f, 0.48f, 4, 1, 255, 255, 255, A(aStreet));
        Text(zone?.ToUpperInvariant(), left, bottom, 0.34f, 4, 1, 200, 205, 210, A(aStreet * 0.85f));
    }
}
