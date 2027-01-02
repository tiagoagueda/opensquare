using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Developer switch <c>-osuiscript file</c> (issue #619): plays a script of
    /// HUD actions in a player, the way a person would. Buttons are found by
    /// name (a tool's or option's id) and clicked with the same event a click
    /// sends, so their lock and "ask the state" rules apply; on the map, a
    /// virtual mouse and keyboard feed the Input System, so the tools read
    /// them exactly as they read a real mouse. The console is never opened.
    ///
    /// Each step and its outcome (done, refused with the reason shown at the
    /// cursor, greyed, missing) is written to a report, by default the script's
    /// path with ".report.txt"; <c>-osuireport file</c> chooses another. The
    /// script's language is in docs/UI.md, "Scripted HUD runs".
    /// </summary>
    public sealed partial class HudScript : MonoBehaviour
    {
        string m_Path;
        string m_ReportPath;
        readonly StringBuilder m_Report = new StringBuilder();
        readonly List<string> m_Refusals = new List<string>();
        Mouse m_Mouse;
        Keyboard m_Keyboard;
        Vector2 m_Pointer;
        float3 m_Origin;
        float m_Yaw = 20f;
        float m_Distance = 400f;
        int m_Failures;

        /// <summary>What the run is doing now, for the banner (issue #889); null hides it (while a screenshot is taken).</summary>
        string m_Now;

        /// <summary>How far a waiting step has got ("day 12 of 90"), for the banner.</summary>
        static string s_Progress;
        GUIStyle m_BannerStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string path = DevCommandLine.Value("-osuiscript");
            if (path == null)
            {
                return;
            }

            var go = new GameObject("HudScript");
            DontDestroyOnLoad(go);
            HudScript script = go.AddComponent<HudScript>();
            script.m_Path = path;
            script.m_ReportPath = DevCommandLine.Value("-osuireport") ?? Path.ChangeExtension(path, ".report.txt");
        }

        IEnumerator Start()
        {
            // A run must go on when the window is not in front, and the virtual devices must stay enabled then.
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            m_Mouse = InputSystem.AddDevice<Mouse>("HudScriptMouse");
            m_Keyboard = InputSystem.AddDevice<Keyboard>("HudScriptKeyboard");
            SentCommands.RefusalRaised += OnRefusal;

            string[] lines;
            try
            {
                lines = File.ReadAllLines(m_Path);
            }
            catch (Exception e)
            {
                Debug.LogError($"OpenSquare: HUD script {m_Path} cannot be read: {e.Message}");
                Application.Quit(2);
                yield break;
            }

            Log($"# HUD script {m_Path}, {DateTime.Now:yyyy-MM-dd HH:mm}");
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                if (line.StartsWith("note ", StringComparison.Ordinal))
                {
                    Log("");
                    Log("## " + line.Substring(5));
                    continue;
                }

                // A watcher sees what the run is doing, and that a long wait is not a hang (issue #889); never in a screenshot.
                s_Progress = null;
                m_Now = line.StartsWith("shot", StringComparison.Ordinal) ? null : $"Scripted run, step {i + 1} of {lines.Length}: {line}";
                m_Refusals.Clear();
                var outcome = new Outcome();
                IEnumerator step = null;
                try
                {
                    step = Step(Split(line), outcome);
                }
                catch (Exception e)
                {
                    outcome.Fail("bad step: " + e.Message);
                }

                if (step != null)
                {
                    yield return RunWithLimit(step, outcome, StepLimitSeconds(Split(line)));
                }

                // Refusals arrive when the command applies, a few frames on.
                for (int f = 0; f < 10 && !outcome.Quit; f++) yield return null;
                // "Proposed: ..." is not a refusal: the step was taken and waits for a vote (reports run in English).
                List<string> proposed = m_Refusals.Where(r => r.StartsWith("Proposed:", StringComparison.Ordinal)).Distinct().ToList();
                List<string> refused = m_Refusals.Where(r => !r.StartsWith("Proposed:", StringComparison.Ordinal)).Distinct().ToList();
                string refusals = (proposed.Count > 0 ? " | proposed: " + string.Join(" / ", proposed) : string.Empty)
                    + (refused.Count > 0 ? " | refused: " + string.Join(" / ", refused) : string.Empty);
                if (refused.Count > 0 && outcome.Status == "ok") outcome.Status = "REFUSED";
                if (outcome.Status != "ok") m_Failures++;
                Log($"{i + 1,4} {outcome.Status,-8} {line}{(outcome.Detail != null ? " | " + outcome.Detail : string.Empty)}{refusals}");
                if (outcome.Quit)
                {
                    break;
                }
            }

            m_Now = null;
            Log("");
            Log($"# {m_Failures} step(s) not ok");
            Debug.Log($"OpenSquare: HUD script done, {m_Failures} step(s) not ok, report {m_ReportPath}");
            SentCommands.RefusalRaised -= OnRefusal;
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(m_Failures == 0 ? 0 : 1);
        }

        void OnRefusal(string why) => m_Refusals.Add(why);

        /// <summary>The banner along the top while a script runs (issue #889): the step, and how far a wait has got.</summary>
        void OnGUI()
        {
            if (m_Now == null || Event.current.type != EventType.Repaint) return;
            m_BannerStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 14, wordWrap = false };
            string text = s_Progress == null ? m_Now : m_Now + "  (" + s_Progress + ")";
            GUI.Box(new Rect(Screen.width * 0.2f, 2f, Screen.width * 0.6f, 26f), text, m_BannerStyle);
        }

        void Log(string line)
        {
            m_Report.AppendLine(line);
            try
            {
                File.WriteAllText(m_ReportPath, m_Report.ToString());
            }
            catch (IOException)
            {
                // The report is rewritten at the next step.
            }
        }

        sealed class Outcome
        {
            public string Status = "ok";
            public string Detail;
            public bool Quit;

            /// <summary>What the step last waited on, for the message when it runs out of time (issue #995).</summary>
            public string Waiting;

            public void Fail(string why, string status = "FAIL")
            {
                Status = status;
                Detail = why;
            }
        }

        /// <summary>The longest a step may take in real time before the run gives up on it (issue #995): its own limit, and a margin.</summary>
        const float LimitMargin = 30f;

        /// <summary>A step with no limit of its own, such as a click, a camera move or a picture: far longer than any of them takes.</summary>
        const float DefaultStepLimit = 300f;

        /// <summary>
        /// How long a step may take, in real seconds: the limit a waiting step names (or its default) plus a margin, so the step's
        /// own limit and its own message come first; <see cref="DefaultStepLimit"/> for every other step. A step that goes past it
        /// has hung (it waits on something that never happens), and the run fails it and goes on instead of waiting for ever.
        /// </summary>
        public static float StepLimitSeconds(string[] w)
        {
            if (w == null || w.Length == 0) return DefaultStepLimit;
            float own;
            switch (w[0])
            {
                case "wait": own = Arg(w, 1, 0f); break;
                case "waitcity": own = 600f; break;
                case "wait-days": own = Arg(w, 2, 300f); break;
                case "wait-roads": own = Arg(w, 1, 300f); break;
                case "wait-people": own = Arg(w, 2, 300f); break;
                case "wait-import": own = Arg(w, 1, 1800f); break;
                case "ride": own = Arg(w, 3, RideWait); break;
                case "expect-evacuate":
                case "expect-notices-placed": own = Arg(w, 2, 120f); break;
                default: own = 0f; break;
            }

            return own > 0f ? own + LimitMargin : DefaultStepLimit;
        }

        static float Arg(string[] w, int at, float fallback) =>
            w.Length > at && float.TryParse(w[at], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0f && !float.IsInfinity(v) ? v : fallback;

        /// <summary>
        /// Runs a step with a time limit (issue #995). The step runs as its own coroutine and this one watches the clock, so a step
        /// stuck on something that never comes (a yield that never returns, a state that never changes) is stopped and fails with a
        /// message that names what it waited on, instead of ending the run's progress for ever.
        /// </summary>
        IEnumerator RunWithLimit(IEnumerator step, Outcome outcome, float limit)
        {
            bool done = false;
            Coroutine running = StartCoroutine(Flag(RunGuarded(step, outcome), () => done = true));
            float began = Time.realtimeSinceStartup;
            while (!done)
            {
                if (Time.realtimeSinceStartup - began > limit)
                {
                    StopCoroutine(running);
                    outcome.Fail($"no end after {limit:0} s, given up" + (outcome.Waiting != null ? " (waiting on " + outcome.Waiting + ")" : string.Empty));
                    yield break;
                }

                yield return null;
            }
        }

        static IEnumerator Flag(IEnumerator inner, Action finished)
        {
            while (inner.MoveNext()) yield return inner.Current;
            finished();
        }

        /// <summary>Runs a step's coroutine, turning an exception into a failed step instead of stopping the run.</summary>
        static IEnumerator RunGuarded(IEnumerator step, Outcome outcome)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(step);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }

                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    outcome.Fail(e.GetType().Name + ": " + e.Message);
                    yield break;
                }

                if (current is IEnumerator nested) stack.Push(nested);
                else
                {
                    outcome.Waiting = current?.GetType().Name ?? "the next frame";
                    yield return current;
                }
            }
        }

        static string[] Split(string line)
        {
            // Words, or "quoted text" as one.
            var words = new List<string>();
            var word = new StringBuilder();
            bool quoted = false;
            foreach (char c in line)
            {
                if (c == '"') { quoted = !quoted; continue; }
                if (char.IsWhiteSpace(c) && !quoted)
                {
                    if (word.Length > 0) { words.Add(word.ToString()); word.Clear(); }
                    continue;
                }

                word.Append(c);
            }

            if (word.Length > 0) words.Add(word.ToString());
            return words.ToArray();
        }

        static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        IEnumerator Step(string[] w, Outcome outcome)
        {
            switch (w[0])
            {
                case "wait":
                    return Wait(F(w[1]));
                case "waitcity":
                    return WaitCity(outcome);
                case "wait-days":
                    return WaitDays(int.Parse(w[1], CultureInfo.InvariantCulture), w.Length > 2 ? F(w[2]) : 300f, outcome);
                case "wait-roads":
                    return WaitRoads(w.Length > 1 ? F(w[1]) : 300f, outcome);
                case "wait-people":
                    return WaitPeople(int.Parse(w[1], CultureInfo.InvariantCulture), w.Length > 2 ? F(w[2]) : 300f, outcome);
                case "press":
                    return Press(w[1], outcome);
                case "tool":
                    return Tool(w[1], outcome);
                case "option":
                    return Option(w[1], outcome);
                case "camera":
                {
                    int at = 1;
                    float3 focus = Point(w, ref at);
                    return Camera(focus, w.Length > at ? F(w[at]) : m_Distance, w.Length > at + 1 ? F(w[at + 1]) : m_Yaw);
                }
                case "walk":
                    return Walk(F(w[1]), outcome);
                case "ride":
                {
                    int at = 1;
                    float3 towards = Point(w, ref at);
                    return Ride(towards, Arg(w, at, RideWait), outcome);
                }
                case "click":
                case "rclick":
                {
                    int at = 1;
                    return Click(Point(w, ref at), outcome, w[0] == "rclick");
                }
                case "drag":
                {
                    int at = 1;
                    float3 from = Point(w, ref at);
                    return Drag(from, Point(w, ref at), outcome);
                }
                case "key":
                    return Key(w[1], outcome);
                case "set":
                    Set(w[1], string.Join(" ", w.Skip(2)), outcome);
                    return null;
                case "expect-works":
                    ExpectWorks(w[1], outcome);
                    return null;
                case "expect-count":
                    ExpectCount(w[1], int.Parse(w[2], CultureInfo.InvariantCulture), outcome);
                    return null;
                case "expect-tool":
                    ExpectTool(w[1], outcome);
                    return null;
                case "expect-permits":
                    ExpectPermits(w[1], int.Parse(w[2], CultureInfo.InvariantCulture), outcome);
                    return null;
                case "expect-firms":
                    ExpectFirms(w[1], int.Parse(w[2], CultureInfo.InvariantCulture), outcome);
                    return null;
                case "expect-evacuations":
                    ExpectEvacuations(int.Parse(w[1], CultureInfo.InvariantCulture), outcome);
                    return null;
                case "expect-served":
                    ExpectServed(w[1], w.Length > 2 ? int.Parse(w[2], CultureInfo.InvariantCulture) : 1, outcome);
                    return null;
                case "heights":
                    Heights(F(w[1]), F(w[2]), F(w[3]), F(w[4]), F(w[5]), w[6], outcome);
                    return null;
                case "dump":
                    Dump(w[1], outcome);
                    return null;
                case "expect-zone":
                {
                    int at = 1;
                    float3 point = Point(w, ref at);
                    ExpectZone(point, w[at], outcome);
                    return null;
                }
                case "economy":
                    EconomyNow(outcome);
                    return null;
                case "plots":
                {
                    int at = 1;
                    float3 point = Point(w, ref at);
                    Plots(point, at < w.Length ? F(w[at]) : 150f, outcome);
                    return null;
                }
                case "git-check":
                    GitCheck(outcome);
                    return null;
                case "lines":
                    LinesNow(outcome);
                    return null;
                case "asks":
                    Asks(outcome);
                    return null;
                case "console":
                    // A console command, as typed there: what it prints goes into the report on one line (#1679).
                    outcome.Detail = GameConsole.Run(string.Join(" ", w.Skip(1))).Replace("\r", string.Empty).Replace("\n", " / ");
                    return null;
                case "dump-vehicles":
                    DumpVehicles(w[1], outcome);
                    return null;
                case "fill":
                {
                    int at = 1;
                    float3 point = Point(w, ref at);
                    return Fill(point, w.Length > at ? F(w[at]) : 50f, outcome);
                }
                case "fillarea":
                {
                    // The area version (#879): the rectangle from one corner to the opposite one.
                    float3 from = Ground(new float2(F(w[1]), F(w[2])));
                    float3 to = Ground(new float2(F(w[3]), F(w[4])));
                    return FillRectangle(from.xz, to.xz, outcome);
                }
                case "dump-lanes":
                    DumpLanes(new float2(F(w[1]), F(w[2])), F(w[3]), w[4], outcome);
                    return null;
                case "notify":
                    Notify(w, outcome);
                    return null;
                case "shot":
                    return Shot(w[1], outcome);
                case "quit":
                    outcome.Quit = true;
                    return null;
                default:
                    if (TryCheckStep(w, outcome, out IEnumerator checkStep)) return checkStep; // HudScript.Checks.cs
                    outcome.Fail("unknown step");
                    return null;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        /// <summary>Waits (real time, up to <paramref name="seconds"/>) until the city has at least <paramref name="n"/> residents.</summary>
        static IEnumerator WaitPeople(int n, float seconds, Outcome outcome)
        {
            float until = Time.realtimeSinceStartup + seconds;
            int residents = 0;
            while (Time.realtimeSinceStartup < until)
            {
                residents = Residents();
                if (residents >= n)
                {
                    outcome.Detail = $"{residents} residents";
                    yield break;
                }

                yield return new WaitForSecondsRealtime(1f);
            }

            outcome.Fail($"{residents} residents after {seconds:0} s, expected at least {n}");
        }

        /// <summary>Waits until <paramref name="n"/> game days have passed (time runs at the speed the script set), at most <paramref name="seconds"/> of real time.</summary>
        static IEnumerator WaitDays(int n, float seconds, Outcome outcome)
        {
            long start = Today(), now = start;
            float began = Time.realtimeSinceStartup, until = began + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                now = Today();
                s_Progress = $"day {now - start} of {n}";
                if (now - start >= n)
                {
                    outcome.Detail = $"{now - start} days passed in {Time.realtimeSinceStartup - began:0} s";
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            outcome.Fail($"{now - start} days passed in {seconds:0} s, expected {n}");
        }

        /// <summary>
        /// Waits until no road is under works (time runs at the speed the script set), at most <paramref name="seconds"/>
        /// of real time: a road under works is closed to traffic, so a line drawn on a street still being built is refused.
        /// </summary>
        static IEnumerator WaitRoads(float seconds, Outcome outcome)
        {
            long start = Today();
            float began = Time.realtimeSinceStartup, until = began + seconds;
            int left = 0;
            while (Time.realtimeSinceStartup < until)
            {
                left = RoadsUnderWorks();
                s_Progress = $"{left} road(s) under works, day {Today() - start}";
                if (left == 0)
                {
                    outcome.Detail = $"no road under works after {Today() - start} days ({Time.realtimeSinceStartup - began:0} s)";
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            outcome.Fail($"{left} road(s) still under works after {Today() - start} days ({seconds:0} s)");
        }

        static int RoadsUnderWorks()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return 0;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Simulation.Roads.RoadWorks>());
            return q.CalculateEntityCount();
        }

        static long Today()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return 0;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            return q.TryGetSingleton(out Core.SimClock clock) ? clock.DayNumber : 0;
        }

        static int Residents()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return 0;
            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Simulation.People.PeopleSingleton>());
            return q.TryGetSingletonEntity<Simulation.People.PeopleSingleton>(out Entity e)
                ? world.EntityManager.GetComponentData<Core.People.PopulationStats>(e).Residents
                : 0;
        }

        IEnumerator WaitCity(Outcome outcome)
        {
            float until = Time.realtimeSinceStartup + 600f;
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                if (MapSession.Current != null && world != null && world.IsCreated && HudRegistry.Tools.Count > 0 &&
                    FindAnyObjectByType<Hud>() != null)
                {
                    yield return new WaitForSecondsRealtime(2f);
                    m_Origin = MapBootstrap.StartPoint;
                    s_Origin = m_Origin;
                    outcome.Detail = $"start point {m_Origin.x:0},{m_Origin.z:0}";
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            outcome.Fail("the city did not open within 10 minutes");
        }

        // ---------- The interface ----------

        /// <summary>The element with this name on any shown document, the first that is on screen.</summary>
        static VisualElement Find(string name)
        {
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement root = doc.rootVisualElement;
                if (root == null) continue;

                // name* : the first shown element whose name starts so (state.meet.core.rail.commuter*).
                bool prefix = name.Length > 1 && name.EndsWith("*", StringComparison.Ordinal);
                string start = prefix ? name.Substring(0, name.Length - 1) : null;
                // .class : the first shown element with that style class (.os-weather: the status bar's weather, which has no name).
                bool byClass = name.Length > 1 && name[0] == '.';
                List<VisualElement> found = byClass
                    ? root.Query<VisualElement>(className: name.Substring(1)).ToList()
                    : prefix
                        ? root.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith(start, StringComparison.Ordinal)).ToList()
                        : root.Query<VisualElement>(name).ToList();
                foreach (VisualElement e in found)
                {
                    if (Shown(e)) return e;
                }
            }

            return null;
        }

        /// <summary>Types a value into a named field, as a player would: a whole number, a number or text.</summary>
        static void Set(string name, string value, Outcome outcome)
        {
            switch (Find(name))
            {
                case null:
                    outcome.Fail("no such field shown");
                    break;
                case IntegerField f:
                    f.value = int.Parse(value, CultureInfo.InvariantCulture);
                    outcome.Detail = f.value.ToString(CultureInfo.InvariantCulture);
                    break;
                case FloatField f:
                    f.value = float.Parse(value, CultureInfo.InvariantCulture);
                    outcome.Detail = f.value.ToString(CultureInfo.InvariantCulture);
                    break;
                case TextField f:
                    f.value = value;
                    outcome.Detail = f.value;
                    break;
                case DropdownField f:
                    // A choice by its place in the list (0 is the first), as a player picks a row.
                    f.index = int.Parse(value, CultureInfo.InvariantCulture);
                    outcome.Detail = f.value;
                    break;
                case Foldout f:
                    // Opened (1) or closed (0), as a player clicks its heading: what is folded in it is then shown.
                    f.value = value == "1";
                    outcome.Detail = f.value ? "open" : "closed";
                    break;
                case SliderInt f:
                    f.value = int.Parse(value, CultureInfo.InvariantCulture);
                    outcome.Detail = f.value.ToString(CultureInfo.InvariantCulture);
                    break;
                case Slider f:
                    f.value = float.Parse(value, CultureInfo.InvariantCulture);
                    outcome.Detail = f.value.ToString(CultureInfo.InvariantCulture);
                    break;
                case Toggle f:
                    f.value = value == "1";
                    outcome.Detail = f.value ? "on" : "off";
                    break;
                default:
                    outcome.Fail("not a field that takes typing");
                    break;
            }
        }

        static bool Shown(VisualElement e)
        {
            if (e.panel == null) return false;
            for (VisualElement p = e; p != null; p = p.parent)
            {
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden || p.ClassListContains("os-hidden"))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Clicks an element as a pointer would: the same submit event, so its own rules (locks) decide.</summary>
        static void Submit(VisualElement e)
        {
            // A tab's header (PanelFrame.NameTabs: economy.budget/treasury) opens on a pointer
            // press, not a click: open its tab, as that press does (issue #908).
            if (e.ClassListContains(Tab.tabHeaderUssClassName))
            {
                TabView view = e.GetFirstAncestorOfType<TabView>();
                Tab tab = view?.Query<Tab>().Where(t => t.tabHeader == e).First();
                if (tab != null)
                {
                    view.activeTab = tab;
                    return;
                }
            }

            if (e is Button || e is Toggle)
            {
                using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
                submit.target = e;
                MenuSubmitHold.Scripted = submit; // a script presses behind the pause menu too (#1995)
                try { e.SendEvent(submit); }
                finally { MenuSubmitHold.Scripted = null; }
                return;
            }

            // Cards and other boxes listen for a click.
            using ClickEvent click = ClickEvent.GetPooled();
            click.target = e;
            e.SendEvent(click);
        }

        static string Greyed(VisualElement e) =>
            e.ClassListContains("os-locked") || !e.enabledInHierarchy ? "greyed" + (string.IsNullOrEmpty(e.tooltip) ? string.Empty : ": " + e.tooltip.Replace('\n', ' ')) : null;

        IEnumerator Press(string target, Outcome outcome)
        {
            // name or name#n: the n-th button (from 0) inside the named element, for a segmented row.
            string name = target;
            int index = -1;
            int hash = target.LastIndexOf('#');
            if (hash > 0)
            {
                name = target.Substring(0, hash);
                index = int.Parse(target.Substring(hash + 1), CultureInfo.InvariantCulture);
            }

            VisualElement e = Find(name);
            if (e != null && index >= 0)
            {
                List<Button> buttons = e.Query<Button>().ToList();
                e = index < buttons.Count ? buttons[index] : null;
            }

            if (e == null)
            {
                outcome.Fail("not on screen", "MISSING");
                yield break;
            }

            string greyed = Greyed(e);
            Submit(e);
            yield return null;
            yield return null;
            if (greyed != null) outcome.Detail = greyed;
        }

        IEnumerator Tool(string id, Outcome outcome)
        {
            HudTool tool = HudRegistry.Tools.FirstOrDefault(t => t.Id == id);
            if (tool == null)
            {
                outcome.Fail("no such tool in the HUD", "MISSING");
                yield break;
            }

            VisualElement e = Find(id);
            if (e == null)
            {
                // A tab of the dock holds it: open the tab first, as a person would.
                yield return OpenTab(tool.Category, tool.Tab);
                e = Find(id);
            }

            if (e == null)
            {
                outcome.Fail("its button is not on screen", "MISSING");
                yield break;
            }

            string greyed = Greyed(e);
            if (!tool.IsActive()) Submit(e);
            yield return null;
            yield return null;
            if (!tool.IsActive())
            {
                outcome.Fail(greyed ?? "the button did not turn the tool on");
                yield break;
            }

            outcome.Detail = Hint();
        }

        IEnumerator Option(string id, Outcome outcome)
        {
            HudMenuOption option = HudRegistry.Options.FirstOrDefault(o => o.Id == id);
            if (option == null)
            {
                outcome.Fail("no such option in the HUD", "MISSING");
                yield break;
            }

            VisualElement e = Find(id);
            if (e == null)
            {
                yield return OpenTab(option.Category, option.Tab);
                e = Find(id);
            }

            if (e == null)
            {
                outcome.Fail(option.Shown != null && !option.Shown() ? "hidden now" : "its button is not on screen", "MISSING");
                yield break;
            }

            string greyed = Greyed(e);
            Submit(e);
            yield return null;
            yield return null;
            if (option.IsSelected != null && !option.IsSelected())
            {
                outcome.Fail(greyed ?? "not selected after the click");
                yield break;
            }

            outcome.Detail = greyed != null ? greyed + "; " + Hint() : Hint();
        }

        /// <summary>Opens the dock's tray at a category and tab (#460), as clicking the category and the tab would.</summary>
        static IEnumerator OpenTab(string category, string tab)
        {
            Hud hud = FindAnyObjectByType<Hud>();
            if (hud == null || category == null) yield break;
            hud.OpenDockTab(category, tab);
            yield return null;
            yield return null;
        }

        /// <summary>The hint of the tool in hand: what it will do, or why it cannot.</summary>
        static string Hint()
        {
            HudTool active = HudRegistry.Tools.FirstOrDefault(t => t.IsActive());
            string hint = active?.Hint?.Invoke();
            // The card by the cursor carries prices and refusals now (#463): report them too.
            if (Core.Draw.CostPreview.TryGet(Time.frameCount, out Core.Draw.CostQuote quote))
            {
                string priced = !string.IsNullOrEmpty(quote.Refusal) ? "refused: " + quote.Refusal
                    : quote.CostCents > 0 ? "cost: " + quote.CostCents / 100 : null;
                if (!string.IsNullOrEmpty(quote.Note)) priced = priced == null ? quote.Note : quote.Note + "; " + priced;
                if (priced != null) hint = string.IsNullOrEmpty(hint) ? priced : hint + "; " + priced;
            }
            return string.IsNullOrEmpty(hint) ? null : "hint: " + hint.Replace('\n', ' ');
        }

        // ---------- The map ----------

        /// <summary>
        /// Ground heights above sea level over a rectangle, every <paramref name="step"/> metres, to a file:
        /// for writing scripts (where a slope or water is), not a player's action.
        /// </summary>
        void Heights(float x0, float z0, float x1, float z1, float step, string file, Outcome outcome)
        {
            float sea = MapSession.Current?.Definition.SeaLevel ?? 0f;
            var text = new StringBuilder("# x z height-above-sea, metres from the start point\n");
            int rows = 0;
            for (float z = z0; z <= z1 + 0.01f; z += step)
            {
                for (float x = x0; x <= x1 + 0.01f; x += step)
                {
                    float h = Ground(new float2(x, z)).y - sea;
                    text.Append(FormattableString.Invariant($"{x:0} {z:0} {h:0.0}\n"));
                }

                rows++;
            }

            File.WriteAllText(file, text.ToString());
            outcome.Detail = $"{rows} rows to {file}";
        }

        float3 Ground(float2 offset)
        {
            float x = m_Origin.x + offset.x, z = m_Origin.z + offset.y;
            return new float3(x, MapSession.GroundHeight(x, z), z);
        }

        /// <summary>
        /// A point of a step, from word <paramref name="at"/> on: "x z" in metres from the start point,
        /// or "@type" for the newest utility or transport facility of that type, "@type:A" / "@type:B"
        /// for its first or second point (a transformer's high and low side), as a player sees them on screen.
        /// </summary>
        float3 Point(string[] w, ref int at)
        {
            if (w[at].StartsWith("@", StringComparison.Ordinal))
            {
                return Facility(w[at++].Substring(1));
            }

            float3 p = Ground(new float2(F(w[at]), F(w[at + 1])));
            at += 2;
            return p;
        }

        static float3 Facility(string spec)
        {
            // @point+dx,dz: metres off a point, e.g. a short street out of a deposit.
            int plus = spec.LastIndexOf('+');
            if (plus > 0)
            {
                string[] d = spec.Substring(plus + 1).Split(',');
                if (d.Length == 2 && float.TryParse(d[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float ox) &&
                    float.TryParse(d[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float oz))
                {
                    float3 basePoint = Facility(spec.Substring(0, plus));
                    float x = basePoint.x + ox, z = basePoint.z + oz;
                    return new float3(x, MapSession.GroundHeight(x, z), z);
                }
            }

            // @mid:first~second, halfway between two points: the middle of the street a script drew between them.
            // x,z: a plain point (metres from the start point), for @mid between a facility and a place.
            string[] xz = spec.Split(',');
            if (xz.Length == 2 && float.TryParse(xz[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                float.TryParse(xz[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
            {
                float gx = s_Origin.x + px, gz = s_Origin.z + pz;
                return new float3(gx, MapSession.GroundHeight(gx, gz), gz);
            }

            if (spec.StartsWith("mid:", StringComparison.Ordinal))
            {
                string[] ends = spec.Substring(4).Split('~');
                if (ends.Length != 2) throw new InvalidOperationException("@mid needs two points: @mid:first~second");
                return (Facility(ends[0]) + Facility(ends[1])) * 0.5f;
            }

            // @deposit:resource, the nearest rich ground for that industry resource (aggregates, clay...):
            // where a player who read the resources map would look.
            if (spec.StartsWith("deposit:", StringComparison.Ordinal)) return Deposit(spec.Substring(8));

            // @node:type, the road junction or end nearest that facility: where a player starts a street off it.
            if (spec.StartsWith("node:", StringComparison.Ordinal))
            {
                float3 near = Facility(spec.Substring(5));
                EntityManager world = World.DefaultGameObjectInjectionWorld.EntityManager;
                using EntityQuery q = world.CreateEntityQuery(ComponentType.ReadOnly<Core.Roads.RoadNode>());
                using NativeArray<Core.Roads.RoadNode> nodes = q.ToComponentDataArray<Core.Roads.RoadNode>(Allocator.Temp);
                if (nodes.Length == 0) throw new InvalidOperationException("no road junction on the map");
                float3 best = nodes[0].Position;
                foreach (Core.Roads.RoadNode n in nodes)
                {
                    if (math.distancesq(n.Position.xz, near.xz) < math.distancesq(best.xz, near.xz)) best = n.Position;
                }

                return best;
            }

            string side = null;
            int colon = spec.LastIndexOf(':');
            if (colon > 0)
            {
                side = spec.Substring(colon + 1);
                spec = spec.Substring(0, colon);
            }

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity newest = Entity.Null;
            float3 position = default;
            Entity a = Entity.Null, b = Entity.Null;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
                    if (f.Type.ToString() != spec || (newest != Entity.Null && !Newer(em, e, newest))) continue;
                    newest = e;
                    position = f.Position;
                    a = f.PointA;
                    b = f.PointB;
                }
            }

            if (newest == Entity.Null)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>());
                using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    TransportFacility f = em.GetComponentData<TransportFacility>(e);
                    if (f.Type.ToString() != spec || (newest != Entity.Null && !Newer(em, e, newest))) continue;
                    newest = e;
                    position = f.Position;
                }
            }

            if (newest == Entity.Null) throw new InvalidOperationException($"no {spec} built");
            Entity point = side == "A" ? a : side == "B" ? b : Entity.Null;
            if (side != null && (point == Entity.Null || !em.HasComponent<UtilityPoint>(point))) throw new InvalidOperationException($"{spec} has no point {side}");
            return point != Entity.Null ? em.GetComponentData<UtilityPoint>(point).Position : position;
        }

        /// <summary>Whether <paramref name="a"/> was built after <paramref name="b"/>: persistent ids count up as things are made; entity indices are reused.</summary>
        static bool Newer(EntityManager em, Entity a, Entity b) =>
            Core.Saving.PersistentIds.Of(em, a) > Core.Saving.PersistentIds.Of(em, b);

        /// <summary>The free camera so many metres forward, as the forward key takes it: through a tunnel's mouth and round its bends (#1679).</summary>
        IEnumerator Walk(float metres, Outcome outcome)
        {
            RtsCameraController camera = FindAnyObjectByType<RtsCameraController>();
            if (camera == null)
            {
                outcome.Fail("no camera");
                yield break;
            }

            camera.Advance(metres);
            yield return null;
            yield return null;
            m_Yaw = camera.Yaw;
            outcome.Detail = FormattableString.Invariant($"heading {camera.Yaw:0}, {(OpenSquare.Presentation.Underground.TunnelPresenter.CameraInside ? "in a tunnel" : "in the open")}");
        }

        /// <summary>How long a ride waits for a vehicle going its way when the step gives no time, seconds.</summary>
        const float RideWait = 90f;

        /// <summary>How far from where the view looks a vehicle may be to be ridden with, metres.</summary>
        const float RideWithin = 150f;

        /// <summary>
        /// The camera behind a vehicle near the view that is heading for a point: a ride through a tunnel, round its bends and
        /// down and up its slopes, as a player following a car sees it (#1679). Waits for such a vehicle to come by.
        /// </summary>
        IEnumerator Ride(float3 towards, float seconds, Outcome outcome)
        {
            RtsCameraController camera = FindAnyObjectByType<RtsCameraController>();
            if (camera == null)
            {
                outcome.Fail("no camera");
                yield break;
            }

            float until = Time.realtimeSinceStartup + seconds;
            while (true)
            {
                Core.Cameras.ICameraTarget best = null;
                float nearest = RideWithin * RideWithin;
                // The sources answer with one of the nearest few, by the seed: asked often enough, each of them comes up.
                for (uint seed = 0; seed < 64; seed++)
                {
                    Core.Cameras.ICameraTarget t = Core.Cameras.CameraTargets.Any(Core.Cameras.CameraTargetKind.Vehicle, camera.Focus, seed);
                    if (t == null || !t.IsValid) continue;
                    float away = math.distancesq(t.Position.xz, camera.Focus.xz);
                    if (away >= nearest || !RideGoes(t.Position.xz, t.Forward.xz, towards.xz)) continue;
                    (best, nearest) = (t, away);
                }

                if (best != null)
                {
                    camera.Follow(best);
                    camera.SetFollowView(FollowView.Chase);
                    yield return null;
                    outcome.Detail = FormattableString.Invariant(
                        $"behind a {best.Name} at {best.Position.x:0} {best.Position.z:0}, {math.sqrt(nearest):0} m from the view, {math.distance(best.Position.xz, towards.xz):0} m to go");
                    yield break;
                }

                if (Time.realtimeSinceStartup >= until)
                {
                    outcome.Fail(FormattableString.Invariant($"no vehicle within {RideWithin:0} m of the view heading for {towards.x:0} {towards.z:0} in {seconds:0} s"));
                    yield break;
                }

                yield return null;
            }
        }

        /// <summary>Whether something at a place, facing a way, is on its way to a point: within 45 degrees of it, and not there yet.</summary>
        public static bool RideGoes(float2 at, float2 facing, float2 towards)
        {
            float2 to = towards - at;
            return math.lengthsq(to) > 25f && math.lengthsq(facing) > 1e-6f && math.dot(math.normalize(facing), math.normalize(to)) >= 0.7f;
        }

        IEnumerator Camera(float3 focus, float distance, float yaw)
        {
            m_Distance = distance;
            m_Yaw = yaw;
            FindAnyObjectByType<RtsCameraController>()?.SetView(focus, yaw, distance);
            yield return null;
            yield return null;
            yield return null;
            // The ground where the camera now looks may take a moment to stream in (a click
            // straight after a jump was lost, #619): wait as a player's eye would.
            yield return new WaitForSecondsRealtime(0.25f);
        }

        static bool Reachable(float3 world, out Vector2 screen) =>
            ToScreen(world, out screen) && !Presentation.Tools.ToolCoordinator.IsOverPanel(screen);

        static bool ToScreen(float3 world, out Vector2 screen)
        {
            screen = default;
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null) return false;
            Vector3 p = cam.WorldToScreenPoint(world);
            screen = new Vector2(p.x, p.y);
            return p.z > 0f && p.x >= 0f && p.y >= 0f && p.x < Screen.width && p.y < Screen.height;
        }

        void Pointer(Vector2 position, bool left, bool right)
        {
            m_Pointer = position;
            m_Mouse.MakeCurrent();
            var state = new MouseState { position = position };
            state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, left).WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right, right);
            InputSystem.QueueStateEvent(m_Mouse, state);
        }

        IEnumerator Click(float3 at, Outcome outcome, bool right)
        {
            if (!Reachable(at, out Vector2 screen))
            {
                // As a player would: bring the point to the middle of the screen and look again.
                yield return Camera(at, m_Distance, m_Yaw);
                if (!Reachable(at, out screen) && UnityEngine.Camera.main is UnityEngine.Camera cam)
                {
                    // Still under a panel (the left-hand submenu): pan so the point sits right of the middle.
                    Vector3 camRight = cam.transform.right;
                    float3 across = math.normalizesafe(new float3(camRight.x, 0f, camRight.z));
                    yield return Camera(at - across * (m_Distance * 0.35f), m_Distance, m_Yaw);
                }

                if (!Reachable(at, out screen))
                {
                    outcome.Fail("the point is off screen or under a panel, even with the camera on it");
                    yield break;
                }

                outcome.Detail = "camera moved to it";
            }

            Pointer(screen, false, false);
            yield return null;
            yield return null;

            // A panel may have come up over the point since (a ticker line, a notice): as a player would,
            // move the view so the point is clear again before pressing.
            if (Presentation.Tools.ToolCoordinator.IsOverPanel(screen) && UnityEngine.Camera.main is UnityEngine.Camera view)
            {
                string first = Covering(screen);
                Vector3 r = view.transform.right, f = view.transform.forward;
                float3 across = math.normalizesafe(new float3(r.x, 0f, r.z)), ahead = math.normalizesafe(new float3(f.x, 0f, f.z));
                foreach (float3 shift in new[] { -ahead * 0.3f, ahead * 0.3f, -across * 0.35f, across * 0.35f })
                {
                    yield return Camera(at + shift * m_Distance, m_Distance, m_Yaw);
                    if (Reachable(at, out screen)) break;
                }

                outcome.Detail = (outcome.Detail != null ? outcome.Detail + "; " : "") + "moved clear of " + first;
                Pointer(screen, false, false);
                yield return null;
                yield return null;
            }

            // What the tools see under the pointer as the button goes down: a panel there takes the click from the map.
            string covered = Presentation.Tools.ToolCoordinator.IsOverPanel(screen) ? "pressed over " + Covering(screen) : null;
            Pointer(screen, !right, right);
            yield return null;
            yield return null;
            Pointer(screen, false, false);
            yield return null;
            yield return null;
            string hint = covered == null ? Hint() : covered + "; " + Hint();

            // A text field with the focus keeps the keyboard, and with it most tools stand still: say which field.
            if (Presentation.Tools.ToolCoordinator.TextInputActive) hint = "a text field holds the keyboard (" + Focused() + "); " + hint;

            // And a pointer with no ground under it draws nothing: the view's ray misses the map (too far, or past its edge).
            if (MapSession.HasMap && UnityEngine.Camera.main is UnityEngine.Camera eye)
            {
                Ray ray = eye.ScreenPointToRay(screen);
                if (!MapSession.Current.Raycast(ray.origin, ray.direction, eye.farClipPlane, out _)) hint = "no ground under the pointer; " + hint;
            }

            if (Keyboard.current == null || Mouse.current == null) hint = "no keyboard or mouse; " + hint;
            outcome.Detail = outcome.Detail != null ? outcome.Detail + "; " + hint : hint;
        }

        /// <summary>The interface element that has the focus, by its name and classes up to the panel it belongs to.</summary>
        static string Focused()
        {
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement root = doc.rootVisualElement;
                if (root?.panel?.focusController?.focusedElement is not VisualElement focused) continue;
                var path = new List<string>();
                for (VisualElement e = focused; e != null && e != root && path.Count < 4; e = e.parent)
                {
                    string classes = string.Join(".", e.GetClasses());
                    path.Add((string.IsNullOrEmpty(e.name) ? e.GetType().Name : "#" + e.name) + (classes.Length > 0 ? "." + classes : ""));
                }

                return string.Join(" < ", path);
            }

            return "none found";
        }

        /// <summary>The interface element at a screen point, by its name and classes up to the panel it belongs to: what took a click from the map.</summary>
        static string Covering(Vector2 screen)
        {
            foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement root = doc.rootVisualElement;
                if (root?.panel == null) continue;
                Vector2 point = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
                VisualElement picked = root.panel.Pick(point);
                if (picked == null || picked == root) continue;
                var path = new List<string>();
                for (VisualElement e = picked; e != null && e != root && path.Count < 4; e = e.parent)
                {
                    string classes = string.Join(".", e.GetClasses());
                    path.Add((string.IsNullOrEmpty(e.name) ? e.GetType().Name : "#" + e.name) + (classes.Length > 0 ? "." + classes : ""));
                }

                return string.Join(" < ", path);
            }

            return "a modal";
        }

        IEnumerator Drag(float3 from, float3 to, Outcome outcome)
        {
            if (!Reachable(from, out Vector2 a) || !Reachable(to, out Vector2 b))
            {
                // As a player would: look at the middle of the stretch, clear of the left-hand panel.
                float3 middle = (from + to) * 0.5f;
                yield return Camera(middle, m_Distance, m_Yaw);
                if ((!Reachable(from, out a) || !Reachable(to, out b)) && UnityEngine.Camera.main is UnityEngine.Camera cam)
                {
                    Vector3 camRight = cam.transform.right;
                    float3 across = math.normalizesafe(new float3(camRight.x, 0f, camRight.z));
                    yield return Camera(middle - across * (m_Distance * 0.2f), m_Distance, m_Yaw);
                }

                if (!Reachable(from, out a) || !Reachable(to, out b))
                {
                    outcome.Fail("an end is off screen or under a panel, even with the camera on the middle: move the camera first");
                    yield break;
                }

                outcome.Detail = "camera moved to it";
            }

            Pointer(a, false, false);
            yield return null;
            Pointer(a, true, false);
            yield return null;
            yield return null;
            const int steps = 12;
            for (int i = 1; i <= steps; i++)
            {
                Pointer(Vector2.Lerp(a, b, i / (float)steps), true, false);
                yield return null;
            }

            Pointer(b, false, false);
            yield return null;
            yield return null;
            outcome.Detail = outcome.Detail != null ? outcome.Detail + "; " + Hint() : Hint();
        }

        IEnumerator Key(string name, Outcome outcome)
        {
            if (!Enum.TryParse(name, true, out UnityEngine.InputSystem.Key key))
            {
                outcome.Fail("no such key");
                yield break;
            }

            m_Keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(m_Keyboard, new KeyboardState());
            yield return null;
            yield return null;
            outcome.Detail = Hint();
        }

        // ---------- Checks ----------

        /// <summary>Every standing utility or transport facility of the type has all it needs to work (#609's checklist).</summary>
        static float3 s_Origin;

        /// <summary>Where a facility stands, in the script's metres from the start point.</summary>
        static string At(float3 p) => FormattableString.Invariant($" (at {p.x - s_Origin.x:0} {p.z - s_Origin.z:0})");

        static void ExpectWorks(string typeId, Outcome outcome)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var missing = new List<string>();
            int count = 0;

            FacilityType utility = UtilityCatalog.Facility(typeId);
            if (utility != null)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
                using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in entities)
                {
                    UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
                    if (f.Type.ToString() != typeId) continue;
                    count++;
                    foreach (UtilityNeed need in utility.Needs)
                    {
                        if (!UtilityNeedsState.Met(em, e, f, utility, need)) missing.Add(UtilityNeeds.Text(utility, need) + At(f.Position));
                    }
                }
            }

            TransportFacilityType transport = TransportCatalog.Type(typeId);
            if (transport != null)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>());
                using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in entities)
                {
                    TransportFacility f = em.GetComponentData<TransportFacility>(e);
                    if (f.Type.ToString() != typeId) continue;
                    count++;
                    foreach (string need in transport.Needs ?? Array.Empty<string>())
                    {
                        if (!UtilityNeedsState.Met(em, e, f, transport, need))
                        {
                            string why = UtilityNeedsState.Why(e, need);
                            missing.Add(TransportNeeds.Text(transport, need) + (why == null ? "" : " [" + why + "]") + At(f.Position));
                        }
                    }
                }
            }

            if (utility == null && transport == null)
            {
                outcome.Fail("not a utility or transport facility type");
            }
            else if (count == 0)
            {
                outcome.Fail("none built");
            }
            else if (missing.Count > 0)
            {
                outcome.Fail($"{count} built, missing: " + string.Join(", ", missing.Distinct()));
            }
            else
            {
                outcome.Detail = $"{count} built, all needs met";
            }
        }

        /// <summary>The centre of the nearest 32 m cell, within 2.5 km of the start, holding at least 20 000 t of a resource (the truth, not what is surveyed).</summary>
        static float3 Deposit(string resource)
        {
            Core.Geology.ResourceDeposits deposits = Simulation.Economy.ResourceSurveySession.Deposits ??
                throw new InvalidOperationException("no geology on this map");
            Core.Geology.ResourceKind[] kinds = Core.Geology.ResourceDeposits.ForIndustryResource(resource);
            float best = float.MaxValue;
            float2 at = default;
            foreach ((int i, int j) in deposits.CellsAround(s_Origin.x, s_Origin.z, 2500f))
            {
                float tonnes = 0f;
                foreach (Core.Geology.ResourceKind k in kinds) tonnes += deposits.Remaining(k, i, j);
                if (tonnes < 20000f) continue;
                var c = new float2(deposits.Grid.CellX(i), deposits.Grid.CellZ(j));
                if (!DryWayTo(c)) continue; // a quarry by a river is reached by a street that does not cross it
                float d = math.distancesq(c, s_Origin.xz);
                if (d < best)
                {
                    best = d;
                    at = c;
                }
            }

            if (best == float.MaxValue) throw new InvalidOperationException($"no {resource} rich enough near the start, on dry ground"); // searched within 2.5 km
            return new float3(at.x, MapSession.GroundHeight(at.x, at.y), at.y);
        }

        /// <summary>Whether the ground around a point, and a straight line to it from the start, is out of the water.</summary>
        static bool DryWayTo(float2 c)
        {
            if (!MapSession.HasMap) return true;
            Core.Terrain.TerrainMap map = MapSession.Current;
            foreach (float2 d in new[] { float2.zero, new float2(80f, 0f), new float2(-80f, 0f), new float2(0f, 80f), new float2(0f, -80f) })
            {
                if (map.WaterDepthAt(c + d) > 0f) return false;
            }

            float2 from = s_Origin.xz;
            int steps = (int)math.ceil(math.distance(from, c) / 20f);
            for (int k = 1; k < steps; k++)
            {
                if (map.WaterDepthAt(math.lerp(from, c, k / (float)steps)) > 0f) return false;
            }

            return true;
        }

        /// <summary>Exactly <paramref name="n"/> environmental permits for the resource are granted.</summary>
        static void ExpectPermits(string resource, int n, Outcome outcome)
        {
            int count = Simulation.Economy.ExtractionPermitSession.Current.All.Count(p => p.Resource == resource);
            int waiting = Core.Politics.PoliticsSession.Current?.OpenProposals.Count(p => p.Kind == Core.Politics.Decisions.EnvironmentalPermit) ?? 0;
            if (count != n) outcome.Fail($"{count} granted, expected {n}; {waiting} waiting for politics");
            else outcome.Detail = $"{count} granted";
        }

        /// <summary>At least <paramref name="atLeast"/> firms of the industry are open and have workers.</summary>
        /// <summary>Land within 60 m of the point is zoned <paramref name="zoneId"/> (e.g. industrial_heavy): what a strip click did.</summary>
        static void ExpectZone(float3 at, string zoneId, Outcome outcome)
        {
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            if (map == null)
            {
                outcome.Fail("no map");
                return;
            }

            int cells = 0, matching = 0;
            var found = new SortedSet<string>();
            for (float dx = -60f; dx <= 60f; dx += 8f)
            for (float dz = -60f; dz <= 60f; dz += 8f)
            {
                if (dx * dx + dz * dz > 3600f) continue;
                cells++;
                Core.Zoning.ZoneRules zone = Core.Zoning.ZoningMap.ZoneAt(map, at.xz + new float2(dx, dz));
                if (zone == null) continue;
                found.Add(zone.Id);
                if (zone.Id == zoneId) matching++;
            }

            string detail = $"{matching} of {cells} cells within 60 m zoned {zoneId}" + (found.Count > 0 ? $" (zones there: {string.Join(", ", found)})" : " (nothing zoned there)");
            if (matching == 0) outcome.Fail(detail);
            else outcome.Detail = detail;
        }

        /// <summary>
        /// The plots near a point, to see why nothing grows on zoned land (never fails, #619):
        /// by zone, how many are built and free, and for the free ones each part of a
        /// developer's daily chance (DevelopmentSystem.Run), whether the ground is too steep and whether an airport holds it.
        /// </summary>
        static void Plots(float3 at, float radius, Outcome outcome)
        {
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Core.Zoning.PlotLayout layout = map == null ? null : Simulation.Zoning.PlotService.Get(em, map);
            if (layout == null)
            {
                outcome.Detail = "no plots laid out";
                return;
            }

            Core.Zoning.DevelopmentDemand demand = Simulation.Zoning.DevelopmentSystem.LastDemand ?? Simulation.Zoning.DevelopmentSystem.Demand(em);
            BroadbandMap broadband = Simulation.Zoning.DevelopmentSystem.Broadband(em);
            long expected = UtilityStatus.Telecom.ExpectedKbps;
            var byZone = new SortedDictionary<string, (int built, int free)>();
            var samples = new List<string>();
            IReadOnlyList<Core.Zoning.Plot> plots = layout.Plots;
            int occupied = Simulation.Zoning.PlotService.OccupiedCount;
            for (int i = 0; i < plots.Count; i++)
            {
                Core.Zoning.Plot p = plots[i];
                float2 c = p.Area.Centre;
                if (math.distance(c, at.xz) > radius) continue;
                Core.Zoning.ZoneRules zone = Core.Zoning.ZoneCatalog.FromValue(p.Zone);
                string id = zone?.Id ?? "none";
                byZone.TryGetValue(id, out (int built, int free) n);
                if (i < occupied) n.built++;
                else n.free++;
                byZone[id] = n;
                if (i < occupied || samples.Count >= 4) continue;

                long[] weights = Simulation.Zoning.DevelopmentSystem.UseWeights(zone);
                int use = 0;
                for (int u = 1; u < weights.Length; u++) if (weights[u] > weights[use]) use = u;
                int mix = demand.ForMix(weights);
                int band = broadband == null ? 1000 : broadband.FactorPermille(c.x, c.y, Simulation.Zoning.DevelopmentSystem.BroadbandSensitivity(zone), expected);
                int ground = Simulation.Zoning.GroundContaminationSystem.DevelopmentPermille(map, zone, c);
                int soil = Simulation.Zoning.SoilFertilitySystem.DevelopmentPermille(map, zone, c);
                int tanker = TankerSession.DevelopmentPermille(zone, c);
                Core.Zoning.SlopeSurvey slope = Simulation.Zoning.BuildingPlacement.Survey(map, p.Area);
                float maxSlope = Core.Zoning.SlopedSite.MaxSlope(use);
                samples.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0} at {1:0},{2:0} ({3:0}x{4:0} m): demand {5}‰, broadband {6}‰, ground {7}‰, soil {8}‰, tanker {9}‰, slope {10:0.00} of {11:0.00}{12}{13}",
                    id, c.x, c.y, p.Area.HalfSize.x * 2f, p.Area.HalfSize.y * 2f, mix, band, ground, soil, tanker, slope.Slope, maxSlope,
                    Core.Zoning.SlopedSite.Fits(slope, maxSlope) ? "" : " TOO STEEP",
                    AirportEditor.GroundsHold(em, p.Area) ? " INSIDE AN AIRPORT" : ""));
            }

            var line = new StringBuilder();
            line.Append(byZone.Count == 0 ? $"no plots within {radius:0} m" : string.Join(", ", byZone.Select(z => $"{z.Key} {z.Value.built} built {z.Value.free} free")));
            if (samples.Count > 0) line.Append("; free: ").Append(string.Join("; ", samples));
            outcome.Detail = line.ToString();
        }

        /// <summary>
        /// The economy in one line, to see why a firm does not open (never fails): firms by industry,
        /// the premises firms wanted and did not find, and what developers build (#619).
        /// </summary>
        static void EconomyNow(Outcome outcome)
        {
            Core.Economy.EconomyWorld economy = Core.Economy.EconomySession.Current;
            if (economy == null)
            {
                outcome.Detail = "no economy";
                return;
            }

            string[] uses = { "homes", "shops", "offices", "industry", "farms" };
            var firms = economy.ActiveFirms.GroupBy(f => f.Industry.Id).OrderByDescending(g => g.Count()).Take(8)
                .Select(g => $"{g.Key} {g.Count()} ({g.Sum(f => f.Workers)} at work)");
            var wanted = Enumerable.Range(1, uses.Length - 1).Select(u => $"{uses[u]} {economy.PremisesWantedM2(u)} m²");
            Core.Zoning.DevelopmentDemand demand = Simulation.Zoning.DevelopmentSystem.LastDemand;
            // Full demand (the cheat, or no people simulated) has no limit: its shortfall is a sentinel, not a number to print.
            string built = demand == null ? "no demand yet"
                : demand.Unconstrained ? "every use at full, with no limit (full demand)"
                : string.Join(", ", Enumerable.Range(0, uses.Length).Select(u => $"{uses[u]} {demand.Permille[u]}‰ short {demand.Shortfall[u]}")) + $", main reason {demand.MainReason()}";
            Core.Economy.MunicipalBudget budget = economy.Budget;
            string money = budget == null ? "no budget" : budget.UnlimitedMoney ? "money unlimited"
                : string.Format(CultureInfo.InvariantCulture, "balance {0:N0}", budget.BalanceCents / 100);
            outcome.Detail = $"{money}; firms: {string.Join(", ", firms)} ({economy.Founded} founded); premises wanted: {string.Join(", ", wanted)}; demand: {built}";
        }

        /// <summary>
        /// Shows that the shipped git client (LibGit2Sharp and its native library) loads and clones in this player (#586);
        /// fails when it does not. The line also goes to the player log.
        /// </summary>
        static void GitCheck(Outcome outcome)
        {
            bool ok = Core.Modding.GitSelfCheck.Run(out string line);
            Debug.Log(line);
            outcome.Detail = line;
            if (!ok) outcome.Fail(line);
        }

        /// <summary>
        /// Each transport line: vehicles on the move and, since the game was opened, departures from its termini, stop
        /// calls and km on its track, so a script shows that lines really run (#1307). Not the day's figures: they start
        /// again at midnight, which the default calendar has every two minutes, and their km are scaled to real days (#1332).
        /// </summary>
        static void LinesNow(Outcome outcome)
        {
            BusService service = TransportSystem.Of(World.DefaultGameObjectInjectionWorld)?.Buses;
            if (service == null || service.Lines.Count == 0)
            {
                outcome.Fail("no line");
                return;
            }

            var lines = new List<string>();
            foreach (BusService.Line line in service.Lines)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}: {3} of {4} on the move, {5} terminus departures, {6} stop calls, {7:0.0} km so far, {8}{9}",
                    line.Number, line.Travel, line.Type?.Id, line.Runs.Count(r => r.Agent >= 0), line.Runs.Count, line.DeparturesSoFar, line.CallsSoFar,
                    line.MetresSoFar / 1000.0, line.HeadwayNow > 0 ? $"every {line.HeadwayNow} s now" : "no service at this hour", line.Suspended ? ", SUSPENDED" : string.Empty));
            }

            outcome.Detail = string.Join("; ", lines);
        }

        /// <summary>
        /// The requests to the state (#608) and how each stands: what a player reads on the
        /// requests' cards, in one line; fails when none was made.
        /// </summary>
        static void Asks(Outcome outcome)
        {
            Core.Politics.PoliticsWorld politics = Core.Politics.PoliticsSession.Current;
            if (politics == null || politics.Lobbies.Count == 0 && politics.Proposals.Count == 0)
            {
                outcome.Fail("no request to the state and no proposal");
                return;
            }

            var lines = new List<string>();
            // The city's own proposals (a loan, a fee, a line) and where each stands: consultation, vote, enacted or rejected.
            foreach (Core.Politics.Proposal p in politics.Proposals)
            {
                string title = p.Title.Args == null || p.Title.Args.Length == 0 ? p.Title.English : string.Format(p.Title.English, p.Title.Args);
                string vote = string.Empty;
                if (p.Vote is Core.Politics.VoteRecord v)
                {
                    // How it was decided: the count, and each party's vote with its reasons (programme, voters, neighbours, loyalty).
                    var parties = new List<string>();
                    for (int k = 0; k < politics.Parties.Count && v.ByParty != null && k < v.ByParty.Length; k++)
                    {
                        Core.Politics.PartyBallot b = v.Ballots != null && k < v.Ballots.Length ? v.Ballots[k] : default;
                        parties.Add($"{politics.Parties[k].Name} {v.ByParty[k]} {b.Seats} seats ({b.Basis}: programme {b.Programme}, voters {b.Voters}, neighbours {b.Neighbours}, loyalty {b.Government})");
                    }

                    vote = v.Referendum
                        ? $" [referendum {v.For} for, {v.Against} against of {v.Total}]"
                        : $" [{v.BodyId}: {v.For} for, {v.Against} against, {v.Abstain} abstain of {v.Total}; {string.Join(", ", parties)}]";
                }

                lines.Add($"proposal {title}: {p.Stage} (until day {p.StageEndsDay}){vote}");
            }

            foreach (Core.Politics.LobbyRequest r in politics.Lobbies)
            {
                string title = r.Title.Args == null || r.Title.Args.Length == 0 ? r.Title.English : string.Format(r.Title.English, r.Title.Args);
                lines.Add($"{title}: {Core.Politics.PoliticsWorld.LobbyStatus(r)} (score {(r.IsWaiting ? politics.LobbyScore(r) : r.LastScore)}, meetings {r.Meetings}, state {r.StateShareCents / 100:N0}, city {r.CityShareCents / 100:N0})");
            }

            outcome.Detail = string.Join("; ", lines) + $"; the state has {politics.National.Budget.LeftCents / 100:N0} left this year, its transport programme {politics.National.Budget.ProgrammeLeftCents / 100:N0}; day {politics.Day}";
        }

        static void ExpectFirms(string industry, int atLeast, Outcome outcome)
        {
            var firms = Core.Economy.EconomySession.Current?.ActiveFirms.Where(f => f.Industry.Id == industry).ToList() ??
                new List<Core.Economy.Firm>();
            int working = firms.Count(f => f.Workers > 0);
            if (working < atLeast)
            {
                // Where a firm of it could open, to tell a city with no premises from one that never wanted it.
                Core.Economy.IndustryDef def = Core.Economy.EconomySession.Catalog?.Industry(industry);
                string sites = def == null || !(Core.Economy.EconomySession.Services.Sites is Simulation.Zoning.FirmSites s) ? "" :
                    "; " + s.Explain(def.LandUse, def.PollutionClass, def.StartWorkers * def.FloorAreaPerWorkerM2, Core.Economy.EconomySession.Current?.ResourceNeeded(def));
                outcome.Fail($"{working} working, expected at least {atLeast} ({firms.Count} open{sites})");
            }
            else outcome.Detail = $"{working} working";
        }

        static void ExpectCount(string typeId, int atLeast, Outcome outcome)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int count = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> all = q.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                foreach (UtilityFacility f in all) if (f.Type.ToString() == typeId) count++;
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>()))
            using (NativeArray<TransportFacility> all = q.ToComponentDataArray<TransportFacility>(Allocator.Temp))
            {
                foreach (TransportFacility f in all) if (f.Type.ToString() == typeId) count++;
            }

            // Funiculars run by themselves between their stations (no depot, no line): counted by type too.
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Funicular>()))
            using (NativeArray<Funicular> all = q.ToComponentDataArray<Funicular>(Allocator.Temp))
            {
                foreach (Funicular f in all) if (f.Type.ToString() == typeId) count++;
            }

            // So are cable cars, ferries and monorails, by their line's type, and airports.
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CableCarLine>()))
            using (NativeArray<CableCarLine> all = q.ToComponentDataArray<CableCarLine>(Allocator.Temp))
            {
                foreach (CableCarLine l in all) if (l.Type.ToString() == typeId) count++;
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FerryLine>()))
            using (NativeArray<FerryLine> all = q.ToComponentDataArray<FerryLine>(Allocator.Temp))
            {
                foreach (FerryLine l in all) if (l.Type.ToString() == typeId) count++;
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<MonorailLine>()))
            using (NativeArray<MonorailLine> all = q.ToComponentDataArray<MonorailLine>(Allocator.Temp))
            {
                foreach (MonorailLine l in all) if (l.Type.ToString() == typeId) count++;
            }

            foreach (Core.Air.Airport a in AirportEditor.Book(em).All) if (a.TypeId == typeId) count++;

            if (count < atLeast) outcome.Fail($"{count} built, expected at least {atLeast}");
            else outcome.Detail = $"{count} built";
        }

        /// <summary>At least <paramref name="atLeast"/> buildings get the service: power, water, sewage, storm, heat, gas or fibre.</summary>
        static void ExpectServed(string service, int atLeast, Outcome outcome)
        {
            Func<UtilityService, bool> served = service switch
            {
                "power" => s => s.HasPower,
                "water" => s => s.HasWater,
                "sewage" => s => s.HasSewage && s.HasWater, // one without water has nothing to drain
                "storm" => s => s.Storm == DrainService.Ok,
                "heat" => s => s.Heat == PowerService.On,
                "gas" => s => s.Gas == PowerService.On,
                "fibre" => s => s.HasFibre,
                _ => null,
            };
            if (served == null)
            {
                outcome.Fail("not a service: power, water, sewage, storm, heat, gas or fibre");
                return;
            }

            // The state of those not served, to say why.
            Func<UtilityService, string> state = service switch
            {
                "power" => s => s.Power.ToString(),
                "water" => s => s.Water.ToString(),
                "sewage" => s => s.Sewage + (s.HasWater ? string.Empty : " (no water)"),
                "storm" => s => s.Storm.ToString(),
                "heat" => s => s.Heat + ", heated by " + s.HeatedBy,
                "gas" => s => s.Gas.ToString(),
                _ => s => s.Fibre.ToString(),
            };
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int count = 0, total = 0;
            var others = new List<string>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityService>()))
            using (NativeArray<UtilityService> all = q.ToComponentDataArray<UtilityService>(Allocator.Temp))
            {
                foreach (UtilityService s in all)
                {
                    total++;
                    if (served(s)) count++;
                    else others.Add(state(s));
                }
            }

            string why = others.Count == 0 ? string.Empty
                : "; the others: " + string.Join(", ", others.GroupBy(o => o).Select(g => $"{g.Count()} {g.Key}"));
            if (count < atLeast) outcome.Fail($"{count} of {total} buildings served, expected at least {atLeast}{why}");
            else outcome.Detail = $"{count} of {total} buildings served";
        }

        /// <summary>Exactly <paramref name="n"/> evacuation orders in force, and how many people they moved.</summary>
        static void ExpectEvacuations(int n, Outcome outcome)
        {
            Core.People.EvacuationLedger ledger = Simulation.People.EvacuationSystem.Of(World.DefaultGameObjectInjectionWorld);
            int inForce = 0;
            if (ledger != null) foreach (Core.People.EvacuationZone z in ledger.Zones) if (z.InForce) inForce++;
            if (inForce != n) outcome.Fail($"{inForce} in force, expected {n}");
            else outcome.Detail = $"{inForce} in force";
        }

        static void ExpectTool(string id, Outcome outcome)
        {
            HudTool active = HudRegistry.Tools.FirstOrDefault(t => t.IsActive());
            if (active?.Id != id) outcome.Fail("in hand: " + (active?.Id ?? "nothing"));
        }

        /// <summary>Every tool and option the HUD has now, with its group, whether it shows and why it is greyed: to write scripts from.</summary>
        static void Dump(string file, Outcome outcome)
        {
            var text = new StringBuilder();
            text.AppendLine("# tools: id | group | name | active | hint");
            foreach (HudTool t in HudRegistry.Tools.OrderBy(t => t.Group).ThenBy(t => t.Order))
            {
                text.AppendLine($"tool {t.Id} | {t.Group} | {t.Name} | {(t.IsActive() ? "on" : "off")}");
            }

            text.AppendLine("# options: id | group | row | name | shown | locked why");
            foreach (HudMenuOption o in HudRegistry.Options.OrderBy(o => o.Group).ThenBy(o => o.Row).ThenBy(o => o.Order))
            {
                string why = null;
                try { why = o.LockedWhy?.Invoke() ?? o.Permission?.Invoke(); }
                catch (Exception e) { why = e.GetType().Name; }
                bool shown = true;
                try { shown = o.Shown == null || o.Shown(); }
                catch (Exception) { shown = false; }
                text.AppendLine($"option {o.Id} | {o.Group} | {o.Row} | {o.Name} | {(shown ? "shown" : "hidden")} | {why}");
            }

            File.WriteAllText(file, text.ToString());
            outcome.Detail = $"{HudRegistry.Tools.Count} tools, {HudRegistry.Options.Count} options to {file}";
        }

        /// <summary>Every line vehicle: its mode, gauge (0: the rules' gauge for its kind), whether it is on order today, and its builds to other gauges.</summary>
        static void DumpVehicles(string file, Outcome outcome)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            long now = q.TryGetSingleton(out Core.SimClock clock) ? clock.CalendarMs : 0;
            var text = new StringBuilder();
            text.AppendLine("# vehicles: id | mode | gauge | second gauge | on order today | builds to other gauges");
            int offered = 0;
            foreach (Core.Transit.TransitVehicleType t in Core.Transit.TransitVehicleCatalog.Types)
            {
                bool on = now == 0 || Core.Transit.TransitVehicleCatalog.Offered(t, now);
                if (on) offered++;
                string gauges = string.Join(" ", Core.Transit.TransitVehicleCatalog.AtEveryGauge(t).Skip(1).Select(b => b.Id));
                text.AppendLine($"vehicle {t.Id} | {t.Mode} | {t.GaugeMm} | {t.SecondGaugeMm} | {(on ? "yes" : "no")} | {gauges}");
            }

            File.WriteAllText(file, text.ToString());
            outcome.Detail = $"{Core.Transit.TransitVehicleCatalog.Types.Count} vehicles, {offered} on order, to {file}";
        }

        /// <summary>
        /// The fill cheat (issue #879) as the building card's button sends it: every
        /// building within <paramref name="radius"/> of a point gets its households
        /// and workers now. Fails when the game refused it (the cheat off) or it found nothing to fill.
        /// </summary>
        static IEnumerator Fill(float3 at, float radius, Outcome outcome)
        {
            var command = new FillBuildingsCommand(at, radius);
            CommandQueue.Enqueue(command);
            for (int f = 0; f < 600 && command.Reason == null && command.HouseholdsSettled + command.Hired == 0; f++) yield return null;
            if (command.Reason != null) outcome.Fail(command.Reason);
            else outcome.Detail = $"{command.HouseholdsSettled} households ({command.PeopleSettled} people) moved in, {command.Hired} hired";
        }

        /// <summary>The fill cheat over a rectangle (issue #879), as the toolbar's area tool sends it; same outcome as <see cref="Fill"/>.</summary>
        static IEnumerator FillRectangle(float2 from, float2 to, Outcome outcome)
        {
            FillBuildingsCommand command = Presentation.Tools.FillAreaTool.Fill(from, to);
            for (int f = 0; f < 600 && command.Reason == null && command.HouseholdsSettled + command.Hired == 0; f++) yield return null;
            if (command.Reason != null) outcome.Fail(command.Reason);
            else outcome.Detail = $"{command.HouseholdsSettled} households ({command.PeopleSettled} people) moved in, {command.Hired} hired";
        }

        /// <summary>
        /// The traffic lanes with an end within <paramref name="radius"/> of a point, and the lanes each leads to:
        /// what vehicles and trains route on, to see why a line cannot run (a track cut at a crossing, the wrong gauge).
        /// </summary>
        void DumpLanes(float2 at, float radius, string file, Outcome outcome)
        {
            Core.Traffic.TrafficNetwork net = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>()?.Sim?.Network;
            if (net == null)
            {
                outcome.Fail("no traffic yet");
                return;
            }

            float2 centre = Ground(at).xz;
            string P(float3 p) => FormattableString.Invariant($"{p.x - m_Origin.x:0} {p.z - m_Origin.z:0}");
            var next = new Dictionary<int, List<int>>();
            foreach (Core.Traffic.Turn t in net.Turns)
            {
                if (!next.TryGetValue(t.FromLane, out List<int> to)) next[t.FromLane] = to = new List<int>();
                to.Add(t.ToLane);
            }

            var text = new StringBuilder("# lanes: id | kind | rail kind (0: not rail) | gauge mm (0: standard) | wired | length m | from x z | to x z | leads to\n");
            int count = 0;
            foreach (Core.Traffic.Lane lane in net.Lanes)
            {
                if (lane.Kind == Core.Traffic.LaneKind.Sidewalk || lane.Path == null || lane.Path.PointCount < 2) continue;
                float3 a = lane.Path[0], b = lane.Path[lane.Path.PointCount - 1];
                if (math.distance(a.xz, centre) > radius && math.distance(b.xz, centre) > radius) continue;
                string to = next.TryGetValue(lane.Id, out List<int> list) ? string.Join(" ", list) : "nothing";
                text.Append(FormattableString.Invariant(
                    $"lane {lane.Id} | {lane.Kind} | {lane.RailKind} | {lane.GaugeMm} | {(lane.Wired ? "yes" : "no")} | {lane.Path.Length:0} | {P(a)} | {P(b)} | {to}\n"));
                count++;
            }

            File.WriteAllText(file, text.ToString());
            outcome.Detail = $"{count} lanes to {file}";
        }

        /// <summary>
        /// <c>notify importance area text</c>: posts a notice to the timeline, as the console's <c>notify</c> does, so a
        /// screenshot can show a toast or an advisor card (a warning or critical one is a toast). The area names the advisor.
        /// </summary>
        static void Notify(string[] w, Outcome outcome)
        {
            if (w.Length < 4 || !Enum.TryParse(w[1], true, out Core.Notifications.Importance importance) ||
                !Enum.TryParse(w[2], true, out Core.Notifications.NotificationArea area))
            {
                outcome.Fail("use: notify info|notable|warning|critical <area> <text>");
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                outcome.Fail("no city is open");
                return;
            }

            using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            long now = q.TryGetSingleton(out Core.SimClock clock) ? clock.CalendarMs : 0;
            Core.Notifications.NotificationFeed.Post(now, area, importance, string.Join(" ", w.Skip(3)));
            outcome.Detail = $"{importance} {area}";
        }

        static IEnumerator Shot(string file, Outcome outcome)
        {
            // With no window (-batchmode, CI in session 0, #908) the end of a frame never comes: draw it offscreen.
            if (Application.isBatchMode)
            {
                yield return OffscreenShots.TakePicture(file, (ok, detail) =>
                {
                    if (ok) outcome.Detail = detail;
                    else outcome.Fail(detail);
                });
                WriteShownTexts(file);
                yield break;
            }

            yield return new WaitForEndOfFrame();
            var texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            texture.Apply();
            File.WriteAllBytes(file, texture.EncodeToPNG());
            Destroy(texture);
            WriteShownTexts(file);
            outcome.Detail = file;
        }
    }
}
