using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace BaviSceneBackup
{
    /// <summary>
    /// Puts a backup back. Nothing is lost by it: before the file is replaced, the file as it is now is backed up
    /// ("before-restore"), and so are the open scene's unsaved changes ("unsaved"). When either cannot be backed up,
    /// nothing is replaced. Those two copies are added to the file's backups and no backup is deleted for them: a
    /// restore never costs a backup, the one being put back least of all.
    ///
    /// | Action | Does |
    /// |---|---|
    /// | Restore | Replaces the scene or prefab file with the backup, and Unity loads it again. A file that was deleted comes back at its old path with its old GUID, so what referred to it finds it again |
    /// | Restore as Copy | Writes the backup as a new file beside the original; nothing is replaced |
    ///
    /// The file is written to a work file, flushed to the disk, then swapped in: a power cut during a restore leaves
    /// the old file or the new one. No other scene is closed or reloaded for it.
    /// </summary>
    internal static class BackupRestore
    {
        /// <summary>The asset path a set's backups go back to: where the file is now, else where it last was; empty when unknown.</summary>
        public static string TargetPath(BackupSet set)
        {
            if (set.IsUntitled) return string.Empty;
            string path = AssetDatabase.GUIDToAssetPath(set.Guid);
            if (!string.IsNullOrEmpty(path) && File.Exists(BackupPaths.Absolute(path))) return path;
            return IsSafeSourcePath(set.SourcePath, set.Category) ? set.SourcePath : string.Empty;
        }

        /// <summary>
        /// The path noted in a set's folder is only a note in a text file: before a file is written there, it must be a
        /// plain path under Assets, of the set's own kind of file, with no step up or out.
        /// </summary>
        internal static bool IsSafeSourcePath(string path, BackupCategory category)
        {
            if (string.IsNullOrEmpty(path) || !BackupPaths.IsUserAsset(path) || BackupPaths.CategoryOf(path) != category) return false;
            if (path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
            foreach (string part in path.Split('/'))
                if (part.Length == 0 || part == "." || part == "..") return false;
            return true;
        }

        /// <summary>Why <see cref="Restore"/> cannot run on this set right now, or null.</summary>
        public static string CannotRestore(BackupSet set)
        {
            string blocked = BackupGuards.Blocked(false);
            if (blocked != null) return "Not now: " + blocked + ".";
            if (PrefabStageUtility.GetCurrentPrefabStage() != null) return "Close Prefab Mode first.";
            string assetPath = TargetPath(set);
            if (string.IsNullOrEmpty(assetPath)) return "This backup has no file to go back to. Use Restore as Copy.";
            if (File.Exists(BackupPaths.Absolute(assetPath)) && AssetDatabase.AssetPathToGUID(assetPath) != set.Guid)
                return "Another file is at " + assetPath + " now. Use Restore as Copy.";
            if (set.Category == BackupCategory.Scenes)
            {
                // Unsaved changes are backed up before a restore. A scene another tool would not let Unity save cannot be:
                // nothing is replaced while that is so.
                Scene open = SceneManager.GetSceneByPath(assetPath);
                string objection = open.IsValid() && open.isLoaded && open.isDirty ? SaveBlockers.For(open) : null;
                if (objection != null)
                    return "The open scene has unsaved changes that cannot be backed up first (" + objection +
                        "). Close the scene without saving it, then restore.";
            }
            return null;
        }

        /// <summary>
        /// True when the backup is in the file's place. <paramref name="note"/>: why not, when false; when true, null or
        /// something the user must know (the file is back but the open scene could not be loaded again).
        /// </summary>
        public static bool Restore(BackupSet set, BackupEntry entry, DateTimeOffset now, out string note)
        {
            note = CannotRestore(set);
            if (note != null) return false;
            BackupWorker.Wait(10000);
            BackupScheduler.Drain();

            byte[] bytes;
            try { bytes = BackupStore.Read(entry); }
            catch (InvalidDataException e) { note = e.Message; return false; }

            string assetPath = TargetPath(set);
            string absolute = BackupPaths.Absolute(assetPath);
            bool existed = File.Exists(absolute);

            // 1. Keep what is there now: the file on disk, then the open scene's unsaved changes (the newer of the two).
            if (existed)
            {
                byte[] current;
                try { current = File.ReadAllBytes(absolute); }
                catch (IOException e) { note = "The file as it is now could not be read: " + e.Message; return false; }
                catch (UnauthorizedAccessException e) { note = "The file as it is now could not be read: " + e.Message; return false; }
                if (!Keep(set, assetPath, current, now, BackupKind.BeforeRestore, out note)) return false;
            }
            if (set.Category == BackupCategory.Scenes)
            {
                Scene open = SceneManager.GetSceneByPath(assetPath);
                if (open.IsValid() && open.isLoaded && open.isDirty)
                {
                    byte[] unsaved = SceneCopy.Copy(open, out string copyError);
                    if (unsaved == null) { note = "Nothing was replaced: the open scene's unsaved changes could not be backed up first. " + copyError; return false; }
                    if (!Keep(set, assetPath, unsaved, now.AddSeconds(1), BackupKind.Unsaved, out note)) return false;
                }
            }

            // 2. The backup takes the file's place. A file that is gone gets its .meta first: with the file there and no
            //    .meta, Unity would give it a new GUID, and what referred to it would not find it.
            string metaWritten = null;
            try
            {
                if (!existed) metaWritten = WriteMetaIfMissing(absolute, set);
                WriteInPlace(absolute, bytes);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (metaWritten != null && !File.Exists(absolute)) TryDelete(metaWritten);   // no .meta without its file
                note = "The file could not be written: " + e.Message;
                return false;
            }

            // 3. Unity reads it again.
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            note = set.Category == BackupCategory.Scenes ? Reload(assetPath) : null;
            BackupScheduler.Restored(set.Guid);
            BackupCatalog.Invalidate();
            return true;
        }

        /// <summary>
        /// Backs up <paramref name="bytes"/> before a restore, deleting nothing for it. False (with the reason) only when
        /// the write failed; damaged content is not worth keeping.
        /// </summary>
        static bool Keep(BackupSet set, string assetPath, byte[] bytes, DateTimeOffset time, BackupKind kind, out string error)
        {
            error = null;
            BackupJob job = BackupScheduler.NewJob(set.Category, set.Guid, assetPath, bytes, time, kind);
            job.PruneAfter = false;
            job.Run();
            if (job.Outcome != BackupOutcome.Failed) return true;
            error = "Nothing was replaced: what is there now could not be backed up first. " + job.Error;
            return false;
        }

        /// <summary>
        /// Writes the backup as a new asset at <paramref name="assetPath"/> (a path no file has yet) and returns true.
        /// </summary>
        public static bool RestoreAsCopy(BackupEntry entry, string assetPath, out string error)
        {
            error = BackupGuards.Blocked(false);
            if (error != null) { error = "Not now: " + error + "."; return false; }
            if (!BackupPaths.IsUserAsset(assetPath)) { error = "The copy must be under Assets."; return false; }
            string absolute = BackupPaths.Absolute(assetPath);
            if (File.Exists(absolute)) { error = "A file is at " + assetPath + " already."; return false; }
            try
            {
                byte[] bytes = BackupStore.Read(entry);
                WriteInPlace(absolute, bytes);
            }
            catch (InvalidDataException e) { error = e.Message; return false; }
            catch (IOException e) { error = "The copy could not be written: " + e.Message; return false; }
            catch (UnauthorizedAccessException e) { error = "The copy could not be written: " + e.Message; return false; }
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return true;
        }

        /// <summary>A free asset path for a copy of a backup: beside the original, named with the backup's date and time.</summary>
        public static string SuggestCopyPath(BackupSet set, BackupEntry entry)
        {
            string original = TargetPath(set);
            string folder = "Assets", name = BackupStore.UntitledFolder;
            if (!string.IsNullOrEmpty(original))
            {
                name = Path.GetFileNameWithoutExtension(original);
                string parent = Path.GetDirectoryName(original)?.Replace('\\', '/');
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(BackupPaths.Absolute(parent))) folder = parent;
            }
            string stamp = entry.Time.DateTime.ToString("yyyy-MM-dd HH-mm", System.Globalization.CultureInfo.InvariantCulture);
            return AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + " (Backup " + stamp + ")." + entry.Extension);
        }

        /// <summary>Writes the bytes to a work file, flushes it to the disk, and swaps it into place. Missing folders are made.</summary>
        static void WriteInPlace(string absolute, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            Directory.CreateDirectory(BackupPaths.TempFolder);
            string temp = Path.Combine(BackupPaths.TempFolder, "restore-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                try
                {
                    if (File.Exists(absolute)) File.Replace(temp, absolute, null);
                    else File.Move(temp, absolute);
                }
                catch (IOException)
                {
                    // Temp on another drive than Assets, or the file held open: write over it. What it held is backed up already.
                    File.Copy(temp, absolute, true);
                }
            }
            finally
            {
                TryDelete(temp);
            }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// A deleted file comes back with the GUID it had: its .meta is written (and its path returned) when none is
        /// there and no other asset has the GUID. Without it Unity would give the file a new GUID, and every scene that
        /// used the prefab would show it as missing.
        /// </summary>
        static string WriteMetaIfMissing(string absolute, BackupSet set)
        {
            string meta = absolute + ".meta";
            if (set.Guid.Length != 32 || File.Exists(meta)) return null;
            string holder = AssetDatabase.GUIDToAssetPath(set.Guid);
            if (!string.IsNullOrEmpty(holder) && File.Exists(BackupPaths.Absolute(holder))) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            string importer = set.Category == BackupCategory.Prefabs ? "PrefabImporter" : "DefaultImporter";
            string text = "fileFormatVersion: 2\nguid: " + set.Guid + "\n" + importer + ":\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";
            File.WriteAllText(meta, text, new UTF8Encoding(false));
            return meta;
        }

        /// <summary>
        /// A scene some tool keeps loaded out of sight (NDM Framework's preview scene: a sub scene from Packages). Such a
        /// scene is its tool's to open and close; every other scene in the Hierarchy is the user's and is left as it is.
        /// </summary>
        static bool IsHiddenHelper(Scene scene) =>
            scene.isSubScene && !string.IsNullOrEmpty(scene.path) && !BackupPaths.IsUserAsset(scene.path);

        /// <summary>
        /// Loads the scene again from its file, where it is in the Hierarchy. No other scene is closed: not one from a
        /// package, not one never saved, not one that is listed without being loaded. Returns null, or what the user
        /// must know when the scene could not be loaded again.
        /// </summary>
        static string Reload(string assetPath)
        {
            Scene scene = SceneManager.GetSceneByPath(assetPath);
            if (!scene.IsValid() || !scene.isLoaded) return null;

            var before = new List<Scene>();
            var after = new List<Scene>();
            bool passed = false, anotherIsLoaded = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (other == scene) { passed = true; continue; }
                if (other.isLoaded) anotherIsLoaded = true;
                if (IsHiddenHelper(other)) continue;
                (passed ? after : before).Add(other);
            }

            // Alone in the Hierarchy (but for hidden helper scenes, which their tools open again): open it as the user would.
            if (before.Count == 0 && after.Count == 0)
            {
                EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Single);
                return null;
            }

            bool wasActive = SceneManager.GetActiveScene() == scene;
            if (anotherIsLoaded && EditorSceneManager.CloseScene(scene, true))
            {
                Scene again = EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Additive);
                if (after.Count > 0 && after[0].IsValid()) EditorSceneManager.MoveSceneBefore(again, after[0]);
                if (wasActive) SceneManager.SetActiveScene(again);
                return null;
            }

            // It is the only scene loaded: Unity closes no last loaded scene. The others are listed without being loaded,
            // so they have nothing unsaved: the scene is opened alone and they are listed again, in their order.
            foreach (Scene other in before) if (other.isLoaded) return CouldNotReload;
            foreach (Scene other in after) if (other.isLoaded) return CouldNotReload;
            var pathsBefore = before.ConvertAll(s => s.path);
            var pathsAfter = after.ConvertAll(s => s.path);
            EditorSceneManager.OpenScene(assetPath, OpenSceneMode.Single);
            Scene alone = SceneManager.GetSceneByPath(assetPath);
            foreach (string path in pathsBefore)
            {
                Scene listed = EditorSceneManager.OpenScene(path, OpenSceneMode.AdditiveWithoutLoading);
                EditorSceneManager.MoveSceneBefore(listed, alone);
            }
            foreach (string path in pathsAfter) EditorSceneManager.OpenScene(path, OpenSceneMode.AdditiveWithoutLoading);
            return null;
        }

        const string CouldNotReload =
            "The file is restored, but the open scene could not be loaded again. Close the scene without saving it, then open it.";
    }
}
