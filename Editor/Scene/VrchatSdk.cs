using System;
using System.Collections;
using System.Reflection;

namespace BaviSceneBackup
{
    /// <summary>
    /// Whether the VRChat SDK is building or uploading right now, read from its control panel without referencing the
    /// SDK (the package installs alone). During a build the scene has a temporary copy of the avatar in it, and the
    /// SDK saves a temporary prefab: neither belongs in a backup. The owner asked for backups to wait through both.
    ///
    /// | Read | From (VRChat SDK 3.10) |
    /// |---|---|
    /// | The open control panel | `VRCSdkControlPanel.window` (a static field; the class has no namespace) |
    /// | Its builders | its private field `_sdkBuilders` |
    /// | A builder's state | the builder's `BuildState` ("Building") and `UploadState` ("Uploading") |
    /// | Building for several platforms | `VRC.SDKBase.VRCMultiPlatformBuild.MPBState` (anything but "Idle") |
    ///
    /// No control panel open means no build: the SDK builds only from it. Anything that cannot be read (an SDK that
    /// renamed these) counts as not building: an unknown SDK must not stop every backup.
    /// </summary>
    internal static class VrchatSdk
    {
        public const string Building = "VRChat build", Uploading = "VRChat upload";

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static bool _looked;
        static Type _panel, _multiPlatform;

        /// <summary>"VRChat build", "VRChat upload", or null when the SDK is idle or not installed.</summary>
        public static string Busy()
        {
            if (!_looked)
            {
                _looked = true;
                _panel = FindType("VRCSdkControlPanel", "VRC.SDKBase.Editor");
                _multiPlatform = FindType("VRC.SDKBase.VRCMultiPlatformBuild", "VRC.SDKBase.Editor");
            }
            return Busy(_panel, _multiPlatform);
        }

        /// <summary>The same, on the given types (tests pass stand-ins).</summary>
        internal static string Busy(Type panel, Type multiPlatform)
        {
            try
            {
                if (panel != null)
                {
                    object window = panel.GetField("window", Any)?.GetValue(null);
                    // Unity's "null" for a closed window is a destroyed object: Equals(null) is true for it.
                    if (window != null && !window.Equals(null) && panel.GetField("_sdkBuilders", Any)?.GetValue(window) is IEnumerable builders)
                    {
                        foreach (object builder in builders)
                        {
                            if (builder == null) continue;
                            if (StateIs(builder, "BuildState", "Building")) return Building;
                            if (StateIs(builder, "UploadState", "Uploading")) return Uploading;
                        }
                    }
                }
                if (multiPlatform != null)
                {
                    object state = multiPlatform.GetProperty("MPBState", Any)?.GetValue(null);
                    if (state != null && state.ToString() != "Idle") return Building;
                }
            }
            catch (Exception) { }   // an SDK shaped otherwise: not building, as far as can be told
            return null;
        }

        static bool StateIs(object builder, string property, string value) =>
            builder.GetType().GetProperty(property, Any)?.GetValue(builder)?.ToString() == value;

        /// <summary>The type of that full name, from the named assembly when it is loaded, else from any.</summary>
        internal static Type FindType(string fullName, string preferredAssembly)
        {
            Type other = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type;
                try { type = assembly.GetType(fullName, false); }
                catch (Exception) { continue; }
                if (type == null) continue;
                if (assembly.GetName().Name == preferredAssembly) return type;
                other ??= type;
            }
            return other;
        }
    }
}
