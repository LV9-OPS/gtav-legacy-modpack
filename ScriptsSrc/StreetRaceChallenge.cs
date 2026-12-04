// StreetRaceChallenge (01/12/2026) - street race challenges against NPC drivers (ScriptHookVDotNet 3).
//  Radar: NPC drivers in sports / super / muscle / sports-classic cars within 200 m get a small purple race-car icon.
//  Any car works: within 20 m of an NPC driver, honk twice quickly. If he is up for it (sports 3/4, others 2/5) he pulls over.
//  Stop next to him: the challenge box opens.
//    left (arrow / D-pad left)  : race type      up / down : bet (100 to 50 000 $)
//    right (arrow / D-pad right / E) : accept     Backspace / B : cancel
//  Race types:
//    DRAG       ~500 m straight ahead, first at the line wins.
//    DRIFT      90 s around the start: controlled slides score (angle x speed) with a growing multiplier (x1..x5);
//               touching anything loses the running streak. Highest total wins. The NPC car gets less grip, so it really slides.
//    LONGUE     4-6 km (open road / highway, no-hesi style): near misses with traffic +points, speed multiplier
//               (<80 km/h x0.5, <130 x1, <180 x2, <230 x3, faster x4), first at the finish +5000. Highest score wins.
//    TOUT-TERRAIN  only in an off-road car or SUV: ~1.2 km across country, first there wins.
//  NPC racers drive with max ability, aggressiveness and racing modifier, and a little extra engine power.
//  Win = +bet and street reputation (100 REP + up to 400 for big bets, 9 ranks, saved in scripts\StreetRaceChallenge.ini); lose = -bet, reputation unchanged. Over 600 m behind (point-to-point) or leaving the drift zone = lost; 2+ stars = cancelled.
//  Elite racers (02/12): every 6-12 min of driving, a rare named racer in a fully tuned car cruises nearby (gold race-car icon).
//  Always accepts, minimum bet 2 500 $, drives harder (more power, top ability), and a win gives 3x the reputation.
// Delete this file to remove it.
using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;

