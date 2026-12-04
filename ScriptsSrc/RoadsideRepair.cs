// RoadsideRepair (01/12/2026) - help drivers broken down at the roadside (ScriptHookVDotNet 3).
//  - Every 4-7 min (no wanted level, no mission) a broken-down car appears by the road 150-300 m ahead:
//    hood open, engine smoking, hazard lights, the driver waiting next to it (yellow wrench blip).
//  - Also works on other broken-down cars (ImmersiveSantos "BrokenDownCar"): a stopped, driverless car with
//    an open hood or a smoking engine and its driver standing next to it.
//  - On foot next to it: press the context key (E / D-pad right) -> 7 s repair, the driver thanks you,
//    pays 150-450 $ and drives off.
// Delete this file to remove it.
using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

public class RoadsideRepair : Script
{
    static readonly string[] CarModels = { "asea", "premier", "emperor", "ingot", "stanier", "primo", "regina", "rancherxl", "bison", "minivan", "surge", "tailgater", "washington", "fugitive" };
    static readonly string[] PedModels = { "a_m_y_business_01", "a_f_y_business_02", "a_m_m_farmer_01", "a_f_m_tourist_01", "a_m_y_hipster_01", "a_f_y_hipster_02", "a_m_m_salton_01", "a_m_y_genstreet_01" };
    readonly Random rnd = new Random();
    readonly HashSet<int> helped = new HashSet<int>();
    Vehicle ourCar; Ped ourDriver; Blip blip;
    Vehicle candCar; Ped candOwner;
    int nextSpawn, nextSearch;

    public RoadsideRepair()
    {
        Tick += OnTick;
        Aborted += (s, e) => Cleanup(true);
    }

