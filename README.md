# Bavi Scene Backup

Automatic backups of your Unity **scenes**, and of the **prefabs you save**. For the day a power cut, a crash or a bad
write leaves a scene file empty. Small on purpose: a few backups per file, compressed, and it stays out of your way.

<p align="center">
  <img src="https://raw.githubusercontent.com/Rappyr/Bavi-Scene-Backup/main/.github/media/scene-backup-window.png" alt="The Scene Backup window: the settings, and a scene with its six backups">
</p>

## Install

- **VRChat Creator Companion:** open https://rappyr.github.io/Bavi-VPM/ and click **Add to VCC** (or add
  `https://rappyr.github.io/Bavi-VPM/index.json` in *Settings ▸ Packages ▸ Add Repository*), then add
  **Bavi Scene Backup** to your project.
- **Manual:** download `com.bavi.scenebackup-<version>.zip` from
  [Releases](https://github.com/Rappyr/Bavi-Scene-Backup/releases) and unzip it into `Packages/com.bavi.scenebackup`,
  or import the `.unitypackage`.

It works by itself once installed. The window is at **Tools ▸ Bavi Scene Backup**.

## What it does

- **Backs up a scene when you open it**, then at most once every 30 minutes, and only when it changed.
- **Includes unsaved changes.** The open scene is copied as it is; your scene file is not saved or touched.
- **Leaves an idle editor alone.** While nothing happens in Unity, nothing is copied.
- **Backs up a prefab when Unity saves it**, and the first time also as it was before that save.
- **Keeps a few backups per file:** the 4 newest, one from the day before, one from the week before.
- **Waits while Unity is busy:** Play Mode, compiling, importing, a build, a VRChat build or upload.
- **Tells you when a file is damaged** (empty, or full of zeros), and never backs the damage up.
- **Restore…** puts a backup in the file's place, after backing up what is there now. **Restore as Copy** writes it as
  a new file instead.

<p align="center">
  <img src="https://raw.githubusercontent.com/Rappyr/Bavi-Scene-Backup/main/.github/media/scene-backup-damaged.png" alt="A damaged scene: a warning, and its backups ready to restore">
</p>

## Settings

| Setting | Default | |
|---|---|---|
| Automatic Backups | On | Off: only **Back Up Now** makes a backup. Restore works either way. |
| Back up every | 30 min | The least time between two backups of one file. |
| Recent | 4 | Backups kept per file: the newest ones. |
| Daily | 1 | Also kept: the last backup of each earlier day, for this many days. |
| Weekly | 1 | Also kept: the last backup of each earlier week, for this many weeks. |
| Unsaved changes | On | Off: only files as they were saved are backed up. |
| Prefabs | On | Off: scenes only. |

## Good to know

- The backups are in a **`SceneBackups`** folder in your project, beside `Assets`. Each is a `.gz` file any archive
  tool opens, and the folder has a `README.txt` that says how to put a file back by hand.
- It is **not version control and not a full project backup.** It copies scenes and the prefabs you saved, nothing
  else: not materials, textures, models or scripts. A scene put back uses your project's other files as they are now.
- The folder has **older versions of your scenes**. Leave it out when you share a project.
- With unsaved changes in a large scene, the copy pauses the editor for about as long as a save, once per interval.

## Requirements

| | |
|---|---|
| Unity | 2022.3 (tested 2022.3.22f1) or Unity 6 (tested 6000.0.67f1) |
| Works with | The VRChat SDK, VRCFury, Modular Avatar and NDM Framework (none required) |
| Tested on | Windows |

## Credits

Made by Bird. Guided by Bird and generated with AI (Claude Code). No third-party code.

License: GPL-3.0-or-later ([LICENSE.md](LICENSE.md)).