public class StreetRaceChallenge : Script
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
    static readonly int[] Bets = { 100, 250, 500, 1000, 2500, 5000, 10000, 25000, 50000 };
    static readonly string[] ModeNames = { "DRAG (ligne droite)", "DRIFT (points)", "LONGUE (autoroute, points)", "TOUT-TERRAIN (4x4)" };
    const int Drag = 0, DriftMode = 1, Long = 2, OffRoad = 3;

    readonly Random rnd = new Random();
    readonly Dictionary<int, Blip> racerBlips = new Dictionary<int, Blip>();
    readonly HashSet<int> declined = new HashSet<int>();   // drivers who said no
    int nextHelp, cooldownUntil, nextBlipScan, lastHornAt = -10000, hornTarget;
    bool racing;
    static float boost;    // extra engine power for the current rival (elite racers)
    int repMult = 1;

    public StreetRaceChallenge()
    {
        Tick += OnTick;
        Aborted += (s, e) => { ClearRacerBlips(); RemoveElite(); };
    }

    // ---------- elite racers: rare, tuned, better drivers, 3x REP ----------
    static readonly string[] EliteModels = { "a80", "bnr32", "skyline", "2015gtr", "evo10", "fd2", "nis13", "gcwrxsti", "nznismo24", "filthynsx",
        "is300", "celgt4", "911turbos", "m2f22", "lhuracant", "c8z06", "jester4", "zr350", "sultanrs", "elegy", "comet6", "rt3000", "silvias15", "rx7tunable", "evo9", "20supra" };
    static readonly string[] EliteNames = { "Kenji 'Typhon' Mori", "Lena Volk", "Dante Reyes", "Yuki Sato", "Marco Bellini", "Sasha Kuznetsova",
        "Tariq 'Sable' Haddad", "Hiro Tanaka", "Nina 'Volt' Duarte", "Viktor Kral", "Aiko Mizuno", "Rico 'Diesel' Santana" };
    Vehicle eliteCar; Ped eliteDriver; Blip eliteBlip; string eliteName;
    int nextElite = Game.GameTime + 240000, eliteUntil, nextEliteCheck;

    bool IsElite(Vehicle v) => eliteCar != null && eliteCar.Exists() && v.Handle == eliteCar.Handle;

    void RemoveElite()
    {
        if (eliteBlip != null && eliteBlip.Exists()) eliteBlip.Delete();
        if (eliteDriver != null && eliteDriver.Exists()) { eliteDriver.IsPersistent = false; eliteDriver.MarkAsNoLongerNeeded(); }
        if (eliteCar != null && eliteCar.Exists()) { eliteCar.IsPersistent = false; eliteCar.MarkAsNoLongerNeeded(); }
        eliteCar = null; eliteDriver = null; eliteBlip = null;
    }

    static void TuneFully(Vehicle v, Random rnd)
    {
        Function.Call(Hash.SET_VEHICLE_MOD_KIT, v, 0);
        foreach (int i in new[] { 0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 15, 16, 23, 48 })
        {
            int n = Function.Call<int>(Hash.GET_NUM_VEHICLE_MODS, v, i);
            if (n <= 0) continue;
            bool perf = i == 11 || i == 12 || i == 13 || i == 15 || i == 16;   // engine, brakes, gearbox, suspension, armour: maxed
            Function.Call(Hash.SET_VEHICLE_MOD, v, i, perf ? n - 1 : rnd.Next(n), false);
        }
        Function.Call(Hash.TOGGLE_VEHICLE_MOD, v, 18, true);   // turbo
        Function.Call(Hash.TOGGLE_VEHICLE_MOD, v, 22, true);   // xenon
        Function.Call(Hash.SET_VEHICLE_WINDOW_TINT, v, 1);
        int[] paint = { 27, 28, 29, 35, 36, 38, 53, 55, 64, 70, 88, 89, 92, 120, 135, 138, 145, 158 };
        Function.Call(Hash.SET_VEHICLE_COLOURS, v, paint[rnd.Next(paint.Length)], 12);
        int[,] neon = { { 255, 0, 255 }, { 0, 150, 255 }, { 0, 255, 140 }, { 255, 60, 0 }, { 255, 255, 255 } };
        int k = rnd.Next(5);
        for (int n = 0; n < 4; n++) Function.Call(Hash.SET_VEHICLE_NEON_ENABLED, v, n, true);
        Function.Call(Hash.SET_VEHICLE_NEON_COLOUR, v, neon[k, 0], neon[k, 1], neon[k, 2]);
        Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, v, "ELITE " + rnd.Next(10, 99));
    }

    void UpdateElite(Ped me)
    {
        if (Game.GameTime < nextEliteCheck) return;
        nextEliteCheck = Game.GameTime + 1000;
        if (eliteCar != null)
        {
            if (racing) return;
            if (!eliteCar.Exists() || eliteCar.IsDead || eliteDriver == null || !eliteDriver.Exists() || eliteDriver.IsDead
                || me.Position.DistanceTo(eliteCar.Position) > 700f || (Game.GameTime > eliteUntil && !eliteCar.IsOnScreen)) RemoveElite();
            return;
        }
        if (racing || !me.IsInVehicle() || Game.Player.WantedLevel > 0 || Game.IsMissionActive || Game.GameTime < nextElite) return;
        nextElite = Game.GameTime + 20000;   // any failure below: try again in 20 s (the 6-12 min wait starts only once one is out)
        var models = EliteModels.Where(n => new Model(n).IsInCdImage).ToArray();
        if (models.Length == 0) return;
        var m = new Model(models[rnd.Next(models.Length)]);
        if (!m.Request(6000)) return;   // add-on cars can take a few seconds to stream
        double a = rnd.NextDouble() * Math.PI * 2;
        Vector3 pos = World.GetNextPositionOnStreet(me.Position + new Vector3((float)Math.Cos(a) * 230f, (float)Math.Sin(a) * 230f, 0f));
        if (pos == Vector3.Zero || pos.DistanceTo(me.Position) < 150f || Function.Call<bool>(Hash.IS_SPHERE_VISIBLE, pos.X, pos.Y, pos.Z, 4f)) { m.MarkAsNoLongerNeeded(); nextElite = Game.GameTime + 30000; return; }
        eliteCar = World.CreateVehicle(m, pos, (float)rnd.NextDouble() * 360f);
        m.MarkAsNoLongerNeeded();
        if (eliteCar == null) return;
        eliteCar.IsPersistent = true;
        TuneFully(eliteCar, rnd);
        eliteDriver = eliteCar.CreateRandomPedOnSeat(VehicleSeat.Driver);
        if (eliteDriver == null) { RemoveElite(); return; }
        eliteDriver.IsPersistent = true;
        Function.Call(Hash.SET_DRIVER_ABILITY, eliteDriver, 1f);
        Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, eliteDriver, 0.8f);
        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, eliteDriver, eliteCar, 24f, 786603);
        eliteName = EliteNames[rnd.Next(EliteNames.Length)];
        eliteBlip = eliteCar.AddBlip();
        eliteBlip.Sprite = BlipSprite.RaceCar;
        eliteBlip.Color = (BlipColor)46;   // gold
        eliteBlip.Scale = 0.85f;
        eliteBlip.Name = "Élite : " + eliteName;
        Function.Call(Hash.SET_BLIP_AS_SHORT_RANGE, eliteBlip, false);   // shown on the minimap edge even ~230 m away
        Function.Call(Hash.SET_BLIP_PRIORITY, eliteBlip, 12);
        Function.Call(Hash.SET_BLIP_FLASHES, eliteBlip, true);
        Function.Call(Hash.SET_BLIP_FLASH_TIMER, eliteBlip, 10000);
        nextElite = Game.GameTime + 360000 + rnd.Next(360000);
        eliteUntil = Game.GameTime + 360000;
        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "CHALLENGE_UNLOCKED", "HUD_AWARDS", true);
        GTA.UI.Notification.Show($"~y~Pilote d'élite~s~ dans le coin : ~y~{eliteName}~s~. Voiture préparée, pilote redoutable : 3x plus de réputation. Double klaxon pour le défier.");
    }

    // ---------- helpers ----------
    static bool Racy(Vehicle v)
        => v.ClassType == VehicleClass.Sports || v.ClassType == VehicleClass.Super || v.ClassType == VehicleClass.Muscle || v.ClassType == VehicleClass.SportsClassics;

    static bool OffRoadCapable(Vehicle v) => v.ClassType == VehicleClass.OffRoad || v.ClassType == VehicleClass.SUVs;

    bool NpcDriven(Vehicle v, Ped me, out Ped d)
    {
        d = v.Driver;
        return d != null && d.Exists() && !d.IsDead && d.Handle != me.Handle && Function.Call<int>(Hash.GET_PED_TYPE, d) != 6
            && (!Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, v) || IsElite(v));
    }

    static void Line(string s, float x, float y, float scale, int r, int g, int b)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0f, scale);
        Function.Call(Hash.SET_TEXT_COLOUR, r, g, b, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.SET_TEXT_DROP_SHADOW);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
    }

    static bool Pressed(int control) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, control);

    // ---------- radar icons on likely racers ----------
    void ClearRacerBlips()
    {
        foreach (var b in racerBlips.Values) if (b.Exists()) b.Delete();
        racerBlips.Clear();
    }

    void UpdateRacerBlips(Ped me)
    {
        var keep = new HashSet<int>();
        if (me.IsInVehicle() && !racing && Game.Player.WantedLevel == 0)
            foreach (Vehicle v in World.GetNearbyVehicles(me, 200f))
            {
                if (!v.Exists() || v.IsDead || !Racy(v) || v.Handle == me.CurrentVehicle.Handle || declined.Contains(v.Handle) || !NpcDriven(v, me, out _)) continue;
                keep.Add(v.Handle);
                if (racerBlips.ContainsKey(v.Handle) || v.AttachedBlip != null) continue;
                Blip b = v.AddBlip();
                b.Sprite = BlipSprite.RaceCar;
                b.Color = BlipColor.Purple;
                b.Scale = 0.6f;
                b.Name = "Pilote (course possible)";
                b.IsShortRange = true;
                racerBlips[v.Handle] = b;
            }
        foreach (var k in new List<int>(racerBlips.Keys))
            if (!keep.Contains(k)) { if (racerBlips[k].Exists()) racerBlips[k].Delete(); racerBlips.Remove(k); }
    }

    Vehicle FindRival(Ped me, Vehicle mine, out Ped racer)
    {
        Vehicle rival = null; racer = null;
        foreach (Vehicle v in World.GetNearbyVehicles(me, 20f))
        {
            if (!v.Exists() || v.Handle == mine.Handle || v.IsDead || !v.Model.IsCar || v.ClassType == VehicleClass.Emergency || declined.Contains(v.Handle)) continue;
            if (!NpcDriven(v, me, out Ped d)) continue;
            if (rival == null || (Racy(v) && !Racy(rival)) || (Racy(v) == Racy(rival) && v.Position.DistanceTo(me.Position) < rival.Position.DistanceTo(me.Position)))
            { rival = v; racer = d; }
        }
        return rival;
    }

    // ---------- main loop: double honk ----------
    void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (Game.GameTime >= nextBlipScan) { nextBlipScan = Game.GameTime + 1000; UpdateRacerBlips(me); }
        UpdateElite(me);
        if (!me.IsInVehicle() || Game.Player.WantedLevel > 0 || Game.IsMissionActive || Game.GameTime < cooldownUntil) return;
        Vehicle mine = me.CurrentVehicle;
        if (mine.Driver != me || !mine.Model.IsCar) return;

        Vehicle rival = FindRival(me, mine, out Ped racer);
        if (rival == null) return;
        if (Racy(rival) && Game.GameTime >= nextHelp)   // hint only next to a likely racer, at most every 3 min
        {
            nextHelp = Game.GameTime + 180000;
            GTA.UI.Notification.Show("~p~Course de rue~s~ : double coup de klaxon pour arrêter ce conducteur et le défier.");
        }
        if (!Game.IsControlJustPressed(Control.VehicleHorn)) return;
        if (Game.GameTime - lastHornAt > 1200 || hornTarget != rival.Handle) { lastHornAt = Game.GameTime; hornTarget = rival.Handle; return; }
        lastHornAt = -10000;
        cooldownUntil = Game.GameTime + 20000;

        bool elite = IsElite(rival);
        if (!elite && rnd.Next(100) >= (Racy(rival) ? 75 : 40))
        {
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, racer, "GENERIC_INSULT_HIGH", "SPEECH_PARAMS_FORCE_SHOUTED");
            GTA.UI.Notification.Show("Conducteur : pas ce soir.");
            declined.Add(rival.Handle);   // no racer icon for him any more, and no new challenge
            return;
        }
        racing = true;
        boost = elite ? 0.15f : 0f;
        repMult = elite ? 3 : 1;
        UpdateRacerBlips(me);
        try
        {
            if (!PullOverAndChoose(me, mine, rival, racer, out int bet, out int mode)) { if (!elite) Release(racer, rival); else if (racer.Exists() && rival.Exists()) Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, racer, rival, 24f, 786603); return; }
            MakeFast(racer, rival);
            switch (mode)
            {
                case Drag: PointRace(me, mine, rival, racer, bet, 500f, false, "Drag"); break;
                case OffRoad: PointRace(me, mine, rival, racer, bet, 1200f, true, "Tout-terrain"); break;
                case DriftMode: DriftBattle(me, mine, rival, racer, bet); break;
                case Long: LongRace(me, mine, rival, racer, bet); break;
            }
            if (elite) { Function.Call(Hash.SET_VEHICLE_REDUCE_GRIP, rival, false); eliteUntil = Game.GameTime; if (racer.Exists() && rival.Exists()) Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, racer, rival, 24f, 786603); if (eliteBlip != null && eliteBlip.Exists()) eliteBlip.Delete(); }   // elite drives off, goes once out of sight
            else Release(racer, rival);
        }
        finally
        {
            if (stake > 0) { Cash += stake; GTA.UI.Notification.Show($"~p~Course~s~ : pas de résultat, mise rendue (~g~+{stake:N0} $~s~)."); stake = 0; }
            racing = false; boost = 0f; repMult = 1;
        }
    }

    // ---------- racer AI: racing line, re-tasks, gets unstuck, keeps the race close ----------
    // style: swerve around cars, drive into oncoming lanes to overtake, change lanes, shortcut links, string pulling at
    // junctions (smoother racing line); never stops at lights or for cars.
    const int RaceStyle = 786988 | 33554432;

    class RacerPilot
    {
        readonly Ped r; readonly Vehicle v; readonly Vector3 target; readonly bool offroad; readonly float cruise;
        int nextTask, nextCheck, stuckSince = -1, unstickUntil;
        public RacerPilot(Ped racer, Vehicle car, Vector3 to, bool offRoad, float speed) { r = racer; v = car; target = to; offroad = offRoad; cruise = speed; }

        public void Drive()
        {
            if (offroad) Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, r, v, target.X, target.Y, target.Z, cruise, 0, v.Model.Hash, RaceStyle | (1 << 22) | (1 << 24), 8f, 1f);
            else Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, r, v, target.X, target.Y, target.Z, cruise, RaceStyle, 8f);
            nextTask = Game.GameTime + 7000;
        }

        // call every frame; myDistToFinish lets the AI push harder when behind and ease off when far ahead
        public void Tick(float myDistToFinish)
        {
            int now = Game.GameTime;
            if (now < nextCheck || !r.Exists() || !v.Exists()) return;
            nextCheck = now + 400;
            if (now < unstickUntil) return;
            float gap = v.Position.DistanceTo(target) - myDistToFinish;   // > 0 = NPC behind you
            float power = (gap > 60f ? 1.35f : gap < -200f ? 1.05f : 1.2f) + boost;
            Function.Call(Hash.SET_VEHICLE_CHEAT_POWER_INCREASE, v, power);

            if (v.UpVector.Z < 0.3f && !v.IsOnScreen) { Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, v, 5f); Drive(); return; }   // flipped, out of sight
            if (v.Speed < 2f) { if (stuckSince < 0) stuckSince = now; } else stuckSince = -1;
            if (stuckSince >= 0 && now - stuckSince > 2500)
            {
                Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, r, v, 3, 1600);   // reverse out of whatever it hit
                unstickUntil = now + 1700; stuckSince = -1; nextTask = now + 1800;
                return;
            }
            if (now >= nextTask) Drive();   // collisions can make the AI drop its task: renew it
        }
    }

    static void MakeFast(Ped racer, Vehicle rival)
    {
        Function.Call(Hash.SET_DRIVER_ABILITY, racer, 1f);
        Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, racer, 1f);
        Function.Call(Hash.SET_DRIVER_RACING_MODIFIER, racer, 1f);
        Function.Call(Hash.SET_VEHICLE_CHEAT_POWER_INCREASE, rival, 1.15f + boost);   // a pro tune: +15 % power (elite +30 %)
        Function.Call(Hash.SET_PED_KEEP_TASK, racer, true);
    }

    static void Release(Ped racer, Vehicle rival)
    {
        if (rival.Exists()) { Function.Call(Hash.SET_VEHICLE_REDUCE_GRIP, rival, false); Function.Call(Hash.SET_VEHICLE_CHEAT_POWER_INCREASE, rival, 1f); rival.IsPersistent = false; rival.MarkAsNoLongerNeeded(); }
        if (racer.Exists()) { Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, racer, false); if (racer.IsInVehicle()) racer.Task.CruiseWithVehicle(racer.CurrentVehicle, 15f, DrivingStyle.Normal); racer.IsPersistent = false; racer.MarkAsNoLongerNeeded(); }
    }

    // ---------- challenge box: race type + bet ----------
    bool PullOverAndChoose(Ped me, Vehicle mine, Vehicle rival, Ped racer, out int bet, out int mode)
    {
        bet = 0; mode = Drag;
        racer.IsPersistent = true; rival.IsPersistent = true;
        Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, racer, true);
        GTA.UI.Notification.Show("~p~Course de rue~s~ : il se range. Arrêtez-vous à côté.");
        bool elite = IsElite(rival);
        int minIdx = elite ? 4 : 0;   // elite: 2 500 $ minimum
        int idx = elite ? 4 : 2;
        int until = Game.GameTime + 30000, nextBrake = 0;
        while (Game.GameTime < until)
        {
            Wait(0);
            if (!racer.Exists() || racer.IsDead || !rival.Exists() || me.IsDead || !me.IsInVehicle()) return false;
            if (Game.GameTime >= nextBrake) { nextBrake = Game.GameTime + 1000; Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, racer, rival, 1, 1500); }
            if (me.Position.DistanceTo(rival.Position) > 40f) { GTA.UI.Notification.Show("~p~Course de rue~s~ : défi abandonné."); return false; }
            bool ready = mine.Speed < 1.5f && rival.Speed < 1.5f && me.Position.DistanceTo(rival.Position) < 15f;
            if (!ready) { GTA.UI.Screen.ShowSubtitle("Arrêtez-vous à côté de lui pour lancer le défi.", 100); continue; }

            foreach (int c in new[] { 27, 172, 173, 174, 175, 176, 177, 51, 85, 81, 82 }) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
            bool offroadOk = OffRoadCapable(mine);
            int money = Math.Max(0, Cash);
            if (Pressed(172)) idx = Math.Min(Bets.Length - 1, idx + 1);
            if (Pressed(173)) idx = Math.Max(minIdx, idx - 1);
            if (Pressed(174)) { mode = (mode + 1) % ModeNames.Length; if (mode == OffRoad && !offroadOk) mode = Drag; }
            while (idx > minIdx && Bets[idx] > money) idx--;

            Function.Call(Hash.DRAW_RECT, 0.5f, 0.80f, 0.34f, 0.155f, 10, 10, 14, 205, false);
            Function.Call(Hash.DRAW_RECT, 0.5f, 0.7235f, 0.34f, 0.003f, 160, 90, 230, 255, false);
            if (elite) Line($"DÉFI  -  ÉLITE : {eliteName.ToUpperInvariant()}  (x3 REP, mise min 2 500 $)", 0.5f, 0.730f, 0.38f, 255, 200, 60);
            else Line($"DÉFI  -  {(Racy(rival) ? "PILOTE" : "CONDUCTEUR")}", 0.5f, 0.730f, 0.38f, 200, 160, 255);
            Line($"TYPE :  {ModeNames[mode]}", 0.5f, 0.755f, 0.50f, 255, 210, 90);
            Line($"MISE :  {Bets[idx]:N0} $", 0.5f, 0.788f, 0.60f, 255, 255, 255);
            // keys spelled out (keyboard arrows = D-pad on the controller)
            Line("FLÈCHE GAUCHE : changer le type      FLÈCHES HAUT / BAS : changer la mise", 0.5f, 0.818f, 0.30f, 230, 230, 230);
            Line($"FLÈCHE DROITE (ou E) : LANCER LA COURSE      RETOUR (B) : annuler      vous avez {money:N0} $", 0.5f, 0.834f, 0.30f, 140, 255, 140);
            if (!offroadOk) Line("Tout-terrain : seulement en 4x4 / SUV", 0.5f, 0.851f, 0.26f, 150, 150, 150);
            Line($"Votre réputation : {RankText()}", 0.5f, 0.866f, 0.28f, 200, 160, 255);

            if (Pressed(177)) { GTA.UI.Notification.Show("~p~Course de rue~s~ : défi annulé."); return false; }
            if (Pressed(175) || Pressed(51))
            {
                if (money < Bets[idx]) { GTA.UI.Notification.Show("Pas assez d'argent pour cette mise."); continue; }
                bet = Bets[idx];
                Cash -= bet;
                stake = bet;
                GTA.UI.Notification.Show($"~p~Mise~s~ : ~r~-{bet:N0} $~s~  (gagne : ~g~+{2 * bet:N0} $~s~)");
                return true;
            }
        }
        return false;
    }

    // ---------- shared ----------
    void Countdown()
    {
        for (int n = 3; n >= 1; n--)
        {
            GTA.UI.Screen.ShowSubtitle($"~y~{n}", 900);
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "3_2_1", "HUD_MINI_GAME_SOUNDSET", true);
            Wait(1000);
        }
        GTA.UI.Screen.ShowSubtitle("~g~GO !", 1200);
        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "GO", "HUD_MINI_GAME_SOUNDSET", true);
    }

    // ---------- street reputation: earned on wins only (never lost), saved in scripts\StreetRaceChallenge.ini ----------
    static readonly int[] RankAt = { 0, 300, 800, 1500, 2500, 4000, 6000, 9000, 13000 };
    static readonly string[] RankName = { "Inconnu", "Amateur", "Habitué", "Pilote de rue", "Confirmé", "Pro", "Star du bitume", "Légende", "Roi de la rue" };
    int rep = -1;

    int Rep { get { if (rep < 0) rep = Settings.GetValue("Reputation", "Points", 0); return rep; } }
    static int RankOf(int points) { int r = 0; for (int i = 0; i < RankAt.Length; i++) if (points >= RankAt[i]) r = i; return r; }
    string RankText()
    {
        int r = RankOf(Rep);
        return r + 1 < RankAt.Length ? $"{RankName[r]} ({Rep:N0} / {RankAt[r + 1]:N0} REP)" : $"{RankName[r]} ({Rep:N0} REP)";
    }

    void AddRep(int bet)
    {
        int before = RankOf(Rep);
        int gain = (100 + Math.Min(400, bet / 100)) * repMult;   // 100 REP per win, up to +400 more for big bets; elite x3
        rep = Rep + gain;
        Settings.SetValue("Reputation", "Points", rep);
        Settings.Save();
        int after = RankOf(rep);
        GTA.UI.Notification.Show($"~p~Réputation~s~ : +{gain} REP  -  {RankText()}");
        if (after > before)
        {
            GTA.UI.Screen.ShowSubtitle($"~p~NOUVEAU RANG : {RankName[after].ToUpperInvariant()}", 4000);
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "RANK_UP", "HUD_AWARDS", true);
        }
    }

    // the bet is paid when the race starts; given back if the race ends without a result (cancelled, script stopped)
    int stake;

    void Win(Ped racer, int bet, string what)
    {
        AddRep(bet);
        stake = 0;
        Cash += 2 * bet;   // your bet back + his
        GTA.UI.Screen.ShowSubtitle("~g~VICTOIRE !", 3000);
        GTA.UI.Notification.Show($"~p~{what}~s~ : gagné ! ~g~+{2 * bet:N0} $~s~ (ta mise + la sienne)");
        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "RACE_PLACED", "HUD_AWARDS", true);
        if (racer.Exists()) Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, racer, "GENERIC_CURSE_HIGH", "SPEECH_PARAMS_FORCE_SHOUTED");
    }

    void Lose(int bet, string what)
    {
        stake = 0;   // already paid at the start
        GTA.UI.Screen.ShowSubtitle("~r~DÉFAITE", 3000);
        GTA.UI.Notification.Show($"~p~{what}~s~ : perdu, ta mise de ~r~{bet:N0} $~s~ est pour lui.");
    }

    static bool Cancelled(Ped me, Ped racer, Vehicle rival)
    {
        if (me.IsDead || !racer.Exists() || racer.IsDead || !rival.Exists()) { GTA.UI.Notification.Show("~p~Course~s~ : annulée."); return true; }
        if (Game.Player.WantedLevel > 1) { GTA.UI.Notification.Show("~p~Course~s~ : la police s'en mêle, annulée."); return true; }
        return false;
    }

    // ---------- DRAG / OFF-ROAD: point to point ----------
    void PointRace(Ped me, Vehicle mine, Vehicle rival, Ped racer, int bet, float dist, bool offroad, string what)
    {
        Vector3 finish;
        if (offroad)
        {
            Vector3 p = mine.Position + mine.ForwardVector * dist;
            finish = new Vector3(p.X, p.Y, World.GetGroundHeight(new Vector2(p.X, p.Y)) + 0.5f);
        }
        else
        {
            finish = World.GetNextPositionOnStreet(mine.Position + mine.ForwardVector * dist);
            if (finish == Vector3.Zero) finish = mine.Position + mine.ForwardVector * dist;
        }
        Blip blip = World.CreateBlip(finish); blip.Color = BlipColor.Yellow; blip.Name = "Arrivée"; blip.ShowRoute = !offroad;
        int cp = Function.Call<int>(Hash.CREATE_CHECKPOINT, 4, finish.X, finish.Y, finish.Z + 1f, finish.X, finish.Y, finish.Z, 10f, 255, 200, 0, 160, 0);
        Blip rb = rival.AddBlip(); rb.Color = BlipColor.Red; rb.Name = "Adversaire";
        try
        {
            GTA.UI.Notification.Show($"~p~{what}~s~ : {bet:N0} $ en jeu. Arrivée à {finish.DistanceTo(mine.Position):0} m.");
            Countdown();
            var pilot = new RacerPilot(racer, rival, finish, offroad, offroad ? 45f : 80f);
            pilot.Drive();
            int end = Game.GameTime + 240000;
            while (Game.GameTime < end)
            {
                Wait(0);
                if (Cancelled(me, racer, rival)) return;
                pilot.Tick(me.Position.DistanceTo(finish));
                if (me.Position.DistanceTo(rival.Position) > 600f && me.Position.DistanceTo(finish) > rival.Position.DistanceTo(finish)) { Lose(bet, what); return; }
                if (me.IsInVehicle() && me.Position.DistanceTo(finish) < 15f) { Win(racer, bet, what); return; }
                if (rival.Position.DistanceTo(finish) < 15f) { Lose(bet, what); return; }
            }
            GTA.UI.Notification.Show($"~p~{what}~s~ : trop long, annulé.");
        }
        finally { if (blip.Exists()) blip.Delete(); if (rb.Exists()) rb.Delete(); Function.Call(Hash.DELETE_CHECKPOINT, cp); }
    }

    // ---------- DRIFT battle ----------
    class DriftScore
    {
        public float Total, Streak; public int Mult = 1; public float DriftTime, CalmTime;
        // slip angle between where the car points and where it goes; score while sliding fast enough
        public void Update(Vehicle v, float dt)
        {
            float speed = v.Speed;
            Vector3 vel = v.Velocity; vel.Z = 0f;
            Vector3 fwd = v.ForwardVector; fwd.Z = 0f;
            float angle = 0f;
            if (speed > 1f && vel.Length() > 0.1f)
            {
                float dot = Vector3.Dot(Vector3.Normalize(vel), Vector3.Normalize(fwd));
                angle = (float)(Math.Acos(Math.Max(-1f, Math.Min(1f, dot))) * 180.0 / Math.PI);
            }
            bool collided = Function.Call<bool>(Hash.HAS_ENTITY_COLLIDED_WITH_ANYTHING, v);
            if (collided && Streak > 0f) { Streak = 0f; Mult = 1; DriftTime = 0f; }        // touching anything loses the running streak
            if (speed > 8f && angle > 12f && angle < 90f)
            {
                DriftTime += dt; CalmTime = 0f;
                Mult = Math.Min(5, 1 + (int)(DriftTime / 2f));                                // +1 every 2 s of continuous drift
                Streak += angle * speed * dt * 0.5f;
            }
            else
            {
                CalmTime += dt;
                if (CalmTime > 1f && Streak > 0f) { Total += Streak * Mult; Streak = 0f; Mult = 1; DriftTime = 0f; }   // bank the streak
            }
        }
        public float Shown => Total + Streak * Mult;
    }

    void DriftBattle(Ped me, Vehicle mine, Vehicle rival, Ped racer, int bet)
    {
        Vector3 centre = mine.Position;
        const float zone = 350f;
        Blip zb = World.CreateBlip(centre, zone); zb.Color = BlipColor.Purple; zb.Alpha = 80; zb.Name = "Zone de drift";
        Blip rb = rival.AddBlip(); rb.Color = BlipColor.Red; rb.Name = "Adversaire";
        var mineScore = new DriftScore(); var npcScore = new DriftScore();
        try
        {
            GTA.UI.Notification.Show($"~p~Drift~s~ : {bet:N0} $ en jeu. 90 s, restez dans la zone violette. Toucher quelque chose fait perdre la série en cours.");
            Countdown();
            Function.Call(Hash.SET_VEHICLE_REDUCE_GRIP, rival, true);   // the NPC car slides, so his drift score is real
            Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, racer, rival, 28f, 786988);
            int start = Game.GameTime, len = 90000, last = Game.GameTime, nextWander = Game.GameTime + 8000;
            while (Game.GameTime - start < len)
            {
                Wait(0);
                float dt = (Game.GameTime - last) / 1000f; last = Game.GameTime;
                if (Cancelled(me, racer, rival)) return;
                if (me.Position.DistanceTo(centre) > zone + 50f) { GTA.UI.Notification.Show("~p~Drift~s~ : sorti de la zone."); Lose(bet, "Drift"); return; }
                if (me.IsInVehicle()) mineScore.Update(me.CurrentVehicle, dt);
                npcScore.Update(rival, dt);
                if (Game.GameTime >= nextWander)   // keep the NPC around the zone
                {
                    nextWander = Game.GameTime + 8000;
                    if (rival.Position.DistanceTo(centre) > zone * 0.7f)
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, racer, rival, centre.X, centre.Y, centre.Z, 25f, 0, rival.Model.Hash, 786988, 20f, 1f);
                    else Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, racer, rival, 28f, 786988);
                }
                int left = len - (Game.GameTime - start);
                Line($"DRIFT   {left / 1000}s", 0.5f, 0.03f, 0.45f, 200, 160, 255);
                Line($"VOUS  {mineScore.Shown:N0}  (série {mineScore.Streak:N0}  x{mineScore.Mult})      PNJ  {npcScore.Shown:N0}", 0.5f, 0.058f, 0.42f, 255, 255, 255);
            }
            mineScore.Update(mine, 2f); npcScore.Update(rival, 2f);
            float a = mineScore.Total + mineScore.Streak * mineScore.Mult, b = npcScore.Total + npcScore.Streak * npcScore.Mult;
            GTA.UI.Notification.Show($"~p~Drift~s~ : vous {a:N0} pts  -  PNJ {b:N0} pts");
            if (a > b) Win(racer, bet, "Drift"); else Lose(bet, "Drift");
        }
        finally { if (zb.Exists()) zb.Delete(); if (rb.Exists()) rb.Delete(); }
    }

    // ---------- LONG race, no-hesi scoring ----------
    class NoHesi
    {
        public float Score; readonly Dictionary<int, int> passed = new Dictionary<int, int>();
        public static float Mult(float kmh) => kmh < 80 ? 0.5f : kmh < 130 ? 1f : kmh < 180 ? 2f : kmh < 230 ? 3f : 4f;
        // near miss: traffic car within 2.5 m while going 25+ m/s faster than it, no contact; each car counts once per 10 s
        public int Update(Vehicle v, Vehicle other, float dt)
        {
            float kmh = v.Speed * 3.6f;
            Score += dt * kmh / 10f * Mult(kmh);                   // distance at speed earns a little too
            int misses = 0;
            if (v.Speed < 15f) return 0;
            foreach (Vehicle t in World.GetNearbyVehicles(v.Position, 4f))
            {
                if (!t.Exists() || t.Handle == v.Handle || (other != null && t.Handle == other.Handle)) continue;
                if (t.Position.DistanceTo(v.Position) > 2.8f + v.Model.Dimensions.frontTopRight.X) continue;
                if ((v.Velocity - t.Velocity).Length() < 10f || Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, v, t)) continue;
                if (passed.TryGetValue(t.Handle, out int when) && Game.GameTime - when < 10000) continue;
                passed[t.Handle] = Game.GameTime;
                Score += 100f * Mult(kmh);
                misses++;
            }
            return misses;
        }
    }

    void LongRace(Ped me, Vehicle mine, Vehicle rival, Ped racer, int bet)
    {
        float dist = 4000f + (float)rnd.NextDouble() * 2000f;
        Vector3 finish = World.GetNextPositionOnStreet(mine.Position + mine.ForwardVector * dist);
        if (finish == Vector3.Zero || finish.DistanceTo(mine.Position) < 2500f) finish = World.GetNextPositionOnStreet(mine.Position + mine.ForwardVector * 3000f);
        Blip blip = World.CreateBlip(finish); blip.Color = BlipColor.Yellow; blip.Name = "Arrivée"; blip.ShowRoute = true;
        int cp = Function.Call<int>(Hash.CREATE_CHECKPOINT, 4, finish.X, finish.Y, finish.Z + 1f, finish.X, finish.Y, finish.Z, 12f, 255, 200, 0, 160, 0);
        Blip rb = rival.AddBlip(); rb.Color = BlipColor.Red; rb.Name = "Adversaire";
        var mineS = new NoHesi(); var npcS = new NoHesi();
        bool meFirst = false, npcFirst = false;
        try
        {
            GTA.UI.Notification.Show($"~p~Course longue~s~ : {bet:N0} $, {finish.DistanceTo(mine.Position) / 1000f:0.0} km. Frôlez le trafic, roulez vite : x0.5 à x4. Premier arrivé +5000.");
            Countdown();
            var pilot = new RacerPilot(racer, rival, finish, false, 85f);
            pilot.Drive();
            int end = Game.GameTime + 600000, last = Game.GameTime, flash = 0;
            while (Game.GameTime < end)
            {
                Wait(0);
                float dt = (Game.GameTime - last) / 1000f; last = Game.GameTime;
                if (Cancelled(me, racer, rival)) return;
                if (!npcFirst) pilot.Tick(me.Position.DistanceTo(finish));
                if (me.IsInVehicle())
                {
                    int m = mineS.Update(me.CurrentVehicle, rival, dt);
                    if (m > 0) { flash = Game.GameTime + 900; Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "CHECKPOINT_NORMAL", "HUD_MINI_GAME_SOUNDSET", true); }
                }
                npcS.Update(rival, mine, dt);
                if (!meFirst && !npcFirst)
                {
                    if (me.IsInVehicle() && me.Position.DistanceTo(finish) < 18f) { meFirst = true; mineS.Score += 5000f; break; }
                    if (rival.Position.DistanceTo(finish) < 18f) { npcFirst = true; npcS.Score += 5000f; GTA.UI.Notification.Show("~p~Course longue~s~ : le PNJ est arrivé (+5000). Finissez pour comparer les points !"); }
                }
                if (npcFirst && me.IsInVehicle() && me.Position.DistanceTo(finish) < 18f) break;
                if (me.Position.DistanceTo(finish) > rival.Position.DistanceTo(finish) + 1500f) { GTA.UI.Notification.Show("~p~Course longue~s~ : trop loin derrière."); Lose(bet, "Course longue"); return; }
                float kmh = me.IsInVehicle() ? me.CurrentVehicle.Speed * 3.6f : 0f;
                Line($"NO HESI   x{NoHesi.Mult(kmh):0.#}   {kmh:0} km/h   reste {me.Position.DistanceTo(finish) / 1000f:0.0} km", 0.5f, 0.03f, 0.42f, Game.GameTime < flash ? 120 : 200, Game.GameTime < flash ? 255 : 160, Game.GameTime < flash ? 120 : 255);
                Line($"VOUS  {mineS.Score:N0}       PNJ  {npcS.Score:N0}", 0.5f, 0.056f, 0.45f, 255, 255, 255);
            }
            GTA.UI.Notification.Show($"~p~Course longue~s~ : vous {mineS.Score:N0} pts  -  PNJ {npcS.Score:N0} pts");
            if (mineS.Score > npcS.Score) Win(racer, bet, "Course longue"); else Lose(bet, "Course longue");
        }
        finally { if (blip.Exists()) blip.Delete(); if (rb.Exists()) rb.Delete(); Function.Call(Hash.DELETE_CHECKPOINT, cp); }
    }
}
