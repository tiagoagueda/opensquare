using System;
using System.Runtime.InteropServices;
using OpenSquare.Core.Setup;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Keeps a plain launch to one copy of the game per profile (#1026, <see cref="SingleInstance"/>):
    /// a second one brings the running window forward and quits before anything is read or written.
    /// Not in the editor.
    /// </summary>
    static class SingleInstanceGuard
    {
        static SingleInstance s_Claim;

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
#endif
        static void Claim()
        {
            if (!SingleInstance.Applies(Environment.GetCommandLineArgs(), Application.isBatchMode)) return;
            int self = System.Diagnostics.Process.GetCurrentProcess().Id;
            s_Claim = SingleInstance.TryClaim(Application.persistentDataPath, self, out int holder);
            if (s_Claim != null)
            {
                Application.quitting += () => s_Claim?.Dispose();
                return;
            }

            Debug.Log("OpenSquare is already running" + (holder > 0 ? " (process " + holder + ")" : string.Empty) + ": bringing it forward and closing this copy (#1026).");
            BringForward(holder);
            Application.Quit();
        }

        const int SwRestore = 9;

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);

        static void BringForward(int pid)
        {
            if (pid <= 0 || Application.platform != RuntimePlatform.WindowsPlayer) return;
            try
            {
                using var other = System.Diagnostics.Process.GetProcessById(pid);
                IntPtr window = other.MainWindowHandle;
                if (window == IntPtr.Zero) return;
                if (IsIconic(window)) ShowWindow(window, SwRestore);
                SetForegroundWindow(window);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is DllNotFoundException
                                      || e is EntryPointNotFoundException || e is NotSupportedException || e is System.ComponentModel.Win32Exception)
            {
                // Gone already, or not Windows after all: quitting is enough.
            }
        }
    }
}
