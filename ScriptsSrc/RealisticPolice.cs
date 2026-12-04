// RealisticPolice (01/12/2026) - graded police response for GTA V Legacy (ScriptHookVDotNet 3).
//  1 star : patrol officers try to arrest you - stun gun only, no drive-bys.
//           Tased / on the ground / standing still 1.5 s next to an officer = arrest: cuffed, put in the
//           nearest patrol car, BUSTED screen, released at the nearest police station (500 $ fine).
//           Keep fleeing in their sight for 20 s and it goes to 2 stars (refusal to comply).
//  2 stars: pursuit, still stun guns. Aiming at, shooting or hurting an officer -> 3 stars.
//  3 stars: lethal force allowed (officers get their firearms back).
//  Always: patrol cars shown on the radar (blue police-car icon) while you are not wanted.
//  Always: no unarmed officer - every cop / NOOSE nearby gets a stun gun + a holstered combat pistol.
//  Not wanted: speeding (> 120 km/h) or running a red light in sight of a patrol car -> 1 star + traffic stop, 250 $ fine.
//  Any level: 6 s above ~140 km/h -> a pursuit sports car / supercar joins the chase (max 1).
//  3 stars: police + FIB; 4 stars: FIB + NOOSE only (dispatch.meta).
//  Helping the police (hurting / killing someone fighting officers): 300 $ / 800 $ and a thank-you,
//  and the wanted level those shots gave is cancelled unless you hit an officer.
//  5 stars: army only (dispatch.meta: Insurgents + Buzzards). While fewer than 8 soldiers are near after 15 s,
//           this script sends an Insurgent with marines (max 3 at a time, 40 s apart).
// Delete this file to remove it.
using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

public class RealisticPolice : Script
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
    const int PedTypeCop = 6, PedTypeArmy = 29;
    readonly HashSet<int> tasered = new HashSet<int>();
    readonly List<Vehicle> armyCars = new List<Vehicle>();
    readonly Random rnd = new Random();
    int nextScan, lastWanted, levelSince, nextArmy;
    float fleeSeconds;
    bool jailLoaded;

    public RealisticPolice()
    {
        Interval = 0;
        Tick += OnTick;
        Aborted += (s, e) => { foreach (var b in patrolBlips.Values) if (b.Exists()) b.Delete(); };
        KeyDown += OnKeyDown;
    }

    void OnTick(object sender, EventArgs e)
    {
        int now = Game.GameTime;
        if (!jailLoaded) { jailLoaded = true; LoadJailFile(); }
        if (inJail || inCustody)   // no wanted stars while locked up (Bolingbroke is a restricted area)
        {
            Function.Call(Hash.SET_MAX_WANTED_LEVEL, 0);
            if (Game.Player.WantedLevel > 0) Game.Player.WantedLevel = 0;
        }
        if (inJail) { JailTick(); return; }
        if (inCustody) { CustodyTick(); return; }
        if (now < nextScan) return;
        float dt = Math.Min(1f, (now - (nextScan - 400)) / 1000f);
        nextScan = now + 400;

        Player pl = Game.Player;
        Ped me = pl.Character;
        int wl = pl.WantedLevel;
        if (now >= nextArmCheck) { nextArmCheck = now + 2000; ArmOfficers(me); RemoveCivilianDrivers(me); PatrolBlips(me, wl == 0); }   // when wanted, the game shows them itself
        PoliceAssist(me, ref wl, now);
        if (wl != lastWanted) { lastWanted = wl; levelSince = now; fleeSeconds = 0f; }

        if (wl == 0)
        {
            tasered.Clear();
            Release(armyCars);
            Release(interceptors);
            fastSince = -1;
            RedLights(me, now);
            if (!Game.IsMissionActive && now >= nextTrafficStop) TrafficStop(me);
            return;
        }
        Interceptors(me, now);

        bool lowLevel = wl <= 2;
        bool escalate = false;
        float nearestCop = float.MaxValue;
        foreach (Ped p in World.GetNearbyPeds(me, 160f))
        {
            if (!p.Exists() || p.IsDead || Function.Call<int>(Hash.GET_PED_TYPE, p) != PedTypeCop) continue;
            int h = p.Handle;
            nearestCop = Math.Min(nearestCop, p.Position.DistanceTo(me.Position));
            if (lowLevel)
            {
                if (!tasered.Contains(h))
                {
                    p.Weapons.Give(WeaponHash.StunGun, 100, true, true);
                    Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p, 2, false);   // no drive-bys
                    tasered.Add(h);
                }
                else if (!p.IsInVehicle() && p.Weapons.Current.Hash != WeaponHash.StunGun)
                    p.Weapons.Select(WeaponHash.StunGun, true);

                if (Function.Call<bool>(Hash.IS_PLAYER_FREE_AIMING_AT_ENTITY, pl, p) || p.HasBeenDamagedBy(me))
                    escalate = true;
            }
            else if (tasered.Remove(h))
            {
                p.Weapons.Remove(WeaponHash.StunGun);                             // falls back to the officer's firearm
                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p, 2, true);
            }
        }

        bool seen = !Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, pl);
        // shooting only escalates if you were already wanted before the shot (not when the shot itself just
        // gave the star while helping the police) and not during a police assist
        bool assisting = now < assistUntil;
        if (lowLevel && !assisting && (escalate || (me.IsShooting && nearestCop < 80f && now - levelSince > 2000)))
        {
            SetWanted(3, "Menace armée sur un agent : force autorisée");
            return;
        }
        if (wl <= 2 && !Game.IsMissionActive && TryArrest(me, now)) return;
        if (!Game.IsMissionActive && TrySurrender(me, wl, now)) return;
        if (wl == 1 && seen && nearestCop < 120f)
        {
            float speed = me.IsInVehicle() ? me.CurrentVehicle.Speed : me.Velocity.Length();
            if (speed > 4f) fleeSeconds += dt;
            if (fleeSeconds > 20f) { SetWanted(2, "Refus d'obtempérer : poursuite engagée"); return; }
        }

        if (wl == 5) ArmyBackup(me, now);
    }

    // ---------- no unarmed officers: every cop / NOOSE gets at least a stun gun and a holstered sidearm ----------
    readonly HashSet<int> armed = new HashSet<int>();
    int nextArmCheck;

    void ArmOfficers(Ped me)
    {
        foreach (Ped p in World.GetNearbyPeds(me, 150f))
        {
            if (!p.Exists() || p.IsDead || armed.Contains(p.Handle)) continue;
            int type = Function.Call<int>(Hash.GET_PED_TYPE, p);
            if (type != PedTypeCop && type != 27) continue;
            if (!p.Weapons.HasWeapon(WeaponHash.StunGun)) p.Weapons.Give(WeaponHash.StunGun, 100, false, false);
            if (p.Weapons.BestWeapon.Hash == WeaponHash.StunGun || p.Weapons.BestWeapon.Hash == WeaponHash.Unarmed)
                p.Weapons.Give(WeaponHash.CombatPistol, 120, false, false);
            armed.Add(p.Handle);
        }
        if (armed.Count > 400) armed.Clear();
    }

    // ---------- civilians driving police / military / armoured vehicles ----------
    // Once the dispatch has loaded these models the population can reuse them as ambient traffic with a random driver.
    // Out of your sight such a vehicle is removed with its occupants; in sight it is left alone until later.
    static readonly HashSet<int> ArmouredModels = new HashSet<int> {
        Game.GenerateHash("insurgent"), Game.GenerateHash("insurgent2"), Game.GenerateHash("insurgent3"),
        Game.GenerateHash("riot"), Game.GenerateHash("riot2"), Game.GenerateHash("barracks"), Game.GenerateHash("crusader") };

    void RemoveCivilianDrivers(Ped me)
    {
        Vehicle mine = Game.Player.LastVehicle;
        foreach (Vehicle v in World.GetNearbyVehicles(me, 250f))
        {
            if (!v.Exists() || v.IsDead || (mine != null && v.Handle == mine.Handle)) continue;
            bool lawOrArmy = v.ClassType == VehicleClass.Emergency || v.ClassType == VehicleClass.Military || ArmouredModels.Contains(v.Model.Hash);
            if (!lawOrArmy || Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, v)) continue;
            Ped d = v.Driver;
            if (d == null || !d.Exists() || d.Handle == me.Handle) continue;
            int t = Function.Call<int>(Hash.GET_PED_TYPE, d);
            if (t == PedTypeCop || t == 27 || t == PedTypeArmy || t == 20 || t == 21) continue;   // cop, swat, army, medic, fireman
            if (v.IsOnScreen || v.Position.DistanceTo(me.Position) < 60f) continue;
            foreach (Ped p in v.Occupants) if (p.Handle != me.Handle) p.Delete();
            v.Delete();
        }
    }

    // ---------- patrols on the radar (no wanted level): small blue police-car icon on every patrol car within 250 m ----------
    readonly Dictionary<int, Blip> patrolBlips = new Dictionary<int, Blip>();

    void PatrolBlips(Ped me, bool show)
    {
        var alive = new HashSet<int>();
        if (show)
            foreach (Vehicle v in World.GetNearbyVehicles(me, 250f))
            {
                if (!v.Exists() || v.IsDead || v.ClassType != VehicleClass.Emergency) continue;
                Ped d = v.Driver;
                if (d == null || !d.Exists() || Function.Call<int>(Hash.GET_PED_TYPE, d) != PedTypeCop) continue;
                alive.Add(v.Handle);
                if (patrolBlips.ContainsKey(v.Handle) || v.AttachedBlip != null) continue;
                Blip b = v.AddBlip();
                b.Sprite = BlipSprite.PoliceCar;
                b.Color = BlipColor.Blue;
                b.Scale = 0.65f;
                b.Name = "Patrouille de police";
                b.IsShortRange = true;
                patrolBlips[v.Handle] = b;
            }
        foreach (var k in new List<int>(patrolBlips.Keys))
            if (!alive.Contains(k)) { if (patrolBlips[k].Exists()) patrolBlips[k].Delete(); patrolBlips.Remove(k); }
    }

    static void Release(List<Vehicle> cars)
    {
        foreach (var v in cars) if (v.Exists()) { foreach (var p in v.Occupants) p.MarkAsNoLongerNeeded(); v.MarkAsNoLongerNeeded(); }
        cars.Clear();
    }

    // ---------- interceptors: 6 s above ~140 km/h while wanted -> a pursuit sports car / supercar joins (max 2, 45 s apart) ----------
    static readonly string[] InterceptorModels = { "polcoquette4", "polignus", "poldominator10", "polgauntlet", "polimpaler6", "polbuffalo6" };
    readonly List<Vehicle> interceptors = new List<Vehicle>();
    int fastSince = -1, nextInterceptor;

    // ---------- speeding in front of the police (no wanted level): traffic stop ----------
    //  Above 120 km/h within 60 m of a police car whose driver can see you -> 1 star, "pull over".
    //  Stop within 15 s and stay put: the patrol car parks ~8 m behind you, the officer walks to your window
