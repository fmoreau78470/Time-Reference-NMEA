# Changelog

Tous les changements notables de ce projet sont documentés dans ce fichier.

## [1.4.4] - 2026-12-12

### Corrections

- **Firmware : le numéro de série custom était écrasé par la lib TinyUSB**. `Adafruit_USBD_Device::begin()` (appelé par le core avant `setup()`) invoque `clearConfiguration()` qui remet le descripteur série à `null` — la valeur posée dans `initVariant()` disparaissait et la lib publiait l'ID de la flash. Désormais `setup()` force une nouvelle énumération : `detach()` → `setSerialDescriptor("TRN-FW-1.4.3")` → `attach()`. Firmware en v1.4.3 ; **reflash requis**.

## [1.4.3] - 2026-12-12

### Corrections

- **Firmware : le numéro de série USB n'était jamais publié**. Le core arduino-pico initialise TinyUSB (descripteurs figés) **avant** `setup()` ; `setSerialDescriptor()` y était donc inerte. La version est désormais publiée dans `initVariant()`, appelée par le core avant l'init USB, via un littéral unique `"TRN-FW-" FW_VERSION` (pointeur stable). Le firmware passe en v1.4.2.
- **Application : lecture du numéro de série au mauvais endroit**. Pour un périphérique composite, le numéro de série USB figure dans le DeviceID du **périphérique parent** (`USB\VID_2E8A&PID_0003\TRN-FW-x.y.z`), pas des interfaces COM (`...&MI_00\6&...`). Le service analyse désormais le parent et les interfaces (validated sur matériel réel) ; version minimale attendue portée à 1.4.2.

## [1.4.2] - 2026-12-12

### Corrections

- **Message de mise à jour firmware** : les `\n` littéraux étaient affichés dans la fenêtre d'avertissement (échappement incorrect dans les fichiers de langue) — de vrais sauts de ligne désormais.
- **Trois cas distincts à la vérification du firmware** : RP2040 non détecté (information), RP2040 détecté avec firmware ancien sans version publiée (avertissement), firmware obsolète version < 1.4.1 (avertissement). La détection d'un RP2040 ancien s'appuie sur son VID USB (2E8A), lisible via WMI.
- Version minimale du firmware portée à 1.4.1 (première version publiant sa version dans le numéro de série USB).

## [1.4.1] - 2026-12-12

### Fonctionnalités

- **Vérification de la version du firmware** : le firmware RP2040 publie désormais sa version dans le numéro de série USB (`TRN-FW-x.y.z`, lisible via WMI même quand ntpd occupe le port COM). Au démarrage, l'application compare cette version au minimum requis et avertit l'utilisateur (fenêtre + log) si le firmware est obsolète ou d'une version indéterminable : mise à jour du firmware nécessaire.

## [1.4.0] - 2026-12-12

### Corrections critiques

- **Heure GPS fausse du décalage fuseau** (`NmeaParser`) : le style `DateTimeStyles.AssumeUniversal` sans `AdjustToUniversal` convertissait l'heure UTC en heure locale. L'heure affichée était fausse de +2 h sur une machine en UTC+2 (plus l'heure d'été).
- **Firmware : trames `$GNRMC` (et `$GL`/`$GA`/`$BD`) non alignées sur le PPS** : le firmware n'interceptait que `$GPRMC` ; en multi-constellations, les RMC arrivaient au PC sans alignement PPS (horodatage décalé d'environ 1 s). Le filtre accepte désormais tous les talkers (`$xxRMC`), le talker d'origine est conservé dans la trame reconstruite.
- **Course critique Stop/Start du lecteur série** (`SerialGpsReader`) : un redémarrage rapide pouvait laisser deux threads lire le même port COM (trames corrompues). Le drapeau partagé est remplacé par un `CancellationTokenSource` par session.

### Corrections majeures

- Validation du **checksum NMEA** avant tout parsing (`NmeaParser`) : les trames corrompues par le bruit série sont rejetées.
- Conservation des **centièmes de seconde** des trames RMC (résolution redevenue 10 ms au lieu de 1 s).
- `ntpq` : lecture des flux **stdout + stderr en parallèle**, **timeout 5 s** avec arrêt du processus, et **garde de ré-entrée** des timers (MainWindow, ClockVarWindow) — plus de gel de l'interface ni d'accumulation de processus bloqués.
- Interrogation du **gestionnaire de services hors du thread UI** (2 requêtes/s causaient des à-coups).
- `config.json` : **écriture unique et atomique** via `ConfigService` (les doubles écritures avec un chemin relatif au CWD créaient un second fichier selon le répertoire de lancement, perdant les réglages).
- `IqtService` : **thread-safety** (verrou + instantané), prise en compte de tous les talkers GGA/GSA/GSV, détection de nouveau cycle GSV même si la première trame est perdue (le SNR moyen était biaisé).
- `NtpVersionService` : `HttpClient` statique réutilisé (plus d'épuisement de sockets) et **validation TLS réactivée**.
- Fenêtre Paramètres : les saisies invalides (débit, fudge, URL) sont désormais **refusées avec un message** au lieu d'être ignorées en silence.
- Firmware : correction de la **course PPS/RMC** (trame pouvant partir 1 s dans le futur), règle de **bissextile complète** (2100…), tampon `char[]` au lieu de `String` (fragmentation du tas sur un fonctionnement 24/7), et **filet de sécurité** : la RMC est envoyée après 1,5 s sans PPS (panne du fil PPS visible au lieu d'un silence total).
- `deploy.bat` : `Set-Version.ps1` échoue désormais correctement (code de sortie non nul), erreurs de commit non masquées, push sans `--force`, répertoire de travail forcé à la racine du dépôt, choix menu remis à zéro.

### Corrections mineures

- Fenêtre de calibration : restauration **fidèle** de `ntp.conf` (un `noselect` préexistant n'est plus transformé en `prefer`), plus de boucle infinie de fermeture si `ntp.conf` disparaît.
- Fusion GPS autour de minuit : la date est lue dans la trame (plus de décalage de ~24 h à 00:00:00).
- `Logger` : écritures sérialisées (plus de logs perdus) et **rotation à 30 jours**.
- `LogReaderService` : parsing du timestamp en `TryParseExact` invariant, validation du nom de fichier (pas de path traversal).
- `NtpService` : avertissement en log si le débit ou le nom de port COM n'est pas reconnu.
- `TranslationManager` : singleton thread-safe, repli sur l'autre langue si le fichier de langue est absent/corrompu.
- Terminal NMEA de l'analyse IQT tronqué à ~1000 lignes (croissance mémoire bornée).
- Fenêtre principale : suppression de la branche « lecteur série direct » jamais démarrée (code mort trompeur) ; les chemins `startup_error.txt`/`fatal_error.txt` sont résolus à côté de l'exécutable.
- Changement de thème : `Completed` ne se déclenche plus deux fois, l'opacité du mode mini est préservée.
- Fichiers morts supprimés : `TimeReference.App/LangExtension.cs` (vide), `DeployFirmware.bat` (vide).

## [1.3.3] - 2026-02-13

- Ajout de la liste des ports COM et du terminal de débogage NMEA.

## [1.3.2] - 2026-01-08

- Corrections diverses et amélioration de l'interface.

## [1.3.1] - 2026-01-08

- Correction de la perte d'élévation satellite.

## [1.3.0] - 2026-01-08

- Version initiale publiée avec installateur Inno Setup et documentation MkDocs.
