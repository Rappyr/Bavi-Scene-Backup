namespace BaviSceneBackup
{
    /// <summary>What a status line says, which sets its color: gray while waiting or idle, plain when done, the warning color, red for an error.</summary>
    internal enum StatusKind
    {
        Waiting = 0,
        Done = 1,
        Warning = 2,
        Error = 3,
    }
}
