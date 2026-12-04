// Diagnostic only (30/11): writes the player's position once per second to scripts\poslog.txt.
// Read-only for the game. Delete this file to remove it.
using System;
using System.IO;
using GTA;

public class PosLog : Script
{
    int last;
    public PosLog() { Tick += OnTick; }
    void OnTick(object sender, EventArgs e)
    {
        if (Game.GameTime - last < 1000) return;
        last = Game.GameTime;
        var p = Game.Player.Character.Position;
        var c = GameplayCamera.Position;
        File.WriteAllText(Path.Combine(BaseDirectory, "poslog.txt"),
            $"{p.X:0.0} {p.Y:0.0} {p.Z:0.0} | cam {c.X:0.0} {c.Y:0.0} {c.Z:0.0} | {DateTime.Now:HH:mm:ss}");
    }
}
