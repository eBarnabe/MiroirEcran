# Miroir d'écran

**Dupliquer l'écran sur un vidéoprojecteur ou un 2e écran, en gardant la résolution native de chacun.**

Télécharger : **[MiroirEcran.exe, dernière version](https://github.com/eBarnabe/MiroirEcran/releases/latest)**

En mode « Dupliquer », Windows n'utilise qu'un seul bureau, donc une seule résolution pour les deux écrans : si les écrans sont différents (portable en 1920 × 1080, vidéoprojecteur en 1024 × 768…), l'un des deux est flou, déformé ou entouré de bandes noires.

Miroir d'écran passe Windows en mode « Étendre » (chaque écran retrouve sa résolution native), puis recopie en continu l'écran source sur l'écran de recopie, mis à l'échelle par la carte graphique grâce à la loupe de Windows (API Magnification).

## Utilisation

`MiroirEcran.exe` ([à télécharger ici](https://github.com/eBarnabe/MiroirEcran/releases/latest)) : un seul fichier, sans installation (Windows 10 et 11).

1. Branchez le 2e écran ou le vidéoprojecteur.
2. Choisissez l'écran source (celui où vous travaillez) et l'écran de recopie.
3. Cliquez sur **Dupliquer** (ou **Ctrl + Alt + M**, depuis n'importe quelle application).
4. Pour finir : **Arrêter la recopie** (Windows reste en Étendre) ou **Revenir au Dupliquer Windows**.

Options : conserver les proportions ou étirer, afficher le curseur sur la recopie, bloquer la souris sur l'écran source, dupliquer dès l'ouverture, lancer avec Windows (réduit près de l'horloge). Si le 2e écran est éteint, débranché ou change de résolution, la recopie reprend toute seule. Une application qui s'ouvre sur l'écran de recopie (beaucoup rouvrent là où on les a fermées) est ramenée sur l'écran source : sinon, cachée sous la recopie, elle ne serait visible nulle part. **F1** ouvre le mode d'emploi complet.

Ce que le logiciel écrit sur l'ordinateur :
- `%APPDATA%\MiroirEcran\config.ini` : les réglages ;
- avec « Lancer avec Windows » : une tâche planifiée « MiroirEcran » (à l'ouverture de session), ou à défaut la valeur `MiroirEcran` de la clé `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Décocher l'option les supprime.

Aucune donnée n'est envoyée sur Internet.

## Construire

```
powershell -ExecutionPolicy Bypass -File construire.ps1
```

Le compilateur C# utilisé fait partie de Windows (.NET Framework 4.x) : il n'y a rien à installer.

## Fichiers

| Fichier | Rôle |
|---|---|
| `src/Program.cs` | Démarrage : DPI, loupe Windows, instance unique, option `/tray` |
| `src/MainForm.cs` | Fenêtre des réglages, icône près de l'horloge, raccourci, modes Étendre / Dupliquer, attente du 2e écran, lancement avec Windows, réglages |
| `src/MirrorForm.cs` | Fenêtre de recopie (loupe Windows plein écran sur l'écran de recopie) ; ramène sur l'écran source les fenêtres qui s'ouvrent dessous |
| `src/HelpForm.cs` | Mode d'emploi, « À propos », icône |
| `src/Native.cs` | Fonctions et constantes de Windows |
| `MiroirEcran.ico` | Icône |
| `construire.ps1` | Compile `MiroirEcran.exe` |

## Historique

- **1.2** : les applications qui s'ouvrent sur l'écran de recopie sont ramenées sur l'écran source (elles étaient cachées sous la recopie).
- **1.1** : le code source d'origine ayant été perdu, celui-ci a été reconstitué en décembre 2026 par décompilation de `MiroirEcran.exe`, puis remis en forme (noms, constantes de Windows nommées, commentaires). L'exécutable reconstruit fait exactement la même chose que l'original : leurs décompilations ont été comparées.
