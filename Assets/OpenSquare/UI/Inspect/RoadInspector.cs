using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a road (issue #566): a click on a street shows its name, its
    /// class, speed limit, its street's length and its own, and renames the
    /// whole street (issue #627) through <see cref="RenameStreetCommand"/>;
    /// at its ends it splits the street or joins another to it.
    /// It picks only where nothing else is nearer (a building, a vehicle).
    /// </summary>
    public sealed partial class RoadInspector : IInspector
    {
        /// <summary>The lengths of works offered, days. Declared before <see cref="Instance"/>, whose construction reads it.</summary>
        static readonly int[] WorksDays = { 1, 7, 30, 90 };

        public static readonly RoadInspector Instance = new RoadInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            InspectPanel.Register(Instance);
            RoadTool.RoadEditRequested -= OpenEdit;
            RoadTool.RoadEditRequested += OpenEdit;
        }

        /// <summary>
        /// A road double-clicked with a drawing tool (#412): its card, on the Lanes page for a
        /// road or a street; a railway or tram track takes the upgrade tool with its section, as
        /// the card's Edit does.
        /// </summary>
        static void OpenEdit(Entity segment)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !Instance.Exists(world.EntityManager, new InspectTarget(segment))) return;
            CrossSection section = SegmentCrossSection.Read(world.EntityManager, segment);
            if (section != null && section.Network == TrackNetwork.Road) NetworkPieceCard.Open(Instance, new InspectTarget(segment), LaneEditorHud.LanesPage);
            else RoadTool.EditRoad(section);
        }

        /// <summary>How far from a road's centre line a click on the ground still picks it, metres.</summary>
        const float PickRadius = 6f;

        TextField m_Name;
        InspectTarget m_Shown;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            // A bridge's deck stands above the ground behind it (#1765).
            if (PickDeck(em, ray, groundDistance, out Entity deck, out float deckDistance))
            {
                target = new InspectTarget(deck);
                distance = deckDistance + 0.5f;
                return true;
            }

            if (float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 p = ray.GetPoint(groundDistance);
            Entity segment = RoadNetworkEditor.FindSegment(em, new float3(p.x, p.y, p.z), PickRadius, out _);
            if (segment == Entity.Null) return false;
            target = new InspectTarget(segment);
            // A little behind the ground, so whatever stands on the road (a vehicle, a stop) is picked first.
            distance = groundDistance + 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<RoadSegment>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity segment = target.Entity;
            string name = StreetNameEditor.Get(em, segment);
            CrossSection section = SegmentCrossSection.Read(em, segment);
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            uint street = StreetEditor.StreetOf(em, segment);
            view.Title(IconOf(section), name.Length > 0 ? name : Unnamed(section),
                // TRANSLATORS: A heading in the road inspector. {0} is the t; {1} is a speed
                section != null ? Translations.T("{0}, {1}", Translations.T(section.Name ?? "Road"), DisplayUnits.Speed(section.SpeedLimit * 3.6f)) : null);
            float streetLength = street != 0 ? StreetEditor.LengthOf(em, street) : 0f;
            if (streetLength > data.Length + 0.5f)
            {
                // TRANSLATORS: A row in a panel in the road inspector, beside the road icon. {0} is a length; {1} is a length
                view.Row(IconKind.Road, Translations.T("Street {0} long; this stretch {1}", DisplayUnits.Length(streetLength), DisplayUnits.Length(data.Length)));
            }
            else
            {
                // TRANSLATORS: A row in a panel in the road inspector, beside the road icon. {0} is a length
                view.Row(IconKind.Road, Translations.T("{0} long", DisplayUnits.Length(data.Length)));
            }
            view.GoTo(data.Curve.Position(0.5f));
            if (section == null || section.Network != TrackNetwork.Rail) view.Lens("traffic");
            if (section != null && section.Network == TrackNetwork.Road)
            {
                // Its lanes, changed in place on the card's Lanes page (#483, #733).
                InspectTarget shown = target;
                view.Edit("road.upgrade", () => NetworkPieceCard.Open(Instance, shown, LaneEditorHud.LanesPage));
            }
            else
            {
                view.Edit("road.upgrade", () => RoadTool.EditRoad(section));   // build mode on it (#412): the upgrade tool, with its lanes taken
            }

            view.Role("road.upgrade");
            FillPiece(em, segment, section, data, view);

            // The name field keeps what the player is typing across the panel's refreshes.
            bool fresh = m_Name == null || !m_Shown.Same(target);
            m_Name ??= new TextField { maxLength = StreetNames.MaxChars };
            if (fresh) m_Name.SetValueWithoutNotify(name);
            m_Shown = target;
            float3 at = data.Curve.Position(0.5f);
            // TRANSLATORS: A row in a panel in the road inspector, beside the tag icon. Short text: keep the translation short too
            VisualElement row = view.Row(IconKind.Tag, Translations.T("Name"));
            m_Name.AddToClassList("os-grow");
            row.Add(m_Name);
            // TRANSLATORS: A button label in the road inspector. Short text: keep the translation short too
            row.Add(Ui.Button("Rename", () => CommandQueue.Enqueue(new RenameStreetCommand(at, m_Name.value, street))));
            view.Note(Translations.T("Renaming names the whole street: every stretch of road it runs along."));
            if (street != 0) FillStreetEnds(em, segment, data, street, at, view);
            RoadPieceFacts.Lines(em, view, RoadPieceFacts.LanesOf(em, segment));   // the transit lines along it (#411)
            FillTrace(view, Instance, target, junction: false);   // where its traffic comes from and goes (#666)

            if (section != null && section.Network != TrackNetwork.Rail && BusStopRules.CarriesBuses(section)) FillTrafficByHour(em, segment, section, data.Length, view);
            if (em.HasComponent<RoadTunnel>(segment)) FillTunnel(em, segment, at, view);
            if (BridgeOperations.IsBridged(em, segment)) FillBridge(em, segment, view);
            NetworkPieceCard.FillPages(NetworkPiece.Segment, em, target, view);
        }

        // ---------- Route tracing (#666) ----------

        static InspectPanel s_Panel;

        /// <summary>
        /// The trace button of a road's or a junction's card (#666): on, the map shows where
        /// the vehicles there come from and go (<see cref="RouteTraceView"/>), and the card
        /// counts their trips by kind in pictures, the figures on mouse-over. The trace
        /// gathers while the card stays open on it; closing the card clears it.
        /// </summary>
        internal static void FillTrace(InspectView view, IInspector inspector, in InspectTarget target, bool junction)
        {
            Entity traced = target.Entity;
            InspectTarget shown = target;
            bool on = RouteTraceView.IsTracing(traced);
            VisualElement row = view.Row(IconKind.Split, on ? Translations.T("Tracing where this traffic comes from and goes") : Translations.T("Where does this traffic come from and go?"));
            System.Func<bool> stillShown = () =>
            {
                if (s_Panel == null) s_Panel = UnityEngine.Object.FindAnyObjectByType<InspectPanel>();
                return s_Panel != null && s_Panel.IsOpen && s_Panel.Inspector == inspector && s_Panel.Target.Same(shown);
            };
            if (on)
            {
                // TRANSLATORS: A button label in the road inspector, beside the eye off icon. Short text: keep the translation short too
                row.Add(Ui.IconButton(IconKind.EyeOff, "Stop tracing", RouteTraceView.Stop, "os-quiet"));
            }
            else if (junction)
            {
                row.Add(Ui.IconButton(IconKind.Eye, "Trace: show on the map where the vehicles through this junction come from and go, and how they turn", () => RouteTraceView.TraceJunction(traced, stillShown), "os-quiet"));
            }
            else
            {
                row.Add(Ui.IconButton(IconKind.Eye, "Trace: show on the map where the vehicles on this road come from and go", () => RouteTraceView.TraceRoad(traced, stillShown), "os-quiet"));
            }

            if (!on)
            {
                return;
            }

            RouteTrace trace = RouteTraceView.Trace;
            if (trace.Vehicles == 0)
            {
                view.Note(Translations.T("Watching for vehicles…"));
                return;
            }

            // The trips by kind, in pictures: a bar each as long as its share, the figures on mouse-over.
            var kinds = Ui.Box("os-row", "os-inspect-row");
            kinds.style.flexWrap = Wrap.Wrap;
            foreach (TraceKind kind in RouteTrace.Kinds)
            {
                long n = trace.Count(kind);
                if (n == 0) continue;
                var tile = Ui.Box("os-row", "os-people-tile");
                tile.Add(new Icon(TraceIcon(kind)).Classes("os-lead-sm"));
                var bar = Ui.Box("os-trace-bar");
                bar.style.height = 6;
                bar.style.width = Mathf.Max(3f, 48f * n / trace.Trips);
                bar.style.backgroundColor = UiColours.Tone(UiTone.Info);
                tile.Add(bar);
                // TRANSLATORS: A tooltip in the road inspector. {0} is the trace name; {1} is a number; {2} is a percentage
                tile.tooltip = Translations.T("{0}: {1} trips ({2})", TraceName(kind), DisplayUnits.Count(n), DisplayUnits.Permille((int)(n * 1000 / trace.Trips)));
                kinds.Add(tile);
            }

            view.Add(kinds);

            // What the discs on the map stand for: a coloured dot per kind of place, its name on mouse-over.
            var ends = Ui.Box("os-row", "os-inspect-row");
            ends.style.flexWrap = Wrap.Wrap;
            foreach (TraceEnd end in System.Enum.GetValues(typeof(TraceEnd)))
            {
                var dot = Ui.Box("os-trace-end");
                dot.style.width = dot.style.height = 12;
                dot.style.marginRight = 4;
                dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = 6;
                Rgb colour = RouteTraceView.EndColour(end);
                dot.style.backgroundColor = UiColours.Of(colour);
                dot.tooltip = EndName(end);
                ends.Add(dot);
            }

            Ui.LocaliseTooltip(ends, "Discs on the map: where the trips start (full) and end (with a white middle), by kind of place, as large as their trips");
            view.Add(ends);

            // TRANSLATORS: A text in the road inspector. {0} is the count; {1} is a number
            string counted = Translations.N(trace.Vehicles, "{0} vehicle seen so far, {1} trips", "{0} vehicles seen so far, {1} trips", DisplayUnits.Count(trace.Trips));
            view.Note(trace.Full ? counted + " " + Translations.T("(as many as a trace keeps)") : counted);
            if (trace.Sampled)
            {
                view.Note(Translations.T("At this pace only a sample of trips is driven; each vehicle counts for the trips it stands for."));
            }
        }

        static IconKind TraceIcon(TraceKind kind) => kind switch
        {
            TraceKind.Work => IconKind.Work,
            TraceKind.School => IconKind.Pupil,
            TraceKind.Shopping => IconKind.Shop,
            TraceKind.Leisure => IconKind.Trees,
            TraceKind.Freight => IconKind.Freight,
            TraceKind.Transit => IconKind.BusLine,
            TraceKind.Service => IconKind.Transport,
            _ => IconKind.Globe,
        };

        static string TraceName(TraceKind kind) => kind switch
        {
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceKind.Work => Translations.T("Work"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceKind.School => Translations.T("School"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceKind.Shopping => Translations.T("Shopping"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceKind.Leisure => Translations.T("Leisure"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceKind.Freight => Translations.T("Freight"),
            TraceKind.Transit => Translations.T("Buses, trams and trains"),
            TraceKind.Service => Translations.T("Services and taxis"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            _ => Translations.T("Through traffic"),
        };

        static string EndName(TraceEnd end) => end switch
        {
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceEnd.Home => Translations.T("Homes"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceEnd.Work => Translations.T("Workplaces"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceEnd.School => Translations.T("Schools"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceEnd.Shop => Translations.T("Shops"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            TraceEnd.Leisure => Translations.T("Leisure"),
            TraceEnd.Firm => Translations.T("Firms and yards"),
            TraceEnd.Edge => Translations.T("The map edge"),
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            _ => Translations.T("Elsewhere"),
        };

        // ---------- The piece itself (#411, #435, M12 G1) ----------

        /// <summary>The picture beside a piece's name: a road, a tram or a train. The card shown over the map uses it too (<see cref="HoverCard"/>).</summary>
        internal static IconKind IconOf(CrossSection section) =>
            section == null ? IconKind.Road
            : section.Network == TrackNetwork.Rail ? IconKind.Train
            : section.Network == TrackNetwork.Tram ? IconKind.Tram
            : IconKind.Road;

        /// <summary>
        /// What a piece with no street name is called: a road, a tram track, or its railway's kind. The card shown over
        /// the map (<see cref="HoverCard"/>) heads the piece with the same name, so a railway is not an "Unnamed road" there.
        /// </summary>
        internal static string Unnamed(CrossSection section)
        {
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            if (section == null || section.Network == TrackNetwork.Road) return Translations.T("Unnamed road");
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            if (section.Network == TrackNetwork.Tram) return Translations.T("Tram track");
            Core.Rail.RailCrossSection rail = RailSections.RailOf(section);
            // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
            return rail == null ? Translations.T("Railway") : rail.Kind switch
            {
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                Core.Rail.RailKind.LightRail => Translations.T("Light rail"),
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                Core.Rail.RailKind.Metro => Translations.T("Metro track"),
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                Core.Rail.RailKind.Commuter => Translations.T("Suburban railway"),
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                Core.Rail.RailKind.HighSpeed => Translations.T("High-speed railway"),
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                Core.Rail.RailKind.Rack => Translations.T("Rack railway"),
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                Core.Rail.RailKind.Maglev => Translations.T("Maglev guideway"),
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                _ => Translations.T("Railway"),
            };
        }

        /// <summary>
        /// A railway's line speed and the restriction signed on it (#1002), with a
        /// step slower and a step faster (<see cref="SetTrackRestrictionCommand"/>).
        /// </summary>
        static void TrackSpeedRow(CrossSection section, float3 at, InspectView view)
        {
            float line = TrackRestrictions.LineKmh(section);
            float now = TrackRestrictions.OfKmh(section);
            VisualElement row = view.Row(IconKind.Train, now > 0f
                    // TRANSLATORS: Track inspector row. {0} is the speed restriction signed on this stretch of railway, {1} the speed its track and curves allow; both with their unit.
                    ? Translations.T("Trains slow to {0} here; the line speed is {1}", DisplayUnits.Speed(now), DisplayUnits.Speed(line))
                    // TRANSLATORS: Track inspector row. {0} is the speed this stretch of railway's track and curves allow, with its unit.
                    : Translations.T("Line speed {0}", DisplayUnits.Speed(line)),
                null, now > 0f ? FactTone.Warning : FactTone.Normal);
            // In steps of the player's units: 10 km/h, or 5 mph (#1002).
            UnitSystem units = DisplayUnits.System;
            float slower = Core.Rail.RailSpeedLimits.Slower(line, now, units: units), faster = Core.Rail.RailSpeedLimits.Faster(line, now, units: units);
            Button less = Ui.IconButton(IconKind.Minus, "Restrict the trains here a step more", () => CommandQueue.Enqueue(SetTrackRestrictionCommand.InUnits(at, slower, units)));
            less.SetEnabled(slower > 0f && (now <= 0f || slower < now - 0.5f));
            row.Add(less);
            Button more = Ui.IconButton(IconKind.Plus, "Let the trains here run a step faster, up to the line speed", () => CommandQueue.Enqueue(SetTrackRestrictionCommand.InUnits(at, faster, units)));
            more.SetEnabled(now > 0f);
            row.Add(more);
        }

        /// <summary>
        /// What every piece of road or track says (issues #411, #435): who
        /// owns it, how it meets the ground, its lanes and parking, the wires
        /// over it and the walls beside it, the utilities under it and how
        /// loaded they are, and its upkeep; and links to the junctions at its
        /// ends.
        /// </summary>
        static void FillPiece(EntityManager em, Entity segment, CrossSection section, RoadSegment data, InspectView view)
        {
            if (section == null) return;
            bool track = section.Network == TrackNetwork.Rail;
            NetworkPieceCard.OwnerRow(view, RoadCosts.IsState(section),
                track ? Translations.T("A state railway: the state builds and runs it.") : Translations.T("A state road: the state builds and runs it."));

            // What it has, not only what it was allowed: a road that may bore and bridge can do either, or both (#1765).
            bool bridged = BridgeOperations.IsBridged(em, segment), bored = em.HasComponent<RoadTunnel>(segment);
            if (bridged)
            {
                if (bored) view.Row(IconKind.RoadTunnel, Translations.T("In a tunnel where it runs deep under the ground"));
                view.Row(IconKind.RoadElevated, Translations.T("On a viaduct where it runs high above the ground"));
            }
            else if (bored || data.Vertical.Tunnels())
            {
                view.Row(IconKind.RoadTunnel, Translations.T("In a tunnel where it runs deep under the ground"));
            }
            else if (data.Vertical.Elevates())
            {
                view.Row(IconKind.RoadElevated, Translations.T("On a viaduct where it runs high above the ground"));
            }
            else
            {
                view.Row(IconKind.RoadFollowTerrain, Translations.T("On the ground"));
            }

            if (!track)
            {
                int forward = section.Count(LaneType.Driving, LaneDirection.Forward), backward = section.Count(LaneType.Driving, LaneDirection.Backward);
                int bus = section.Count(LaneType.Bus, LaneDirection.Forward) + section.Count(LaneType.Bus, LaneDirection.Backward);
                int bike = section.Count(LaneType.Biking, LaneDirection.Forward) + section.Count(LaneType.Biking, LaneDirection.Backward) + section.Count(LaneType.Biking, LaneDirection.Both);
                int parking = section.Count(LaneType.Parking, LaneDirection.Forward) + section.Count(LaneType.Parking, LaneDirection.Backward) + section.Count(LaneType.Parking, LaneDirection.Both);
                if (forward + backward > 0)
                {
                    view.Row(IconKind.Traffic, section.IsOneWay
                        // TRANSLATORS: A row in a panel in the road inspector, beside the traffic icon. {0} is the count
                        ? Translations.N(forward + backward, "One way, {0} lane", "One way, {0} lanes")
                        // TRANSLATORS: A row in a panel in the road inspector, beside the traffic icon. {0} is the count; {1} is the backward
                        : Translations.N(forward, "{0} lane one way, {1} the other", "{0} lanes one way, {1} the other", backward));
                }

                // TRANSLATORS: A row in a panel in the road inspector, beside the bus line icon. {0} is the count
                if (bus > 0) view.Row(IconKind.BusLine, Translations.N(bus, "{0} bus lane", "{0} bus lanes"));
                // TRANSLATORS: A row in a panel in the road inspector, beside the transport icon. {0} is the count
                if (bike > 0) view.Row(IconKind.Transport, Translations.N(bike, "{0} cycle lane", "{0} cycle lanes"));
                // TRANSLATORS: A row in a panel in the road inspector, beside the surface parking icon. {0} is the count
                if (parking > 0) view.Row(IconKind.SurfaceParking, Translations.N(parking, "Parking along {0} side", "Parking along {0} sides"));
            }

            if (section.Overhead != OverheadWires.None)
            {
                view.Row(IconKind.Electric, (section.Overhead & OverheadWires.RailCatenary) != 0 ? Translations.T("Electrified: overhead wires")
                    : (section.Overhead & OverheadWires.ThirdRail) != 0 ? Translations.T("Electrified: a third rail")
                    : (section.Overhead & OverheadWires.TramCatenary) != 0 ? Translations.T("Tram wires overhead")
                    : Translations.T("Trolleybus wires overhead"));
            }
            else if (track)
            {
                // TRANSLATORS: A row in a panel in the road inspector, beside the electric icon. Short text: keep the translation short too
                view.Row(IconKind.Electric, Translations.T("Not electrified"));
            }

            if (track) TrackSpeedRow(section, data.Curve.Position(0.5f), view);

            if (section.NoiseWalls != NoiseWallSides.None) view.Row(IconKind.Sound, Translations.T("Noise walls beside it"));

            // The utilities it carries, each with how loaded it is at the last solve.
            foreach (Core.Networks.UndergroundModule module in section.Modules)
            {
                string load = Simulation.Utilities.UtilityStatus.Modules.TryGetValue((segment, module.Kind, module.Rating), out Simulation.Utilities.LineStatus status) && status.Live
                    // TRANSLATORS: A text in the road inspector. {0} is a number
                    ? Translations.T("{0} % of what it can carry", DisplayUnits.Number(status.LoadPermille / 10.0, "0"))
                    : Translations.T("Nothing through it now");
                // TRANSLATORS: A row in a panel in the road inspector. {0} is the kind name; {1} is the load
                view.Row(NetworkPieceCard.KindIcon(module.Kind), Translations.T("{0} under it: {1}", NetworkPieceCard.KindName(module.Kind), load),
                    null, status.Tripped ? FactTone.Warning : FactTone.Normal);
            }

            long upkeep = RoadCosts.UpkeepPerYear(section, data.Length).Total;
            // TRANSLATORS: A row in a panel in the road inspector, beside the money icon. {0} is an amount of money
            if (upkeep > 0) view.Row(IconKind.Money, Translations.T("Upkeep {0} a year", DisplayUnits.Money(upkeep / 100.0)));

            // Its surface, what happened on it and where it is (#411).
            if (!track) RoadPieceFacts.Wear(view, segment);
            RoadPieceFacts.Accidents(em, view, RoadPieceFacts.Along(data), RoadPieceFacts.RoadAccidentRadius);
            RoadPieceFacts.District(view, data.Curve.Position(0.5f));

            // Its ends: a junction is a link to its card.
            var ends = Ui.Box("os-row", "os-inspect-row");
            ends.style.flexWrap = Wrap.Wrap;
            foreach (Entity node in new[] { data.Start, data.End })
            {
                if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) continue;
                int arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length;
                if (arms < 3) continue;
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                ends.Add(NetworkPieceCard.Link(Translations.T("Junction"), Translations.T("Open the junction at this end"), JunctionInspector.Instance, new InspectTarget(node)));
            }

            if (ends.childCount > 0) view.Add(ends);
        }

        // ---------- The street's ends (#627) ----------

        /// <summary>
        /// At each end of the road: a button to split the street there, where
        /// it goes on past that end, and one to join each other street that
        /// meets it there (<see cref="SplitStreetCommand"/>, <see cref="JoinStreetsCommand"/>).
        /// </summary>
        static void FillStreetEnds(EntityManager em, Entity segment, RoadSegment data, uint street, float3 at, InspectView view)
        {
            var buttons = Ui.Box("os-row", "os-inspect-row");
            buttons.style.flexWrap = Wrap.Wrap;
            var joined = new HashSet<uint>();
            foreach (Entity node in new[] { data.Start, data.End })
            {
                if (!em.HasBuffer<NodeSegment>(node)) continue;
                float3 corner = em.GetComponentData<RoadNode>(node).Position;
                bool goesOn = false;
                var arms = new List<Entity>();
                foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, isReadOnly: true)) arms.Add(n.Segment);
                foreach (Entity arm in arms)
                {
                    if (arm == segment) continue;
                    RoadSegment armData = em.GetComponentData<RoadSegment>(arm);
                    uint other = StreetEditor.StreetOf(em, arm);
                    if (other == street) goesOn = true;
                    else if (other != 0 && joined.Add(other))
                    {
                        float3 there = armData.Curve.Position(0.5f);
                        buttons.Add(Ui.Plain(new Button(() => SentCommands.Send(new JoinStreetsCommand(at, there)))
                        {
                            // TRANSLATORS: A tooltip in the road inspector. {0} is the 
                            text = Translations.T("Join {0}", StreetNameEditor.Get(em, arm)),
                            tooltip = Translations.T("Make it part of this street, with this street's name"),
                        }));
                    }
                }

                if (!goesOn) continue;
                float3 away = corner - at;
                buttons.Add(Ui.Plain(new Button(() => SentCommands.Send(new SplitStreetCommand(corner, at)))
                {
                    // TRANSLATORS: A tooltip in the road inspector. {0} is the towards
                    text = Translations.T("Split at the {0} end", Towards(away.x, away.z)),
                    tooltip = Translations.T("This road and the street beyond it on this side become a new street, with a new name"),
                }));
            }

            if (buttons.childCount > 0) view.Add(buttons);
        }

        /// <summary>The compass point a ground direction (X east, Z north) is towards, translated.</summary>
        internal static string Towards(float x, float z)
        {
            int point = (int)math.round(math.atan2(x, z) / (math.PI / 4f)) & 7;
            switch (point)
            {
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 0: return Translations.T("north");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 1: return Translations.T("north-east");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 2: return Translations.T("east");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 3: return Translations.T("south-east");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 4: return Translations.T("south");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 5: return Translations.T("south-west");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                case 6: return Translations.T("west");
                // TRANSLATORS: A text in the road inspector. Short text: keep the translation short too
                default: return Translations.T("north-west");
            }
        }

        // ---------- Traffic by hour (#731) ----------

        static string Clock(int hour) => (hour % 24).ToString("00", CultureInfo.InvariantCulture) + ":00";

        /// <summary>
        /// The road's typical day (<see cref="TrafficByHour{TKey}"/>): bars of
        /// the vehicles on it hour by hour, its rush hours, its busiest hour and
        /// the speed then, and a warning near or over capacity.
        /// </summary>
        static void FillTrafficByHour(EntityManager em, Entity segment, CrossSection section, float length, InspectView view)
        {
            view.Section(IconKind.Traffic, Translations.T("Traffic by hour"));
            TrafficByHour<Entity> hours = TrafficByHourSystem.Of(em.World);
            RoadDay day = hours?.DayOf(segment);
            if (day == null)
            {
                view.Note(Translations.T("No traffic counted on this road yet: each hour is counted as the day goes by."));
                return;
            }

            RoadPeak peak = hours.PeakOf(segment);
            var rush = new List<string>();
            foreach ((int from, int to) in TrafficByHour<Entity>.RushHours(day)) rush.Add(Clock(from) + "-" + (to == 24 ? "24:00" : Clock(to)));
            // TRANSLATORS: A row in a panel in the road inspector, beside the traffic icon. {0} is a list of names, joined with commas
            if (rush.Count > 0) view.Row(IconKind.Traffic, Translations.T("Rush hours: {0}", string.Join(", ", rush)));
            int lanes = section.Count(LaneType.Driving, LaneDirection.Forward) + section.Count(LaneType.Driving, LaneDirection.Backward)
                + section.Count(LaneType.Bus, LaneDirection.Forward) + section.Count(LaneType.Bus, LaneDirection.Backward);
            RoadLoad load = RoadCapacity.LoadOf(peak, lanes, length);
            // TRANSLATORS: A row in a panel in the road inspector, beside the traffic icon. {0} is the clock; {1} is a number; {2} is a number
            view.Row(IconKind.Traffic, Translations.T("Busiest at {0}: {1} vehicles on it at a time, at {2} % of free speed.",
                Clock(peak.Hour), DisplayUnits.Number(peak.Vehicles, "0.#"), DisplayUnits.Number(math.round(peak.Share * 100f))));
            if (load != RoadLoad.Fine)
            {
                view.Row(IconKind.Warning, load == RoadLoad.Over ? Translations.T("Over capacity then.") : Translations.T("Near capacity then."), null,
                    load == RoadLoad.Over ? FactTone.Bad : FactTone.Warning);
            }

            var labels = new string[24];
            var titles = new string[24];
            var vehicles = new double[24];
            for (int h = 0; h < 24; h++)
            {
                bool seen = hours.Seen(h);
                labels[h] = h.ToString("00", CultureInfo.InvariantCulture);
                // TRANSLATORS: A text in the road inspector. {0} is the clock
                titles[h] = !seen ? Translations.T("{0}: not counted yet", Clock(h))
                    // TRANSLATORS: A text in the road inspector. {0} is the clock; {1} is a number
                    : day.Vehicles[h] > 0f ? Translations.T("{0}: at {1} % of free speed", Clock(h), DisplayUnits.Number(math.round(day.Share[h] * 100f)))
                    : Clock(h);
                vehicles[h] = seen ? day.Vehicles[h] : double.NaN;
            }

            var chart = new Chart { Format = v => DisplayUnits.Number(v, "0.#") };
            chart.SetData(ChartKind.Bar, labels, titles, new ChartSeries("Vehicles on the road", vehicles));
            view.Add(chart);
        }

        // ---------- A road tunnel (#617) ----------

        int m_WorksDays = WorksDays[0];

        /// <summary>The last tunnel command sent from the card, and the tunnel it was for: its refusal is shown.</summary>
        ISimCommand m_Sent;
        InspectTarget m_SentFor;

        /// <summary>
        /// On a road in a tunnel: its dangerous-goods category (<see cref="SetTunnelDangerousGoodsCommand"/>),
        /// whether it is closed and why, and closing it for works (<see cref="CloseTunnelForWorksCommand"/>).
        /// All of it holds for the whole tunnel, portal to portal.
        /// </summary>
        void FillTunnel(EntityManager em, Entity segment, float3 at, InspectView view)
        {
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(em, segment);
            if (tunnel == null) return;
            if (!tunnel.Road)
            {
                FillLineTunnel(em, segment, at, view);
                return;
            }

            // TRANSLATORS: A text in the road inspector, beside the underground icon. {0} is a length
            view.Section(IconKind.Underground, Translations.T("Tunnel {0} long", DisplayUnits.Length(tunnel.Length)));
            if (tunnel.UnderConstruction)
            {
                view.Note(Translations.T("The tunnel is still being built."));
                return;
            }

            string height = TunnelDecks.HeightLine(UndergroundTunnels.HeightLimitOf(em, segment)); // #1679
            if (height != null) view.Row(IconKind.Warning, height);

            // Dangerous goods: the rules' category, or one the traffic office sets.
            TunnelAdr now = TunnelOperationsSystem.CategoryOf(tunnel);
            // TRANSLATORS: A row in a panel in the road inspector, beside the warning icon. {0} is the letter; {1} is the auto; {2} is the t
            view.Row(IconKind.Warning, Translations.T("Dangerous goods category {0} ({1}): {2}.", TunnelDangerousGoods.Letter(now),
                tunnel.Built.Adr == TunnelAdr.Auto ? Translations.T("as the tunnel rules suggest") : Translations.T("set by the traffic office"),
                Translations.T(TunnelDangerousGoods.Meaning(now))));
            var categories = Ui.Box("os-row", "os-inspect-row");
            categories.style.flexWrap = Wrap.Wrap;
            InspectTarget shown = m_Shown;
            for (TunnelAdr adr = TunnelAdr.Auto; adr <= TunnelAdr.E; adr++)
            {
                TunnelAdr choice = adr;
                Button b = adr == TunnelAdr.Auto
                    // TRANSLATORS: A button label in the road inspector. Short text: keep the translation short too
                    ? Ui.Button("Rules", () => SendTunnel(shown, new SetTunnelDangerousGoodsCommand(at, choice)))
                    : Ui.Plain(new Button(() => SendTunnel(shown, new SetTunnelDangerousGoodsCommand(at, choice))) { text = TunnelDangerousGoods.Letter(choice) });
                b.SetSelected(tunnel.Built.Adr == choice);
                b.tooltip = choice == TunnelAdr.Auto
                    ? Translations.T("Follow the tunnel rules: by length, and whether it is under water")
                    : Translations.T(TunnelDangerousGoods.Meaning(choice));
                categories.Add(b);
            }

            view.Add(categories);

            // Whether it is closed now: a fire's hours, or road works' days.
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                long nowMs = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
                int daysLeft = 0;
                bool fire = false, phased = false, night = false;
                foreach (Entity e in tunnel.Segments)
                {
                    fire |= em.GetComponentData<RoadTunnel>(e).ClosedByFire;
                    if (!em.HasComponent<RoadWorks>(e)) continue;
                    RoadWorks works = em.GetComponentData<RoadWorks>(e);
                    if (works.Kind != RoadWorksKind.TunnelMaintenance && works.Kind != RoadWorksKind.TunnelFireRepair && works.Kind != RoadWorksKind.TunnelRenewal && works.Kind != RoadWorksKind.TunnelWidening) continue;
                    daysLeft = math.max(daysLeft, works.DaysLeft(nowMs));
                    phased |= works.Phased;
                    night |= works.Night && nowMs >= works.DayUntilMs;
                }

                if (fire) view.Row(IconKind.Warning, tunnel.Built.Fire == TunnelFireKind.Breakdown ? Translations.T("Closed: its equipment failed.") : Translations.T("Closed after a fire."), null, FactTone.Bad);
                if (daysLeft > 0 && night)
                {
                    view.Row(IconKind.Construction, phased
                        // TRANSLATORS: A row on a road tunnel's card, beside the construction icon: works done at night, when half the tunnel's lanes are closed; by day it is open. {0} is the days left
                        ? Translations.T("Night works, half its lanes closed at night: {0} days left.", daysLeft)
                        // TRANSLATORS: A row on a road tunnel's card, beside the construction icon: works done at night, when the tunnel is closed; by day it is open. {0} is the days left
                        : Translations.T("Night works, closed at night: {0} days left.", daysLeft), null, FactTone.Warning);
                }
                else if (daysLeft > 0)
                {
                    view.Row(IconKind.Construction, phased
                        // TRANSLATORS: A row in a panel in the road inspector, beside the construction icon. {0} is the days left
                        ? Translations.T("Half its lanes closed for works: {0} days left.", daysLeft)
                        // TRANSLATORS: A row in a panel in the road inspector, beside the construction icon. {0} is the days left
                        : Translations.T("Closed for works: {0} days left.", daysLeft), null, FactTone.Warning);
                }
            }

            var close = Ui.Box("os-row", "os-inspect-row");
            close.style.flexWrap = Wrap.Wrap;
            // TRANSLATORS: A tooltip in the road inspector. {0} is the works days
            var days = new Button { text = Translations.T("{0} days", m_WorksDays), tooltip = Translations.T("How long the works take: click for the next") };
            days.clicked += () =>
            {
                m_WorksDays = WorksDays[(System.Array.IndexOf(WorksDays, m_WorksDays) + 1) % WorksDays.Length];
                // TRANSLATORS: A label in the road inspector. {0} is the works days
                days.text = Translations.T("{0} days", m_WorksDays);
            };
            close.Add(days);
            close.Add(Ui.Button("Close for works", () => SendTunnel(shown, new CloseTunnelForWorksCommand(at, m_WorksDays))));
            if (tunnel.Twin)
            {
                close.Add(Ui.Button("Close half at a time", () => SendTunnel(shown, new CloseTunnelForWorksCommand(at, m_WorksDays, true))));
            }

            view.Add(close);
            FillTunnelRunning(em, tunnel, at, view, shown);
            ShowTunnelRefusal(view, shown);
        }

        void SendTunnel(InspectTarget shown, ISimCommand command)
        {
            m_Sent = command;
            m_SentFor = shown;
            SentCommands.Send(command);
        }
    }
}
