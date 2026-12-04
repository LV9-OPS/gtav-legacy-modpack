# A lancer apres un lancement du jeu (VERIFIER_APRES_LANCEMENT.bat) : lit les logs, dit ce qui ne va pas,
# et copie les logs dans DIAGNOSTIC_<nom du PC>\logs_<date> sur ce disque (pour depanner depuis l'autre PC). Lecture seule sur le jeu.
# Texte en ASCII expres : Windows PowerShell 5.1 lit les .ps1 sans BOM en ANSI (accents casses).
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'commun.ps1')
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$diag = Join-Path $PSScriptRoot "DIAGNOSTIC_$env:COMPUTERNAME"
$logs = Join-Path $diag "logs_$stamp"
New-Item -ItemType Directory -Force $logs | Out-Null
try { Start-Transcript -Path (Join-Path $diag "verification_$stamp.txt") | Out-Null } catch {}

$GameDir = Get-Content (Join-Path $diag 'jeu.txt') -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $GameDir -or -not (Test-Path (Join-Path $GameDir 'GTA5.exe'))) { $GameDir = @(Find-Games) | Select-Object -First 1 }
if (-not $GameDir) { $GameDir = (Read-Host "Chemin du dossier de GTA V (celui qui contient GTA5.exe)").Trim().Trim('"') }
Write-Host "Jeu : $GameDir  (version $((Get-Item (Join-Path $GameDir 'GTA5.exe')).VersionInfo.FileVersion))"
$ok = 0; $ko = 0
function Res($good, $msg) { if ($good) { Write-Host "OK   $msg"; $script:ok++ } else { Write-Warning "PB   $msg"; $script:ko++ } }
function Log($n) { $p = Join-Path $GameDir $n; if (Test-Path $p) { Copy-Item $p $logs; return Get-Content $p } }

# 1. chargeur d'ASI : chaque ASI du modpack doit etre charge
$asi = Log 'asiloader.log'
Res ($asi) "asiloader.log present (sinon dinput8.dll n'est pas charge : VC++ x64 manquant ou fichier absent)"
foreach ($a in Get-ChildItem (Join-Path $PSScriptRoot 'JEU') -File -Filter *.asi) {
    Res (($asi -match [regex]::Escape("`"$($a.Name)`" =>")).Count -gt 0) "ASI charge : $($a.Name)"
}

# 2. ScriptHookV reconnait la version du jeu
$shv = Log 'ScriptHookV.log'
Res (($shv -match 'INIT: Success, game version is').Count -gt 0) "ScriptHookV : version du jeu reconnue"

# 3. OpenIV.asi lit bien le dossier mods (lignes 'mods/...' {M}) : c'est ce qui applique les mods
$oiv = Log 'OpenIV.log'
$m = ($oiv -match "'mods/.*\{M\}").Count
Res ($m -gt 0) "OpenIV.asi utilise le dossier mods ($m acces)"
Res (($oiv -match "'mods/update/update.rpf'").Count -gt 0) "mods\update\update.rpf lu (liste des dlcpacks du modpack)"

# 4. scripts SHVDN
$net = Log 'ScriptHookVDotNet.log'
$err = @($net -match '\[ERROR\]')
Res ($net) "ScriptHookVDotNet.log present"
Res ($err.Count -eq 0) "aucune erreur de script ($($err.Count))"
$err | Select-Object -First 10 | ForEach-Object { Write-Host "     $_" }
Res (@(Get-ChildItem (Join-Path $GameDir 'scripts') -Filter *.cs -ErrorAction SilentlyContinue).Count -eq 0) "aucun .cs dans scripts (ils font planter SHVDN au demarrage)"
foreach ($n in 'GTAV.ResourceAdjuster.log', 'HeapAdjuster.log', 'ImmersiveSantos.log') { $null = Log $n }

# 5. lancement : -nobattleye passe au jeu ?
$ll = Join-Path (Get-RockstarDocs) 'Launcher\launcher.log'
if (Test-Path $ll) {
    Copy-Item $ll $logs
    $cl = Select-String -Path $ll -Pattern '\[gamelaunch\].*Command Line:' | Select-Object -Last 1
    Res ($cl -and $cl.Line -match '-nobattleye') "dernier lancement avec -nobattleye"
}

# 6. crash : dernier dump du jeu
$cd = Join-Path $env:LOCALAPPDATA 'Rockstar Games\GTAV\CrashLogs'
$dmp = Get-ChildItem $cd -Filter *.dmp -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($dmp -and $dmp.LastWriteTime -gt (Get-Item (Join-Path $GameDir 'ScriptHookV.log') -ErrorAction SilentlyContinue).LastWriteTime) {
    Write-Warning "PB   crash au dernier lancement : $($dmp.Name) ($($dmp.LastWriteTime))"; $ko++
    Copy-Item $dmp.FullName $logs; Copy-Item (Join-Path $cd 'crashcontext.log') $logs -ErrorAction SilentlyContinue
} else { Res $true "pas de crash au dernier lancement" }

# 7. sauvegardes
$s = Get-ProfileDirs | ForEach-Object { Get-ChildItem $_.FullName -File -Filter 'SGTA5*' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
Res ($s) "sauvegarde presente$(if ($s) { " : $($s.FullName) ($($s.LastWriteTime))" })"

Write-Host ""
Write-Host "$ok OK, $ko probleme(s). Logs copies dans $logs"
try { Stop-Transcript | Out-Null } catch {}