    void OnTick(object sender, EventArgs e)
    {
        int now = Game.GameTime;
        Ped me = Game.Player.Character;
        if (nextSpawn == 0) nextSpawn = now + 90000;

        if (ourCar != null && (!ourCar.Exists() || ourCar.Position.DistanceTo(me.Position) > 450f)) Cleanup(true);
        if (now >= nextSpawn) { nextSpawn = now + rnd.Next(240000, 420000); TrySpawn(me); }

        if (now >= nextSearch) { nextSearch = now + 400; FindCandidate(me); }
        if (candCar == null || me.IsInVehicle() || me.IsDead) return;
        if (candCar.Position.DistanceTo(me.Position) > 4.5f) return;

        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_HELP, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, "Appuyez sur ~INPUT_CONTEXT~ pour aider à réparer le véhicule.");
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_HELP, 0, false, true, -1);
        if (Game.IsControlJustPressed(Control.Context)) Repair(me, candCar, candOwner);
    }

    static bool LooksBroken(Vehicle v)
        => v.EngineHealth < 400f || v.Doors[VehicleDoorIndex.Hood].IsOpen;

    void FindCandidate(Ped me)
    {
        candCar = null; candOwner = null;
        if (me.IsInVehicle()) return;
        Vehicle mine = Game.Player.LastVehicle;
        foreach (Vehicle v in World.GetNearbyVehicles(me, 7f))
        {
            if (!v.Exists() || v.IsDead || v.Speed > 0.5f || v.Driver != null || helped.Contains(v.Handle)) continue;
            if (mine != null && v.Handle == mine.Handle) continue;
            if (v.ClassType == VehicleClass.Emergency || !LooksBroken(v)) continue;
            Ped owner = v == ourCar ? ourDriver : null;
            if (owner == null)
            {
                float best = 10f;
                foreach (Ped p in World.GetNearbyPeds(v.Position, 10f))
                {
                    if (!p.Exists() || p.IsDead || p.IsInVehicle() || p.Handle == me.Handle) continue;
                    if (Function.Call<int>(Hash.GET_VEHICLE_PED_IS_IN, p, true) != v.Handle) continue;
                    float d = p.Position.DistanceTo(v.Position);
                    if (d < best) { best = d; owner = p; }
                }
            }
            if (owner == null || !owner.Exists() || owner.IsDead) continue;
            candCar = v; candOwner = owner;
            return;
        }
    }

    void TrySpawn(Ped me)
    {
        if (ourCar != null || me.IsDead || Game.IsMissionActive || Game.Player.WantedLevel > 0) return;
        Vector3 fwd = me.IsInVehicle() ? me.CurrentVehicle.ForwardVector : me.ForwardVector;
        Vector3 probe = me.Position + fwd * 220f;
        var node = new OutputArgument(); var head = new OutputArgument();
        if (!Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING, probe.X, probe.Y, probe.Z, node, head, 1, 3f, 0)) return;
        Vector3 pos = node.GetResult<Vector3>(); float h = head.GetResult<float>();
        double rad = h * Math.PI / 180.0;
        Vector3 right = new Vector3((float)Math.Cos(rad), (float)Math.Sin(rad), 0f);
        pos += right * 4.5f;
        float d = pos.DistanceTo(me.Position);
        if (d < 150f || d > 300f) return;
        if (Function.Call<bool>(Hash.IS_SPHERE_VISIBLE, pos.X, pos.Y, pos.Z, 4f)) return;   // never pop in on screen

        var vm = new Model(CarModels[rnd.Next(CarModels.Length)]);
        var pm = new Model(PedModels[rnd.Next(PedModels.Length)]);
        if (!vm.Request(3000) || !pm.Request(3000)) return;
        ourCar = World.CreateVehicle(vm, pos, h);
        if (ourCar == null) return;
        ourCar.PlaceOnGround();
        ourCar.IsPersistent = true;
        ourCar.EngineHealth = 250f;                 // smoking engine
        ourCar.IsEngineRunning = false;
        ourCar.Doors[VehicleDoorIndex.Hood].Open();
        Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, ourCar, 0, true);
        Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, ourCar, 1, true);
        ourDriver = World.CreatePed(pm, ourCar.Position + ourCar.ForwardVector * 3f + ourCar.RightVector * 1.5f);
        if (ourDriver != null)
        {
            ourDriver.IsPersistent = true;
            ourDriver.Heading = (ourCar.Position - ourDriver.Position).ToHeading();
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, ourDriver, "WORLD_HUMAN_STAND_MOBILE", 0, true);
            Function.Call(Hash.SET_PED_KEEP_TASK, ourDriver, true);
        }
        blip = ourCar.AddBlip();
        blip.Sprite = (BlipSprite)446;              // wrench
        blip.Color = BlipColor.Yellow;
        blip.Name = "Véhicule en panne";
        blip.IsShortRange = true;
        vm.MarkAsNoLongerNeeded(); pm.MarkAsNoLongerNeeded();
    }

    void Repair(Ped me, Vehicle car, Ped owner)
    {
        helped.Add(car.Handle);
        Player pl = Game.Player;
        Vector3 front = car.Position + car.ForwardVector * 2.6f;
        me.Task.GoTo(front);
        for (int t = 0; t < 40 && me.Position.DistanceTo(front) > 1.2f; t++) Wait(100);
        pl.CanControlCharacter = false;
        try
        {
            me.Task.ClearAll();
            me.Heading = (car.Position - me.Position).ToHeading();
            car.Doors[VehicleDoorIndex.Hood].Open();
            Function.Call(Hash.REQUEST_ANIM_DICT, "mini@repair");
            for (int t = 0; t < 20 && !Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mini@repair"); t++) Wait(50);
            Function.Call(Hash.TASK_PLAY_ANIM, me, "mini@repair", "fixing_a_player", 8f, -8f, -1, 1, 0f, false, false, false);
            if (owner.Exists()) { owner.Task.ClearAll(); owner.Task.LookAt(me, 8000); }

            int start = Game.GameTime, len = 7000;
            while (Game.GameTime - start < len)
            {
                float k = (Game.GameTime - start) / (float)len;
                Function.Call(Hash.DRAW_RECT, 0.5f, 0.86f, 0.22f, 0.014f, 8, 9, 11, 200, false);
                Function.Call(Hash.DRAW_RECT, 0.5f - 0.105f + 0.105f * k, 0.86f, 0.21f * k, 0.008f, 255, 196, 60, 255, false);
                GTA.UI.Screen.ShowSubtitle("Réparation en cours...", 100);
                Wait(0);
            }
            me.Task.ClearAll();
            car.Repair();
            car.EngineHealth = 1000f;
            car.Doors[VehicleDoorIndex.Hood].Close();
            Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, car, 0, false);
            Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, car, 1, false);
        }
        finally { pl.CanControlCharacter = true; }

        int pay = rnd.Next(150, 451);
        int h = Game.Player.Character.Model.Hash;   // NewHero's hero: money in scripts\HeroCash.txt (stat writes refused on the Online body)
        if (h == Game.GenerateHash("mp_m_freemode_01") || h == Game.GenerateHash("mp_f_freemode_01"))
        {
            int cur = 0;
            try { cur = int.Parse(System.IO.File.ReadAllText(@"scripts\HeroCash.txt").Trim()); } catch { }
            System.IO.File.WriteAllText(@"scripts\HeroCash.txt", (cur + pay).ToString());
        }
        else pl.Money += pay;
        GTA.UI.Notification.Show($"~g~Merci !~s~ Le conducteur vous donne ~g~{pay} $");
        if (owner.Exists())
        {
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, owner, "GENERIC_THANKS", "SPEECH_PARAMS_FORCE_NORMAL");
            owner.Task.EnterVehicle(car, VehicleSeat.Driver, 15000, 1f);
            for (int t = 0; t < 150 && owner.Exists() && !owner.IsInVehicle(car); t++) Wait(100);
            if (owner.Exists() && owner.IsInVehicle(car)) owner.Task.CruiseWithVehicle(car, 15f, DrivingStyle.Normal);
        }
        if (car == ourCar) Cleanup(false);
    }

    // delete = player far away / script stopped; otherwise just hand the car and driver back to the game
    void Cleanup(bool delete)
    {
        if (blip != null && blip.Exists()) blip.Delete();
        blip = null;
        if (delete)
        {
            if (ourDriver != null && ourDriver.Exists()) ourDriver.Delete();
            if (ourCar != null && ourCar.Exists()) ourCar.Delete();
        }
        else
        {
            if (ourDriver != null && ourDriver.Exists()) { ourDriver.IsPersistent = false; ourDriver.MarkAsNoLongerNeeded(); }
            if (ourCar != null && ourCar.Exists()) { ourCar.IsPersistent = false; ourCar.MarkAsNoLongerNeeded(); }
        }
        ourCar = null; ourDriver = null;
    }
}
