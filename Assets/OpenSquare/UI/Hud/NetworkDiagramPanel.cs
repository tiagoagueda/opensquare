using System.Collections.Generic;
using System.Threading.Tasks;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The network diagram (issue #675): every line running now as a metro map
    /// (<see cref="NetworkDiagram"/>), opened from the lines panel. Names show
    /// on mouse-over, or all at once with the name button; the row of
    /// pictograms under the header hides and shows kinds of line; a station
    /// dragged stays where it was put, for everyone and in the save. A click
    /// on a station goes there, one on a line opens its card. Drawn again when
    /// the lines, the hubs or the places change, laid out off the main thread.
    /// </summary>
    public static class NetworkDiagramPanel
    {
        const string PanelId = "transit.diagram";

        /// <summary>Real seconds a tick may spend looking up stations' names, which are addresses and so searched for.</summary>
        const float NamesSeconds = 0.003f;

        /// <summary>Line chips on the mouse-over at most; the rest are counted.</summary>
        const int ChipsShown = 14;

        static PanelFrame s_Frame;
        static NetworkDiagramView s_View;
        static VisualElement s_Tip, s_TipLines, s_Empty;
        static Label s_TipName;
        static Button s_NamesButton, s_ResetButton;

        /// <summary>Kinds of line hidden: none to begin with, for the whole network is what it is for.</summary>
        static readonly HashSet<TransitMode> s_Hidden = new HashSet<TransitMode>();
        static readonly List<TransitMode> s_Modes = new List<TransitMode>();
        static bool s_ShowNames;

        // What the drawing shown, or being made, is of.
        static TransitGraph s_Graph;
        static (uint, uint, uint, uint, uint) s_LooksVersion;
        static uint s_Places, s_Hubs;
        static bool s_Stale = true;
        static Dictionary<int, LineLook> s_Looks = new Dictionary<int, LineLook>();
        static Task<NetworkDiagram> s_Building;

        static string[] s_Names;
        static bool[] s_Named;

        public static bool IsOpen => s_Frame != null && s_Frame.IsOpen;

        /// <summary>The drawing shown, or null: for the console and tests.</summary>
        public static NetworkDiagram Shown => s_View?.Diagram;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Frame = null;
            s_View = null;
            s_Hidden.Clear();
            s_Modes.Clear();
            s_ShowNames = false;
            Forget();
        }

        static void Forget()
        {
            s_Graph = null;
            s_Stale = true;
            s_Building = null;
            s_Looks = new Dictionary<int, LineLook>();
            s_Names = null;
            s_Named = null;
        }

        public static void Register()
        {
            // Registered again (a new HUD or language): the old panel leaves the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            Forget();

            // TRANSLATORS: Title of the panel that draws the public transport lines as a metro map, not to scale
            var frame = new PanelFrame(PanelId, HudSlot.Manage, IconKind.Team, "Network diagram", scroll: false);
            s_Frame = frame;
            frame.Root.AddToClassList("os-diagram-frame");
            frame.SetHelp();

            // TRANSLATORS: Button of the network diagram. Short text: keep the translation short too
            s_NamesButton = Named(Ui.IconButton(IconKind.Tag, "Show every station's name", ToggleNames, "os-frame-button"), "transit.diagram.names");
            frame.Tools.Add(s_NamesButton);
            // TRANSLATORS: Button of the network diagram: zoom so that all of it shows. Short text: keep the translation short too
            frame.Tools.Add(Named(Ui.IconButton(IconKind.Measure, "Show the whole network", () => s_View.Fit(), "os-frame-button"), "transit.diagram.fit"));
            // TRANSLATORS: Button of the network diagram: stations the player dragged go back where the game would draw them
            s_ResetButton = Named(Ui.IconButton(IconKind.ResetView, "Lay out again: stations moved by hand go back", () => CommandQueue.Enqueue(new ResetDiagramCommand(0, true)), "os-frame-button"), "transit.diagram.reset");
            frame.Tools.Add(s_ResetButton);

            var view = new NetworkDiagramView();
            s_View = view;
            frame.Body.Add(view);
            view.StationClicked += s => Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(new float3(s.MapX, 0f, s.MapZ));
            view.LineClicked += id =>
            {
                if (s_Looks.TryGetValue(id, out LineLook look)) PickTool.OpenLine?.Invoke(look.Kind, look.Number);
            };
            view.StationMoved += Move;
            view.StationReleased += Release;
            view.Hovered += ShowTip;

            s_Empty = Ui.Box("os-col", "os-diagram-empty");
            s_Empty.Add(new Icon(IconKind.BusLine).Classes("os-lead-lg"));
            s_Empty.Add(Ui.Text("No line runs yet.", "os-dim"));
            s_Empty.SetShown(false);
            frame.Body.Add(s_Empty);

            s_Tip = Ui.Box("os-panel", "os-col", "os-diagram-tip");
            s_Tip.pickingMode = PickingMode.Ignore;
            s_TipName = Ui.Raw(string.Empty, "os-diagram-tip-name");
            s_TipLines = Ui.Box("os-row", "os-wrap-items");
            s_Tip.Add(s_TipName);
            s_Tip.Add(s_TipLines);
            s_Tip.SetShown(false);
            view.Add(s_Tip);

            frame.Root.schedule.Execute(Follow).Every(100);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });
        }

        static Button Named(Button button, string name)
        {
            button.name = name;   // for scripted runs (-osuiscript)
            return button;
        }

        /// <summary>The lines panel's button.</summary>
        // TRANSLATORS: Button of the lines panel: opens a drawing of the network as a metro map, not to scale
        public static Button OpenButton() => Named(Ui.IconButton(IconKind.Team, "Network diagram: the lines as a metro map", Toggle, "os-frame-button"), "transit.diagram.open");

        public static void Toggle()
        {
            if (s_Frame == null) return;
            if (s_Frame.IsOpen) s_Frame.Close();
            else s_Frame.Open();
        }

        public static void Open()
        {
            if (!IsOpen) Toggle();
        }

        // ---------------------------------------------------------------- keeping up

        static void Follow()
        {
            if (!IsOpen) return;
            World world = World.DefaultGameObjectInjectionWorld;
            TransitDemandSystem demand = world != null && world.IsCreated ? world.GetExistingSystemManaged<TransitDemandSystem>() : null;
            if (demand == null) return;
            EntityManager em = world.EntityManager;

            if (s_Building != null && s_Building.IsCompleted)
            {
                Task<NetworkDiagram> done = s_Building;
                s_Building = null;
                if (done.IsFaulted) Debug.LogException(done.Exception);
                else Show(done.Result);
            }

            TransitGraph graph = demand.LinesNow();
            uint hubs = TransitHubSystem.Of(world)?.Hubs.Version ?? 0;
            (uint, uint, uint, uint, uint) looks = TransitLineLooks.Version(em);
            if (looks != s_LooksVersion || graph != s_Graph)
            {
                s_LooksVersion = looks;
                s_Looks = TransitLineLooks.All(em);
                ShowModes(graph);
                if (graph == s_Graph && s_Building == null) s_View.Recolour(s_Looks);
            }

            s_Stale |= graph != s_Graph || hubs != s_Hubs || demand.Diagram.Version != s_Places;
            if (s_Stale && s_Building == null)
            {
                s_Stale = false;
                s_Graph = graph;
                s_Hubs = hubs;
                s_Places = demand.Diagram.Version;
                s_Building = Build(graph, demand.Diagram);
            }

            s_ResetButton.SetEnabled(demand.Diagram.Count > 0);
            if (s_ShowNames) FindNames(world);
        }

        /// <summary>Copies what the layout reads, and lays it out on another thread: a big network takes longer than a frame.</summary>
        static Task<NetworkDiagram> Build(TransitGraph graph, DiagramPlaces diagram)
        {
            (List<DiagramStop> stops, List<DiagramLine> lines) = Input(graph, s_Hidden);
            var places = new Dictionary<long, (float x, float z)>();
            foreach (KeyValuePair<long, (float x, float z)> p in diagram.Places) places[p.Key] = p.Value;
            return Task.Run(() => NetworkDiagram.Build(stops, lines, places));
        }

        /// <summary>The network as the diagram takes it: the lines of the kinds not hidden, without street lifts.</summary>
        public static (List<DiagramStop> stops, List<DiagramLine> lines) Input(TransitGraph graph, ICollection<TransitMode> hidden)
        {
            var stops = new List<DiagramStop>();
            var lines = new List<DiagramLine>();
            if (graph == null) return (stops, lines);
            foreach (TransitGraph.Stop s in graph.Stops) stops.Add(new DiagramStop(s.Key, s.X, s.Z, s.Hub));
            foreach (TransitGraph.Line l in graph.Lines)
            {
                if (TransitLineLooks.IsLine(l.Id) && (hidden == null || !hidden.Contains(l.Mode))) lines.Add(new DiagramLine(l.Id, l.Round));
            }

            return (stops, lines);
        }

        static void Show(NetworkDiagram diagram)
        {
            s_Names = new string[diagram.Stations.Count];
            s_Named = new bool[diagram.Stations.Count];
            s_View.Show(diagram, s_Looks);
            // With every kind hidden the map stays, empty: there are lines.
            bool none = diagram.Stations.Count == 0 && s_Modes.Count == 0;
            s_View.SetShown(!none);
            s_Empty.SetShown(none);
        }

        // ---------------------------------------------------------------- kinds of line

        static void ShowModes(TransitGraph graph)
        {
            var modes = new SortedSet<TransitMode>();
            if (graph != null)
            {
                foreach (TransitGraph.Line l in graph.Lines) if (TransitLineLooks.IsLine(l.Id)) modes.Add(l.Mode);
            }

            if (modes.SetEquals(s_Modes) && s_Frame.Under.childCount == s_Modes.Count) return;
            s_Modes.Clear();
            s_Modes.AddRange(modes);
            s_Frame.Under.Clear();
            foreach (TransitMode m in s_Modes)
            {
                TransitMode mode = m;
                Button button = null;
                button = Named(Ui.IconButton(TransitSystemIcons.Of(mode), null, () =>
                {
                    if (!s_Hidden.Remove(mode)) s_Hidden.Add(mode);
                    button.SetSelected(!s_Hidden.Contains(mode));
                    s_Stale = true;
                }), "transit.diagram.mode." + (int)mode);
                button.tooltip = Translations.T(TransitSystems.Of(mode).Name);
                button.SetSelected(!s_Hidden.Contains(mode));
                s_Frame.Under.Add(button);
            }

            // One kind only: nothing to choose, unless it is the one hidden.
            s_Frame.Under.SetShown(s_Modes.Count > 1 || s_Hidden.Count > 0);
        }

        // ---------------------------------------------------------------- moving stations

        static DiagramPlaces Places()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated ? world.GetExistingSystemManaged<TransitDemandSystem>()?.Diagram : null;
        }

        static void Move(DiagramStation station, float x, float y)
        {
            DiagramPlaces places = Places();
            if (places == null || Mathf.RoundToInt(station.X) == x && Mathf.RoundToInt(station.Y) == y && station.Pinned) return;
            (float px, float pz) = s_View.Diagram.PlaceOf(x, y);
            px = Mathf.Clamp(px, -DiagramPlaces.MaxMetres, DiagramPlaces.MaxMetres);
            pz = Mathf.Clamp(pz, -DiagramPlaces.MaxMetres, DiagramPlaces.MaxMetres);
            CommandQueue.Enqueue(new MoveDiagramStationCommand(places.KeyOf(station), px, pz));
        }

        static void Release(DiagramStation station)
        {
            DiagramPlaces places = Places();
            if (places == null) return;
            foreach (long key in station.Keys)
            {
                if (places.Places.ContainsKey(key)) CommandQueue.Enqueue(new ResetDiagramCommand(key));
            }
        }

        // ---------------------------------------------------------------- names

        static void ToggleNames()
        {
            s_ShowNames = !s_ShowNames;
            s_NamesButton.SetSelected(s_ShowNames);
            s_View.ShowNames(s_ShowNames ? s_Names : null);
        }

        static string NameOf(World world, int station)
        {
            if (s_Names == null || station >= s_Names.Length) return null;
            if (!s_Named[station])
            {
                DiagramStation s = s_View.Diagram.Stations[station];
                s_Named[station] = true;
                s_Names[station] = LineChips.StopName(world, s.Hub, s.MapX, s.MapZ);
            }

            return s_Names[station];
        }

        /// <summary>Looks up names not known yet, a few milliseconds' worth, and writes them on the drawing.</summary>
        static void FindNames(World world)
        {
            if (s_Names == null) return;
            float until = Time.realtimeSinceStartup + NamesSeconds;
            bool found = s_View.NamesShown != s_Names;
            for (int i = 0; i < s_Names.Length; i++)
            {
                if (s_Named[i]) continue;
                found = true;
                NameOf(world, i);
                if (Time.realtimeSinceStartup > until) break;
            }

            if (found) s_View.ShowNames(s_Names);
        }

        static void ShowTip(int station, int line, Vector2 at)
        {
            NetworkDiagram diagram = s_View.Diagram;
            if (diagram == null || station < 0 && line < 0)
            {
                s_Tip.SetShown(false);
                return;
            }

            object of = station >= 0 ? (object)diagram.Stations[station] : line;
            if (!of.Equals(s_Tip.userData) || s_Tip.ClassListContains("os-hidden"))
            {
                s_Tip.userData = of;
                s_TipLines.Clear();
                string name = null;
                IReadOnlyList<int> lines = new[] { line };
                if (station >= 0)
                {
                    name = NameOf(World.DefaultGameObjectInjectionWorld, station);
                    lines = diagram.Stations[station].Lines;
                }
                else if (s_Looks.TryGetValue(line, out LineLook look))
                {
                    name = look.Name;
                }

                s_TipName.text = name ?? string.Empty;
                s_TipName.SetShown(!string.IsNullOrEmpty(name));
                for (int i = 0; i < lines.Count && i < ChipsShown; i++)
                {
                    Button chip = LineChips.Of(s_Looks.TryGetValue(lines[i], out LineLook l) ? l : null, lines[i]);
                    chip.pickingMode = PickingMode.Ignore;
                    s_TipLines.Add(chip);
                }

                if (lines.Count > ChipsShown) s_TipLines.Add(Ui.Raw("+" + (lines.Count - ChipsShown).ToString(Translations.Culture), "os-dim"));
                s_Tip.SetShown(true);
            }

            // Beside the pointer, on the side with more room.
            bool left = at.x > s_View.layout.width * 0.6f, above = at.y > s_View.layout.height * 0.6f;
            s_Tip.style.left = left ? StyleKeyword.Auto : at.x + 16f;
            s_Tip.style.right = left ? s_View.layout.width - at.x + 12f : StyleKeyword.Auto;
            s_Tip.style.top = above ? StyleKeyword.Auto : at.y + 16f;
            s_Tip.style.bottom = above ? s_View.layout.height - at.y + 12f : StyleKeyword.Auto;
        }
    }
}
