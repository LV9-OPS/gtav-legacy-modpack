# Installe le modpack dans GTA V Version originale (Legacy) 1.0.3889. Lance par INSTALLER.bat (double-clic).
# - trouve le jeu tout seul (Steam, Rockstar Games Launcher, Epic), sinon demande le dossier
# - ne supprime rien : les anciens dossiers "mods" et "scripts" sont renommes avec la date, les fichiers remplaces sont sauvegardes
# - copie le contenu de JEU\ dans le dossier du jeu et verifie chaque fichier (deja installe et complet -> copie sautee)
# - pose la partie exportee (PARTIE\ : sauvegardes de l'histoire + reglages du profil) et les reglages graphiques adaptes a ce PC
# - ecrit tout ce qu'il fait dans DIAGNOSTIC_<nom du PC>\ sur ce disque (pour depanner depuis l'autre PC)
# Texte en ASCII expres : Windows PowerShell 5.1 lit les .ps1 sans BOM en ANSI (accents casses).
param([string]$GameDir = "")

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'commun.ps1')
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$diag = Join-Path $PSScriptRoot "DIAGNOSTIC_$env:COMPUTERNAME"
New-Item -ItemType Directory -Force $diag | Out-Null
try { Start-Transcript -Path (Join-Path $diag "installation_$stamp.txt") | Out-Null } catch {}

$src = Join-Path $PSScriptRoot 'JEU'
if (-not (Test-Path $src)) { throw "Dossier JEU introuvable a cote de ce script : $src" }

