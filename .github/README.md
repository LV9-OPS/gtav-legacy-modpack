# GTA V Legacy 1.0.3889 - modpack "Ultimate Realism" (code et outils)

Ce depot ne contient que le code ecrit pour le modpack. Les mods eux-memes (dossier `mods`, fichiers du jeu modifies, mods d'auteurs tiers, ScriptHookV, OpenIV.asi...) ne sont pas ici : ils appartiennent a Rockstar et a leurs auteurs.

| Dossier | Contenu |
|---|---|
| `ScriptsSrc/` | scripts ScriptHookVDotNet 3 (`Atelier`, `RealisticPolice`, `NewHero`, `CarMeet`, `NFSCareer`, `StreetRaceChallenge`...). `build.ps1 [Nom]` compile chaque `.cs` en `.dll` du meme nom et la copie dans `GTA V\scripts` (pas de `.cs` dans le jeu : leur compilation au demarrage fait planter SHVDN 3.7 au hasard). |
| `Modpack_GTAV_Legacy_3889/` | `INSTALLER`, `EXPORTER_MA_PARTIE`, `VERIFIER_APRES_LANCEMENT` (`.bat` + `.ps1`), `README.md` (mods, touches, installation), `PROMPT_CLAUDE_PC2.md`. |
| `Tools/src/GtaTex/` | outil en ligne de commande pour lire / ecrire dans les RPF (textures, ymaps). Depend de CodeWalker (`Tools/src/CodeWalker`, a cloner a part). |
| `Tools/src/ImmersiveHUD/` | source du script HUD. |
| `Tools/*.ps1`, `*.sh` | scripts de reglage et de reconstruction utilises pendant le moddage. |

Hors ligne uniquement : ne jamais lancer GTA Online avec ces fichiers.
