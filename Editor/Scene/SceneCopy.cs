using System;
using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace BaviSceneBackup
{
    /// <summary>
    /// The open scene as it is now, unsaved changes included, as the bytes a save would write: Unity saves a copy of
    /// it into the project's Temp folder, and the copy is read and deleted. The scene's own file, its path and its
    /// unsaved mark stay as they are (checked in Unity 2022.3.22f1: a copy of a scene with no unsaved change is
    /// byte for byte its file).
    ///
    /// Unity raises its scene-saving events for the copy too. <see cref="Copying"/> is true meanwhile, so the package's
    /// own hooks do not take the copy for the user's save.
    /// </summary>
    internal static class SceneCopy
    {
        public static bool Copying { get; private set; }

        /// <summary>How many copies were made since the scripts were loaded (a test counts the work the timer does).</summary>
        internal static int Count { get; private set; }

        /// <summary>The scene's bytes, or null when Unity could not save the copy (<paramref name="error"/> says why).</summary>
        public static byte[] Copy(Scene scene, out string error)
        {
            error = null;
            string relative = "Temp/BaviSceneBackup/copy-" + Guid.NewGuid().ToString("N") + ".unity";
            string absolute = BackupPaths.Absolute(relative);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(absolute));
                bool saved;
                Count++;
                Copying = true;
                try { saved = EditorSceneManager.SaveScene(scene, relative, true); }
                finally { Copying = false; }
                if (!saved || !File.Exists(absolute))
                {
                    error = "Unity could not save a copy of the scene.";
                    return null;
                }
                return File.ReadAllBytes(absolute);
            }
            catch (IOException e) { error = e.Message; return null; }
            catch (UnauthorizedAccessException e) { error = e.Message; return null; }
            finally
            {
                try { if (File.Exists(absolute)) File.Delete(absolute); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
