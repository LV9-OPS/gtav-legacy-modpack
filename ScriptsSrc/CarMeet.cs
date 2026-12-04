// CarMeet (02/12/2026) - night car meets on a random car park. ScriptHookVDotNet 3.
//   Every night (21:00-05:00) one car park is picked at random and gets a purple car icon on the map.
//   Within 200 m the meet appears: modified cars (body kits, wheels, neons, xenons, lowered), hoods / trunks open,
//   one car playing loud hip-hop radio, people hanging out, smoking, filming, walking between the cars.
//   Some drivers stay at the wheel: they rev (exhaust pops on, rev limiter) and now and then do a burnout,
//   the crowd turns to film. Every 1-2 min a car leaves and another modified car arrives and parks.
//   Leaving (> 350 m) releases everything to the game. No key. Delete this file to remove it.
using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;

public class CarMeet : Script
{
    // car parks (qb-garages style spots, ground level). Paleto left out: its LSC is next door (NewHero LSC body swap).
    static readonly (string name, Vector3 pos)[] Parks =
    {
        ("Legion Square",       new Vector3(215.7f, -809.1f, 30.7f)),
        ("Motel Pink Cage",     new Vector3(273.4f, -344.0f, 44.9f)),
        ("Parking aéroport",    new Vector3(-796.9f, -2024.9f, 8.9f)),
        ("Plage de Vespucci",   new Vector3(-1183.1f, -1511.1f, 4.4f)),
        ("Laguna Place",        new Vector3(364.4f, 297.8f, 103.5f)),
        ("Spanish Avenue",      new Vector3(-1160.5f, -741.0f, 20.0f)),
        ("Hawick",              new Vector3(69.8f, 12.6f, 69.0f)),
        ("Sandy Shores",        new Vector3(1737.6f, 3710.2f, 34.1f)),
        ("Observatoire Galileo", new Vector3(-411.0f, 1176.0f, 325.6f)),
    };
    static readonly string[] CarModels =
    {
        "elegy", "elegy2", "jester", "jester3", "jester4", "sultan", "sultanrs", "sultan2", "kuruma", "futo", "futo2",
        "zr350", "calico", "remus", "euros", "growler", "vectre", "comet6", "comet2", "tailgater2", "cypher", "rt3000",
        "previon", "warrener2", "dominator7", "dominator8", "banshee", "sentinel3", "penumbra2", "gauntlet4", "vigero2",
    };
    static readonly string[] PedModels =
    {
        "a_m_y_hipster_01", "a_m_y_hipster_02", "a_m_y_stbla_01", "a_m_y_stbla_02", "a_m_y_stwhi_01", "a_m_y_stwhi_02",
        "a_m_y_vinewood_01", "a_m_y_downtown_01", "a_m_y_genstreet_01", "a_m_y_genstreet_02", "a_m_y_ktown_01",
        "a_m_y_latino_01", "a_f_y_hipster_01", "a_f_y_hipster_02", "a_f_y_genhot_01", "a_f_y_vinewood_01", "a_f_y_scdressy_01",
    };
    static readonly string[] Idle =
    {
        "WORLD_HUMAN_HANG_OUT_STREET", "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_STAND_MOBILE", "WORLD_HUMAN_DRINKING",
        "WORLD_HUMAN_PARTYING", "WORLD_HUMAN_MOBILE_FILM_SHOCKING", "WORLD_HUMAN_TOURIST_MOBILE", "WORLD_HUMAN_HANG_OUT_STREET",
    };
    static readonly int[] Paint = { 0, 1, 4, 12, 27, 28, 29, 35, 38, 41, 49, 53, 55, 62, 64, 70, 73, 82, 88, 89, 92, 107, 111, 118, 120, 135, 137, 145, 150, 158 };

    class Revver { public Vehicle Car; public Ped Driver; public Vector3 Slot; public int Next, Start, Until; public bool Burnout; }

    readonly Random rnd = new Random();
    readonly List<Entity> owned = new List<Entity>();
    readonly List<Revver> revvers = new List<Revver>();
    readonly List<(Vector3 pos, float heading)> free = new List<(Vector3, float)>();
    readonly List<(Ped ped, int at, string scenario)> later = new List<(Ped, int, string)>();
    int night = -1, park, tries, nextTry, nextLife;
    bool live;
    Blip blip;
    Vehicle incoming; Ped incomingDriver; Vector3 incomingSlot; float incomingHeading; int incomingUntil;

    public CarMeet()
    {
        Tick += OnTick;
        Aborted += (s, e) => { foreach (var x in owned) if (x != null && x.Exists()) x.Delete(); if (blip != null && blip.Exists()) blip.Delete(); };
    }

