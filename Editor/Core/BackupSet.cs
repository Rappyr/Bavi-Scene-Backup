using System.Collections.Generic;

namespace BaviSceneBackup
{
    /// <summary>
    /// Every backup of one scene or prefab: one folder in the store, named after the file and its GUID
    /// ("Main_0123…cdef"), so a renamed or moved file keeps its backups. A scene never saved has no GUID: its
    /// backups are in the one folder "Untitled".
    /// </summary>
    internal sealed class BackupSet
    {
        public string Folder;
        public BackupCategory Category;
        /// <summary>The file's asset GUID (32 hex digits), or empty for the Untitled folder.</summary>
        public string Guid = string.Empty;
        /// <summary>The asset path the file had when it was last backed up ("Assets/Scenes/Main.unity"), or empty.</summary>
        public string SourcePath = string.Empty;
        /// <summary>The newest first.</summary>
        public List<BackupEntry> Entries = new List<BackupEntry>();

        public BackupEntry Newest => Entries.Count > 0 ? Entries[0] : null;
        public bool IsUntitled => Guid.Length == 0;

        public long StoredBytes
        {
            get
            {
                long total = 0;
                foreach (BackupEntry e in Entries) total += e.StoredBytes;
                return total;
            }
        }

        public bool HasContent(string shortHash)
        {
            foreach (BackupEntry e in Entries)
                if (e.Hash == shortHash) return true;
            return false;
        }
    }
}
