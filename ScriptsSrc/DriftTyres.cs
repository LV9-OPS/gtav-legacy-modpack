// DriftTyres (01/12/2026) - Online's drift tyres (LS Tuners) in story mode (ScriptHookVDotNet 3).
//  Insert (keyboard) or LB + D-pad down (controller) switches drift mode ON / OFF (saved in scripts\DriftTyres.ini).
//  While ON, every rear-wheel-drive car you drive gets drift tyres - game cars and add-on cars alike
//  (rear-wheel drive = handling fDriveBiasFront 0, read from the car's own handling). AWD / FWD cars are left alone.
//  OFF puts normal tyres back on the car you are in.
// Delete this file to remove it.
using System;
using System.Windows.Forms;
using GTA;
using GTA.Native;

public class DriftTyres : Script
{
    bool on;
    int lastCar, next;

    public DriftTyres()
    {
        on = Settings.GetValue("General", "DriftMode", false);
        Tick += OnTick;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Insert) Toggle(); };
    }

    static bool RearWheelDrive(Vehicle v) => v.Model.IsCar && v.HandlingData.DriveBiasFront < 0.05f;

    void Toggle()
    {
        on = !on;
        Settings.SetValue("General", "DriftMode", on);
        Settings.Save();
        Ped me = Game.Player.Character;
        Vehicle v = me.IsInVehicle() ? me.CurrentVehicle : null;
        if (v != null && v.Model.IsCar) Function.Call(Hash.SET_DRIFT_TYRES, v, on && RearWheelDrive(v));
        string car = v == null ? "" : RearWheelDrive(v) ? " (propulsion : pneus montés)" : " (ce véhicule n'est pas une propulsion)";
        GTA.UI.Screen.ShowSubtitle(on ? "~g~DRIFT MOD ON" : "~r~DRIFT MOD OFF", 2500);
        GTA.UI.Notification.Show($"~p~Drift mod~s~ {(on ? "~g~ON" : "~r~OFF")}~s~{(on ? car : "")}");
        lastCar = 0;
    }

    void OnTick(object sender, EventArgs e)
    {
        // controller: LB + D-pad down
        if (Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, 205) && Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, 173)) Toggle();
        if (!on || Game.GameTime < next) return;
        next = Game.GameTime + 500;
        Ped me = Game.Player.Character;
        if (!me.IsInVehicle()) { lastCar = 0; return; }
        Vehicle v = me.CurrentVehicle;
        if (v.Handle == lastCar || v.Driver != me) return;
        lastCar = v.Handle;
        if (!RearWheelDrive(v)) return;
        if (!Function.Call<bool>(Hash.GET_DRIFT_TYRES_SET, v)) Function.Call(Hash.SET_DRIFT_TYRES, v, true);
    }
}
