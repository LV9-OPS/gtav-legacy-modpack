# Prompt à coller dans Claude Code sur le PC 2

Ouvre Claude Code (onglet Code de l'app Claude) sur le PC 2. Choisis comme dossier de travail le dossier du modpack sur le disque externe, puis colle tout le texte entre les deux lignes ci-dessous.

---

Tu installes et dépannes un modpack GTA V **Version originale (Legacy) 1.0.3889.0** sur ce PC. Le modpack est sur un disque externe, dans ce dossier (la lettre du disque peut être différente ici) : `<LETTRE>:\IA\GTA V MODDING\Modpack_GTAV_Legacy_3889`. Il contient :
- `INSTALLER.bat` / `INSTALLER.ps1` (+ `commun.ps1`) : installateur automatique. Il trouve le jeu, vérifie la version, renomme l'ancien `mods` / `scripts`, sauvegarde les fichiers remplacés, copie `JEU\` et vérifie chaque fichier (copie sautée si tout est déjà là), met de côté les ASI étrangers, règle Resource Adjuster selon la VRAM, pose la partie de `PARTIE\` dans les profils, installe `OPTIONNEL\settings.xml` adapté à l'écran (si 12 Go de VRAM ou plus), vérifie VC++ et .NET, et écrit son journal dans `DIAGNOSTIC_<nom du PC>\`.
- `VERIFIER_APRES_LANCEMENT.bat` : après un lancement, contrôle les logs (ASI chargés, ScriptHookV, OpenIV qui lit `mods\`, erreurs de scripts, `-nobattleye`, crash, sauvegarde) et copie les logs dans `DIAGNOSTIC_<nom du PC>\logs_<date>\`. Lance-le en premier pour diagnostiquer.
- `PARTIE\` : ma partie (sauvegardes `SGTA5*` + `pc_settings.bin`, `info.txt` = profil et dates), exportée par `EXPORTER_MA_PARTIE.bat` sur mon PC.
- `JEU\` (58,2 Go, 512 fichiers) : à copier dans le dossier du jeu.
  - Racine : `dinput8.dll` (chargeur d'ASI), `xinput1_4.dll` (2ᵉ chargeur), `ScriptHookV.dll`, ScriptHookVDotNet 3.7 (`ScriptHookVDotNet*.dll`, `-Loader.asi`, `.ini`), `OpenIV.asi`, `HeapAdjuster.asi` (2000 Mo), `PackfileLimitAdjuster.asi`, `GTAV.ResourceAdjuster.asi` + `ResourceAdjuster.ini` (`additionalGPUMemory=4096`), `ImmersiveSantos.asi`, `InversePower.asi`, `TrainerV.asi`, `VStancer.asi` + `VStancer\`, `openCameraV.asi`, `shadows.asi`, `irrKlang.dll`, `hashes.ini`, `args.txt` (`-nobattleye -noBE`).
  - `mods\` : copies **modifiées** des archives de la version 1.0.3889 (`update\update.rpf`, `update\update2.rpf`, `common.rpf`, `x64a/e/g/i/j/k/l/o/p/v.rpf`) et 153 dlcpacks dans `mods\update\x64\dlcpacks`, listés dans le `dlclist.xml` de `mods\update\update.rpf`.
  - `scripts\` : scripts SHVDN en .dll, dont `000_InvariantCulture.dll` (indispensable avec Windows en français), `Atelier.dll`, `RealisticPolice.dll`, `CarMeet.dll`, `NewHero.dll`, etc. Les scripts du modpack sont précompilés exprès : il ne doit y avoir aucun `.cs` dans `scripts\` (la compilation des `.cs` au démarrage fait planter SHVDN 3.7 au hasard, `MissingMethodException`).
- `OPTIONNEL\settings.xml` : mes réglages graphiques (écran 3840×1600, Radeon RX 9070 XT 16 Go) ; l'installateur remplace la résolution, la fréquence et le nom de la carte par ceux de ce PC.
- `README.md` : liste des mods et des touches.

Symptômes sur ce PC : les scripts sont là, mais les mods semblent mal appliqués, et au lancement une cinématique démarre puis le jeu plante.

## Règles (obligatoires)
- Ne jamais toucher à GTA Online. Hors ligne seulement.
- Ne jamais supprimer ni écraser un fichier sans sauvegarde. Demande-moi avant toute action destructive ou irréversible : suppression, écrasement, fermeture du jeu.
- Ne pas supprimer de sauvegarde de partie. Le jeu Legacy 3889 les lit dans `Documents\Rockstar Games\GTAV Enhanced\Profiles\<id>\SGTA5*` (l'installateur les pose aussi dans `GTA V\Profiles\<id>\`, et garde les anciennes dans `avant_modpack_<date>`).
- Ne rien télécharger sans mon accord (nom du fichier, source, taille). Aucun lien inventé, aucune version piratée.
- Ne pas dire qu'un test a réussi sans l'avoir fait. Lis les logs avant toute conclusion.
- Ne **jamais** taper `Reload()` dans la console F7 de ScriptHookVDotNet : ça fait planter le jeu. Pour recharger les scripts, il faut redémarrer le jeu.
- Pour fermer ou tuer le jeu, demande-moi d'abord.
- Réponds en français.

## Étapes
0. **Lance `VERIFIER_APRES_LANCEMENT.bat`** (après un lancement du jeu) et lis son résultat et les fichiers de `DIAGNOSTIC_<nom du PC>\`.
1. **État du PC (lecture seule).**
   - Dossier du jeu : clé `InstallFolder` sous `HKLM\SOFTWARE\WOW6432Node\Rockstar Games\Grand Theft Auto V`, bibliothèques Steam `libraryfolders.vdf`, chemins Epic / Rockstar.
   - Version de `GTA5.exe` : elle doit être **1.0.3889.0**. Ce ne doit pas être la Version améliorée : pas de `GTA5_Enhanced.exe` dans le dossier.
   - Launcher utilisé : Steam, Rockstar Games Launcher ou Epic.
   - Carte graphique et VRAM, RAM, place libre.
   - Présence de Visual C++ 2015-2022 x64 et de .NET Framework 4.8.
   - Ce qui existe déjà dans le dossier du jeu : `mods\`, `scripts\`, les fichiers de racine listés plus haut, et d'éventuels restes d'une autre installation (`NVE.asi`, `dxgi.dll`, `d3d11.dll` / ReShade, `RAGEPluginHook`…).
2. **Comparer avec le modpack.** Tous les fichiers de `JEU\` doivent être présents dans le dossier du jeu, avec la même taille. Si besoin, vérifie le contenu (hash) des gros fichiers : `mods\update\update.rpf`, `mods\update\update2.rpf`, chaque `mods\x64*.rpf`, chaque `dlc.rpf` de `mods\update\x64\dlcpacks`. Liste tout ce qui manque ou diffère. Une copie incomplète (disque plein, robocopy interrompue) suffit à faire planter le jeu.
3. **Lire les logs** dans le dossier du jeu : `asiloader.log` (quels ASI ont été chargés), `ScriptHookV.log` (version du jeu reconnue ?), `ScriptHookVDotNet.log` (erreurs de compilation ou d'exécution des scripts), `GTAV.ResourceAdjuster.log`, `HeapAdjuster.log`, `ImmersiveSantos.log`, `OpenIV.log`. Puis :
   - `%LOCALAPPDATA%\Rockstar Games\GTAV\CrashLogs\*.dmp` : code d'exception et module ou offset fautif (`GTA5.exe+0x…` ou une DLL).
   - `Documents\Rockstar Games\Launcher\launcher.log` : ligne `Command Line:` (`-nobattleye` est-il passé ?) et erreurs.
4. **Causes probables, à vérifier dans cet ordre** :
   - **Version différente de 1.0.3889.0** : les copies modifiées de `mods\update\update.rpf` et des `x64*.rpf` ne correspondent plus et le jeu plante. Ne pas mettre à jour le modpack de ton côté : dis-le-moi.
   - **Copie incomplète ou erronée** (étape 2).
   - **Prérequis manquants** : sans VC++ x64, ScriptHookV ne se charge pas. Sans .NET 4.8, les scripts ne tournent pas.
   - **Moins de 16 Go de VRAM** : `ResourceAdjuster.ini` a `additionalGPUMemory=4096`, réglé pour 16 Go. Avec 8 Go, remets 1900 (valeur par défaut de l'auteur). Avec moins, retire `GTAV.ResourceAdjuster.asi` (garde une copie). Vérifie aussi que `OPTIONNEL\settings.xml` (3840×1600) n'a pas été installé sur un écran ou une carte plus petits. Si oui, restaure le `settings.avant_modpack_*.xml` que l'installateur a gardé, ou laisse le jeu recréer ses réglages.
   - **Prologue d'une nouvelle partie** (la « cinématique ») : la sauvegarde de `PARTIE\` n'a pas été posée dans le profil que le jeu utilise. Cherche les dossiers `Documents\Rockstar Games\GTAV Enhanced\Profiles\<id>\` et `GTA V\Profiles\<id>\` (et une redirection OneDrive des Documents). Si le jeu n'avait jamais été lancé, il faut le lancer une fois jusqu'au menu, quitter, puis relancer `INSTALLER.bat` (la copie de 58 Go est sautée). Vérifie aussi que les sauvegardes cloud Rockstar ne remplacent pas la partie.
   - **Launcher autre que Steam** : `args.txt` n'est sûrement lu que par le lancement Steam. Avec le Rockstar Games Launcher ou Epic, ajoute `-nobattleye` dans les arguments de lancement de ce launcher. Si BattlEye se lance, le jeu moddé s'arrête.
   - **Écran noir « Accès au mode en ligne » au démarrage** : c'est EnableAllInteriors qui charge les cartes Online. Si ça bloque plus de 3 minutes, propose-moi de désactiver le chargement des cartes MP dans `scripts\EnableAllInteriors.ini`, avec une copie de sauvegarde.
   - **Restes d'une autre installation** : ASI ou DLL non listés dans `JEU\` (ex. `NVE.asi`, incompatible). Mets-les de côté dans un dossier daté, sans les supprimer.
5. **Si ça plante encore : élimination**, une chose à la fois, avec une copie avant chaque test. Je lance le jeu et je te dis le résultat, et tu relis les logs à chaque fois. Ordre :
   1. `GTAV.ResourceAdjuster.asi`.
   2. `ImmersiveSantos.asi`.
   3. Les scripts lourds : `CarMeet.dll`, `RealisticPolice.dll`, `NewHero.dll`.
   4. Enfin, un dlcpack suspect : retire sa ligne de `dlclist.xml` dans `mods\update\update.rpf`. Pour ça, il faut un outil RPF (OpenIV en mode édition) et une sauvegarde de `update.rpf` avant.
6. Une fois corrigé, résume-moi ce qui a été changé, ce qui reste à tester en jeu, et où sont les sauvegardes.

Lancement du jeu après installation : depuis Steam, **Jouer**, puis **Mode Histoire**. Jamais GTA Online. Le premier chargement prend 1 à 2 minutes.

---
