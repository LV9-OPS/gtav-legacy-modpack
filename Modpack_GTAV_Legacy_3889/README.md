# Modpack GTA V « Ultimate Realism » — Version originale (Legacy) 1.0.3889

Copie complète de l'installation moddée du 01/12/2026, pour avoir exactement le même jeu sur un autre PC.

**Pour la Version originale (Legacy) seulement**, version **1.0.3889.0**. Pas pour la Version améliorée (Enhanced).
**Hors ligne uniquement :** ne lancez jamais GTA Online avec ces fichiers.

## Contenu du dossier

| Dossier / fichier | Rôle |
|---|---|
| `INSTALLER.bat` | **double-clic sur l'autre PC** : installe tout automatiquement (voir plus bas) |
| `EXPORTER_MA_PARTIE.bat` | **sur le PC où tu joues** : copie ta partie dans ce dossier (sauvegardes, progression des scripts, réglages) |
| `VERIFIER_APRES_LANCEMENT.bat` | après un lancement du jeu : lit les logs, dit ce qui ne va pas, copie les logs sur ce disque |
| `JEU\` | tout ce qui va dans le dossier du jeu (celui qui contient `GTA5.exe`) : `mods\` (≈ 58 Go : voitures, carte, police, textures, intérieurs), `scripts\` (scripts ScriptHookVDotNet précompilés en `.dll`), chargeurs et plugins de la racine (`*.asi`, `*.dll`, `*.ini`) |
| `PARTIE\` | ta partie exportée : sauvegardes de l'histoire (`SGTA5*`) et réglages du profil (`pc_settings.bin`) ; `info.txt` donne la date de la sauvegarde |
| `OPTIONNEL\settings.xml` | tes réglages graphiques (l'installateur les adapte à l'écran de l'autre PC) |
| `DIAGNOSTIC_<nom du PC>\` | créé par l'installateur et le vérificateur : tout ce qu'ils ont fait, et les logs du jeu |
| `commun.ps1` | fonctions communes aux trois scripts |

## Transférer ta partie sur un autre PC

### 1. Sur ton PC (avant de débrancher le disque)
1. Dans le jeu : téléphone → **Sauvegarde rapide** à l'endroit voulu, puis quitte le jeu.
2. Double-clic sur **`EXPORTER_MA_PARTIE.bat`**. Il copie la sauvegarde la plus récente, la progression des scripts (argent du 4ᵉ personnage, garage carrière, réputation, sons moteur, profils VStancer, stickers…) et tes réglages graphiques. L'export précédent est gardé (`PARTIE.ancienne_<date>`).

### 2. Prérequis sur l'autre PC
1. GTA V **Version originale (Legacy) 1.0.3889.0** installée, lancée une fois jusqu'au menu, puis fermée (ça crée le profil où la partie sera posée).
2. **Visual C++ 2015-2022 x64** et **.NET Framework 4.8** (souvent déjà là ; l'installateur vérifie et donne le lien officiel).
3. Environ **60 Go** libres sur le disque du jeu.

### 3. Sur l'autre PC : double-clic sur `INSTALLER.bat`
Il fait tout seul, sans rien supprimer :
1. trouve GTA V Version originale (Steam, Rockstar Games Launcher, Epic), vérifie la version, que le jeu est fermé, qu'il y a la place, et se relance en administrateur si besoin ;
2. renomme l'ancien `mods` / `scripts` avec la date, sauvegarde les fichiers de la racine remplacés, copie `JEU\` et **vérifie chaque fichier** (relancé alors que tout est déjà là : la copie est sautée) ;
3. met de côté les ASI d'une autre installation (ex. `NVE.asi`) dans `asi_mis_de_cote_<date>` ;
4. règle Resource Adjuster selon la carte graphique (moins de 15 Go de VRAM → 1900 Mo) ;
5. **pose ta partie** dans `Documents\Rockstar Games\GTAV Enhanced\Profiles\<id>\` et `GTA V\Profiles\<id>\` (le jeu Legacy 3889 lit ses sauvegardes dans `GTAV Enhanced`) ; les sauvegardes déjà présentes sont gardées dans `avant_modpack_<date>` ;
6. installe tes réglages graphiques **adaptés à l'écran de ce PC** (résolution et fréquence réelles, nom de la carte) si la carte a 12 Go de VRAM ou plus ; sinon garde ceux du jeu ;
7. vérifie Visual C++ et .NET, écrit tout dans `DIAGNOSTIC_<nom du PC>\`, puis propose de lancer le jeu (Steam : `args.txt` passe déjà `-nobattleye`).

Au menu du jeu : **Mode Histoire**. Le jeu charge la sauvegarde la plus récente, celle de ton export (premier chargement : 1 à 2 min).

### 4. Si quelque chose ne va pas
Lance le jeu une fois, quitte-le, puis double-clic sur **`VERIFIER_APRES_LANCEMENT.bat`**. Il contrôle chaque ASI, ScriptHookV, l'utilisation du dossier `mods` par OpenIV (c'est ce qui applique les mods), les erreurs de scripts, `-nobattleye`, un éventuel crash et la sauvegarde, puis copie les logs dans `DIAGNOSTIC_<nom du PC>\logs_<date>\`. Rebranche le disque sur ton PC : tout y est pour le dépannage.

- Le jeu lance le **prologue** : la partie n'a pas été posée dans le bon profil (jeu jamais lancé avant l'installation). Lance le jeu jusqu'au menu, quitte, relance `INSTALLER.bat` (la copie de 58 Go est sautée).
- Hors Steam (Rockstar Games Launcher / Epic) : ajoute `-nobattleye` dans les arguments de lancement de ce launcher.
- Sauvegardes cloud Rockstar activées avec un autre compte : elles peuvent remplacer la partie posée ; désactive-les dans les réglages du jeu.

### Copie à la main (sans l'installateur)
Copier **tout le contenu** de `JEU\` dans le dossier du jeu (remplacer les fichiers), puis les fichiers de `PARTIE\Profiles\` dans `Documents\Rockstar Games\GTAV Enhanced\Profiles\<id>\`.

## Ce que contient le modpack

**Chargeurs :** ScriptHookV, ScriptHookVDotNet 3.7, OpenIV.asi + `dinput8.dll` (chargeur d'ASI), `xinput1_4.dll` (2ᵉ chargeur, fait partie de l'installation qui marche), HeapAdjuster, PackfileLimitAdjuster, Resource Adjuster (budget de streaming carte/textures : `additionalGPUMemory=4096` dans `ResourceAdjuster.ini`).

**Plugins ASI :** ImmersiveSantos (vie de la ville, événements, courses, car meets, pannes), InversePower, openCameraV, shadows (phares dynamiques des PNJ), TrainerV.

**Dossier mods (OpenIV) :**
- **109 packs ajoutés :**
  - **Voitures réelles** : BMW, Porsche, Ferrari, Nissan, Toyota, Jeep, Lincoln, Golf, etc., plus le pack de SUV Flowa.
  - **Cartes** : V4EVER, forêts, police de Mission Row et de Paleto avec cellules.
- **Circulation** : vraies voitures dans la circulation (popgroups refait).
- **Graphismes** : VisualV, forêts.
- **Interface** : roue des armes animée et colorée, minimap ronde, carte Atlas en couleurs (menu pause + minimap).
- **Police par niveau d'étoiles** :
  - 1-2 étoiles : police.
  - 3 étoiles : police + FIB.
  - 4 étoiles : FIB + NOOSE.
  - 5 étoiles : armée en Insurgent + Buzzard.

**Scripts (dossier scripts) :**
- `ImmersiveHUD.dll` : HUD complet. F8 l'affiche ou le masque, F9 permet de régler le cercle autour de la minimap.
- `RealisticPolice.dll` :
  - taser à 1-2 étoiles, reddition, arrestation, cellule de garde à vue, prison de Bolingbroke ;
  - contrôle routier (1 étoile, arrêt sur le côté, amende 250 $) pour excès de vitesse ou feu rouge grillé devant une patrouille, voitures d'interception, récompense quand vous aidez la police ;
  - **Maj+F6** enregistre la tenue de prisonnier du personnage.
- `RoadsideRepair.dll` : réparer les voitures en panne (touche E ou →).
- `StreetRaceChallenge.dll` : défier un pilote (double klaxon) en Drag / Drift / Course longue / Tout-terrain, avec mise et réputation. La mise est payée au départ ; victoire = deux fois la mise (la tienne + la sienne), défaite = rien, course annulée = mise rendue. Des **pilotes d'élite** rares (icône course dorée) roulent en voiture préparée : mise minimum 2 500 $, réputation x3.
- `NFSCareer.dll` : carrière façon Need for Speed. **Garage carrière** (icône garage dorée) sur le parking derrière Premium Deluxe Motorsport : voiture de départ gratuite, puis concession avec des prix par palier. Les voitures se débloquent au rang de réputation. Les améliorations faites chez Los Santos Customs / Benny's sont gardées. Les ateliers de tuning ont une icône dorée sur la carte.
- `NewHero.dll` : **4ᵉ personnage** personnalisable comme un perso Online (parents, visage, cheveux, maquillage, vêtements…). **F6** ou **LB + croix gauche**. Il a **son propre argent** (5 000 $ au départ, dans `scripts\HeroCash.txt`, affiché à la place du compteur du jeu) : l'argent du personnage dont il vient est mis de côté et rendu au retour. Aux Los Santos Customs, il prend le corps de ce personnage le temps du garage (le jeu ne sert que Michael / Franklin / Trevor) et paie avec son argent à lui. Pour les missions de l'histoire, il faut revenir à Michael, Franklin ou Trevor.
- `DriftTyres.dll` : pneus drift sur les propulsions (Inser ou LB + croix bas).
- `StickerEditor.dll` : **stickers** à coller n'importe où sur une voiture (17 designs, 3 tailles). À pied près d'une voiture : **\*** (touche à gauche d'Entrée) ou **LB + →**, vise la carrosserie, ←/→ design, ↑/↓ taille, Z/X rotation, Entrée coller, Retour arrière retirer. Le sticker posé est un aperçu plat ; jeu fermé, lancer **`Stickers - cuire.cmd`** (dossier du jeu) le « cuit » sur la vraie carrosserie : il épouse les courbes et suit les portières / le capot. Sauvegarde par voiture (modèle + plaque) dans `scripts\Stickers.txt`. Vos propres stickers : PNG dans `Tools\stickers\png`, puis la même cuisson.
- `Atelier.dll` : **menu Atelier (J)** qui regroupe les **strobes**, l'éditeur de **stickers** et **VStancer** (suspensions / carrossage). Strobes : 8 petits points lumineux (blanc devant, rouge derrière, en bas et en haut), chacun avec ses rafales aléatoires et ses temps éteints, sans toucher aux vrais phares. Aussi : reset roues / carrossage (recrée la voiture d'origine), boîte manuelle (stick gauche ↑ / ↓), **jantes chrome auto** (ON : la voiture où tu montes passe en jantes chrome, d'origine ou modifiées ; OFF rend la couleur d'avant pour les voitures de la session), clignotants automatiques (braquer plus de 0,4 s), réparation moteur / direction au bord de la route (E devant la voiture). **Son moteur** : toute voiture (la tienne et le trafic) avec un **pot modifié** (LSC « Échappement ») prend un son plus agressif du pack addonsounds choisi selon sa catégorie, avec pétarades ; dans le menu, « Son moteur » choisit un son précis pour le modèle de ta voiture (enregistré dans `scripts\Atelier.ini`, « origine » remet le son du jeu).
- `CarMeet.dll` : **rassemblements auto de nuit** (21 h - 5 h) sur un parking tiré au hasard chaque nuit (icône violette sur la carte). Voitures modifiées (kits, jantes, néons, xénons, rabaissées), capots / coffres ouverts, une voiture avec la radio rap à fond, des PNJ qui traînent, fument, filment ou marchent entre les voitures. Des pilotes restent au volant : coups d'accélérateur (rupteur, pétarades) et burnouts de temps en temps, la foule se retourne pour filmer. Toutes les 1 à 2 min, une voiture part et une autre arrive se garer.
- Missions et commerces du mode Online en solo : Online Workshops, Smuggling HQ, Lowriders, Properties Expanded, OnlineVehiclesShops, OnlineWeapons, MK2AmmoGiver, Hao's Special Works, All MP Vehicles in SP, Enable All Interiors, iFruitAddon2, Ambient Hit Squads, HKH Mod Helper.

## Touches utiles

| Touche | Action |
|---|---|
| F5 | menu ImmersiveSantos |
| F7 | console ScriptHookVDotNet (ne jamais taper `Reload()` : plante le jeu, redémarrer le jeu à la place) |
| F8 / F9 | HUD affiché ou masqué / réglage du cercle de la minimap |
| Maj+F6 | enregistrer la tenue de prisonnier du personnage actuel |
| E ou → | interactions (réparer, acheter, etc.) |
| Double klaxon | défier un pilote (course de rue) |
| E ou → sur le marqueur doré (Premium Deluxe Motorsport) | garage carrière / concession |
| F6 ou LB + ← | menu du nouveau personnage |
| Inser ou LB + ↓ | pneus drift ON / OFF |
| F10 ou RB + ↓ | VStancer (carrossage, hauteur) |
| F11 ou LB + ↑ | zoom de la minimap |
| \* ou LB + → | éditeur de stickers (à pied, près d'une voiture) |
| J ou L1 + R1 | menu Atelier : strobes, stickers, suspensions / carrossage, son moteur, profils stance, reset roues / carrossage, boîte manuelle, jantes chrome auto, supprimer le personnage (↑/↓, Entrée, Retour arrière) |
| stick gauche ↑ / ↓ | boîte manuelle (si activée dans le menu J) : monter / descendre un rapport |
| E (ou → manette) devant ta voiture arrêtée et abîmée | réparer moteur et direction, bosses gardées (la carrosserie : Los Santos Customs) |
| E (ou → manette) près d'un pneu crevé | changer le pneu |
| Menu J → « Supprimer le personnage » : ←, puis ← encore (« Êtes-vous sûr ? »), puis taper son nom | supprime le 4ᵉ personnage (apparence, nom, argent) et repart du personnage par défaut ; copie dans `scripts\NewHero_supprime_<date>.ini` |
| L3 + R3, à pied sans arme | lever / baisser les mains (recherché : reddition, un agent vient te menotter) |

## Problèmes connus
- Plantage occasionnel pendant le chargement `GTA5.exe+0xC730D4` (aucun mod dans la pile, cause inconnue) : relancer le jeu.
- Plantage occasionnel `GTA5.exe+0x9452DA` à l'apparition d'un véhicule : la cause n'est pas encore trouvée.
- Si le jeu se met à jour (nouvelle version que 1.0.3889), le dossier `mods` (qui contient une copie de `update.rpf`) peut faire planter le jeu. Il faut alors refaire les fichiers pour la nouvelle version.

## Désinstaller
Supprimer (ou renommer) `mods` et `scripts`, puis retirer de la racine les fichiers listés plus haut (`*.asi`, `ScriptHookV*.dll`, `dinput8.dll`, `xinput1_4.dll`, et leurs `.ini`). L'installeur a gardé les anciens fichiers dans `avant_modpack_<date>`.
