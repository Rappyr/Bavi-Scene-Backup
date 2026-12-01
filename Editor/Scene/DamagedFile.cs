namespace BaviSceneBackup
{
    /// <summary>A scene or prefab whose file on disk is damaged (<see cref="ContentCheck"/>), as the window lists it.</summary>
    internal sealed class DamagedFile
    {
        public BackupCategory Category;
        public string Guid;
        public string AssetPath;
        public ContentState State;
    }
}