//  (flashlight on you at night, 20:00-6:00), 250 $ fine, stars cleared.
    //  Not stopping, or driving off before the officer reaches you -> 2 stars (refusal to comply).
    //  Same for a red light run in front of the police (02/12): you pass an NPC car waiting at a red light
    //  (IS_VEHICLE_STOPPED_AT_TRAFFIC_LIGHTS), same direction, and drive on beyond it above ~22 km/h.
    int nextTrafficStop, ranRedAt = -100000;
    readonly Dictionary<int, float> redAlong = new Dictionary<int, float>();   // stopped car -> how far ahead of it you were last scan

    void RedLights(Ped me, int now)
    {
        Vehicle mine = me.IsInVehicle() ? me.CurrentVehicle : null;
        if (mine == null || mine.Driver != me || !mine.Model.IsCar && !mine.Model.IsBike) { redAlong.Clear(); return; }
        var seen = new HashSet<int>();
        foreach (Vehicle v in World.GetNearbyVehicles(me, 35f))
        {
            if (v.Handle == mine.Handle || !Function.Call<bool>(Hash.IS_VEHICLE_STOPPED_AT_TRAFFIC_LIGHTS, v)) continue;
            if (Vector3.Dot(v.ForwardVector, mine.ForwardVector) < 0.85f) continue;   // cross traffic or oncoming
            Vector3 rel = mine.Position - v.Position;
            float along = Vector3.Dot(rel, v.ForwardVector), side = Math.Abs(Vector3.Dot(rel, v.RightVector));
            seen.Add(v.Handle);
            if (redAlong.TryGetValue(v.Handle, out float was) && was < 1f && along > 3f && side < 9f && mine.Speed > 6f) ranRedAt = now;
            redAlong[v.Handle] = along;
        }
        foreach (int h in new List<int>(redAlong.Keys)) if (!seen.Contains(h)) redAlong.Remove(h);
    }
    const float SpeedingLimit = 33.3f;   // m/s = 120 km/h

    void DroveOff(Player pl, Ped cop, Vehicle copCar)
    {
        Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, false);
        SetWanted(2, "Refus d'obtempérer : poursuite engagée");
        if (cop.Exists() && !cop.IsInVehicle()) cop.Task.EnterVehicle(copCar, VehicleSeat.Driver, 10000, 2f);
    }

    void TrafficStop(Ped me)
    {
        nextTrafficStop = Game.GameTime + 1000;
        Vehicle mine = me.IsInVehicle() ? me.CurrentVehicle : null;
        if (mine == null || mine.Driver != me) return;
        bool speeding = mine.Speed >= SpeedingLimit;
        if (!speeding && Game.GameTime - ranRedAt > 3000) return;
        string what = speeding ? "excès de vitesse" : "feu rouge grillé";
        Ped cop = null;
        foreach (Vehicle v in World.GetNearbyVehicles(me, 60f))
        {
            if (!v.Exists() || v.ClassType != VehicleClass.Emergency || !v.Model.IsCar) continue;
            Ped d = v.Driver;
            if (d == null || !d.Exists() || d.IsDead || Function.Call<int>(Hash.GET_PED_TYPE, d) != PedTypeCop) continue;
            if (!Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, d, me, 17)) continue;
            cop = d; break;
        }
        if (cop == null) return;

        Player pl = Game.Player;
        Vehicle copCar = cop.CurrentVehicle;
        cop.IsPersistent = true; copCar.IsPersistent = true;
        nextTrafficStop = Game.GameTime + 90000;
        pl.WantedLevel = 1;
        copCar.IsSirenActive = true;
        Function.Call(Hash.TASK_VEHICLE_CHASE, cop, me);
        GTA.UI.Notification.Show($"~b~Police~s~ : {what} ! Arrêtez-vous sur le côté.");
        try
        {
            // 15 s to stop (2 s below 1 m/s)
            int stillSince = -1, deadline = Game.GameTime + 15000;
            while (Game.GameTime < deadline)
            {
                Wait(200);
                if (!cop.Exists() || cop.IsDead || pl.WantedLevel == 0) return;
                if (pl.WantedLevel > 1) return;                       // something worse happened meanwhile
                Vehicle v = me.IsInVehicle() ? me.CurrentVehicle : null;
                float speed = v != null ? v.Speed : me.Velocity.Length();
                if (speed < 1f) { if (stillSince < 0) stillSince = Game.GameTime; if (Game.GameTime - stillSince > 2000) break; }
                else stillSince = -1;
            }
            if (Game.GameTime >= deadline) { SetWanted(2, "Refus d'obtempérer : poursuite engagée"); return; }

            // stopped: the other units stand down, this officer comes to the door
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, true);
            pl.WantedLevel = 0;
            Vector3 stopAt = me.Position;
            Vehicle mineNow = me.IsInVehicle() ? me.CurrentVehicle : null;
            // 1) the patrol car pulls in ~8 m behind you, slightly to the kerb side, and stops
            Vector3 fwd = mineNow != null ? mineNow.ForwardVector : me.ForwardVector;
            Vector3 right = mineNow != null ? mineNow.RightVector : me.RightVector;
            Vector3 park = stopAt - fwd * 8f + right * 0.6f;
            Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, cop, copCar, park.X, park.Y, park.Z, 6f, 0, copCar.Model.Hash, 786475, 1.5f, 1f);
            GTA.UI.Screen.ShowSubtitle("~b~Agent~s~ : restez dans votre véhicule, moteur coupé.", 4000);
            int until = Game.GameTime + 15000;
            while (Game.GameTime < until && copCar.Position.DistanceTo(park) > 3f)
            {
                Wait(200);
                if (!cop.Exists() || cop.IsDead) return;
                if (me.Position.DistanceTo(stopAt) > 4f) { DroveOff(pl, cop, copCar); return; }
            }
            Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, cop, copCar, 1, 2000);   // brake and stay
            Wait(1200);
            // 2) the officer gets out (flashlight at night) and walks to the driver's window
            bool night = World.CurrentTimeOfDay.Hours >= 20 || World.CurrentTimeOfDay.Hours < 6;
            cop.Task.LeaveVehicle(copCar, false);
            Wait(1800);
            if (night) { cop.Weapons.Give(WeaponHash.Flashlight, 1, true, true); cop.Weapons.Select(WeaponHash.Flashlight, true); }
            Vector3 window = mineNow != null ? mineNow.Position - mineNow.RightVector * 1.4f + mineNow.ForwardVector * 0.3f : me.Position;
            Function.Call(Hash.TASK_FOLLOW_NAV_MESH_TO_COORD, cop, window.X, window.Y, window.Z, 1f, 20000, 0.4f, 0, 0f);
            until = Game.GameTime + 20000;
            while (Game.GameTime < until)
            {
                Wait(200);
                if (!cop.Exists() || cop.IsDead) return;
                if (me.Position.DistanceTo(stopAt) > 4f) { DroveOff(pl, cop, copCar); return; }   // drove off
                if (cop.Position.DistanceTo(window) < 1.2f) break;
            }
            Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, cop, me, 2000);
            Wait(800);
            if (night) Function.Call(Hash.TASK_AIM_GUN_AT_ENTITY, cop, me, 4500, false);   // torch on you, flashlight beam
            cop.Task.LookAt(me, 5000);
            int fine = Math.Min(250, Math.Max(0, Cash));
            Cash -= fine;
            GTA.UI.Screen.ShowSubtitle($"~b~Agent~s~ : {what}. Amende de {fine} $. Roulez prudemment.", 5000);
            Wait(4000);
            GTA.UI.Notification.Show($"~b~Police~s~ : amende réglée (~r~-{fine} $~s~).");
            cop.Weapons.Remove(WeaponHash.Flashlight);
            cop.Task.EnterVehicle(copCar, VehicleSeat.Driver, 15000, 1f);
        }
        finally
        {
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, false);
            if (copCar != null && copCar.Exists()) { copCar.IsSirenActive = false; copCar.IsPersistent = false; copCar.MarkAsNoLongerNeeded(); }
            if (cop.Exists()) { cop.IsPersistent = false; cop.MarkAsNoLongerNeeded(); }
        }
    }

    void Interceptors(Ped me, int now)
    {
        interceptors.RemoveAll(v => !v.Exists() || v.IsDead);
        Vehicle mine = me.IsInVehicle() ? me.CurrentVehicle : null;
        if (mine == null) { fastSince = -1; return; }
        if (mine.Speed > 38f) { if (fastSince < 0) fastSince = now; }
        else if (mine.Speed < 25f) fastSince = -1;
        if (fastSince < 0 || now - fastSince < 6000 || now < nextInterceptor || interceptors.Count >= 1) return;

        Vector3 pos = World.GetNextPositionOnStreet(me.Position - mine.ForwardVector * 170f);
        float d = pos.DistanceTo(me.Position);
        nextInterceptor = now + 5000;
        if (pos == Vector3.Zero || d < 100f || d > 280f) return;
        var vm = new Model(InterceptorModels[rnd.Next(InterceptorModels.Length)]);
        var dm = new Model("s_m_y_hwaycop_01"); var cm = new Model("s_m_y_cop_01");
        if (!vm.IsInCdImage || !vm.Request(3000) || !dm.Request(3000) || !cm.Request(3000)) return;
        Vehicle car = World.CreateVehicle(vm, pos, mine.Heading);
        if (car == null) return;
        car.IsSirenActive = true;
        Ped driver = car.CreatePedOnSeat(VehicleSeat.Driver, dm);
        Ped mate = car.CreatePedOnSeat(VehicleSeat.Passenger, cm);
        foreach (var p in new[] { driver, mate }) if (p != null) Function.Call(Hash.SET_PED_AS_COP, p, true);
        if (driver != null)
        {
            Function.Call(Hash.SET_DRIVER_ABILITY, driver, 1f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, driver, 1f);
            Function.Call(Hash.TASK_VEHICLE_CHASE, driver, me);
        }
        car.ForwardSpeed = mine.Speed * 0.9f;
        interceptors.Add(car);
        nextInterceptor = now + 45000;
        vm.MarkAsNoLongerNeeded(); dm.MarkAsNoLongerNeeded(); cm.MarkAsNoLongerNeeded();
        GTA.UI.Notification.Show("~b~Police~s~ : unité d'interception engagée");
    }

    // ---------- helping the police: hurting / killing someone who fights the police pays and gives no wanted level ----------
    readonly HashSet<int> criminals = new HashSet<int>(), rewarded = new HashSet<int>();
    readonly List<Ped> criminalPeds = new List<Ped>();
    int assistUntil, assistBase, prevWanted;

    void PoliceAssist(Ped me, ref int wl, int now)
    {
        var cops = new List<Ped>();
        var others = new List<Ped>();
        bool copHurt = false;
        foreach (Ped p in World.GetNearbyPeds(me, 100f))
        {
            if (!p.Exists()) continue;
            int type = Function.Call<int>(Hash.GET_PED_TYPE, p);
            if (type == PedTypeCop || type == 27) { if (!p.IsDead) cops.Add(p); if (p.HasBeenDamagedBy(me)) copHurt = true; }
            else if (!p.IsDead) others.Add(p);
        }
        foreach (Ped p in others)
        {
            if (criminals.Contains(p.Handle)) continue;
            foreach (Ped c in cops)
                if (Function.Call<bool>(Hash.IS_PED_IN_COMBAT, c, p) || Function.Call<bool>(Hash.IS_PED_IN_COMBAT, p, c))
                { criminals.Add(p.Handle); criminalPeds.Add(p); break; }
        }
        criminalPeds.RemoveAll(p => !p.Exists());

        foreach (Ped p in criminalPeds)
        {
            if (rewarded.Contains(p.Handle) || !p.HasBeenDamagedBy(me)) continue;
            rewarded.Add(p.Handle);
            if (now >= assistUntil) assistBase = prevWanted;
            assistUntil = now + 5000;
            int pay = p.IsDead ? 800 : 300;
            Cash += pay;
            GTA.UI.Notification.Show($"~b~LSPD~s~ : merci pour votre aide, citoyen ! ~g~+{pay} $");
        }
        // the shots that helped may have given a wanted level: cancel it, unless an officer was hit
        if (now < assistUntil && wl > assistBase && !copHurt)
        {
            Game.Player.WantedLevel = assistBase;
            wl = assistBase;
        }
        prevWanted = wl;
        if (criminals.Count > 500) { criminals.Clear(); rewarded.Clear(); criminalPeds.Clear(); }
    }

    // ---------- arrests ----------
    //  1-2 stars: cuffed, put in a patrol car, BUSTED, fade, released at the nearest station after custody (+6 h, 500 $ fine).
    //  3-5 stars: cuffed, put in a police Riot van, BUSTED, fade, Bolingbroke prison yard (own character, saved prison outfit)
    //             for 1 minute; then released at the gate with your own clothes and weapons back.
    //             Leaving the prison before the end = escape: clothes and weapons back, 3 stars.
    // The station cells are not used: GTA V single player has no solid police station interior (Paleto's is not solid).
    static readonly Vector4[] Stations =
    {
        new Vector4(432.2f, -981.8f, 30.7f, 90f),     // Mission Row
        new Vector4(-1092.6f, -808.1f, 19.3f, 40f),   // Vespucci
        new Vector4(360.9f, -1584.7f, 29.3f, 50f),    // Davis
        new Vector4(826.8f, -1290.0f, 28.2f, 90f),    // La Mesa
        new Vector4(638.9f, 1.8f, 82.8f, 250f),       // Vinewood
        new Vector4(-561.6f, -131.6f, 38.4f, 200f),   // Rockford Hills
        new Vector4(1853.2f, 3686.6f, 34.3f, 210f),   // Sandy Shores
        new Vector4(-448.4f, 6012.6f, 31.7f, 225f),   // Paleto Bay
    };
    static readonly Vector3 PrisonYard = new Vector3(1641.6f, 2571.1f, 45.6f);    // inside Bolingbroke
    static readonly Vector3 PrisonCentre = new Vector3(1690f, 2600f, 45.6f);
    static readonly Vector3 PrisonGate = new Vector3(1848.6f, 2585.8f, 45.7f);    // public car park outside the gate
    int stillSince = -1, surrenderSince = -1;

    static bool IsLaw(Ped p)
    {
        int t = Function.Call<int>(Hash.GET_PED_TYPE, p);
        return t == PedTypeCop || t == 27 || t == PedTypeArmy;
    }

    static Ped NearestLaw(Ped me, float radius, bool onFootOnly)
    {
        Ped best = null; float bd = radius;
        foreach (Ped p in World.GetNearbyPeds(me, radius))
            if (p.Exists() && !p.IsDead && IsLaw(p) && (!onFootOnly || !p.IsInVehicle()))
            { float d = p.Position.DistanceTo(me.Position); if (d < bd) { bd = d; best = p; } }
        return best;
    }

    // 1-2 stars: an officer on foot within 3 m and you tased, on the ground, or standing still for 1.5 s
    bool TryArrest(Ped me, int now)
    {
        if (me.IsInVehicle() || me.IsDead) { stillSince = -1; return false; }
        Ped cop = NearestLaw(me, 3f, true);
        if (cop == null) { stillSince = -1; return false; }
        bool down = me.IsBeingStunned || me.IsRagdoll;
        if (me.Velocity.Length() < 1f && !Game.Player.IsAiming) { if (stillSince < 0) stillSince = now; } else stillSince = -1;
        if (!down && (stillSince < 0 || now - stillSince < 1500)) return false;
        stillSince = -1;
        Arrest(me, cop, false);
        return true;
    }

    // any level: weapon put away, hands raised with L3 + R3 (Atelier.cs sets "Police.HandsUp"), an officer within 25 m -> an officer comes to cuff you
    bool TrySurrender(Ped me, int wl, int now)
    {
        bool unarmed = me.Weapons.Current.Hash == WeaponHash.Unarmed;
        bool asked = Equals(AppDomain.CurrentDomain.GetData("Police.HandsUp"), true);
        if (me.IsInVehicle() || me.IsDead || !unarmed || !asked) return false;
        Ped cop = NearestLaw(me, 25f, true) ?? NearestLaw(me, 25f, false);
        if (cop == null) return false;
        AppDomain.CurrentDomain.SetData("Police.HandsUp", null);

        Player pl = Game.Player;
        Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, true);   // nobody shoots someone with raised hands
        Function.Call(Hash.REQUEST_ANIM_DICT, "random@mugging3");
        for (int t = 0; t < 20 && !Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "random@mugging3"); t++) Wait(50);
        Function.Call(Hash.TASK_PLAY_ANIM, me, "random@mugging3", "handsup_standing_base", 8f, -8f, -1, 49, 0f, false, false, false);
        GTA.UI.Notification.Show("~b~Police~s~ : vous vous rendez. Ne bougez plus.");
        cop.IsPersistent = true;
        if (cop.IsInVehicle()) cop.Task.LeaveVehicle();
        Function.Call(Hash.TASK_GO_TO_ENTITY, cop, me, -1, 1.5f, 1.5f, 0, 0);
        for (int t = 0; t < 120; t++)   // up to 12 s for him to reach you; moving or drawing a weapon cancels
        {
            Wait(100);
            if (!cop.Exists() || cop.IsDead) break;
            if (me.Velocity.Length() > 1.2f || me.Weapons.Current.Hash != WeaponHash.Unarmed)
            {
                me.Task.ClearAll();
                Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, false);
                cop.IsPersistent = false;
                GTA.UI.Notification.Show("~r~Police~s~ : reddition annulée.");
                return true;
            }
            if (cop.Position.DistanceTo(me.Position) < 2.2f) break;
        }
        if (!cop.Exists() || cop.IsDead) { Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, false); me.Task.ClearAll(); return true; }
        lastHeavyLevel = wl;
        Arrest(me, cop, wl >= 3);
        return true;
    }

    void Arrest(Ped me, Ped cop, bool heavy)
    {
        Player pl = Game.Player;
        Vector3 where = me.Position;
        pl.WantedLevel = 0;
        Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, true);
        pl.CanControlCharacter = false;
        cop.IsPersistent = true;
        cop.Task.ClearAll();
        Vehicle car = null; Ped vanDriver = null; bool spawnedVan = false;
        bool jailed = false;
        try
        {
            for (int t = 0; t < 40 && (me.IsRagdoll || me.IsBeingStunned); t++) Wait(100);   // let him get up
            Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, me);
            Function.Call(Hash.REQUEST_ANIM_DICT, "mp_arresting");
            for (int t = 0; t < 20 && !Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_arresting"); t++) Wait(50);
            Function.Call(Hash.TASK_PLAY_ANIM, me, "mp_arresting", "idle", 8f, -8f, -1, 49, 0f, false, false, false);
            cop.Task.LookAt(me, 6000);
            GTA.UI.Screen.ShowSubtitle("~b~Police~s~ : vous êtes en état d'arrestation.", 3000);

            if (heavy) { car = SpawnRiotVan(me, out vanDriver); spawnedVan = car != null; }
            Wait(3000);
            if (car == null)
                foreach (Vehicle v in World.GetNearbyVehicles(me, 60f))
                    if (v.Exists() && v.IsDriveable && v.ClassType == VehicleClass.Emergency && v.Model.IsCar
                        && v.IsSeatFree(VehicleSeat.LeftRear) && (car == null || v.Position.DistanceTo(me.Position) < car.Position.DistanceTo(me.Position)))
                        car = v;
            if (car != null)
            {
                car.IsPersistent = true;
                VehicleSeat seat = car.IsSeatFree(VehicleSeat.LeftRear) ? VehicleSeat.LeftRear : VehicleSeat.RightRear;
                me.Task.EnterVehicle(car, seat, 20000, 1f);
                if (vanDriver == null && car.IsSeatFree(VehicleSeat.Driver)) cop.Task.EnterVehicle(car, VehicleSeat.Driver, 20000, 1f);
                for (int t = 0; t < 220 && !me.IsInVehicle(car); t++) Wait(100);
                for (int t = 0; t < 60 && car.Driver == null; t++) Wait(100);
                if (car.Driver != null) Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, car.Driver, car, 14f, 786603);
                Wait(2500);
            }
            ShowBusted();
            Function.Call(Hash.DO_SCREEN_FADE_OUT, 1200);
            for (int t = 0; t < 40 && !Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT); t++) Wait(50);

            int fine = Math.Min(heavy ? 2000 : 500, Math.Max(0, Cash));
            Cash -= fine;
            Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, me);
            if (heavy)
            {
                StartJail(30);   // 01/12: 30 seconds, whatever the level
                jailed = true;
            }
            else
            {
                if (StartCustody(where))
                    GTA.UI.Notification.Show($"~b~Police~s~ : garde à vue. Amende : {fine} $");
                else
                {
                    // interior not available: straight release in front of the nearest station
                    Vector4 st = Stations[0];
                    foreach (var s in Stations) if (new Vector3(s.X, s.Y, s.Z).DistanceTo(where) < new Vector3(st.X, st.Y, st.Z).DistanceTo(where)) st = s;
                    me.Position = new Vector3(st.X, st.Y, st.Z);
                    me.Heading = st.W;
                    Function.Call(Hash.ADD_TO_CLOCK_TIME, 6, 0, 0);   // a night in custody
                    GTA.UI.Notification.Show($"~b~Police~s~ : libéré après garde à vue. Amende : {fine} $");
                }
            }
            Wait(800);
        }
        finally
        {
            pl.WantedLevel = 0;
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, pl, false);
            pl.CanControlCharacter = true;
            if (car != null && car.Exists())
            {
                if (spawnedVan) { if (vanDriver != null && vanDriver.Exists()) vanDriver.Delete(); car.Delete(); }
                else { car.IsPersistent = false; car.MarkAsNoLongerNeeded(); }
            }
            if (cop.Exists()) { cop.IsPersistent = false; cop.MarkAsNoLongerNeeded(); }
            Function.Call(Hash.DO_SCREEN_FADE_IN, 1500);
        }
        if (jailed) GTA.UI.Notification.Show($"~r~Prison de Bolingbroke~s~ : {jailMinutes} s de détention.");
    }

    int lastHeavyLevel = 3;

    // ---------- custody cells (1-2 stars): Community Mission Row PD (dlcpacks\mrpd) and Paleto Bay Sheriff (dlcpacks\paletopd) ----------
    // Cell positions read from the interiors' own placement data (GtaTex mlo): cell gates v_ilev_ph_cellgate, beds, toilets.
    static readonly Vector4[] MrpdCells = { new Vector4(459.9f, -1001.5f, 24.9f, 270f), new Vector4(459.9f, -997.9f, 24.9f, 270f), new Vector4(459.6f, -994.0f, 24.9f, 270f) };
    static readonly Vector4[] PaletoCells = { new Vector4(-429.2f, 6001.4f, 31.9f, 225f), new Vector4(-426.2f, 5998.7f, 31.9f, 225f) };
    static readonly Vector4 MrpdExit = new Vector4(432.2f, -981.8f, 30.7f, 90f), PaletoExit = new Vector4(-448.4f, 6012.6f, 31.7f, 225f);
    static readonly int CellGate = Game.GenerateHash("v_ilev_ph_cellgate");
    bool inCustody; int custodyUntil; Vector3 custodyCell; Vector4 custodyExit;

    bool StartCustody(Vector3 where)
    {
        bool north = where.Y > 2000f;
        Vector4[] cells = north ? PaletoCells : MrpdCells;
        Vector4 c = cells[rnd.Next(cells.Length)];
        Vector3 pos = new Vector3(c.X, c.Y, c.Z);
        int interior = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, pos.X, pos.Y, pos.Z);
        if (interior == 0) return false;
        Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, interior);
        for (int t = 0; t < 50 && !Function.Call<bool>(Hash.IS_INTERIOR_READY, interior); t++) Wait(100);
        Ped me = Game.Player.Character;
        me.Position = pos;
        me.Heading = c.W;
        Wait(2500);   // still faded out: let the cell furniture stream in (tested 01/12: missing on the first frames)
        me.Weapons.Select(WeaponHash.Unarmed, true);
        Function.Call(Hash.SET_STATE_OF_CLOSEST_DOOR_OF_TYPE, CellGate, pos.X + 2f, pos.Y, pos.Z, true, 0f, 0);
        custodyCell = pos;
        custodyExit = north ? PaletoExit : MrpdExit;
        custodyUntil = Game.GameTime + 60000;
        inCustody = true;
        return true;
    }

    // every frame in custody: no weapons, countdown, release or escape
    void CustodyTick()
    {
        Ped me = Game.Player.Character;
        foreach (int c in new[] { 24, 25, 37, 140, 141, 142, 257, 263, 264 }) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
        int left = custodyUntil - Game.GameTime;
        if (me.Position.DistanceTo(custodyCell) > 25f)
        {
            inCustody = false;
            Function.Call(Hash.SET_STATE_OF_CLOSEST_DOOR_OF_TYPE, CellGate, custodyCell.X + 2f, custodyCell.Y, custodyCell.Z, false, 0f, 0);
            Function.Call(Hash.SET_MAX_WANTED_LEVEL, 5);
            Game.Player.WantedLevel = 2;
            GTA.UI.Notification.Show("~r~Police~s~ : évasion de garde à vue !");
            return;
        }
        if (left <= 0)
        {
            inCustody = false;
            Function.Call(Hash.DO_SCREEN_FADE_OUT, 800);
            for (int t = 0; t < 30 && !Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT); t++) Wait(50);
            Function.Call(Hash.SET_STATE_OF_CLOSEST_DOOR_OF_TYPE, CellGate, custodyCell.X + 2f, custodyCell.Y, custodyCell.Z, false, 0f, 0);
            me.Position = new Vector3(custodyExit.X, custodyExit.Y, custodyExit.Z);
            me.Heading = custodyExit.W;
            Function.Call(Hash.ADD_TO_CLOCK_TIME, 6, 0, 0);
            Function.Call(Hash.DO_SCREEN_FADE_IN, 1200);
            Function.Call(Hash.SET_MAX_WANTED_LEVEL, 5);
            GTA.UI.Notification.Show("~b~Police~s~ : fin de garde à vue, vous êtes libre.");
            return;
        }
        string txt = $"GARDE À VUE  -  SORTIE DANS {left / 60000}:{(left / 1000) % 60:00}";
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0f, 0.45f);
        Function.Call(Hash.SET_TEXT_COLOUR, 120, 180, 255, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.SET_TEXT_DROP_SHADOW);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, txt);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0.5f, 0.04f, 0);
    }

    Vehicle SpawnRiotVan(Ped me, out Ped driver)
    {
        driver = null;
        Vector3 pos = World.GetNextPositionOnStreet(me.Position + me.ForwardVector * 25f);
        if (pos == Vector3.Zero || pos.DistanceTo(me.Position) > 45f) return null;
        var vm = new Model("riot"); var dm = new Model("s_m_y_swat_01");
        if (!vm.Request(3000) || !dm.Request(3000)) return null;
        Vehicle van = World.CreateVehicle(vm, pos, (me.Position - pos).ToHeading());
        if (van == null) return null;
        van.IsPersistent = true;
        driver = van.CreatePedOnSeat(VehicleSeat.Driver, dm);
        vm.MarkAsNoLongerNeeded(); dm.MarkAsNoLongerNeeded();
        return van;
    }

    // ---------- prison: prisoner model while jailed, own clothes and weapons saved to a file (survives a script reload) ----------
    class WeaponSave { public uint Hash; public int Ammo, Tint; public List<uint> Comps = new List<uint>(); }
    int jailModel, jailUntilMs, jailMinutes;
    readonly int[] sDraw = new int[12], sTex = new int[12], sPal = new int[12], sProp = new int[8], sPropTex = new int[8];
    readonly List<WeaponSave> sWeapons = new List<WeaponSave>();
    bool inJail;
    int nextPacify;
    string JailFile => System.IO.Path.Combine(BaseDirectory, "RealisticPolice_jail.txt");

    // ---------- prison outfit per character: dress Michael / Franklin / Trevor in a jumpsuit in a clothes shop once,
    // then Shift+F6 saves it (scripts\RealisticPolice.ini, [PrisonOutfit], key = model hash). Without one, own clothes are kept.
    static string OutfitString(Ped p)
    {
        var parts = new List<string>();
        for (int i = 0; i < 12; i++) parts.Add($"{Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, p, i)},{Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, p, i)},{Function.Call<int>(Hash.GET_PED_PALETTE_VARIATION, p, i)}");
        var props = new List<string>();
        for (int i = 0; i < 8; i++) props.Add($"{Function.Call<int>(Hash.GET_PED_PROP_INDEX, p, i)},{Function.Call<int>(Hash.GET_PED_PROP_TEXTURE_INDEX, p, i)}");
        return string.Join(";", parts) + "|" + string.Join(";", props);
    }

    static void ApplyOutfit(Ped p, string s)
    {
        var halves = s.Split('|');
        var comps = halves[0].Split(';');
        for (int i = 0; i < 12 && i < comps.Length; i++) { var v = comps[i].Split(','); Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, i, int.Parse(v[0]), int.Parse(v[1]), int.Parse(v[2])); }
        if (halves.Length < 2) return;
        var props = halves[1].Split(';');
        for (int i = 0; i < 8 && i < props.Length; i++) { var v = props[i].Split(','); int d = int.Parse(v[0]); if (d >= 0) Function.Call(Hash.SET_PED_PROP_INDEX, p, i, d, int.Parse(v[1]), true); else Function.Call(Hash.CLEAR_PED_PROP, p, i); }
    }

    void OnKeyDown(object sender, System.Windows.Forms.KeyEventArgs e)
    {
        if (e.KeyCode != System.Windows.Forms.Keys.F6 || !e.Shift || inJail) return;
        Ped me = Game.Player.Character;
        Settings.SetValue("PrisonOutfit", ((uint)me.Model.Hash).ToString(), OutfitString(me));
        Settings.Save();
        GTA.UI.Notification.Show("~b~Bolingbroke~s~ : tenue de prisonnier enregistrée pour ce personnage.");
    }

    // guards (and everyone else) leave a prisoner alone while the sentence runs
    void PacifyGuards(Ped me)
    {
        Function.Call(Hash.SET_EVERYONE_IGNORE_PLAYER, Game.Player, true);
        foreach (Ped p in World.GetNearbyPeds(me, 150f))
            if (p.Exists() && !p.IsDead && Function.Call<bool>(Hash.IS_PED_IN_COMBAT, p, me)) p.Task.ClearAll();
    }

    void StartJail(int seconds)
    {
        Ped me = Game.Player.Character;
        jailModel = me.Model.Hash;
        for (int i = 0; i < 12; i++) { sDraw[i] = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, me, i); sTex[i] = Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, me, i); sPal[i] = Function.Call<int>(Hash.GET_PED_PALETTE_VARIATION, me, i); }
        for (int i = 0; i < 8; i++) { sProp[i] = Function.Call<int>(Hash.GET_PED_PROP_INDEX, me, i); sPropTex[i] = Function.Call<int>(Hash.GET_PED_PROP_TEXTURE_INDEX, me, i); }
        sWeapons.Clear();
        foreach (WeaponHash h in Enum.GetValues(typeof(WeaponHash)))
        {
            if (h == WeaponHash.Unarmed || !Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, me, (uint)h, false)) continue;
            Weapon w = me.Weapons[h];
            var ws = new WeaponSave { Hash = (uint)h, Ammo = w.Ammo, Tint = (int)w.Tint };
            foreach (WeaponComponent c in w.Components) if (c.Active) ws.Comps.Add((uint)c.ComponentHash);
            sWeapons.Add(ws);
        }
        jailMinutes = seconds;   // (seconds since 01/12)
        jailUntilMs = Game.GameTime + seconds * 1000;
        SaveJailFile(seconds * 1000);
        // own character, own skin: weapons taken, prison outfit if one was saved for this character
        me.Weapons.RemoveAll();
        string outfit = Settings.GetValue("PrisonOutfit", ((uint)me.Model.Hash).ToString(), "");
        if (outfit != "") ApplyOutfit(me, outfit);
        else GTA.UI.Notification.Show("~b~Astuce~s~ : habillez ce personnage en combinaison dans un magasin puis Maj+F6 pour sa tenue de prison.");
        me.Position = PrisonYard;
        me.Heading = 90f;
        inJail = true;
        PacifyGuards(me);
    }

    void EndJail(bool escaped, bool stay = false)
    {
        inJail = false;
        Ped me = Game.Player.Character;
        Vector3 pos = escaped || stay ? me.Position : PrisonGate;
        if (!escaped) { Function.Call(Hash.DO_SCREEN_FADE_OUT, 800); for (int t = 0; t < 30 && !Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT); t++) Wait(50); }
        Function.Call(Hash.SET_EVERYONE_IGNORE_PLAYER, Game.Player, false);
        if (me.Model.Hash != jailModel) ChangeModel(jailModel);   // only for a sentence started by the older prisoner-skin version
        me = Game.Player.Character;
        for (int i = 0; i < 12; i++) Function.Call(Hash.SET_PED_COMPONENT_VARIATION, me, i, sDraw[i], sTex[i], sPal[i]);
        for (int i = 0; i < 8; i++) { if (sProp[i] >= 0) Function.Call(Hash.SET_PED_PROP_INDEX, me, i, sProp[i], sPropTex[i], true); else Function.Call(Hash.CLEAR_PED_PROP, me, i); }
        foreach (var ws in sWeapons)
        {
            Function.Call(Hash.GIVE_WEAPON_TO_PED, me, ws.Hash, ws.Ammo, false, false);
            Function.Call(Hash.SET_PED_AMMO, me, ws.Hash, ws.Ammo, false);
            foreach (uint c in ws.Comps) Function.Call(Hash.GIVE_WEAPON_COMPONENT_TO_PED, me, ws.Hash, c);
            Function.Call(Hash.SET_PED_WEAPON_TINT_INDEX, me, ws.Hash, ws.Tint);
        }
        me.Position = pos;
        try { System.IO.File.Delete(JailFile); } catch { }
        Function.Call(Hash.SET_MAX_WANTED_LEVEL, 5);
        if (escaped) { Game.Player.WantedLevel = 3; GTA.UI.Notification.Show("~r~Police~s~ : évasion de Bolingbroke !"); }
        else { Function.Call(Hash.DO_SCREEN_FADE_IN, 1200); GTA.UI.Notification.Show("~b~Bolingbroke~s~ : peine purgée, vous êtes libre."); }
    }

    static void ChangeModel(int hash)
    {
        var m = new Model(hash);
        if (!m.Request(5000)) return;
        Game.Player.ChangeModel(m);
        m.MarkAsNoLongerNeeded();
    }

    // every frame while jailed: countdown, release, escape check
    void JailTick()
    {
        Ped me = Game.Player.Character;
        int left = jailUntilMs - Game.GameTime;
        if (me.IsDead) return;
        if (me.Position.DistanceTo(PrisonCentre) > 230f) { EndJail(true); return; }
        if (left <= 0) { EndJail(false); return; }
        if (Game.GameTime >= nextPacify) { nextPacify = Game.GameTime + 1000; PacifyGuards(me); }
        if (Game.GameTime % 5000 < 20) SaveJailFile(left);
        string txt = $"BOLINGBROKE  -  LIBÉRATION DANS {left / 60000}:{(left / 1000) % 60:00}";
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0f, 0.45f);
        Function.Call(Hash.SET_TEXT_COLOUR, 255, 196, 60, 255);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.SET_TEXT_DROP_SHADOW);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, txt);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0.5f, 0.04f, 0);
    }

    void SaveJailFile(int leftMs)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"model={jailModel}");
        sb.AppendLine($"left={leftMs}");
        sb.AppendLine("draw=" + string.Join(",", sDraw) + ";" + string.Join(",", sTex) + ";" + string.Join(",", sPal));
        sb.AppendLine("prop=" + string.Join(",", sProp) + ";" + string.Join(",", sPropTex));
        foreach (var w in sWeapons) sb.AppendLine($"w={w.Hash},{w.Ammo},{w.Tint}," + string.Join("|", w.Comps));
        try { System.IO.File.WriteAllText(JailFile, sb.ToString()); } catch { }
    }

    // after a script reload / game restart while jailed: read the file back and keep the sentence going
    void LoadJailFile()
    {
        if (!System.IO.File.Exists(JailFile)) return;
        try
        {
            int left = 60000;
            foreach (string line in System.IO.File.ReadAllLines(JailFile))
            {
                int eq = line.IndexOf('='); if (eq < 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                if (k == "model") jailModel = int.Parse(v);
                else if (k == "left") left = int.Parse(v);
                else if (k == "draw") { var p = v.Split(';'); Fill(sDraw, p[0]); Fill(sTex, p[1]); Fill(sPal, p[2]); }
                else if (k == "prop") { var p = v.Split(';'); Fill(sProp, p[0]); Fill(sPropTex, p[1]); }
                else if (k == "w")
                {
                    var p = v.Split(',');
                    var ws = new WeaponSave { Hash = uint.Parse(p[0]), Ammo = int.Parse(p[1]), Tint = int.Parse(p[2]) };
                    if (p.Length > 3 && p[3] != "") foreach (string c in p[3].Split('|')) ws.Comps.Add(uint.Parse(c));
                    sWeapons.Add(ws);
                }
            }
            jailUntilMs = Game.GameTime + left;
            jailMinutes = Math.Max(1, left / 1000);
            inJail = true;
            // still the prisoner skin of the older version, or a restart put the own model back: keep serving the rest
            if (left <= 0) EndJail(false);
            else if (Game.Player.Character.Position.DistanceTo(PrisonCentre) > 230f) EndJail(false, true);   // game restarted elsewhere: just give things back
        }
        catch { }
    }

    static void Fill(int[] a, string csv) { var p = csv.Split(','); for (int i = 0; i < a.Length && i < p.Length; i++) a[i] = int.Parse(p[i]); }

    void ShowBusted()
    {
        var sc = new Scaleform("MP_BIG_MESSAGE_FREEMODE");
        for (int t = 0; t < 40 && !sc.IsLoaded; t++) Wait(50);
        sc.CallFunction("SHOW_SHARD_WASTED_MP_MESSAGE", "~r~BUSTED", "Vous avez été arrêté", 5);
        Function.Call(Hash.ANIMPOSTFX_PLAY, "DeathFailNeutralIn", 0, false);
        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Bed", "WastedSounds", true);
        int end = Game.GameTime + 4000;
        while (Game.GameTime < end) { sc.Render2D(); Wait(0); }
        Function.Call(Hash.ANIMPOSTFX_STOP, "DeathFailNeutralIn");
        sc.Dispose();
    }

    void SetWanted(int level, string why)
    {
        Game.Player.WantedLevel = level;
        GTA.UI.Notification.Show("~r~Police~s~ : " + why);
    }

    void ArmyBackup(Ped me, int now)
    {
        armyCars.RemoveAll(v => !v.Exists() || v.IsDead);
        if (now - levelSince < 15000 || now < nextArmy || armyCars.Count >= 3) return;
        int armyNear = 0;
        foreach (Ped p in World.GetNearbyPeds(me, 200f))
            if (p.Exists() && !p.IsDead && Function.Call<int>(Hash.GET_PED_TYPE, p) == PedTypeArmy) armyNear++;
        if (armyNear >= 8) { nextArmy = now + 15000; return; }

        // on the road behind you (or a random side when on foot), 120-220 m away
        Vector3 back = me.IsInVehicle() ? -me.CurrentVehicle.ForwardVector : new Vector3((float)Math.Cos(rnd.NextDouble() * 6.283), (float)Math.Sin(rnd.NextDouble() * 6.283), 0f);
        Vector3 pos = World.GetNextPositionOnStreet(me.Position + back * 150f);
        float d = pos.DistanceTo(me.Position);
        nextArmy = now + 40000;
        if (pos == Vector3.Zero || d < 100f || d > 240f) { nextArmy = now + 3000; return; }

        var vm = new Model("insurgent2"); var pm = new Model("s_m_y_marine_03");
        if (!vm.Request(3000) || !pm.Request(3000)) return;
        Vehicle car = World.CreateVehicle(vm, pos, (me.Position - pos).ToHeading());
        if (car == null) return;
        foreach (var seat in new[] { VehicleSeat.Driver, VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear })
        {
            Ped m = car.CreatePedOnSeat(seat, pm);
            if (m == null) continue;
            m.Weapons.Give(WeaponHash.CarbineRifle, 400, true, true);
            Function.Call(Hash.SET_PED_AS_COP, m, true);
            if (seat == VehicleSeat.Driver)
            {
                Function.Call(Hash.SET_DRIVER_ABILITY, m, 1f);
                Function.Call(Hash.TASK_VEHICLE_CHASE, m, me);   // drive to you first, then they fight
            }
            else m.Task.FightAgainst(me);
        }
        armyCars.Add(car);
        vm.MarkAsNoLongerNeeded(); pm.MarkAsNoLongerNeeded();
        GTA.UI.Notification.Show("~r~Police~s~ : l'armée est déployée");
    }
}