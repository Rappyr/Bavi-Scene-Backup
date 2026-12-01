# Changelog

## [1.0.0] - 2026-12-01

First release.

- Automatic backups of scenes, and of prefabs when Unity saves them, in `SceneBackups` beside `Assets`.
- A backup when a scene is opened, then at most one every 30 minutes; unsaved changes included.
- Kept per file: the 4 newest, one from the day before, one from the week before.
- Waits during Play Mode, compiling, importing, builds, VRChat builds and uploads.
- Damaged files (empty, or full of zeros) are flagged and never backed up.
- Restore, and Restore as Copy.
