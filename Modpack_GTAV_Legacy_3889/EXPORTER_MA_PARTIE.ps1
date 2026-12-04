# A lancer sur le PC ou tu joues (EXPORTER_MA_PARTIE.bat) : copie ta partie dans ce modpack, pour la retrouver telle quelle sur un autre PC.
#  - sauvegardes de l'histoire (SGTA5*, le jeu charge la plus recente) + reglages du profil (pc_settings.bin) -> PARTIE\
#  - progression et reglages des scripts (scripts\*.ini / *.txt / *.dll, VStancer\*.ini) -> JEU\
#  - reglages graphiques (Documents\Rockstar Games\GTA V\settings.xml) -> OPTIONNEL\settings.xml
# Avant : dans le jeu, telephone > Sauvegarde rapide a l'endroit voulu, puis quitte le jeu.
# Ne supprime rien : l'export precedent est renomme PARTIE.ancienne_<date>.
# Texte en ASCII expres : Windows PowerShell 5.1 lit les .ps1 sans BOM en ANSI (accents casses).
param([string]$GameDir = "")

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'commun.ps1')
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'

if (-not $GameDir) { $GameDir = @(Find-Games) | Select-Object -First 1 }
if (-not $GameDir) { $GameDir = (Read-Host "Chemin du dossier de GTA V (celui qui contient GTA5.exe)").Trim().Trim('"') }
if (-not (Test-Path (Join-Path $GameDir 'GTA5.exe'))) { throw "GTA5.exe introuvable dans $GameDir" }
Write-Host "Jeu : $GameDir"
if (Get-Process GTA5 -ErrorAction SilentlyContinue) {
    Write-Warning "GTA V est lance : fais une sauvegarde rapide (telephone) puis quitte le jeu avant d'exporter, sinon la progression des scripts peut etre incomplete."
    if (-not (Ask "Exporter quand meme ?")) { return }
}

# ---------- sauvegardes : le profil qui a la sauvegarde la plus recente ----------
$saves = @(Get-ProfileDirs | ForEach-Object { Get-ChildItem $_.FullName -File -Filter 'SGTA5*' })
if ($saves.Count -eq 0) { throw "Aucune sauvegarde SGTA5* dans Documents\Rockstar Games\...\Profiles." }
$prof = ($saves | Sort-Object LastWriteTime -Descending | Select-Object -First 1).Directory
$out = Join-Path $PSScriptRoot 'PARTIE'
if (Test-Path $out) { Rename-Item $out "PARTIE.ancienne_$stamp" }
New-Item -ItemType Directory -Force (Join-Path $out 'Profiles') | Out-Null
Copy-Item (Join-Path $prof.FullName 'SGTA5*') (Join-Path $out 'Profiles')
# reglages du profil : celui a cote des sauvegardes, sinon celui de "GTA V\Profiles"
$ps = @(Get-ChildItem (Join-Path $prof.FullName 'pc_settings.bin'), (Join-Path (Get-RockstarDocs) "GTA V\Profiles\$($prof.Name)\pc_settings.bin") -ErrorAction SilentlyContinue)[0]
if ($ps) { Copy-Item $ps.FullName (Join-Path $out 'Profiles') }
$info = @("Profil=$($prof.Name)", "Dossier=$($prof.Parent.Parent.Name)", "Exporte le $(Get-Date -Format 'dd/MM/yyyy HH:mm') depuis $($prof.FullName)")
$info += Get-ChildItem (Join-Path $out 'Profiles') -Filter 'SGTA5*' | Where-Object { $_.Extension -ne '.bak' } | Sort-Object LastWriteTime -Descending |
    ForEach-Object { "{0}  {1:dd/MM/yyyy HH:mm}" -f $_.Name, $_.LastWriteTime }
Set-Content (Join-Path $out 'info.txt') $info
$info | ForEach-Object { Write-Host "   $_" }

# ---------- progression des scripts -> JEU (les logs, sondes et scripts de debug restent ici) ----------
$skip = 'PosLog.dll', 'VehLog.dll', 'poslog.txt', 'vehlog.txt', 'blipprobe.txt', 'celltest.txt', 'inputprobe.txt', 'sirenprobe.txt', 'NFSCareer_catalog.txt', '*_supprime_*', '*.tmp', '*.log'
robocopy (Join-Path $GameDir 'scripts') (Join-Path $PSScriptRoot 'JEU\scripts') *.ini *.txt *.dll /E /R:1 /W:1 /NP /NDL /NJH /NJS /XF $skip | Out-Host
if ($LASTEXITCODE -ge 8) { throw "robocopy scripts a echoue (code $LASTEXITCODE)" }
robocopy (Join-Path $GameDir 'VStancer') (Join-Path $PSScriptRoot 'JEU\VStancer') *.ini /E /R:1 /W:1 /NP /NDL /NJH /NJS /XD Configs_supprimes | Out-Host
if ($LASTEXITCODE -ge 8) { throw "robocopy VStancer a echoue (code $LASTEXITCODE)" }

# ---------- reglages graphiques ----------
$set = Join-Path (Get-RockstarDocs) 'GTA V\settings.xml'
if (Test-Path $set) { Copy-Item $set (Join-Path $PSScriptRoot 'OPTIONNEL\settings.xml') -Force; Write-Host "Reglages graphiques copies." }

Write-Host ""
Write-Host "EXPORT TERMINE : sur l'autre PC, lance INSTALLER.bat."
