# MopDisk

**MopDisk** est un analyseur d'espace disque pour Windows, inspiré de SpaceSniffer :
il scanne un disque ou un dossier et affiche son contenu sous forme de **treemap**
(des rectangles proportionnels à la taille de chaque dossier/fichier).

> *English: MopDisk is a Windows disk space analyzer (C# / .NET 10 / WPF) that shows
> a folder tree as a nested, zoomable treemap. Build instructions below.*

## Fonctionnalités (v0.1)

- Scan récursif **asynchrone, parallèle et annulable** (bouton Annuler ou `Échap`), avec progression en direct.
- Les dossiers inaccessibles (accès refusé) sont signalés au lieu de bloquer le scan.
- Les liens symboliques / jonctions ne sont pas suivis (pas de boucles ni de doublons).
- Treemap **squarifiée** imbriquée : chaque dossier a un bandeau avec son nom et sa taille.
- Survol : carte d'infos (chemin, taille, % de la vue, nombre de fichiers).
- **Double-clic** pour zoomer dans un dossier ; remonter avec `↑`, `Retour arrière`, `Alt+←`,
  le bouton « précédent » de la souris, ou le fil d'Ariane.
- **Clic droit** : ouvrir dans l'Explorateur, zoomer, copier le chemin.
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
    Scanning/            FsNode (arbre), IDiskScanner, DirectoryScanner
    Treemap/             SquarifiedLayout (algorithme), TreemapBuilder (cellules imbriquées)
    Formatting/          SizeFormatter (Ko, Mo, Go…)
  MopDisk.App/           Application WPF (MVVM avec CommunityToolkit.Mvvm)
    Controls/            TreemapControl (dessin rapide via DrawingVisual)
    ViewModels/          MainViewModel, DriveItem
    Themes/              Thème sombre
tests/
  MopDisk.Core.Tests/    Tests xUnit (scan, treemap, formatage)
```

Le scan passe par l'interface `IDiskScanner` : un futur scanner NTFS (lecture directe de la MFT)
pourra remplacer `DirectoryScanner` sans toucher à l'interface.

## Feuille de route

- [ ] Scan ultra-rapide par lecture de la **MFT NTFS** (mode administrateur)
- [ ] Mise à jour en direct avec `FileSystemWatcher`
- [ ] Filtres (extension, taille minimale) et couleurs par type de fichier
- [ ] Suggestions de nettoyage (caches, fichiers temporaires, vieux installeurs, doublons)
- [ ] IA locale optionnelle (LLamaSharp / ONNX Runtime GenAI / Ollama) pour expliquer un dossier inconnu
- [ ] Historique et comparaison entre deux scans
- [ ] Réduction de la mémoire pour les très gros disques (plusieurs millions de fichiers)

## Licence

À définir.
