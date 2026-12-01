using System;

namespace BaviSceneBackup
{
    /// <summary>One backup file, as its name describes it (<see cref="BackupName"/>).</summary>
    internal sealed class BackupEntry
    {
        public string FilePath;
        public DateTimeOffset Time;
        public BackupKind Kind;
        /// <summary>The first 12 hex digits of the SHA-256 of the content.</summary>
        public string Hash;
        /// <summary>The extension of the file it is a copy of, without the dot ("unity", "prefab").</summary>
        public string Extension;
        /// <summary>The size of the compressed file on disk.</summary>
        public long StoredBytes;

        /// <summary>The calendar day on the user's clock when it was made: what "the day before" counts in.</summary>
        public DateTime Day => Time.DateTime.Date;
    }
}
