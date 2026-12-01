namespace BaviSceneBackup
{
    /// <summary>How a <see cref="BackupJob"/> ended.</summary>
    internal enum BackupOutcome
    {
        NotRun = 0,
        /// <summary>A new backup was written.</summary>
        Written = 1,
        /// <summary>The file's set already has this content: no copy was made.</summary>
        Unchanged = 2,
        /// <summary>The content is damaged (<see cref="ContentCheck"/>): it was not backed up.</summary>
        Damaged = 3,
        /// <summary>The backup could not be written; <see cref="BackupJob.Error"/> says why.</summary>
        Failed = 4,
    }
}
