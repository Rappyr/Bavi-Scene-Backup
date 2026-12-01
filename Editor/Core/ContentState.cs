namespace BaviSceneBackup
{
    /// <summary>What <see cref="ContentCheck"/> found in a scene or prefab file.</summary>
    internal enum ContentState
    {
        Good = 0,
        /// <summary>No bytes at all.</summary>
        Empty = 1,
        /// <summary>It starts, or (a text file) ends, with zero bytes: what a write cut short by a power cut leaves.</summary>
        ZeroFilled = 2,
    }
}
