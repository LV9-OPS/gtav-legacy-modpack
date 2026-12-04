// Atelier (02/12/2026) - one menu for the car customisation mods. J opens / closes it. ScriptHookVDotNet 3.
//   The menu is drawn with its own boxes (help text flickered when another script or the game showed one).
//   Strobes            : aftermarket strobe kit (replaces Strobes.cs). 8 small light points (headlights, tail lights,
//                        windscreen top front / rear), each with its own random bursts of 1-4 short flashes and random
//                        dark gaps, so no two lamps line up. The car's real headlights are not touched.
//   Stickers           : opens StickerEditor (on foot, next to the car).
//   Suspensions / carrossage : opens the VStancer menu (closed ASI, its menu cannot be embedded: we press its F10 key).
//   Son moteur         : engine sound of the current car's model (Enter cycles auto -> the 11 addonsounds -> origine), saved in Atelier.ini.
//   Auto (no choice saved): every car within 150 m, yours and traffic, with an aftermarket exhaust (LSC "Échappement")
//                        gets a louder engine sound from the addonsounds pack, picked by class, plus exhaust pops.
//   Profils stance     : VStancer profiles (VStancer\Configs\*.ini): left arrow twice = delete (moved to VStancer\Configs_supprimes),
//                        right arrow = duplicate (<name>_copie.ini). VStancer's own menu cannot do it (closed ASI).
//   Reset roues / carrossage : Enter twice. VStancer has no reset and keeps its values in the car's memory, so the car is
//                        rebuilt stock (same model, LSC parts, colours, neons, plate) and the VStancer profiles of that model
//                        are moved to VStancer\Configs_supprimes (not erased).
//   Boîte de vitesses  : auto / manuelle (saved). Manual: left stick up = gear up, left stick down = gear down
//                        (keyboard: the vehicle lean keys). Reverse stays automatic (brake when stopped).
//   Always on: auto indicators (steer left / right for more than 0.4 s -> that indicator, off 0.6 s after
//   straightening), hands up (L3 + R3 on foot, unarmed; when wanted = surrender, see RealisticPolice.cs), tyre change
//   (E / D-pad right next to a burst tyre) and roadside repair of your own car (stopped, on foot at its front, E: engine, fuel tank,
//   steering geometry; the dents are put back, the body stays damaged: Los Santos Customs repairs it).
//   Menu keys: J or L1 + R1 (controller) open / close; up / down (D-pad) choose, Enter (A) select, Backspace (B) back.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;

