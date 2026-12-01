using System;

namespace BaviSceneBackup
{
    /// <summary>
    /// One backup to make: the content, already read on the main thread, and where it goes. <see cref="Run"/> checks
    /// the content, skips what the set already has, writes the backup, then prunes the set. It uses no Unity call, so
    /// it runs on a worker thread; the fields under "Result" are read back on the main thread afterwards.
    /// </summary>
    internal sealed class BackupJob
    {
        // What to back up.
        public string StoreRoot;
        public BackupCategory Category;
        public string Guid = string.Empty;
        /// <summary>The file's name without extension, for a new set's folder name.</summary>
        public string DisplayName;
        public string SourcePath = string.Empty;
        /// <summary>"unity" or "prefab".</summary>
        public string Extension;
        public byte[] Bytes;
        public DateTimeOffset Time;
        public BackupKind Kind;
        public int KeepRecent, KeepDaily, KeepWeekly;
        /// <summary>
        /// False for the copies a restore makes of what it is about to replace: they are added, and nothing is deleted
        /// for them. A restore must not cost the user a backup (the one being put back least of all).
        /// </summary>
        public bool PruneAfter = true;

        // Result.
        public BackupOutcome Outcome;
        public BackupEntry Entry;
        /// <summary>The set as it is after the job (null when damaged or failed before the set was found).</summary>
        public BackupSet Set;
        public ContentState Content;
        public string Error;

        public void Run()
        {
            try
            {
                Content = ContentCheck.Inspect(Bytes);
                if (Content != ContentState.Good) { Outcome = BackupOutcome.Damaged; return; }

                var store = new BackupStore(StoreRoot);
                if (!store.CanWrite(out string why)) { Outcome = BackupOutcome.Failed; Error = why; return; }

                string fullHash = ContentHash.Full(Bytes);
                Set = store.FindOrCreate(Category, Guid, DisplayName, SourcePath);
                if (Set == null) { Outcome = BackupOutcome.Failed; Error = "The backup folder could not be made."; return; }
                if (Set.HasContent(ContentHash.Short(fullHash))) { Outcome = BackupOutcome.Unchanged; return; }

                Entry = BackupStore.Write(Set.Folder, Bytes, fullHash, Time, Kind, Extension);
                if (PruneAfter) BackupStore.Prune(Set.Folder, KeepRecent, KeepDaily, KeepWeekly, Entry.FilePath);
                Set = store.LoadSet(Set.Folder, Category);
                Outcome = BackupOutcome.Written;
            }
            catch (Exception e)
            {
                // Every failure ends here: a worker thread must not throw, and a failed backup must not stop the next.
                Outcome = BackupOutcome.Failed;
                Error = e.Message;
            }
            finally
            {
                Bytes = null;
            }
        }
    }
}
