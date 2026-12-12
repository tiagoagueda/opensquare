using System;
using System.Globalization;
using OpenSquare.Core.Modding;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Writes two lines to the log, so a smoke test or the alpha bar run can
    /// read how long loading takes in a player (#1011): launch to menu, once,
    /// when the menu scene first loads, and menu to city, from the moment a
    /// city is asked for (<see cref="CityAsked"/>, a new game or a save) to
    /// the moment its scene loads. Each gives how many times the installed
    /// packages were opened (<see cref="InstalledPackages"/>) and the managed
    /// heap. Lines start with <see cref="Prefix"/>.
    /// </summary>
    public static class LoadTimings
    {
        public const string Prefix = "OpenSquare timing: ";

        /// <summary>The menu's scene (GameFlow.MenuScene, which this assembly cannot see).</summary>
        const string MenuScene = "Menu";

        static bool s_MenuSeen;
        static float s_CityAsked = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            s_MenuSeen = false;
            s_CityAsked = -1f;
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        /// <summary>A city is asked for from the menu: the menu-to-city time counts from here.</summary>
        public static void CityAsked() => s_CityAsked = Time.realtimeSinceStartup;

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            if (scene.name == MenuScene)
            {
                s_CityAsked = -1f;
                if (s_MenuSeen) return;
                s_MenuSeen = true;
                Write("launch to menu", Time.realtimeSinceStartup);
                return;
            }

            if (s_CityAsked >= 0f)
            {
                Write("menu to city", Time.realtimeSinceStartup - s_CityAsked);
                s_CityAsked = -1f;
            }
        }

        static void Write(string what, float seconds) =>
            Debug.Log(Prefix + Line(what, seconds, InstalledPackages.Opened, InstalledPackages.OpenedMilliseconds,
                Profiler.GetMonoHeapSizeLong(), GC.GetTotalMemory(false)));

        /// <summary>
        /// One line, the same on every machine: for example
        /// <c>launch to menu 4.21 s; packages opened 1 time (850 ms in all); managed heap 412 MB, 188 MB in use</c>.
        /// </summary>
        public static string Line(string what, float seconds, int opened, long openedMs, long heapBytes, long usedBytes) =>
            string.Format(CultureInfo.InvariantCulture,
                "{0} {1:0.00} s; packages opened {2} time{3} ({4} ms in all); managed heap {5} MB, {6} MB in use",
                what, seconds, opened, opened == 1 ? "" : "s", openedMs, heapBytes >> 20, usedBytes >> 20);
    }
}