public class Atelier : Script
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

    static readonly string[] Items = { "Strobes", "Stickers", "Suspensions / carrossage (VStancer)", "Son moteur", "Profils stance : supprimer / dupliquer", "Reset roues / carrossage (voiture actuelle)", "Boîte de vitesses", "Jantes chrome auto", "Supprimer le personnage (NewHero)" };
    bool menu, on, pressF10, manual, padHeld, chrome;
    int sel, resetArmedUntil, closeF10At, heroArmedUntil;
    Vehicle car;

    public Atelier()
    {
        manual = Settings.GetValue("Conduite", "Manuelle", false);
        chrome = Settings.GetValue("Jantes", "AutoChrome", false);
        Tick += OnTick;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.J && !e.Shift && !e.Control && !e.Alt) menu = !menu; };
        Aborted += (s, e) => StopStrobes();
    }

    // ---------- menu ----------
    static bool Pressed(int c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, c);

    void Menu()
    {
        foreach (int c in new[] { 27, 172, 173, 174, 175, 176, 177, 199, 200 }) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
        if (stance) { StanceMenu(); return; }
        if (Pressed(172)) sel = (sel + Items.Length - 1) % Items.Length;
        if (Pressed(173)) sel = (sel + 1) % Items.Length;
        if (Pressed(177)) { menu = false; return; }
        if (Pressed(176)) Select();
        if (sel == 8 && Pressed(174)) DeleteHero();
        if (!menu || stance) return;
        var lines = new List<string>();
        for (int i = 0; i < Items.Length; i++)
            lines.Add(i == 0 ? $"{Items[0]} : {(on ? "~g~ON" : "~r~OFF")}~s~" : i == 3 ? $"{Items[3]} : {SoundLabel()}"
                    : i == 5 && Game.GameTime < resetArmedUntil ? "~r~Entrée encore pour confirmer le reset~s~"
                    : i == 6 ? $"{Items[6]} : {(manual ? "~y~manuelle" : "auto")}~s~"
                    : i == 7 ? $"{Items[7]} : {(chrome ? "~g~ON" : "~r~OFF")}~s~"
                    : i == 8 ? (Game.GameTime < heroArmedUntil ? "~r~Êtes-vous sûr ? Gauche encore pour supprimer~s~" : $"{Items[8]} : Gauche") : Items[i]);
        DrawMenu("ATELIER", lines, sel, "Haut / Bas : choisir    Entrée : valider    J : fermer");
    }

    // own drawing, every frame, in the 16:9-safe scaled space
    static void DrawMenu(string title, List<string> lines, int selected, string footer)
    {
        const float x = 40f, y = 70f, w = 470f, lh = 27f;
        float h = 46f + lines.Count * lh + 34f;
        new GTA.UI.ContainerElement(new PointF(x, y), new SizeF(w, h), Color.FromArgb(190, 8, 8, 12)).ScaledDraw();
        new GTA.UI.ContainerElement(new PointF(x, y), new SizeF(w, 38f), Color.FromArgb(235, 20, 105, 190)).ScaledDraw();
        new GTA.UI.TextElement(title, new PointF(x + 12f, y + 3f), 0.6f, Color.White, GTA.UI.Font.ChaletComprimeCologne, GTA.UI.Alignment.Left, false, true).ScaledDraw();
        for (int i = 0; i < lines.Count; i++)
        {
            float ly = y + 44f + i * lh;
            if (i == selected) new GTA.UI.ContainerElement(new PointF(x, ly), new SizeF(w, lh), Color.FromArgb(200, 240, 240, 240)).ScaledDraw();
            new GTA.UI.TextElement(lines[i], new PointF(x + 14f, ly + 2f), 0.38f, i == selected ? Color.Black : Color.White, GTA.UI.Font.ChaletLondon, GTA.UI.Alignment.Left, false, false).ScaledDraw();
        }
        new GTA.UI.TextElement(footer, new PointF(x + 12f, y + h - 28f), 0.3f, Color.FromArgb(200, 200, 200), GTA.UI.Font.ChaletLondon, GTA.UI.Alignment.Left, false, false).ScaledDraw();
    }

    void Select()
    {
        Ped me = Game.Player.Character;
        switch (sel)
        {
            case 0:
                if (on) { StopStrobes(); break; }
                if (!me.IsInVehicle() || me.CurrentVehicle.Driver != me) { GTA.UI.Notification.Show("~b~Strobes~s~ : monte au volant d'abord."); break; }
                car = me.CurrentVehicle; on = true;
                break;
            case 1:
                menu = false;
                if (me.IsInVehicle()) { GTA.UI.Notification.Show("~b~Stickers~s~ : descends de la voiture et mets-toi à côté."); break; }
                AppDomain.CurrentDomain.SetData("Atelier.Stickers", true);   // read by StickerEditor.cs (same script domain)
                break;
            case 2:
                menu = false;
                pressF10 = true;   // next tick, once our help text is gone
                break;
            case 3:
                if (!me.IsInVehicle()) { GTA.UI.Notification.Show("~b~Son moteur~s~ : monte dans la voiture d'abord."); break; }
                string key = me.CurrentVehicle.Model.Hash.ToString(), cur = Settings.GetValue("Son", key, "");
                int idx = Array.IndexOf(Sounds, cur);   // "" (auto) -> -1 -> first sound; last ("origine") -> back to auto
                string next = idx + 1 >= Sounds.Length ? "" : Sounds[idx + 1];
                Settings.SetValue("Son", key, next);
                Settings.Save();
                nextAudio = 0;   // apply now
                break;
            case 4:
                stance = true; ssel = 0; armedDelete = null;
                break;
            case 5:
                if (!me.IsInVehicle() || me.CurrentVehicle.Driver != me) { GTA.UI.Notification.Show("~b~Reset~s~ : monte au volant d'abord."); break; }
                if (Game.GameTime >= resetArmedUntil) { resetArmedUntil = Game.GameTime + 3000; break; }
                resetArmedUntil = 0;
                ResetCar(me);
                break;
            case 6:
                manual = !manual; mg = 0;
                Settings.SetValue("Conduite", "Manuelle", manual);
                Settings.Save();
                break;
            case 8:
                GTA.UI.Notification.Show("~y~Personnage~s~ : flèche gauche pour le supprimer.");
                break;
            case 7:
                chrome = !chrome;
                if (!chrome) RestoreRims();
                Settings.SetValue("Jantes", "AutoChrome", chrome);
                Settings.Save();
                break;
        }
    }

    // ---------- reset: rebuild the current car stock ----------
    void ResetCar(Ped me)
    {
        Vehicle old = me.CurrentVehicle;
        if (on && car == old) StopStrobes();

        // VStancer profiles of this model ([ID] ModelHash = hex), moved aside so VStancer does not re-apply them
        int moved = 0;
        string hex = ((uint)old.Model.Hash).ToString("X8");
        if (Directory.Exists(StanceDir))
            foreach (string f in Directory.GetFiles(StanceDir, "*.ini"))
            {
                if (!File.ReadAllLines(f).Any(l => l.Replace(" ", "").Equals("ModelHash=" + hex, StringComparison.OrdinalIgnoreCase))) continue;
                string bin = Path.Combine(Path.GetDirectoryName(StanceDir), "Configs_supprimes");
                Directory.CreateDirectory(bin);
                File.Move(f, Path.Combine(bin, $"{Path.GetFileNameWithoutExtension(f)}_{DateTime.Now:yyyyMMdd_HHmmss}.ini"));
                moved++;
            }

        // copy what LSC can change
        var m = old.Mods;
        var wheelType = m.WheelType;
        var mods = m.ToArray().Select(x => new { x.Type, x.Index, x.Variation }).ToList();
        var toggles = new[] { VehicleToggleModType.Turbo, VehicleToggleModType.TireSmoke, VehicleToggleModType.XenonHeadlights }.Where(t => m[t].IsInstalled).ToList();
        var neons = new[] { VehicleNeonLight.Left, VehicleNeonLight.Right, VehicleNeonLight.Front, VehicleNeonLight.Back }.Where(n => m.HasNeonLight(n) && m.IsNeonLightsOn(n)).ToList();
        var extras = Enumerable.Range(0, 15).Where(i => old.ExtraExists(i)).ToDictionary(i => i, i => old.IsExtraOn(i));
        var pc = m.PrimaryColor; var sc = m.SecondaryColor; var pearl = m.PearlescentColor; var rim = m.RimColor;
        bool cp = m.IsPrimaryColorCustom, cs = m.IsSecondaryColorCustom;
        var cpc = m.CustomPrimaryColor; var csc = m.CustomSecondaryColor;
        var neonColor = m.NeonLightsColor; var smoke = m.TireSmokeColor; var tint = m.WindowTint;
        int livery = m.Livery; string plate = m.LicensePlate; var plateStyle = m.LicensePlateStyle;
        Model model = old.Model; Vector3 pos = old.Position; float heading = old.Heading;

        old.Delete();
        Vehicle v = World.CreateVehicle(model, pos, heading);
        if (v == null) { GTA.UI.Notification.Show("~r~Reset~s~ : la voiture n'a pas pu être recréée."); return; }

        var n2 = v.Mods;
        n2.InstallModKit();
        n2.WheelType = wheelType;
        foreach (var x in mods) { n2[x.Type].Index = x.Index; n2[x.Type].Variation = x.Variation; }
        foreach (var t in toggles) n2[t].IsInstalled = true;
        n2.PrimaryColor = pc; n2.SecondaryColor = sc; n2.PearlescentColor = pearl; n2.RimColor = rim;
        if (cp) n2.CustomPrimaryColor = cpc;
        if (cs) n2.CustomSecondaryColor = csc;
        foreach (var nl in neons) n2.SetNeonLightsOn(nl, true);
        n2.NeonLightsColor = neonColor; n2.TireSmokeColor = smoke; n2.WindowTint = tint;
        if (livery >= 0) n2.Livery = livery;
        n2.LicensePlate = plate; n2.LicensePlateStyle = plateStyle;
        foreach (var e in extras) v.ToggleExtra(e.Key, e.Value);
        v.IsPersistent = true;
        me.SetIntoVehicle(v, VehicleSeat.Driver);
        applied.Remove(old.Handle); nextAudio = 0;   // engine sound re-applied to the new car

        if (moved > 0) { menu = false; pressF10 = true; closeF10At = Game.GameTime + 600; }   // open + close VStancer's menu so it re-reads Configs
        GTA.UI.Notification.Show($"~b~Reset~s~ : roues et carrossage d'origine." + (moved > 0 ? $" {moved} profil(s) VStancer mis dans VStancer\\Configs_supprimes." : ""));
    }

    // ---------- VStancer profiles (VStancer\Configs\*.ini; VStancer re-reads the folder when its menu opens) ----------
    bool stance;
    int ssel, armedUntil;
    string armedDelete;
    string StanceDir => Path.Combine(Path.GetDirectoryName(BaseDirectory.TrimEnd('\\', '/')), "VStancer", "Configs");

    void StanceMenu()
    {
        string[] files = Directory.Exists(StanceDir) ? Directory.GetFiles(StanceDir, "*.ini").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];
        if (Pressed(177)) { stance = false; return; }
        if (files.Length > 0)
        {
            ssel = Math.Min(ssel, files.Length - 1);
            if (Pressed(172)) { ssel = (ssel + files.Length - 1) % files.Length; armedDelete = null; }
            if (Pressed(173)) { ssel = (ssel + 1) % files.Length; armedDelete = null; }
            string f = files[ssel], name = Path.GetFileNameWithoutExtension(f);
            if (Pressed(174))   // delete: press twice; the file goes to VStancer\Configs_supprimes, not erased
            {
                if (armedDelete == f && Game.GameTime < armedUntil)
                {
                    string bin = Path.Combine(Path.GetDirectoryName(StanceDir), "Configs_supprimes");
                    Directory.CreateDirectory(bin);
                    File.Move(f, Path.Combine(bin, $"{name}_{DateTime.Now:yyyyMMdd_HHmmss}.ini"));
                    GTA.UI.Notification.Show($"~b~Stance~s~ : profil « {name} » supprimé (copie dans VStancer\\Configs_supprimes).");
                    armedDelete = null;
                }
                else { armedDelete = f; armedUntil = Game.GameTime + 3000; }
            }
            if (Pressed(175))
            {
                string copy; int n = 1;
                do copy = Path.Combine(StanceDir, $"{name}_copie{(n > 1 ? " " + n : "")}.ini"); while (File.Exists(copy) && ++n < 100);
                File.Copy(f, copy);
                GTA.UI.Notification.Show($"~b~Stance~s~ : « {name} » dupliqué en « {Path.GetFileNameWithoutExtension(copy)} ».");
            }
        }
        files = Directory.Exists(StanceDir) ? Directory.GetFiles(StanceDir, "*.ini").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];   // after a delete / copy
        var lines = files.Select(f => Path.GetFileNameWithoutExtension(f)).ToList();
        if (lines.Count == 0) lines.Add("(aucun profil : crée-en un dans VStancer, F10)");
        if (armedDelete != null && Game.GameTime < armedUntil) lines.Add("~r~Gauche encore pour supprimer~s~");
        DrawMenu("PROFILS STANCE", lines, files.Length > 0 ? Math.Min(ssel, files.Length - 1) : -1, "Gauche : supprimer    Droite : dupliquer    Retour arrière : retour");
    }

    // ---------- engine sounds ----------
    static readonly string[] Sounds = { "rb26dett", "toysupmk4", "k20a", "rotary7", "lambov10", "gt3flat6", "brabus850", "predatorv8", "m297zonda", "m158huayra", "musv8", "origine" };
    static readonly Dictionary<VehicleClass, string[]> ByClass = new Dictionary<VehicleClass, string[]>
    {
        { VehicleClass.Compacts, new[] { "k20a", "rb26dett" } },
        { VehicleClass.Sedans, new[] { "brabus850", "toysupmk4", "k20a" } },
        { VehicleClass.Coupes, new[] { "brabus850", "rb26dett", "toysupmk4" } },
        { VehicleClass.Muscle, new[] { "predatorv8", "musv8" } },
        { VehicleClass.SportsClassics, new[] { "gt3flat6", "predatorv8", "m297zonda" } },
        { VehicleClass.Sports, new[] { "rb26dett", "toysupmk4", "rotary7", "gt3flat6", "brabus850" } },
        { VehicleClass.Super, new[] { "lambov10", "m158huayra", "m297zonda", "gt3flat6" } },
        { VehicleClass.SUVs, new[] { "brabus850", "predatorv8" } },
        { VehicleClass.OffRoad, new[] { "predatorv8" } },
    };
    static readonly HashSet<int> Custom = new HashSet<int>(new[] { "bnr32", "skyline", "a80", "lhuracant", "r8ppi", "rmodlp570", "huayra14", "fd2", "rx7tunable", "rx7tunable2" }.Select(n => new Model(n).Hash));
    readonly Dictionary<int, string> applied = new Dictionary<int, string>();   // vehicle handle -> sound forced on it
    int nextAudio, nextPrune;

    string SoundLabel()
    {
        Ped me = Game.Player.Character;
        if (!me.IsInVehicle()) return "(dans une voiture)";
        string s = Settings.GetValue("Son", me.CurrentVehicle.Model.Hash.ToString(), "");
        return s == "" ? "auto (pot modifié)" : s;
    }

    // saved choice for the model, else a class sound when the car has an aftermarket exhaust, else null (game sound)
    string Wanted(Vehicle v)
    {
        string s = Settings.GetValue("Son", v.Model.Hash.ToString(), "");
        if (s == "origine") return null;
        if (s != "") return s;
        if (Custom.Contains(v.Model.Hash)) return null;   // already has its own addonsounds engine (vehicles.meta)
        if (v.Mods[VehicleModType.Exhaust].Index < 0 || !ByClass.TryGetValue(v.ClassType, out var pool)) return null;
        return pool[(v.Model.Hash & 0x7fffffff) % pool.Length];   // same model -> same sound
    }

    void EngineSounds()
    {
        if (Game.GameTime < nextAudio) return;
        nextAudio = Game.GameTime + 1000;
        foreach (var v in World.GetNearbyVehicles(Game.Player.Character.Position, 150f))
        {
            if (!v.Model.IsCar) continue;
            string want = Wanted(v);
            applied.TryGetValue(v.Handle, out string cur);
            if (want == cur) continue;
            // shortcut: going back uses the model name, right for game cars; an add-on car keeps the forced sound until it respawns
            string name = want ?? Function.Call<string>(Hash.GET_DISPLAY_NAME_FROM_VEHICLE_MODEL, v.Model.Hash).ToLowerInvariant();
            Function.Call((Hash)0x4F0C413926060B38, v, name);   // FORCE_USE_AUDIO_GAME_OBJECT
            Function.Call((Hash)0x2BE4BC731D039D5A, v, want != null);   // ENABLE_VEHICLE_EXHAUST_POPS
            if (want == null) applied.Remove(v.Handle); else applied[v.Handle] = want;
        }
        if (Game.GameTime >= nextPrune)
        {
            nextPrune = Game.GameTime + 30000;
            foreach (int h in applied.Keys.ToList()) if (!(Entity.FromHandle(h) is Vehicle x) || !x.Exists()) applied.Remove(h);
        }
    }

    static void TapKey(byte vk)
    {
        byte scan = (byte)MapVirtualKey(vk, 0);
        keybd_event(vk, scan, 0, UIntPtr.Zero);
        Script.Wait(60);
        keybd_event(vk, scan, 2, UIntPtr.Zero);   // KEYEVENTF_KEYUP
    }

    // ---------- strobes ----------
    struct Lamp
    {
        public string Bone; public float Side, Up, Out; public bool Red;
        public Lamp(string bone, float side, float up, float out_, bool red) { Bone = bone; Side = side; Up = up; Out = out_; Red = red; }
    }
    // Out > 0 = in front of the bone, < 0 = behind: just outside the lamp glass, so the point is visible.
    static readonly Lamp[] Lamps =
    {
        new Lamp("headlight_l",   0f,    0f,    0.03f, false),   // on the lamp glass
        new Lamp("headlight_r",   0f,    0f,    0.03f, false),
        new Lamp("taillight_l",   0f,    0f,   -0.03f, true),
        new Lamp("taillight_r",   0f,    0f,   -0.03f, true),
        new Lamp("windscreen",   -0.35f, 0.2f, -0.05f, false),   // top of the windscreen, just behind the glass
        new Lamp("windscreen",    0.35f, 0.2f, -0.05f, false),
        new Lamp("windscreen_r", -0.35f, 0.15f, 0.05f, true),    // top of the rear window, just inside
        new Lamp("windscreen_r",  0.35f, 0.15f, 0.05f, true),
    };
    readonly int[] lampOnUntil = new int[8], lampNext = new int[8], lampLeft = new int[8];
    readonly Random rnd = new Random();

    void StopStrobes()
    {
        on = false;
        car = null;
    }

    void Strobes()
    {
        if (car == null || !car.Exists() || car.IsDead || Game.Player.Character.CurrentVehicle != car) { StopStrobes(); return; }
        int t = Game.GameTime;
        Vector3 f = car.ForwardVector, r = car.RightVector, u = car.UpVector;
        for (int i = 0; i < Lamps.Length; i++)
        {
            if (t >= lampNext[i])   // next flash: bursts of 1-4 short flashes, then a random dark gap
            {
                if (lampLeft[i] <= 0) lampLeft[i] = rnd.Next(1, 5);
                lampOnUntil[i] = t + rnd.Next(30, 70);
                lampLeft[i]--;
                lampNext[i] = lampOnUntil[i] + (lampLeft[i] > 0 ? rnd.Next(40, 100) : rnd.Next(150, 1100));
            }
            if (t >= lampOnUntil[i]) continue;
            var l = Lamps[i];
            int b = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, car, l.Bone);
            if (b < 0) continue;
            // + velocity x frame time: bone positions are read before this frame's physics step, so at speed the points trailed behind the lamps
            Vector3 p = Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, car, b) + r * l.Side + u * l.Up + f * l.Out + car.Velocity * Game.LastFrameTime;
            Color c = l.Red ? Color.FromArgb(255, 255, 20, 20) : Color.FromArgb(255, 255, 255, 255);
            World.DrawMarker(MarkerType.Sphere, p, Vector3.Zero, Vector3.Zero, new Vector3(0.07f, 0.07f, 0.07f), c);
            Function.Call(Hash.DRAW_LIGHT_WITH_RANGE, p.X, p.Y, p.Z, c.R, c.G, c.B, 1.8f, 6f);
        }
    }

    // ---------- roadside jobs on your own car (stopped, on foot, context key E / D-pad right) ----------
    //   next to a burst tyre: change that tyre (6 s).
    //   at the front: engine, fuel tank and steering (8 s). The pull to one side comes from the crash deformation of
    //   the suspension, which only SET_VEHICLE_FIXED undoes; so the car is fully fixed, then the dents away from the
    //   wheels are put back (sampled before with GET_VEHICLE_DEFORMATION_AT_POS, re-applied with SET_VEHICLE_DAMAGE,
    //   same method as Kiminaze's VehicleDeformation), plus smashed windows and lost doors. The body stays damaged.
    static readonly string[] WheelBones = { "wheel_lf", "wheel_rf", "wheel_lm1", "wheel_rm1", "wheel_lr", "wheel_rr" };   // tyre index = array index
    Vehicle repairCar;
    int repairUntil, repairTyre = -1;

    static bool Damaged(Vehicle v) => v.EngineHealth < 990f || v.PetrolTankHealth < 990f || v.Wheels.GetAllWheels().Any(w => w.Health < 990f);

    void SelfRepair(Ped me)
    {
        if (repairCar != null)
        {
            if (!repairCar.Exists() || me.IsDead || me.IsInVehicle() || me.Position.DistanceTo(repairCar.Position) > 6f) { EndRepair(me, false); return; }
            int left = repairUntil - Game.GameTime, total = repairTyre >= 0 ? 6000 : 8000;
            if (left > 0) { GTA.UI.Screen.ShowSubtitle($"{(repairTyre >= 0 ? "Changement du pneu" : "Réparation moteur et direction")}… {100 - left * 100 / total} %", 100); return; }
            EndRepair(me, true);
            return;
        }
        if (menu || me.IsInVehicle() || me.IsDead) return;
        Vehicle v = Game.Player.LastVehicle;
        if (v == null || !v.Exists() || v.IsDead || v.Speed > 0.5f || v.Driver != null && v.Driver.Exists()) return;
        if (me.Position.DistanceTo(v.Position) > 5f) return;
        int tyre = -1;
        for (int i = 0; i < WheelBones.Length; i++)
        {
            int b = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, WheelBones[i]);
            if (b < 0 || !Function.Call<bool>(Hash.IS_VEHICLE_TYRE_BURST, v, i, false)) continue;
            if (Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, v, b).DistanceTo(me.Position) < 1.4f) { tyre = i; break; }
        }
        Vector3 d = me.Position - v.Position;
        bool front = d.Length() < 4.5f && Vector3.Dot(d, v.ForwardVector) > 1f && Damaged(v);
        if (tyre < 0 && !front) return;
        GTA.UI.Screen.ShowHelpTextThisFrame(tyre >= 0 ? "~INPUT_CONTEXT~ Changer le pneu" : "~INPUT_CONTEXT~ Réparer moteur et direction (pas la carrosserie : Los Santos Customs)");
        if (!Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, 51)) return;
        repairCar = v; repairTyre = tyre; repairUntil = Game.GameTime + (tyre >= 0 ? 6000 : 8000);
        me.Heading = (v.Position - me.Position).ToHeading();
        string dict = tyre >= 0 ? "amb@medic@standing@tendtodead@idle_a" : "mini@repair", anim = tyre >= 0 ? "idle_a" : "fixing_a_player";   // kneeling at the wheel / bent over the engine
        if (tyre < 0) Function.Call(Hash.SET_VEHICLE_DOOR_OPEN, v, 4, false, false);   // bonnet
        Function.Call(Hash.REQUEST_ANIM_DICT, dict);
        for (int t = 0; t < 20 && !Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict); t++) Wait(50);
        Function.Call(Hash.TASK_PLAY_ANIM, me, dict, anim, 8f, -8f, -1, 1, 0f, false, false, false);
    }

    void EndRepair(Ped me, bool done)
    {
        Vehicle v = repairCar;
        int tyre = repairTyre;
        repairCar = null; repairTyre = -1;
        me.Task.ClearAll();
        if (v == null || !v.Exists()) return;
        if (tyre < 0) Function.Call(Hash.SET_VEHICLE_DOOR_SHUT, v, 4, false);
        if (!done) { GTA.UI.Notification.Show("~b~Réparation~s~ interrompue."); return; }
        if (tyre >= 0)
        {
            Function.Call(Hash.SET_VEHICLE_TYRE_FIXED, v, tyre);
            GTA.UI.Notification.Show("~b~Pneu~s~ changé.");
            return;
        }
        FixMechanicsKeepBody(v);
        GTA.UI.Notification.Show("~b~Réparation~s~ : moteur et direction réparés. La carrosserie se répare chez Los Santos Customs.");
    }

    void FixMechanicsKeepBody(Vehicle v)
    {
        // 1) what the body looks like now
        var dims = v.Model.Dimensions;
        Vector3 lo = dims.rearBottomLeft, hi = dims.frontTopRight, mid = (lo + hi) * 0.5f, half = (hi - lo) * 0.5f;
        var wheels = new List<Vector3>();
        foreach (string wb in WheelBones)
        {
            int b = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, wb);
            if (b >= 0) wheels.Add(v.GetPositionOffset(Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, v, b)));
        }
        var dents = new List<Tuple<Vector3, float>>();   // offset, inward depth
        for (float x = -1f; x <= 1.01f; x += 0.25f)
            for (float y = -1f; y <= 1.01f; y += 0.25f)
                for (float z = -1f; z <= 1.01f; z += 0.5f)
                {
                    Vector3 off = mid + new Vector3(x * half.X, y * half.Y, z * half.Z);
                    if (wheels.Any(w => new Vector2(w.X - off.X, w.Y - off.Y).Length() < 0.8f)) continue;   // never re-bend a wheel
                    float depth = InwardDepth(v, off);
                    if (depth > 0.05f) dents.Add(Tuple.Create(off, depth));
                }
        var windows = Enumerable.Range(0, 8).Where(i => !Function.Call<bool>(Hash.IS_VEHICLE_WINDOW_INTACT, v, i)).ToList();
        var lostDoors = Enumerable.Range(0, 6).Where(i => Function.Call<bool>(Hash.IS_VEHICLE_DOOR_DAMAGED, v, i)).ToList();
        float body = v.BodyHealth, dirt = v.DirtLevel;
        var burst = Enumerable.Range(0, WheelBones.Length).Where(i => Function.Call<bool>(Hash.IS_VEHICLE_TYRE_BURST, v, i, false)).ToList();   // tyres are a separate job

        // 2) full fix (suspension / steering geometry included)
        Function.Call(Hash.SET_VEHICLE_FIXED, v);
        Function.Call(Hash.SET_VEHICLE_DEFORMATION_FIXED, v);

        // 3) dents back: damage = radius, raised by 5 per frame until each point is as deep as before (max 50 frames)
        var power = dents.Select(_ => 45f).ToArray();
        for (int it = 0; it < 50 && dents.Count > 0; it++)
        {
            bool more = false;
            for (int i = 0; i < dents.Count; i++)
            {
                if (InwardDepth(v, dents[i].Item1) >= dents[i].Item2) continue;
                power[i] += 5f; more = true;
                Vector3 o = dents[i].Item1;
                Function.Call(Hash.SET_VEHICLE_DAMAGE, v, o.X, o.Y, o.Z, power[i], power[i], true);
            }
            if (!more) break;
            Wait(0);
        }
        foreach (int w in windows) Function.Call(Hash.SMASH_VEHICLE_WINDOW, v, w);
        foreach (int d in lostDoors) Function.Call(Hash.SET_VEHICLE_DOOR_BROKEN, v, d, true);
        foreach (int t in burst) Function.Call(Hash.SET_VEHICLE_TYRE_BURST, v, t, true, 1000f);
        v.BodyHealth = body; v.DirtLevel = dirt;
        v.EngineHealth = 1000f; v.PetrolTankHealth = 1000f;   // re-denting can knock these again
        foreach (var w in v.Wheels.GetAllWheels()) w.Health = 1000f;
        v.IsUndriveable = false;
    }

    static float InwardDepth(Vehicle v, Vector3 off)
    {
        Vector3 d = Function.Call<Vector3>(Hash.GET_VEHICLE_DEFORMATION_AT_POS, v, off.X, off.Y, off.Z);
        Vector3 inward = -off; inward.Normalize();
        return Vector3.Dot(d, inward);
    }

    // ---------- delete the NewHero character: left, left again within 4 s, then type his name ----------
    void DeleteHero()
    {
        if (Game.GameTime >= heroArmedUntil) { heroArmedUntil = Game.GameTime + 4000; return; }
        heroArmedUntil = 0; menu = false;
        string name = ScriptSettings.Load(@"scripts\NewHero.ini").GetValue("Hero", "Name", "Nouveau héros").Trim();
        GTA.UI.Screen.ShowSubtitle("Tape le nom du personnage pour confirmer la suppression", 15000);
        string typed = Game.GetUserInput(WindowTitle.EnterMessage60, "", 40);   // blocks until Enter / Escape
        GTA.UI.Screen.ShowSubtitle("", 1);
        if (string.Equals(typed?.Trim(), name, StringComparison.OrdinalIgnoreCase))
            AppDomain.CurrentDomain.SetData("NewHero.Reset", true);   // done by NewHero.cs (same script domain)
        else
            GTA.UI.Notification.Show($"~y~Personnage~s~ : nom différent de « {name} », suppression annulée.");
    }

    // ---------- auto chrome rims: the player's vehicle gets chrome wheel colour (stock or modded rims) ----------
    readonly List<KeyValuePair<Vehicle, VehicleColor>> rimBefore = new List<KeyValuePair<Vehicle, VehicleColor>>();

    void AutoChrome(Ped me)
    {
        Vehicle v = me.CurrentVehicle;
        if (!chrome || v == null || v.Mods.RimColor == VehicleColor.Chrome) return;
        if (!rimBefore.Any(p => p.Key == v)) rimBefore.Add(new KeyValuePair<Vehicle, VehicleColor>(v, v.Mods.RimColor));
        v.Mods.RimColor = VehicleColor.Chrome;   // also re-applied if LSC changes it while ON
    }

    // OFF: give back the rim colour of the vehicles chromed in this session
    void RestoreRims()
    {
        foreach (var p in rimBefore) if (p.Key.Exists()) p.Key.Mods.RimColor = p.Value;
        rimBefore.Clear();
    }

    // ---------- manual gearbox: left stick up = gear up, down = gear down ----------
    int mg;
    bool stickArmed = true;

    void Gearbox(Ped me)
    {
        Vehicle v = me.CurrentVehicle;
        if (!manual || v == null || v.Driver != me || !(v.Model.IsCar || v.Model.IsBike || v.Model.IsQuadBike)) { mg = 0; return; }
        float y = Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 60), x = Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 59);   // VEH_MOVE_UD (up < 0), VEH_MOVE_LR
        if (Math.Abs(y) < 0.3f) stickArmed = true;
        if (mg < 1 || v.Speed < 1f && mg > 1) mg = 1;   // stopped: back to 1st (the game drops to neutral, the held gear stayed 4th-5th)
        if (stickArmed && Math.Abs(x) < 0.5f && !menu)
        {
            if (y < -0.75f && mg < v.HighGear) { mg++; stickArmed = false; }
            else if (y > 0.75f && mg > 1) { mg--; stickArmed = false; }
        }
        if (v.CurrentGear == 0) return;   // reversing: the game handles reverse
        if (v.CurrentGear != mg || v.NextGear != mg) { v.NextGear = mg; v.CurrentGear = mg; }   // hold the chosen gear
    }

    // ---------- hands up: L3 + R3 (both sticks) on foot, unarmed; again to lower them ----------
    // When wanted, "Police.HandsUp" tells RealisticPolice.cs that you surrender (an officer comes to cuff you).
    bool handsUp, sticksHeld;

    void HandsUp(Ped me)
    {
        bool sticks = Game.LastInputMethod == InputMethod.GamePad
                      && Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 209) && Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 210);   // FRONTEND_LS + RS
        bool pressed = sticks && !sticksHeld;
        sticksHeld = sticks;
        bool canRaise = !me.IsInVehicle() && !me.IsDead && me.Weapons.Current.Hash == WeaponHash.Unarmed;
        if (handsUp && (!canRaise || pressed))
        {
            handsUp = false;
            AppDomain.CurrentDomain.SetData("Police.HandsUp", null);
            if (canRaise) me.Task.ClearAll();
            return;
        }
        if (handsUp && Game.Player.WantedLevel > 0) AppDomain.CurrentDomain.SetData("Police.HandsUp", true);   // hands already up when the stars come
        if (!pressed || !canRaise || handsUp) return;
        handsUp = true;
        Function.Call(Hash.REQUEST_ANIM_DICT, "random@mugging3");
        for (int t = 0; t < 20 && !Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "random@mugging3"); t++) Wait(50);
        Function.Call(Hash.TASK_PLAY_ANIM, me, "random@mugging3", "handsup_standing_base", 8f, -8f, -1, 49, 0f, false, false, false);
        if (Game.Player.WantedLevel > 0) AppDomain.CurrentDomain.SetData("Police.HandsUp", true);
    }

    // ---------- auto indicators: steer one way for more than 0.4 s ----------
    int steerSide = -1, steerSince, centreSince, ourInd = -1;

    void Indicators(Ped me)
    {
        Vehicle v = me.CurrentVehicle;
        if (v == null || v.Driver != me) { steerSide = -1; ourInd = -1; return; }
        float x = Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 59);
        int side = x < -0.35f ? 1 : x > 0.35f ? 0 : -1;   // SET_VEHICLE_INDICATOR_LIGHTS: 1 = left, 0 = right
        int t = Game.GameTime;
        if (side >= 0)
        {
            centreSince = 0;
            if (side != steerSide) { steerSide = side; steerSince = t; }
            if (t - steerSince >= 400 && ourInd != side)
            {
                Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, v, side, true);
                Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, v, 1 - side, false);
                ourInd = side;
            }
            return;
        }
        steerSide = -1;
        if (ourInd < 0) return;
        if (centreSince == 0) centreSince = t;
        if (t - centreSince < 600) return;
        Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, v, 0, false);
        Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, v, 1, false);
        ourInd = -1;
    }

    void OnTick(object sender, EventArgs e)
    {
        // controller: L1 + R1 (FRONTEND_LB 205 + FRONTEND_RB 206) toggles the menu like J; gamepad only, so Q + E on the keyboard do nothing
        bool pad = Game.LastInputMethod == InputMethod.GamePad && Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 205) && Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, 206);
        if (pad && !padHeld) menu = !menu;
        padHeld = pad;
        if (pressF10) { pressF10 = false; TapKey(0x79); }   // VK_F10 = VStancer MenuKey (VStancer\settings_menu.ini)
        if (closeF10At > 0 && Game.GameTime >= closeF10At) { closeF10At = 0; TapKey(0x79); }   // close it again after a reset
        if (menu) Menu();
        if (on) Strobes();
        EngineSounds();
        Ped me = Game.Player.Character;
        SelfRepair(me);
        Gearbox(me);
        Indicators(me);
        HandsUp(me);
        AutoChrome(me);
    }
}
