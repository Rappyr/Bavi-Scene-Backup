using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BaviSceneBackup
{
    /// <summary>
    /// Whether another tool would stop Unity from saving a scene as it is now. The package copies an open scene with
    /// Unity's save as copy, which does not ask the tools that guard a save (they are asked with the saved file's
    /// path, and a copy has none of theirs). So it asks here, before it copies: a scene a tool refuses to let Unity
    /// save must not be saved into a backup either.
    ///
    /// | Tool | It refuses when | Read, without referencing it |
    /// |---|---|---|
    /// | VRCFury | A VRCFury component in the scene failed to load (made by a newer VRCFury, or its data did not read): saving would write the scene with that component's settings gone | `VF.VRCFuryComponentExtensions.IsBroken(component)` on every `VF.Component.VRCFuryComponent` in the scene (VRCFury 1.1426; its own check before a save, `PreSaveVerifier`) |
    ///
    /// The scene's file on disk is still backed up; only the copy of the open scene is left out. Anything that cannot
    /// be read (a VRCFury that renamed these) counts as "no objection": an unknown tool must not stop the backups.
    /// </summary>
    internal static class SaveBlockers
    {
        public const string VrcfuryBroken = "a VRCFury component in the scene is broken";

        static bool _looked;
        static Type _furyComponent;
        static MethodInfo _furyIsBroken;

        /// <summary>Why the scene must not be saved as it is now, in the window's words, or null.</summary>
        public static string For(Scene scene)
        {
            if (!_looked)
            {
                _looked = true;
                _furyComponent = VrchatSdk.FindType("VF.Component.VRCFuryComponent", "VRCFury");
                Type extensions = VrchatSdk.FindType("VF.VRCFuryComponentExtensions", "VRCFury-Editor-Common");
                _furyIsBroken = extensions?.GetMethod("IsBroken", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            }
            return For(scene, _furyComponent, _furyIsBroken);
        }

        /// <summary>Tests put a stand-in for VRCFury's component and check in; null and null: look for the real ones again.</summary>
        internal static void UseForTests(Type component, MethodInfo isBroken)
        {
            _looked = component != null;
            _furyComponent = component;
            _furyIsBroken = isBroken;
        }

        /// <summary>The same, with the component type and its "is broken" method given (tests pass stand-ins).</summary>
        internal static string For(Scene scene, Type component, MethodInfo isBroken)
        {
            if (component == null || isBroken == null || !scene.IsValid() || !scene.isLoaded) return null;
            try
            {
                var arguments = new object[1];
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (Component c in root.GetComponentsInChildren(component, true))
                    {
                        if (c == null) continue;
                        arguments[0] = c;
                        if (isBroken.Invoke(null, arguments) is bool broken && broken) return VrcfuryBroken;
                    }
            }
            catch (Exception) { }   // shaped otherwise than expected: no objection, as far as can be told
            return null;
        }
    }
}
