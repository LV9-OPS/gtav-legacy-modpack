// Diagnostic only (01/12): logs every vehicle that appears within 250 m (model, hash, distance) to
// scripts\vehlog.txt, flushed at once, so the last lines before a crash show what was spawning.
// Delete this file to remove it.
using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Native;

public class VehLog : Script
{
    readonly HashSet<int> seen = new HashSet<int>();
    StreamWriter w;
    int next;

    public VehLog()
    {
        string f = Path.Combine(BaseDirectory, "vehlog.txt");
        if (File.Exists(f) && new FileInfo(f).Length > 2_000_000) File.Delete(f);
        w = new StreamWriter(f, true) { AutoFlush = true };
        w.WriteLine($"==== start {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Tick += OnTick;
        Aborted += (s, e) => w?.Dispose();
    }

    void OnTick(object sender, EventArgs e)
    {
        if (Game.GameTime < next) return;
        next = Game.GameTime + 500;
        var me = Game.Player.Character.Position;
        var now = new HashSet<int>();
        foreach (Vehicle v in World.GetNearbyVehicles(Game.Player.Character, 250f))
        {
            if (!v.Exists()) continue;
            now.Add(v.Handle);
            if (seen.Contains(v.Handle)) continue;
            string disp = Function.Call<string>(Hash.GET_DISPLAY_NAME_FROM_VEHICLE_MODEL, v.Model.Hash);
            int kit = Function.Call<int>(Hash.GET_VEHICLE_MOD_KIT, v);
            w.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {disp,-12} 0x{(uint)v.Model.Hash:X8} kit={kit} d={v.Position.DistanceTo(me):0} at {v.Position.X:0} {v.Position.Y:0}");
        }
        seen.Clear(); seen.UnionWith(now);
    }
}
