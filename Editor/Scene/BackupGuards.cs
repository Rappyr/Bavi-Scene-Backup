using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BaviSceneBackup
{
    /// <summary>
    /// When no backup is made, and the words the window shows for it ("Waiting: Play Mode"). The owner asked for
    /// these checks (2026-12-01): Play Mode, compiling, a VRChat upload in progress. A backup that had to wait is made
    /// as soon as the editor is free again.
    ///
    /// | State | Why a backup waits |
    /// |---|---|
    /// | Play Mode, or entering or leaving it | The scene holds the running game's objects, and build tools have changed the avatar |
    /// | Scripts compiling | The scripts are reloaded at its end, which would stop a backup half way |
    /// | Assets importing | Files are changing |
    /// | A player build | Unity is busy with the scene |
    /// | A VRChat build or upload | <see cref="VrchatSdk"/> |
    /// | A mouse button held on a control, a field being typed in | The user is in the middle of something: no pause now. A minute at most (<see cref="BackupScheduler"/>): a search field left with the cursor in it must not stop the backups |
    /// | Prefab Mode (a scene copy only) | The scene is shown as the prefab's surroundings; files are still copied |
    /// | Another tool would not let the scene be saved (a scene copy only) | <see cref="SaveBlockers"/>: a broken VRCFury component; files are still copied |
    /// </summary>
    internal static class BackupGuards
    {
        /// <summary>
        /// Why nothing is backed up right now, in the window's words, or null when a backup may run.
        /// <paramref name="includeMouse"/> false: for what the user asked for with a click (the click itself holds the mouse).
        /// </summary>
        public static string Blocked(bool includeMouse = true)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode";
            if (EditorApplication.isCompiling) return "scripts are compiling";
            if (EditorApplication.isUpdating) return "assets are importing";
            if (BuildPipeline.isBuildingPlayer) return "a build is running";
            string vrchat = VrchatSdk.Busy();
            if (vrchat != null) return vrchat;
            if (includeMouse && GUIUtility.hotControl != 0) return MouseHeld;
            if (includeMouse && EditorGUIUtility.editingTextField) return Typing;
            return null;
        }

        /// <summary>The two states that are the user's hands, not the editor's work: the timer waits for them a minute at most.</summary>
        public const string MouseHeld = "a mouse button is held", Typing = "a field is being typed in";

        /// <summary>Why the open scene is not copied right now (its file on disk still may be), or null.</summary>
        public static string BlockedForSceneCopy() =>
            PrefabStageUtility.GetCurrentPrefabStage() != null ? "Prefab Mode" : null;

        /// <summary>
        /// A save Unity makes now is not the user's: a VRChat build's temporary prefab, or a save in Play Mode.
        /// Such a file is not taken into the backups.
        /// </summary>
        public static bool SaveIsNotTheUsers() =>
            EditorApplication.isPlayingOrWillChangePlaymode || VrchatSdk.Busy() != null;
    }
}
