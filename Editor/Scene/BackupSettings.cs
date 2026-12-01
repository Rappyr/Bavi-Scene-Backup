using UnityEditor;
using UnityEngine;

namespace BaviSceneBackup
{
    /// <summary>
    /// The settings, in EditorPrefs (this machine, every project). Nothing of them is stored in a project. The keys
    /// never change once released.
    ///
    /// | Setting | Default | Range | Means |
    /// |---|---|---|---|
    /// | Enabled | on | | Off: nothing is backed up by itself |
    /// | IntervalMinutes | 30 | 1 to 1440 | The least time between two backups of one file |
    /// | KeepRecent | 4 | 1 to 50 | <see cref="KeepRules"/>, Recent |
    /// | KeepDaily | 1 | 0 to 30 | <see cref="KeepRules"/>, Daily |
    /// | KeepWeekly | 1 | 0 to 52 | <see cref="KeepRules"/>, Weekly |
    /// | UnsavedChanges | on | | A timed backup copies the open scene with its unsaved changes; off, only files as saved |
    /// | Prefabs | on | | A prefab is backed up when Unity saves it |
    ///
    /// The defaults are the owner's plan (2026-12-01): a backup every 30 minutes, four kept, then one a day and one a week before.
    /// </summary>
    internal static class BackupSettings
    {
        const string P = "BaviSceneBackup.";

        public const int DefaultInterval = 30, LeastInterval = 1, MostInterval = 1440;
        public const int DefaultRecent = 4, LeastRecent = 1, MostRecent = 50;
        public const int DefaultDaily = 1, MostDaily = 30;
        public const int DefaultWeekly = 1, MostWeekly = 52;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(P + "Enabled", true);
            set => EditorPrefs.SetBool(P + "Enabled", value);
        }

        public static int IntervalMinutes
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(P + "IntervalMinutes", DefaultInterval), LeastInterval, MostInterval);
            set => EditorPrefs.SetInt(P + "IntervalMinutes", Mathf.Clamp(value, LeastInterval, MostInterval));
        }

        public static int KeepRecent
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(P + "KeepRecent", DefaultRecent), LeastRecent, MostRecent);
            set => EditorPrefs.SetInt(P + "KeepRecent", Mathf.Clamp(value, LeastRecent, MostRecent));
        }

        public static int KeepDaily
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(P + "KeepDaily", DefaultDaily), 0, MostDaily);
            set => EditorPrefs.SetInt(P + "KeepDaily", Mathf.Clamp(value, 0, MostDaily));
        }

        public static int KeepWeekly
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(P + "KeepWeekly", DefaultWeekly), 0, MostWeekly);
            set => EditorPrefs.SetInt(P + "KeepWeekly", Mathf.Clamp(value, 0, MostWeekly));
        }

        public static bool UnsavedChanges
        {
            get => EditorPrefs.GetBool(P + "UnsavedChanges", true);
            set => EditorPrefs.SetBool(P + "UnsavedChanges", value);
        }

        public static bool Prefabs
        {
            get => EditorPrefs.GetBool(P + "Prefabs", true);
            set => EditorPrefs.SetBool(P + "Prefabs", value);
        }

        /// <summary>Every key, for a test or a capture that must leave the user's settings as it found them.</summary>
        internal static readonly string[] Keys =
        {
            P + "Enabled", P + "IntervalMinutes", P + "KeepRecent", P + "KeepDaily", P + "KeepWeekly", P + "UnsavedChanges", P + "Prefabs",
        };
    }
}