    static int Hour => Function.Call<int>(Hash.GET_CLOCK_HOURS);
    static bool IsNight => Hour >= 21 || Hour < 5;
    // 00:00-05:00 belongs to the night that started the day before
    static int NightKey => Function.Call<int>(Hash.GET_CLOCK_MONTH) * 40 + Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH) - (Hour < 5 ? 1 : 0);

    static float? Ground(float x, float y, float fromZ)
    {
        var z = new OutputArgument();
        return Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, x, y, fromZ, z, false, false) ? z.GetResult<float>() : (float?)null;
    }

    T Pick<T>(IList<T> list) => list[rnd.Next(list.Count)];

    void PickPark(bool moved)
    {
        park = rnd.Next(Parks.Length);
        tries = 0;
        if (blip != null && blip.Exists()) blip.Delete();
        blip = World.CreateBlip(Parks[park].pos);
        blip.Sprite = (BlipSprite)225;
        blip.Color = BlipColor.Purple;
        blip.Name = "Rassemblement auto";
        GTA.UI.Notification.Show($"~p~Rassemblement auto~s~ {(moved ? "déplacé" : "ce soir")} : ~y~{Parks[park].name}~s~ (icône violette).");
    }

    void OnTick(object sender, EventArgs e)
    {
        Ped me = Game.Player.Character;
        if (!live)
        {
            if (!IsNight) { if (blip != null && blip.Exists()) blip.Delete(); blip = null; return; }
            if (NightKey != night || blip == null || !blip.Exists()) { night = NightKey; PickPark(false); }
            Vector3 p = Parks[park].pos;
            float d = me.Position.DistanceTo2D(p);
            if (d < 300f) Function.Call(Hash.REQUEST_COLLISION_AT_COORD, p.X, p.Y, p.Z);
            if (d < 200f && Game.GameTime >= nextTry)
            {
                nextTry = Game.GameTime + 1000;
                if (Spawn()) live = true;
                else if (++tries > 15) PickPark(true);   // no usable ground there: try another car park
            }
            return;
        }
        if (me.Position.DistanceTo2D(Parks[park].pos) > 350f) { Release(); return; }
        Life(me);
    }

    // ---------- spawn ----------
    bool Spawn()
    {
        Vector3 p = Parks[park].pos;
        float? gz = Ground(p.X, p.Y, p.Z + 3f) ?? Ground(p.X, p.Y, p.Z + 25f);
        if (gz == null) return false;   // collision not loaded yet
        Vector3 c = new Vector3(p.X, p.Y, gz.Value);
        float heading = rnd.Next(360);
        Vector3 f = new Vector3((float)-Math.Sin(heading * Math.PI / 180), (float)Math.Cos(heading * Math.PI / 180), 0f), r = new Vector3(f.Y, -f.X, 0f);

        // two facing rows of cars on each side of the centre aisle, closest spots first
        var slots = new List<(Vector3 pos, float heading)>();
        var cands = from row in new[] { -1, 1, -2, 2 } from col in Enumerable.Range(-4, 9)
                    let pos = c + r * (col * 3.4f) + f * (row * 5.5f + Math.Sign(row) * (Math.Abs(row) - 1) * 1.5f)
                    orderby pos.DistanceTo(c) select (pos, row);
        foreach (var (pos, row) in cands)
        {
            if (slots.Count >= 14) break;
            float? g = Ground(pos.X, pos.Y, c.Z + 3f);
            if (g == null || Math.Abs(g.Value - c.Z) > 1.2f) continue;              // wall, slope, other level
            var at = new Vector3(pos.X, pos.Y, g.Value);
            if (Function.Call<bool>(Hash.IS_POSITION_OCCUPIED, at.X, at.Y, at.Z + 0.8f, 2.4f, false, true, true, false, false, 0, false)) continue;
            if (World.Raycast(c + Vector3.WorldUp * 1.2f, at + Vector3.WorldUp * 1.2f, IntersectFlags.Map).DidHit) continue;   // behind a wall
            slots.Add((at, row < 0 ? heading + 180f : heading));                    // noses face the aisle
        }
        if (slots.Count < 6) return false;

        int cars = slots.Count - 3;   // 3 spots kept for arrivals
        for (int i = 0; i < slots.Count; i++)
        {
            if (i >= cars) { free.Add(slots[i]); continue; }
            var (at, h) = slots[i];
            Vehicle v = MakeCar(at, h);
            if (v == null) continue;
            if (i % 3 == 0 && revvers.Count < 4)
            {
                Ped dr = v.CreatePedOnSeat(VehicleSeat.Driver, Pick(PedModels));
                if (dr != null)
                {
                    owned.Add(dr);
                    Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, true, false);
                    revvers.Add(new Revver { Car = v, Driver = dr, Slot = at, Next = Game.GameTime + rnd.Next(3000, 15000) });
                }
            }
            else if (rnd.Next(4) == 0) v.Doors[VehicleDoorIndex.Hood].Open(false, true);   // show car
            if (i == 1)   // the sound system car
            {
                v.Doors[VehicleDoorIndex.Trunk].Open(false, true);
                Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, true, false);
                Function.Call(Hash.SET_VEHICLE_RADIO_ENABLED, v, true);
                Function.Call(Hash.SET_VEH_RADIO_STATION, v, rnd.Next(2) == 0 ? "RADIO_03_HIPHOP_NEW" : "RADIO_09_HIPHOP_OLD");
                Function.Call(Hash.SET_VEHICLE_RADIO_LOUD, v, true);
            }
            for (int k = 0, n = rnd.Next(1, 3); k < n; k++)
                MakePed(at + r * (rnd.Next(2) == 0 ? 2.1f : -2.1f) + f * (float)(rnd.NextDouble() * 3 - 1.5), c);
        }
        nextLife = Game.GameTime + rnd.Next(60000, 120000);
        return true;
    }

    Vehicle MakeCar(Vector3 at, float heading)
    {
        Model m = default(Model);
        for (int t = 0; t < 6; t++) { m = new Model(Pick(CarModels)); if (m.IsInCdImage && m.IsVehicle) break; }
        if (!m.IsInCdImage || !m.Request(2000)) return null;
        Vehicle v = World.CreateVehicle(m, at + Vector3.WorldUp * 0.3f, heading);
        m.MarkAsNoLongerNeeded();
        if (v == null) return null;
        owned.Add(v);
        v.PlaceOnGround();
        Tune(v);
        return v;
    }

    void Tune(Vehicle v)
    {
        v.Mods.InstallModKit();
        v.Mods.WheelType = (VehicleWheelType)Pick(new[] { 0, 5, 7 });   // sport, tuner, high end - before the wheel index
        foreach (VehicleModType t in Enum.GetValues(typeof(VehicleModType)))
        {
            int n = v.Mods[t].Count;
            if (n <= 0) continue;
            v.Mods[t].Index = t == VehicleModType.Suspension ? n - 1 : rnd.Next(-1, n);   // always lowered
        }
        v.Mods[VehicleToggleModType.Turbo].IsInstalled = true;
        v.Mods[VehicleToggleModType.XenonHeadlights].IsInstalled = rnd.Next(3) > 0;
        Function.Call(Hash.SET_VEHICLE_COLOURS, v, Pick(Paint), Pick(Paint));
        Function.Call(Hash.SET_VEHICLE_EXTRA_COLOURS, v, Pick(Paint), Pick(Paint));
        Function.Call(Hash.SET_VEHICLE_WINDOW_TINT, v, rnd.Next(1, 4));
        if (rnd.Next(2) == 0)
        {
            foreach (VehicleNeonLight n in Enum.GetValues(typeof(VehicleNeonLight))) v.Mods.SetNeonLightsOn(n, true);
            v.Mods.NeonLightsColor = Pick(new[] { System.Drawing.Color.Purple, System.Drawing.Color.Cyan, System.Drawing.Color.Red, System.Drawing.Color.Lime, System.Drawing.Color.White, System.Drawing.Color.Magenta });
        }
        v.AreLightsOn = true;
        Function.Call((Hash)0x2BE4BC731D039D5A, v, true);   // ENABLE_VEHICLE_EXHAUST_POPS
    }

    Ped MakePed(Vector3 at, Vector3 centre)
    {
        Model m = new Model(Pick(PedModels));
        if (!m.IsInCdImage || !m.Request(2000)) return null;
        Ped p = World.CreatePed(m, at, rnd.Next(360));
        m.MarkAsNoLongerNeeded();
        if (p == null) return null;
        owned.Add(p);
        if (rnd.Next(10) < 3) Function.Call(Hash.TASK_WANDER_IN_AREA, p, centre.X, centre.Y, centre.Z, 22f, 2f, 6f);   // walks between the cars
        else Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p, Pick(Idle), 0, true);
        return p;
    }

    // ---------- life ----------
    // rev pattern: vroom, vroom, vrooooom on the limiter
    static bool RevOn(int u) => u < 250 || (u >= 500 && u < 750) || (u >= 1000 && u < 2400);

    void Life(Ped me)
    {
        int now = Game.GameTime;
        foreach (var r in revvers)
        {
            if (!r.Car.Exists() || !r.Driver.Exists() || r.Driver.IsDead || !r.Driver.IsInVehicle(r.Car)) continue;
            if (r.Until == 0 && now >= r.Next)
            {
                r.Start = now; r.Burnout = rnd.Next(5) == 0; r.Until = now + (r.Burnout ? 3500 : 2600);
                if (r.Burnout)
                {
                    Function.Call(Hash.SET_VEHICLE_BURNOUT, r.Car, true);
                    Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, r.Driver, r.Car, 23, 3500);   // full throttle while the burnout holds the car
                }
                Watch(r.Car);
            }
            if (r.Until == 0) continue;
            if (!r.Burnout && RevOn(now - r.Start)) r.Car.CurrentRPM = 1f;
            if (now >= r.Until)
            {
                if (r.Burnout) { Function.Call(Hash.SET_VEHICLE_BURNOUT, r.Car, false); r.Driver.Task.ClearAll(); }
                r.Until = 0; r.Next = now + rnd.Next(9000, 25000);
            }
        }
        for (int i = later.Count - 1; i >= 0; i--)
            if (now >= later[i].at)
            {
                if (later[i].ped.Exists() && !later[i].ped.IsInVehicle()) Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, later[i].ped, later[i].scenario, 0, true);
                later.RemoveAt(i);
            }

        if (incoming != null) Arriving(now);
        else if (now >= nextLife)
        {
            nextLife = now + rnd.Next(60000, 120000);
            var go = revvers.Where(r => r.Until == 0 && r.Car.Exists() && r.Driver.Exists() && r.Driver.IsInVehicle(r.Car)).ToList();
            if (go.Count > 0 && rnd.Next(2) == 0) Leave(Pick(go));
            else if (free.Count > 0) Arrive(me);
        }
    }

    // the 2 closest people on foot turn to the car, then film it
    void Watch(Vehicle car)
    {
        foreach (var p in owned.OfType<Ped>().Where(p => p.Exists() && !p.IsInVehicle() && !p.IsDead).OrderBy(p => p.Position.DistanceTo(car.Position)).Take(2))
        {
            Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, p, car, 1500);
            later.Add((p, Game.GameTime + 1700, rnd.Next(3) == 0 ? "WORLD_HUMAN_CHEERING" : "WORLD_HUMAN_MOBILE_FILM_SHOCKING"));
        }
    }

    void Leave(Revver r)
    {
        revvers.Remove(r);
        free.Add((r.Slot, r.Car.Heading));
        Watch(r.Car);
        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, r.Driver, r.Car, 25f, 786603);
        owned.Remove(r.Car); owned.Remove(r.Driver);
        r.Car.MarkAsNoLongerNeeded(); r.Driver.MarkAsNoLongerNeeded();
    }

    void Arrive(Ped me)
    {
        Vector3 c = Parks[park].pos;
        Vector3 from = World.GetNextPositionOnStreet(c.Around(170f));
        if (from == Vector3.Zero || from.DistanceTo(me.Position) < 120f || Function.Call<bool>(Hash.IS_SPHERE_VISIBLE, from.X, from.Y, from.Z, 4f)) return;
        int i = rnd.Next(free.Count);
        var (slot, h) = free[i];
        Vehicle v = MakeCar(from, 0f);
        if (v == null) return;
        Ped dr = v.CreatePedOnSeat(VehicleSeat.Driver, Pick(PedModels));
        if (dr == null) { v.Delete(); owned.Remove(v); return; }
        owned.Add(dr);
        free.RemoveAt(i);
        incoming = v; incomingDriver = dr; incomingSlot = slot; incomingHeading = h; incomingUntil = Game.GameTime + 90000;
        Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, dr, v, slot.X, slot.Y, slot.Z, 10f, 1, v.Model.Hash, 786603, 4f, true);
    }

    void Arriving(int now)
    {
        bool lost = !incoming.Exists() || !incomingDriver.Exists() || incomingDriver.IsDead;
        if (!lost && incoming.Position.DistanceTo(incomingSlot) < 7f && incoming.Speed < 1f)
        {
            if (rnd.Next(2) == 0) revvers.Add(new Revver { Car = incoming, Driver = incomingDriver, Slot = incomingSlot, Next = now + rnd.Next(4000, 12000) });
            else
            {
                Function.Call(Hash.TASK_LEAVE_VEHICLE, incomingDriver, incoming, 0);
                later.Add((incomingDriver, now + 4000, Pick(Idle)));
            }
            incoming = null;
            return;
        }
        if (lost || now > incomingUntil)   // stuck or killed: give it back to the game
        {
            if (incoming.Exists()) { owned.Remove(incoming); incoming.MarkAsNoLongerNeeded(); }
            if (incomingDriver.Exists()) { owned.Remove(incomingDriver); incomingDriver.MarkAsNoLongerNeeded(); }
            free.Add((incomingSlot, incomingHeading));
            incoming = null;
        }
    }

    void Release()
    {
        foreach (var x in owned) if (x != null && x.Exists()) x.MarkAsNoLongerNeeded();
        owned.Clear(); revvers.Clear(); free.Clear(); later.Clear();
        incoming = null; incomingDriver = null;
        live = false;
        if (!IsNight && blip != null && blip.Exists()) { blip.Delete(); blip = null; }
    }
}
