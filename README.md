# MopDisk

**MopDisk** est un analyseur d'espace disque pour Windows, inspiré de SpaceSniffer :
il scanne un disque ou un dossier et affiche son contenu sous forme de **treemap**
(des rectangles proportionnels à la taille de chaque dossier/fichier).

> *English: MopDisk is a Windows disk space analyzer (C# / .NET 10 / WPF) that shows
> a folder tree as a nested, zoomable treemap. Build instructions below.*

## Fonctionnalités

- **Scan rapide (MFT)** : sur un disque NTFS et en administrateur, MopDisk lit directement la table MFT
  au lieu de parcourir les dossiers un par un (bien plus rapide sur un gros disque).
  Si ce n'est pas possible (pas admin, pas NTFS, lecteur réseau…), il bascule **automatiquement**
  sur le scan classique et affiche pourquoi. Le bouton « 🛡 Relancer en admin » relance l'appli avec l'invite UAC.
- Scan classique **asynchrone, parallèle et annulable** (bouton Annuler ou `Échap`), avec progression en direct.
- Les dossiers inaccessibles (accès refusé) sont signalés au lieu de bloquer le scan.
- Les liens symboliques / jonctions ne sont pas suivis (pas de boucles ni de doublons).
- Treemap **squarifiée** imbriquée : chaque dossier a un bandeau avec son nom et sa taille.
- Survol : carte d'infos (chemin, taille, % de la vue, nombre de fichiers).
- **Double-clic** pour zoomer dans un dossier ; remonter avec `↑`, `Retour arrière`, `Alt+←`,
  le bouton « précédent » de la souris, ou le fil d'Ariane.
- **Clic droit** : ouvrir dans l'Explorateur, zoomer, copier le chemin, supprimer.
- **Suppression** : `Suppr` envoie l'élément survolé à la corbeille, `Maj+Suppr` le supprime définitivement
  (avec un avertissement renforcé). Une confirmation est toujours demandée, et la treemap se met à jour sans rescanner.
  Les emplacements critiques sont bloqués : racines de disque, `C:\Windows` et son contenu, Program Files,
  ProgramData, dossiers de profil, fichiers système de la racine (`pagefile.sys`, `System Volume Information`…).
- **Panneau « Explication »** (à droite) : cliquez sur un élément (ou clic droit › Expliquer) pour savoir ce que c'est
  et s'il peut être supprimé (✓ Supprimable, ⚠ À vérifier, ■ À garder). Environ 35 règles intégrées reconnaissent
  les dossiers connus : fichiers temporaires, caches de navigateur, `node_modules`, cache NuGet/npm, Windows Update,
  `Windows.old`, disques virtuels WSL/Docker, etc.
- **À nettoyer ici** : liste des plus gros éléments nettoyables de la vue courante.
- **Demander à l'IA** (optionnel, bouton « ✨ Réglages IA » en haut à droite) : pour un dossier inconnu, MopDisk interroge une IA via une API compatible OpenAI
  (Google Gemini par défaut, qui propose une clé gratuite ; aussi OpenAI, Mistral ou Ollama en local).
  Seules des métadonnées sont envoyées (chemin avec le nom d'utilisateur masqué, tailles, dates, types et noms des
  plus gros éléments), jamais le contenu des fichiers. La clé API est chiffrée avec DPAPI et les réponses sont mises
  en cache dans `%LocalAppData%\MopDisk`. L'IA ne supprime jamais rien : elle donne un avis.
- Raccourcis : `F5` analyser, `Ctrl+O` choisir un dossier.

## Prérequis

- Windows 10 ou 11
- [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0)
- (optionnel) Visual Studio 2022 17.14+ / 2026 ou Rider

## Compiler et lancer

```powershell
git clone https://github.com/kakotodev/MopDisk.git
cd MopDisk
dotnet run --project src/MopDisk.App
```

Ou ouvrez `MopDisk.sln` dans Visual Studio et lancez le projet **MopDisk.App** (F5).

Lancer les tests :

```powershell
dotnet test
```

Créer un exécutable autonome (un seul `.exe`, sans installer .NET) :

```powershell
dotnet publish src/MopDisk.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

> Astuce : pour analyser tout `C:\` y compris les dossiers système, lancez MopDisk en administrateur.

## Structure du projet

```
src/
  MopDisk.Core/          Bibliothèque sans dépendance à l'UI (testable)
    Scanning/            FsNode (arbre), IDiskScanner, DirectoryScanner, SmartScanner, FsTree
    Scanning/Ntfs/       MftScanner (lecture brute de la MFT NTFS)
    Cleanup/             DeletionGuard (chemins protégés)
    Insights/            InsightEngine + BuiltInRules (explications par règles), NodeProfile (résumé d'un dossier)
    Ai/                  OpenAiCompatibleClient, AiPromptBuilder (anonymisation), AiFolderExplainer, cache
    Treemap/             SquarifiedLayout (algorithme), TreemapBuilder (cellules imbriquées)
    Formatting/          SizeFormatter (Ko, Mo, Go…)
  MopDisk.App/           Application WPF (MVVM avec CommunityToolkit.Mvvm)
    Controls/            TreemapControl (dessin rapide via DrawingVisual)
    ViewModels/          MainViewModel, DriveItem
    Themes/              Thème sombre
tests/
  MopDisk.Core.Tests/    Tests xUnit (scan, treemap, formatage)
```

Le scan passe par l'interface `IDiskScanner`. `SmartScanner` essaie `MftScanner` (lecture brute de la MFT)
puis se replie sur `DirectoryScanner`. Différence connue : en mode MFT, un fichier à plusieurs liens physiques
(ex : `C:\Windows\WinSxS`) n'est compté qu'une fois, ce qui est plus proche de l'espace réellement occupé.

Le lecteur MFT est testé sur une vraie image NTFS (`tests/MopDisk.Core.Tests/Fixtures/ntfs-small.img.gz`,
régénérable sous Linux avec `make-ntfs-fixture.sh`).

## Feuille de route

- [x] Scan ultra-rapide par lecture de la **MFT NTFS** (mode administrateur)
- [x] Suppression (corbeille / définitive) avec chemins protégés
- [ ] Mise à jour en direct avec `FileSystemWatcher`
- [ ] Filtres (extension, taille minimale) et couleurs par type de fichier
- [x] Suggestions de nettoyage par règles (caches, fichiers temporaires, dépendances de dev…)
- [x] Explication d'un dossier inconnu par une IA en ligne (API compatible OpenAI, Gemini par défaut)
- [ ] Doublons et vieux installeurs
- [ ] IA 100 % locale intégrée (LLamaSharp), en plus d'Ollama
- [ ] Historique et comparaison entre deux scans
- [ ] Réduction de la mémoire pour les très gros disques (plusieurs millions de fichiers)

## Licence

À définir.
