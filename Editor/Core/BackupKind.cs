namespace BaviSceneBackup
{
    /// <summary>
    /// What a backup is a copy of. Written into the file's name as a word (<see cref="BackupName"/>), so the numbers
    /// here are never stored; the words never change once released.
    ///
    /// | Kind | Word in the name | A copy of |
    /// |---|---|---|
    /// | Saved | saved | The file as it is on disk |
    /// | Unsaved | unsaved | The open scene with changes not yet saved (the scene's own file is not touched) |
    /// | BeforeRestore | before-restore | The file as it was just before a backup was put back in its place |
    /// </summary>
    internal enum BackupKind
    {
        Saved = 0,
        Unsaved = 1,
        BeforeRestore = 2,
    }
}
