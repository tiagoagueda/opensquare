using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Carries out a <see cref="ScreenStart.Plan"/> in Unity (#1220, #1268): moves the window to the chosen monitor
    /// first, waits for the move (it takes frames), then sets the window mode, resolution and refresh rate. Never
    /// called in the editor, and at start only when <see cref="ScreenStart.AtStart"/> says so (#908).
    /// </summary>
    public static class WindowScreen
    {
        static readonly List<DisplayInfo> s_Displays = new List<DisplayInfo>();
        static bool s_Moving;
        static ScreenStart.Plan? s_Queued;

        /// <summary>Raised once a plan is in force (after a move, too), so the settings page can list the new monitor's resolutions.</summary>
        public static event Action Changed;

        public static ScreenPlatform Platform
        {
            get
            {
                switch (Application.platform)
                {
                    case RuntimePlatform.WindowsPlayer:
                    case RuntimePlatform.WindowsEditor:
                        return ScreenPlatform.Windows;
                    case RuntimePlatform.OSXPlayer:
                    case RuntimePlatform.OSXEditor:
                        return ScreenPlatform.MacOS;
                    default:
                        return ScreenPlatform.Linux;
                }
            }
        }

        /// <summary>The connected monitors, in Unity's order (Windows, macOS and Linux players).</summary>
        public static IReadOnlyList<DisplayInfo> Displays()
        {
            s_Displays.Clear();
            Screen.GetDisplayLayout(s_Displays);
            return s_Displays;
        }

        /// <summary>The connected monitors' names, in Unity's order, for <see cref="ScreenStart.PickMonitor"/>.</summary>
        public static List<string> MonitorNames()
        {
            var names = new List<string>();
            foreach (DisplayInfo d in Displays()) names.Add(d.name ?? string.Empty);
            return names;
        }

        /// <summary>The monitor the window is on, by its place in <see cref="Displays"/>; -1 when not found.</summary>
        public static int CurrentMonitor()
        {
            DisplayInfo here = Screen.mainWindowDisplayInfo;
            IReadOnlyList<DisplayInfo> displays = Displays();
            for (int i = 0; i < displays.Count; i++)
            {
                if (displays[i].Equals(here)) return i;
            }

            return -1;
        }

        /// <summary>A monitor's label on the settings page: its name, numbered when two share it or it has none.</summary>
        public static string MonitorLabel(IReadOnlyList<string> names, int index)
        {
            string name = names[index];
            // TRANSLATORS: the name of a screen in the Monitor dropdown on the Graphics tab when the system gives it no name; {0} is its number (1, 2, 3...).
            if (string.IsNullOrWhiteSpace(name)) return Translations.T("Monitor {0}", index + 1);
            int same = 0;
            foreach (string n in names)
            {
                if (n == name) same++;
            }

            return same > 1 ? $"{name} ({index + 1})" : name;
        }

        /// <summary>The settings put in force at start (#1220): only when <see cref="ScreenStart.AtStart"/> says so, and only then are the monitors asked for.</summary>
        public static void ApplyAtStart(UserSettings settings)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            if (!ScreenStart.AtStart(arguments, Application.isBatchMode, settings.ScreenChoice, Platform, null).Applies) return;
            Apply(ScreenStart.AtStart(arguments, Application.isBatchMode, settings.ScreenChoice, Platform, MonitorNames()));
        }

        /// <summary>Puts <paramref name="plan"/> in force: the move to another monitor first, then mode, size and rate.</summary>
        public static void Apply(ScreenStart.Plan plan)
        {
            if (!plan.Applies) return;
            if (s_Moving)
            {
                s_Queued = plan; // the newest choice wins once the window has moved
                return;
            }

            if (plan.MonitorIndex >= 0)
            {
                IReadOnlyList<DisplayInfo> displays = Displays();
                if (plan.MonitorIndex < displays.Count)
                {
                    DisplayInfo target = displays[plan.MonitorIndex];
                    if (!target.Equals(Screen.mainWindowDisplayInfo))
                    {
                        // Relative to the monitor's top left; a full-screen window snaps to the corner and fills it.
                        var at = new Vector2Int(Math.Max(0, (target.width - Screen.width) / 2), Math.Max(0, (target.height - Screen.height) / 2));
                        AsyncOperation move = Screen.MoveMainWindowTo(in target, at);
                        if (move != null)
                        {
                            s_Moving = true;
                            move.completed += _ => Moved(plan);
                            return;
                        }
                    }
                }
            }

            SetMode(plan);
        }

        static void Moved(ScreenStart.Plan plan)
        {
            s_Moving = false;
            if (s_Queued is ScreenStart.Plan newer)
            {
                s_Queued = null;
                Apply(newer);
                return;
            }

            SetMode(plan); // never moves again: a move that did not land would loop
        }

        static void SetMode(ScreenStart.Plan plan)
        {
            switch (plan.Kind)
            {
                case ScreenStart.Kind.FullScreenAtSize:
                    SetSize(plan.Width, plan.Height, plan);
                    break;
                case ScreenStart.Kind.FullScreenNative:
                    Resolution native = NativeResolution();
                    SetSize(native.width, native.height, plan);
                    break;
                case ScreenStart.Kind.Windowed:
                    Screen.fullScreenMode = FullScreenMode.Windowed;
                    break;
                case ScreenStart.Kind.Maximized:
                    Screen.fullScreenMode = FullScreenMode.MaximizedWindow;
                    break;
            }

            Changed?.Invoke();
        }

        static void SetSize(int width, int height, ScreenStart.Plan plan)
        {
            FullScreenMode mode = plan.Mode == WindowMode.Exclusive ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow;
            if (plan.HasRefreshRate)
            {
                var rate = new RefreshRate { numerator = (uint)plan.RefreshNumerator, denominator = (uint)plan.RefreshDenominator };
                Screen.SetResolution(width, height, mode, rate);
            }
            else
            {
                Screen.SetResolution(width, height, mode);
            }
        }

        /// <summary>
        /// The monitor's own resolution: the largest it lists. <see cref="Screen.currentResolution"/> would keep a
        /// lower size exclusive full screen switched the monitor to.
        /// </summary>
        public static Resolution NativeResolution()
        {
            Resolution best = Screen.currentResolution;
            long area = 0;
            foreach (Resolution r in Screen.resolutions)
            {
                long a = (long)r.width * r.height;
                if (a > area)
                {
                    area = a;
                    best = r;
                }
            }

            return best;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Moving = false;
            s_Queued = null;
            Changed = null;
        }
    }
}
