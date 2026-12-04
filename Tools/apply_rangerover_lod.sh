#!/bin/bash
# 02/12/2026: rangerover2 / rangenew (flowa_suvpack) lodDistances -> 350 x4 / 500 x2, like the Golf / Cherokee fix of 01/12.
# Waits for GTA to close, writes the prepared vehicles.meta into the pack, reads it back, then syncs the modpack copy.
# Backup: Backups\2026-12-02_before_rangerover_lod
X="/f/IA/GTA V MODDING/Tools/src/GtaTex/bin/Release/net8.0-windows/GtaTex.exe"
G="D:/SteamLibrary/steamapps/common/Grand Theft Auto V"
SRC="$1"
B='\'
P="update${B}x64${B}dlcpacks${B}flowa_suvpack${B}dlc.rpf${B}common${B}data${B}levels${B}gta5${B}vehicles.meta"
while tasklist | grep -qi "GTA5.exe\|PlayGTAV.exe"; do sleep 10; done
sleep 5
"$X" put "$G" "$P" "$SRC" </dev/null || { echo "PUT FAILED"; exit 1; }
"$X" get "$G" "$P" "${SRC}.readback" </dev/null >/dev/null || { echo "READBACK FAILED"; exit 1; }
cmp "$SRC" "${SRC}.readback" || { echo "MISMATCH"; exit 1; }
M="/f/IA/GTA V MODDING/Modpack_GTAV_Legacy_3889/JEU/mods/update/x64/dlcpacks/flowa_suvpack/dlc.rpf"
if cmp -s "$M" "/f/IA/GTA V MODDING/Backups/2026-12-02_before_rangerover_lod/flowa_suvpack_dlc.rpf"; then
  cp "$G/mods/update/x64/dlcpacks/flowa_suvpack/dlc.rpf" "$M" && echo "modpack synced"
else
  echo "modpack copy differs from the pre-fix pack: not synced"
fi
echo "LOD fix applied and verified"
