using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;

namespace BaviSceneBackup
{
    /// <summary>
    /// Whether anything happened in the editor: the user's input while Unity is the active application, or a change
    /// Unity reports. An open scene with unsaved changes is copied again only when something happened since its last
    /// copy (the owner, 2026-12-01: no copy after copy while the editor is left open and the user is away or busy
    /// elsewhere; but changes made in a short burst before leaving are still backed up).
    ///
    /// <see cref="Serial"/> goes up at each sign of activity; <see cref="BackupScheduler"/> remembers its value at a
    /// scene's last copy.
    ///
    /// | Sign | From |
    /// |---|---|
    /// | A change Unity records (Undo, the inspector, an object made or deleted), an undo or redo | `ObjectChangeEvents.changesPublished`, `Undo.undoRedoPerformed` |
    /// | Objects made, deleted, renamed or moved in the Hierarchy, also by a script | `EditorApplication.hierarchyChanged` |
    /// | A scene with nothing unsaved gets its first change | `EditorSceneManager.sceneDirtied` |
    /// | Mouse or keyboard input while Unity is the active application | Windows' time of the last input, looked at every two seconds |
    /// | The user comes to Unity, or leaves it | Unity becoming or ceasing to be the active application: seen at the two-second look, and told by Unity at once (`EditorApplication.focusChanged`), so a visit shorter than two seconds counts too |
    ///
    /// The signs are the editor's, not one scene's: any of them counts for every open scene with unsaved changes.
    ///
    /// Why not ask Unity "did the scene change?": it has no count to compare. A scene's unsaved mark stays as it is from
    /// the first change on, its internal number behind that mark stops moving once a tool marks the scene as changed
    /// without Undo, and a script can change a scene with no event at all (asked of 2022.3.22f1). Input is the sign
    /// that covers those: nothing changes a scene by hand without it.
    ///
    /// Not seen: a script that changes a scene on its own, with no event, while the user gives Unity no input. Such a
    /// change is in the next copy, made after the next sign. On macOS and Linux the time of the last input is not
    /// read: Unity being the active application counts as input there, so copies stop only once the user works elsewhere.
    /// </summary>
    internal static class EditorActivity
    {
        static bool _hooked, _wasActive;
        static uint _lastInput;

        /// <summary>Whether Unity is the active application now (a test puts its own answer in).</summary>
        internal static Func<bool> IsUnityActive = () => InternalEditorUtility.isApplicationActive;

        /// <summary>The system's time of the last mouse or keyboard input, or null where it cannot be read (a test puts its own in).</summary>
        internal static Func<uint?> LastInputTime = ReadLastInputTime;

        /// <summary>Goes up at each sign of activity. Starts above zero: after a script reload nothing is known, which counts as activity.</summary>
        public static int Serial { get; private set; } = 1;

        /// <summary>Something happened in the editor.</summary>
        public static void Note() => Serial++;

        /// <summary>Listens to Unity's own reports of change. Once, in an editor with a user.</summary>
        public static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            ObjectChangeEvents.changesPublished += Changed;
            Undo.undoRedoPerformed += Note;
            EditorApplication.hierarchyChanged += Note;
            EditorSceneManager.sceneDirtied += scene => Note();
            EditorApplication.focusChanged += focused => Note();
        }

        static void Changed(ref ObjectChangeEventStream stream) => Note();

        /// <summary>One look at the user, every two seconds: input in Unity since the last look, or coming to or leaving Unity.</summary>
        public static void Sample()
        {
            bool active = IsUnityActive();
            if (active != _wasActive)
            {
                // Leaving counts too: what the user did in the two seconds before switching away was not looked at yet.
                Note();
                InputSinceLastLook();   // the input that came with it is this sign's, not the next look's
            }
            else if (active && InputSinceLastLook()) Note();
            _wasActive = active;
        }

        /// <summary>Input since the last look taken while Unity was active. Where the time cannot be read: yes (the user counts as there).</summary>
        static bool InputSinceLastLook()
        {
            uint? time = LastInputTime();
            if (time == null) return true;
            if (time.Value == _lastInput) return false;
            _lastInput = time.Value;
            return true;
        }

#if UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct LastInputInfo
        {
            public uint Size;
            public uint Time;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LastInputInfo info);

        static uint? ReadLastInputTime()
        {
            var info = new LastInputInfo { Size = 8 };
            try
            {
                return GetLastInputInfo(ref info) ? info.Time : (uint?)null;
            }
            catch (Exception) { return null; }   // cannot tell: the user counts as there
        }
#else
        // The time of the last input is not read here: while Unity is the active application, the user counts as there.
        static uint? ReadLastInputTime() => null;
#endif

        /// <summary>Back to "nothing known yet", with the real readings (tests).</summary>
        internal static void ResetForTests()
        {
            Serial = 1;
            _wasActive = false;
            _lastInput = 0;
            IsUnityActive = () => InternalEditorUtility.isApplicationActive;
            LastInputTime = ReadLastInputTime;
        }
    }
}