# chaque fichier de JEU doit etre dans le dossier du jeu avec la meme taille (une copie incomplete fait planter le jeu)
function Get-BadFiles {
    foreach ($f in Get-ChildItem $src -Recurse -File) {
        $rel = $f.FullName.Substring($src.Length).TrimStart('\')
        $d = Join-Path $GameDir $rel
        if (-not (Test-Path -LiteralPath $d) -or (Get-Item -LiteralPath $d).Length -ne $f.Length) { $rel }
    }
}

# ---------- 1. trouver GTA V Legacy ----------
if (-not $GameDir) {
    $found = @(Find-Games)
    if ($found.Count -eq 1) { $GameDir = $found[0]; Write-Host "GTA V Version originale trouve : $GameDir" }
    else { foreach ($f in $found) { if (Ask "GTA V Version originale trouve : $f`nInstaller ici ?") { $GameDir = $f; break } } }
    if (-not $GameDir) { $GameDir = Read-Host "Chemin du dossier de GTA V Version originale (celui qui contient GTA5.exe)" }
}
$GameDir = $GameDir.Trim().Trim('"')
$exe = Join-Path $GameDir 'GTA5.exe'
if (-not (Test-Path $exe)) { throw "GTA5.exe introuvable dans $GameDir" }
if (Test-Path (Join-Path $GameDir 'GTA5_Enhanced.exe')) { throw "C'est la Version amelioree (Enhanced). Ce modpack est pour la Version originale (Legacy)." }
Set-Content (Join-Path $diag 'jeu.txt') $GameDir

$ver = (Get-Item $exe).VersionInfo.FileVersion
Write-Host "Version du jeu : $ver"
if ($ver -ne '1.0.3889.0') {
    Write-Warning "Ce modpack a ete fait pour la version 1.0.3889.0. Avec une autre version, le dossier mods (copie de update.rpf) peut faire planter le jeu."
    if (-not (Ask "Continuer quand meme ?")) { return }
}
if (Get-Process GTA5, PlayGTAV -ErrorAction SilentlyContinue) { throw "GTA V est lance : ferme-le puis relance l'installation." }

# ---------- 2. droits d'ecriture (Program Files) : relance en administrateur si besoin ----------
$probe = Join-Path $GameDir ".modpack_test_$PID"
try { [IO.File]::WriteAllText($probe, 'x'); Remove-Item $probe }
catch {
    Write-Host "Le dossier du jeu demande les droits administrateur : relance en administrateur..."
    try { Stop-Transcript | Out-Null } catch {}
    Start-Process powershell -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -NoExit -File `"$PSCommandPath`" -GameDir `"$GameDir`""
    return
}

$gpu = Get-Gpu; $vram = $gpu.Vram
$mode = Get-PrimaryMode
Write-Host ("Carte graphique : {0} ({1:N0} Go), ecran principal {2} x {3} {4} Hz" -f $gpu.Name, ($vram / 1GB), $mode.Width, $mode.Height, $mode.Hz)

# ---------- 3. copie de JEU (sautee si deja installe et complet) ----------
$bad = @(Get-BadFiles)
if ($bad.Count -eq 0) { Write-Host "Modpack deja installe et complet : copie sautee." }
else {
    $need = (Get-ChildItem $src -Recurse -File | Measure-Object Length -Sum).Sum
    $free = (Get-PSDrive ((Get-Item $GameDir).PSDrive.Name)).Free
    Write-Host ("A copier : {0:N1} Go, libre sur le disque du jeu : {1:N1} Go" -f ($need / 1GB), ($free / 1GB))
    if ($free -lt $need + 2GB) { throw ("Pas assez de place sur le disque du jeu (il faut environ {0:N0} Go)." -f (($need + 2GB) / 1GB)) }
    if (-not (Ask "Installer le modpack dans $GameDir ?")) { return }

    # sauvegarde de l'existant
    foreach ($d in 'mods', 'scripts') {
        $p = Join-Path $GameDir $d
        if (Test-Path $p) { Rename-Item $p "$d.avant_modpack_$stamp"; Write-Host "Ancien dossier $d renomme en $d.avant_modpack_$stamp (a supprimer plus tard si tout marche)" }
    }
    $bak = Join-Path $GameDir "avant_modpack_$stamp"
    foreach ($f in Get-ChildItem $src -File) {
        $dst = Join-Path $GameDir $f.Name
        if (Test-Path $dst) { New-Item -ItemType Directory -Force $bak | Out-Null; Copy-Item $dst $bak }
    }

    Write-Host ("Copie en cours ({0:N0} Go, plusieurs minutes)..." -f ($need / 1GB))
    robocopy $src $GameDir /E /R:2 /W:2 /NP /NFL /NDL /NJH | Out-Host
    if ($LASTEXITCODE -ge 8) { throw "robocopy a echoue (code $LASTEXITCODE)" }

    Write-Host "Verification de la copie..."
    $bad = @(Get-BadFiles)
    if ($bad.Count -gt 0) {
        $bad | Select-Object -First 20 | ForEach-Object { Write-Warning "Manquant ou incomplet : $_" }
        throw "$($bad.Count) fichier(s) mal copie(s). Verifie la place libre puis relance INSTALLER.bat."
    }
    Write-Host "Copie verifiee : tous les fichiers sont la."
}

# ASI d'une autre installation (ex. NVE.asi) : mis de cote, pas supprimes
$ours = @(Get-ChildItem $src -File -Filter *.asi | ForEach-Object Name)
$foreign = @(Get-ChildItem $GameDir -File -Filter *.asi | Where-Object { $ours -notcontains $_.Name })
if ($foreign.Count -gt 0) {
    $aside = Join-Path $GameDir "asi_mis_de_cote_$stamp"
    New-Item -ItemType Directory -Force $aside | Out-Null
    $foreign | Move-Item -Destination $aside
    Write-Warning ("ASI etrangers au modpack mis de cote dans {0} : {1}" -f $aside, (($foreign | ForEach-Object Name) -join ', '))
}
foreach ($n in 'dxgi.dll', 'd3d11.dll', 'd3d9.dll', 'version.dll', 'winmm.dll') {
    if (Test-Path (Join-Path $GameDir $n)) { Write-Warning "$n present dans le dossier du jeu (ReShade / ENB / autre chargeur ?) : s'il y a un crash, mets-le de cote." }
}

# Resource Adjuster est regle pour 16 Go de VRAM (additionalGPUMemory=4096) : moins de VRAM -> valeur de l'auteur (1900)
$ra = Join-Path $GameDir 'ResourceAdjuster.ini'
if (-not $vram) { Write-Warning "VRAM non detectee : verifie additionalGPUMemory dans ResourceAdjuster.ini (4096 = 16 Go, 1900 = 8 Go)." }
elseif ($vram -lt 15GB -and (Test-Path $ra) -and (Select-String -Path $ra -Pattern '^additionalGPUMemory=4096' -Quiet)) {
    Copy-Item $ra "$ra.avant_modpack_$stamp"
    (Get-Content $ra) -replace '^additionalGPUMemory=\d+', 'additionalGPUMemory=1900' | Set-Content $ra -Encoding ASCII
    Write-Host ("Carte graphique {0:N0} Go : Resource Adjuster regle a 1900 Mo (au lieu de 4096)." -f ($vram / 1GB))
}

# ---------- 4. la partie : sauvegardes de l'histoire + reglages du profil (anciens fichiers gardes dans avant_modpack_<date>) ----------
$part = Join-Path $PSScriptRoot 'PARTIE'
if (Test-Path (Join-Path $part 'Profiles\SGTA5*')) {
    $docs = Get-RockstarDocs
    $targets = @(Get-ProfileDirs)
    # pc_settings.bin va dans le meme dossier ("GTAV Enhanced" ou "GTA V") que celui d'ou il a ete exporte
    $root = ((Get-Content (Join-Path $part 'info.txt') -ErrorAction SilentlyContinue) -match '^Dossier=' | Select-Object -First 1) -replace '^Dossier=', ''
    if (-not $root) { $root = 'GTA V' }
    if ($targets.Count -eq 0) {
        $id = ((Get-Content (Join-Path $part 'info.txt') -ErrorAction SilentlyContinue) -match '^Profil=' | Select-Object -First 1) -replace '^Profil=', ''
        if (-not $id) { $id = '00000000' }
        $targets = 'GTAV Enhanced', 'GTA V' | ForEach-Object { New-Item -ItemType Directory -Force (Join-Path $docs "$_\Profiles\$id") }
        Write-Warning "Aucun profil GTA V sur ce PC (jeu jamais lance avec ce compte). Si le jeu lance le prologue : lance-le une fois jusqu'au menu, quitte, puis relance INSTALLER.bat (la copie du modpack sera sautee)."
    }
    foreach ($t in $targets) {
        $old = @(Get-ChildItem $t.FullName -File | Where-Object { $_.Name -like 'SGTA5*' -or $_.Name -eq 'pc_settings.bin' })
        if ($old.Count -gt 0) { $b = Join-Path $t.FullName "avant_modpack_$stamp"; New-Item -ItemType Directory -Force $b | Out-Null; $old | Copy-Item -Destination $b }
        Copy-Item (Join-Path $part 'Profiles\SGTA5*') $t.FullName -Force
        if ($t.Parent.Parent.Name -eq $root -and (Test-Path (Join-Path $part 'Profiles\pc_settings.bin'))) { Copy-Item (Join-Path $part 'Profiles\pc_settings.bin') $t.FullName -Force }
        Write-Host "Partie copiee dans $($t.FullName)$(if ($old.Count) { " (anciens fichiers : avant_modpack_$stamp)" })"
    }
    Get-Content (Join-Path $part 'info.txt') -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "   $_" }
} else { Write-Warning "Pas de dossier PARTIE : aucune sauvegarde a poser (lance EXPORTER_MA_PARTIE.bat sur le PC d'origine)." }

# ---------- 5. reglages graphiques : ceux du modpack, adaptes a l'ecran et a la carte de ce PC ----------
$opt = Join-Path $PSScriptRoot 'OPTIONNEL\settings.xml'
$doc = Join-Path (Get-RockstarDocs) 'GTA V'
if ((Test-Path $opt) -and $vram -ge 12GB -and $mode) {
    New-Item -ItemType Directory -Force $doc | Out-Null
    $cur = Join-Path $doc 'settings.xml'
    if (Test-Path $cur) { Copy-Item $cur (Join-Path $doc "settings.avant_modpack_$stamp.xml") }
    $x = [IO.File]::ReadAllText($opt)
    $x = $x -replace '<ScreenWidth value="\d+"', "<ScreenWidth value=`"$($mode.Width)`""
    $x = $x -replace '<ScreenHeight value="\d+"', "<ScreenHeight value=`"$($mode.Height)`""
    $x = $x -replace '<RefreshRate value="\d+"', "<RefreshRate value=`"$($mode.Hz)`""
    $x = $x -replace '<VideoCardDescription>[^<]*<', "<VideoCardDescription>$($gpu.Name)<"
    [IO.File]::WriteAllText($cur, $x, (New-Object Text.UTF8Encoding($false)))
    Write-Host "Reglages graphiques du modpack installes pour $($mode.Width) x $($mode.Height) $($mode.Hz) Hz (ancien fichier : settings.avant_modpack_$stamp.xml)."
} else { Write-Host "Reglages graphiques du jeu gardes (ceux du modpack demandent une carte de 12 Go ou plus)." }

# ---------- 6. prerequis (ScriptHookV / ScriptHookVDotNet ne demarrent pas sans eux) ----------
$vc = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64' -ErrorAction SilentlyContinue
if (-not $vc -or $vc.Installed -ne 1) { Write-Warning "Visual C++ 2015-2022 x64 manquant : https://aka.ms/vs/17/release/vc_redist.x64.exe" }
else { Write-Host "Visual C++ 2015-2022 x64 : OK ($($vc.Version))" }
$net = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue).Release
if ($net -lt 528040) { Write-Warning ".NET Framework 4.8 manquant : https://dotnet.microsoft.com/download/dotnet-framework/net48" }
else { Write-Host ".NET Framework 4.8 : OK" }

Write-Host ""
Write-Host "TERMINE."
Write-Host " - Hors ligne uniquement : ne lance jamais GTA Online avec ces fichiers."
Write-Host " - Au menu du jeu : Mode Histoire. La partie se charge toute seule (premier chargement : 1 a 2 minutes)."
Write-Host " - Apres le premier lancement : VERIFIER_APRES_LANCEMENT.bat (lit les logs et les copie sur ce disque)."
if ($GameDir -like '*\steamapps\common\*') {
    Write-Host " - Steam : args.txt passe deja -nobattleye au jeu."
    if (Ask "Lancer GTA V maintenant ?") { Start-Process 'steam://rungameid/271590' }
} else { Write-Warning "Jeu hors Steam : ajoute -nobattleye dans les arguments de lancement du Rockstar Games Launcher / d'Epic." }
try { Stop-Transcript | Out-Null } catch {}
