using System;

namespace UnityEngine
{
    public enum RuntimePlatform { WindowsEditor = 7, WindowsPlayer = 2, Android = 11, LinuxPlayer = 13 }
    public static class Application
    {
        public static event Action onBeforeRender;
        public static bool isPlaying => true;
        public static bool isEditor => true;
        public static bool isFocused { get; set; } = true;
        public static bool isMobilePlatform => platform == RuntimePlatform.Android;
        public static bool runInBackground { get; set; }
        public static int targetFrameRate { get; set; } = -1;
        public static RuntimePlatform platform { get; set; } = RuntimePlatform.WindowsEditor;
        public static string persistentDataPath { get; set; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chum-fake-unity");
        public static string cloudProjectId => "";
        public static string version => "0.1";
        public static void Quit() { }
        internal static void RaiseBeforeRender() => onBeforeRender?.Invoke();
        internal static void ResetForTests() { onBeforeRender = null; }
    }
}
