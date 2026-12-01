using System;
using UnityEditor;

namespace BaviSceneBackup
{
    /// <summary>
    /// Hears of every asset Unity is about to save, and passes scenes and prefabs to <see cref="BackupScheduler.WillSave"/>.
    /// This is how a prefab comes to be backed up: Prefab Mode's save, Apply Overrides and Save Project all pass here
    /// (checked in Unity 2022.3.22f1). A scene saved by a script passes Unity's scene-saving event instead, which the
    /// scheduler hears too. The paths are returned as given: nothing is ever held back from saving.
    /// </summary>
    internal sealed class BackupSaveHook : AssetModificationProcessor
    {
        static string[] OnWillSaveAssets(string[] paths)
        {
            if (!BackupScheduler.Active || paths == null) return paths;
            // A backup that fails must never stop the user's save: whatever goes wrong stays in Guarded.
            BackupScheduler.Guarded(() =>
            {
                DateTimeOffset now = DateTimeOffset.Now;
                foreach (string path in paths) BackupScheduler.WillSave(path, now);
            });
            return paths;
        }
    }
}
