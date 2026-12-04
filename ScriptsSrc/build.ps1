# Compile chaque script SHVDN (.cs de ce dossier) en .dll du meme nom, puis le copie dans GTA V\scripts.
# Pourquoi : quand SHVDN compile des .cs au demarrage, il charge son compilateur en meme temps que la console F7
# -> parfois 2 copies -> crash MissingMethodException (01-04/12/2026). Avec des .dll, plus de compilation au demarrage.
# Usage : .\build.ps1            (tous les scripts)
#         .\build.ps1 Atelier    (un seul)
param([string]$Only = "", [string]$GameDir = "D:\SteamLibrary\steamapps\common\Grand Theft Auto V")
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $PSScriptRoot '..\Tools\dotnet\dotnet.exe'
$files = Get-ChildItem $PSScriptRoot -Filter *.cs | Where-Object { -not $Only -or $_.BaseName -eq $Only }
if (-not $files) { throw "Aucun script trouve ($Only)." }
foreach ($f in $files) {
    $out = Join-Path $PSScriptRoot "out\$($f.BaseName)"
    & $dotnet build (Join-Path $PSScriptRoot 'Script.csproj') -c Release --nologo -v q --no-incremental `
        "-p:Src=$($f.FullName)" "-p:AssemblyName=$($f.BaseName)" "-p:GameDir=$GameDir" -o $out
    if ($LASTEXITCODE -ne 0) { throw "Echec de compilation : $($f.Name)" }
    Copy-Item (Join-Path $out "$($f.BaseName).dll") (Join-Path $GameDir 'scripts') -Force
    Write-Host "OK $($f.BaseName).dll"
}
