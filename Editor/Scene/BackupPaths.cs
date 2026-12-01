using System;
using System.IO;
using UnityEngine;

namespace BaviSceneBackup
{
    /// <summary>
    /// Where things are in a project. The backups are in "SceneBackups" beside Assets: outside Assets, so Unity
    /// imports none of it; not in Library or Temp, which users and Unity delete.
    /// </summary>
    internal static class BackupPaths
    {
        public const string StoreFolderName = "SceneBackups";

        static string _project;

        /// <summary>Tests put the store in a folder of their own.</summary>
        internal static string StoreRootOverride;

        /// <summary>The project folder (the one that has Assets). First read on the main thread.</summary>
        public static string ProjectRoot => _project ??= Path.GetDirectoryName(Application.dataPath);

        public static string StoreRoot => StoreRootOverride ?? Path.Combine(ProjectRoot, StoreFolderName);

        /// <summary>Work files (a scene's copy before it is compressed, a file on its way back): Unity's own Temp, emptied at exit.</summary>
        public static string TempFolder => Path.Combine(ProjectRoot, "Temp", "BaviSceneBackup");

        public static string Absolute(string assetPath) => Path.GetFullPath(Path.Combine(ProjectRoot, assetPath));

        /// <summary>Only files under Assets are backed up: a package's scenes and prefabs are its author's (NDM Framework loads its own preview scene from Packages).</summary>
        public static bool IsUserAsset(string assetPath) =>
            !string.IsNullOrEmpty(assetPath) && assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase);

        /// <summary>The category of an asset path by its extension, or null for any other file.</summary>
        public static BackupCategory? CategoryOf(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return null;
            if (assetPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) return BackupCategory.Scenes;
            if (assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return BackupCategory.Prefabs;
            return null;
        }

        public static string ExtensionOf(BackupCategory category) => category == BackupCategory.Prefabs ? "prefab" : "unity";
    }
}
