// Stand-ins for UnityEngine attributes used by otherwise Unity-free files, so
// they compile as plain .NET. Only used by DotNet/; Unity never sees this file.
// Keep it to attributes, plain values and shipped data files; anything with real engine behaviour
// means the file is not Unity-free and should stay out of OpenSquare.Pure.
using System;
using System.IO;

namespace UnityEngine
{
    public enum RuntimeInitializeLoadType
    {
        AfterSceneLoad,
        BeforeSceneLoad,
        AfterAssembliesLoaded,
        BeforeSplashScreen,
        SubsystemRegistration,
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    /// <summary>Paths under the temp folder, so path helpers have something to combine.</summary>
    public static class Application
    {
        public static string streamingAssetsPath => Path.Combine(Path.GetTempPath(), "OpenSquare.Pure", "StreamingAssets");
        public static string persistentDataPath => Path.Combine(Path.GetTempPath(), "OpenSquare.Pure", "PersistentData");
    }

    /// <summary>A file of <c>Resources</c>, as its bytes.</summary>
    public sealed class TextAsset
    {
        public byte[] bytes;
    }

    /// <summary>The shipped data tables (<c>Resources/Data/*.bytes</c>) the test project copies beside the tests; null for others.</summary>
    public static class Resources
    {
        public static T Load<T>(string path) where T : class
        {
            string file = Path.Combine(AppContext.BaseDirectory, "Resources", path + ".bytes");
            return File.Exists(file) ? new TextAsset { bytes = File.ReadAllBytes(file) } as T : null;
        }
    }
}
