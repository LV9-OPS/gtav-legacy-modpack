# Fonctions communes a INSTALLER.ps1, EXPORTER_MA_PARTIE.ps1 et VERIFIER_APRES_LANCEMENT.ps1 (charge avec ". commun.ps1").
# Texte en ASCII expres : Windows PowerShell 5.1 lit les .ps1 sans BOM en ANSI (accents casses).

function Ask($q) { (Read-Host "$q (o/n)").Trim().ToLower() -eq 'o' }

# dossiers de GTA V Version originale (Legacy) trouves sur ce PC : registre Rockstar, bibliotheques Steam, chemins Epic / Rockstar
function Find-Games {
    $c = New-Object System.Collections.Generic.List[string]
    foreach ($k in 'HKLM:\SOFTWARE\WOW6432Node\Rockstar Games\Grand Theft Auto V', 'HKLM:\SOFTWARE\Rockstar Games\Grand Theft Auto V') {
        try { $p = (Get-ItemProperty $k -ErrorAction Stop).InstallFolder; if ($p) { $c.Add($p) } } catch {}
    }
    try {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath
        $libs = @($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
        foreach ($l in $libs) { $c.Add((Join-Path $l 'steamapps\common\Grand Theft Auto V')) }
    } catch {}
    $c.Add('C:\Program Files\Epic Games\GTAV')
    $c.Add('C:\Program Files\Rockstar Games\Grand Theft Auto V')
    $c | Where-Object { (Test-Path (Join-Path $_ 'GTA5.exe')) -and -not (Test-Path (Join-Path $_ 'GTA5_Enhanced.exe')) } |
        ForEach-Object { (Resolve-Path $_).Path } | Select-Object -Unique
}

# dossier "Documents\Rockstar Games" (suit une redirection OneDrive)
function Get-RockstarDocs { Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Rockstar Games' }

# dossiers de profil (Profiles\<id>) des deux emplacements : le jeu Legacy 3889 ecrit ses sauvegardes dans "GTAV Enhanced\Profiles"
function Get-ProfileDirs {
    $d = Get-RockstarDocs
    Get-ChildItem (Join-Path $d 'GTAV Enhanced\Profiles'), (Join-Path $d 'GTA V\Profiles') -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^[0-9A-Fa-f]{8}$' }
}

# carte graphique qui a le plus de VRAM (pas l'iGPU) : Name, Vram en octets (0 si inconnue)
function Get-Gpu {
    $g = Get-ItemProperty 'HKLM:\SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0*' -ErrorAction SilentlyContinue |
         Where-Object { $_.'HardwareInformation.qwMemorySize' } | Sort-Object { [int64]$_.'HardwareInformation.qwMemorySize' } -Descending | Select-Object -First 1
    if ($g) { [pscustomobject]@{ Name = $g.DriverDesc; Vram = [int64]$g.'HardwareInformation.qwMemorySize' } }
    else { [pscustomobject]@{ Name = ''; Vram = [int64]0 } }
}

# mode reel de l'ecran principal (pixels physiques, pas de mise a l'echelle Windows) : Width, Height, Hz
function Get-PrimaryMode {
    if (-not ('ModpackDisp' -as [type])) {
        Add-Type @'
using System.Runtime.InteropServices;
public static class ModpackDisp {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct DEVMODE {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Ansi)] public static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
}
'@
    }
    Add-Type -AssemblyName System.Windows.Forms
    $dm = New-Object ModpackDisp+DEVMODE
    $dm.dmSize = [Runtime.InteropServices.Marshal]::SizeOf($dm)
    if ([ModpackDisp]::EnumDisplaySettings([System.Windows.Forms.Screen]::PrimaryScreen.DeviceName, -1, [ref]$dm)) { [pscustomobject]@{ Width = $dm.dmPelsWidth; Height = $dm.dmPelsHeight; Hz = $dm.dmDisplayFrequency } }
}
