using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a junction or a road's end (issue #411): who goes first there
    /// and whether the player or the game chose it, the signal timing or the
    /// toll, who owns it, and the roads that meet, each a link to its own
    /// card. Edit takes the junction tool with this junction picked (#412).
    /// A click within a junction's own area picks it rather than one of its
    /// roads; a bend between two roads is left to the road.
    /// </summary>
    public sealed class JunctionInspector : IInspector
    {
        public static readonly JunctionInspector Instance = new JunctionInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!RoadInspector.PickSurface(em, ray, groundDistance, out float3 p, out float surface, out Entity deck)) return false;
            Entity node = deck != Entity.Null ? RoadTool.NodeOn(em, deck, p, ends: true) : RoadTool.NodeAt(em, p, ends: true); // #1765: on a bridge, the bridge's own
            if (node == Entity.Null) return false;
            target = new InspectTarget(node);
            // Behind what stands on it, but in front of the road under it (RoadInspector's 0.5).
            distance = surface + 0.25f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<RoadNode>(target.Entity) && em.HasBuffer<NodeSegment>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity node = target.Entity;
            float3 at = em.GetComponentData<RoadNode>(node).Position;
            var arms = new List<Entity>();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true)) arms.Add(s.Segment);

            var names = new List<string>();
            bool rail = false, road = false;
            foreach (Entity arm in arms)
            {
                CrossSection section = SegmentCrossSection.Read(em, arm);
                if (section.Network == TrackNetwork.Rail) rail = true;
                else road = true;
                string name = StreetNameEditor.Get(em, arm);
                if (name.Length > 0 && !names.Contains(name)) names.Add(name);
            }

            JunctionSettings settings = JunctionEditor.Get(em, node);
            IntersectionControl control = ControlInForce(em, node, settings);
            if (arms.Count == 1)
            {
                // TRANSLATORS: A heading in the junction inspector, beside the road icon. {0} is the names
                view.Title(IconKind.Road, names.Count > 0 ? Translations.T("End of {0}", names[0]) : Translations.T("A road's end"));
            }
            else
            {
                view.Title(control == IntersectionControl.Roundabout ? IconKind.Roundabout : IconKind.Junction,
                    // TRANSLATORS: A heading in the junction inspector, beside the roundabout icon. Short text: keep the translation short too
                    names.Count > 0 ? string.Join(" / ", names) : Translations.T("Junction"),
                    ControlName(control));
            }

            view.GoTo(at);
            view.Lens("traffic");
            view.Edit("road.junction", () => RoadTool.EditJunction(at, node));   // its edit window (#412)
            view.Role("road.junction");

            if (arms.Count > 1)
            {
                // TRANSLATORS: A row in a panel in the junction inspector, beside the junction icon. {0} is the count
                view.Row(IconKind.Junction, Translations.T("{0} roads meet here", arms.Count));
                view.Row(IconKind.Traffic, ControlName(control),
                    settings.Override ? Translations.T("Set by you, with the junction tool.") : Translations.T("The game chose it from the roads that meet."));
            }

            if (control == IntersectionControl.Signal)
            {
                view.Row(IconKind.Clock, settings.GreenMs > 0
                    // TRANSLATORS: A row in a panel in the junction inspector, beside the clock icon. {0} is a number
                    ? Translations.T("Green for {0} s at each stage", DisplayUnits.Number(settings.GreenMs / 1000.0, "0"))
                    : Translations.T("Green as long as the game times it"));
            }

            if (settings.IsToll)
            {
                // TRANSLATORS: A row in a panel in the junction inspector, beside the money icon. {0} is an amount of money
                view.Row(IconKind.Money, Translations.T("Toll: {0} a vehicle", DisplayUnits.Money(settings.TollCents / 100.0, "#,0.00")));
            }

            if (rail && road) view.Row(IconKind.Train, Translations.T("A level crossing: road and railway cross here."));

            CrossingBridgeRow.Fill(em, node, at, view);   // a path's level crossing taken over on a bridge (#1765)

            // How long it holds the traffic up (#411): the mean wait since the roads last changed.
            if (arms.Count > 1 && MeanWait(em, node, out float wait, out int vehicles) && vehicles > 0)
            {
                // TRANSLATORS: A row in a panel in the junction inspector, beside the clock icon. {0} is a number
                view.Row(IconKind.Clock, Translations.T("Vehicles wait {0} s here on average", DisplayUnits.Number(wait, "0")),
                    // TRANSLATORS: A row in a panel in the junction inspector, beside the clock icon. {0} is the vehicles
                    Translations.T("Over the {0} vehicles through since the roads last changed", vehicles),
                    wait >= 60f ? FactTone.Bad : wait >= 30f ? FactTone.Warning : FactTone.Normal);
            }

            // What would shorten those waits most (#728), one click away.
            if (arms.Count > 2 && JunctionAdviceRow.Build(em, node, s => JunctionHud.ApplyAdvice(em, node, s)) is UnityEngine.UIElements.VisualElement advice) view.Add(advice);

            RoadPieceFacts.Accidents(em, view, new[] { (at.x, at.z) }, RoadPieceFacts.JunctionAccidentRadius);

            string needs = JunctionArms.NodePermission(em, node);
            NetworkPieceCard.OwnerRow(view, needs != Core.Politics.Permissions.RoadsTraffic,
                Translations.T("A state road or railway meets here: the state decides how it is run."));
            RoadPieceFacts.District(view, at);

            if (arms.Count > 1) FillApproaches(em, node, at, view);
            if (arms.Count > 1) RoadInspector.FillTrace(view, Instance, target, junction: true);   // where its traffic comes from and goes, and how it turns (#666)
            if (arms.Count > 1) FillTramTurns(em, node, at, view);   // a plain street corner too (#1292)

            // TRANSLATORS: A text in the junction inspector, beside the road icon. Short text: keep the translation short too
            view.Section(IconKind.Road, Translations.T("Roads"));
            var links = Ui.Box("os-row", "os-inspect-row");
            links.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            foreach (Entity arm in arms)
            {
                string name = StreetNameEditor.Get(em, arm);
                CrossSection section = SegmentCrossSection.Read(em, arm);
                string shown = name.Length > 0 ? name : Translations.T(section.Name ?? "Road");
                links.Add(NetworkPieceCard.Link(shown, Translations.T("Open this road's card"), RoadInspector.Instance, new InspectTarget(arm)));
            }

            view.Add(links);
            if (arms.Count > 1) RoadPieceFacts.Lines(em, view, TurnsAt(em, node));
            NetworkPieceCard.FillPages(NetworkPiece.Junction, em, target, view);
        }

        // ---------- Tram turns (#1142) ----------

        /// <summary>How far round a junction buildings are looked for in a tram's swept path, metres: past a corner's longest curve and a car's length.</summary>
        const float FrontsAround = 60f;

        /// <summary>
        /// Where trams meet: each way from one tram arm into another, joined or left
        /// out, by the sides they lie on; why one is left out on mouse-over (too sharp
        /// a turn for a tram, or the tracks not joined that way).
        /// </summary>
        static void FillTramTurns(EntityManager em, Entity node, float3 at, InspectView view)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            int index = lanes?.Nodes == null ? -1 : System.Array.IndexOf(lanes.Nodes, node);
            List<TramJunctionTurn> turns = TramJunctionTurns.At(lanes?.Network, index);
            if (turns.Count == 0) return;
            // Again with the buildings round it, to warn of one in a tram's way (#1291).
            turns = TramJunctionTurns.At(lanes.Network, index, Simulation.Zoning.StandingFronts.Near(em, new float4(at.xz - FrontsAround, at.xz + FrontsAround)));

            // TRANSLATORS: A text in the junction inspector, beside the tram icon. Short text: keep the translation short too
            view.Section(IconKind.Tram, Translations.T("Tram turns"));
            foreach (TramJunctionTurn turn in turns)
            {
                string from = RoadInspector.Towards(turn.FromDirection.x, turn.FromDirection.y);
                string to = RoadInspector.Towards(turn.ToDirection.x, turn.ToDirection.y);
                // TRANSLATORS: A text in the junction inspector. {0} is the from; {1} is a value
                string way = Translations.T("From the {0} to the {1}", from, to);
                string why = turn.Gap switch
                {
                    // TRANSLATORS: A text in the junction inspector. {0} is the angle
                    TramTurnGap.None => Translations.T("Trams turn this way: {0}.", DisplayUnits.Angle(turn.Degrees)),
                    // TRANSLATORS: A text in the junction inspector. {0} is the angle; {1} is the angle
                    TramTurnGap.TooSharp => Translations.T("Left out: a {0} turn is too sharp for a tram, at most {1} at a junction. Trams come round on a turning loop where the track ends.",
                        DisplayUnits.Angle(turn.Degrees), DisplayUnits.Angle(Core.Rail.RailBends.TramMaxTurnDegrees)),
                    _ => Translations.T("Left out: the tracks are not joined this way (lane connections or turn bans)."),
                };
                if (turn.Joined && !float.IsInfinity(turn.Radius) && turn.Degrees >= Core.Rail.RailBends.SwitchDegrees)
                {
                    // Its curve, the trams that take it and the kerbs its swept path clears (#1258); the names on mouse-over.
                    // TRANSLATORS: On a junction card. {0} is the way, such as "From the north to the east"; {1} a distance, such as "18 m".
                    way = Translations.T("{0}: a curve of {1} radius", way, DisplayUnits.Length(turn.Radius));
                    why = why + " " + TramsThatFit(turn.Radius);
                    if (!turn.SweptPathClear)
                    {
                        // TRANSLATORS: On a junction card, a tram turn. {0} is a distance, such as "0.8 m". The kerb corner is the corner of the pavement inside the turn.
                        why = why + " " + Translations.T("A tram's body sweeps within {0} of the kerb corner here.", DisplayUnits.Length(turn.Clearance));
                    }
                }

                if (turn.FrontInPath)
                {
                    // TRANSLATORS: On a junction card, a tram turn: a tram's body swings out on the curve, and a building stands where it would pass.
                    why = why + " " + Translations.T("A building stands in the way of a tram's body on this curve.");
                }

                view.Row(IconKind.Tram, way, why, !turn.Joined || !turn.SweptPathClear || turn.FrontInPath ? FactTone.Warning : FactTone.Normal);
            }
        }

        /// <summary>The trams that take a curve of <paramref name="radius"/> and those that do not (#1258, their <c>min_curve_radius_m</c>), in words.</summary>
        static string TramsThatFit(float radius)
        {
            var fit = new List<string>();
            var not = new List<string>();
            foreach (Core.Transit.TransitVehicleType type in Core.Transit.TransitVehicleCatalog.Types)
            {
                if (!Core.Transit.TransitSystems.Of(type.Mode).StreetTrack || type.MinCurveRadiusMetres <= 0f) continue;
                (Core.Rail.TramCurves.Fits(radius, type.MinCurveRadiusMetres) ? fit : not).Add(Translations.T(type.Name));
            }

            // TRANSLATORS: On a junction card. {0} is a list of tram names, such as "Low-floor tram, Hill tram".
            string fits = fit.Count == 0 ? Translations.T("No tram that gives its tightest curve takes it.") : Translations.T("Trams that take it: {0}.", string.Join(", ", fit));
            // TRANSLATORS: On a junction card, after the trams that take a tram turn. {0} is a list of tram names its curve is too tight for.
            return not.Count == 0 ? fits : fits + " " + Translations.T("Too tight for: {0}.", string.Join(", ", not));
        }

        // ---------- Each road's wait (#411) ----------

        /// <summary>
        /// The traffic and the junction's index in it, or false when the traffic does not follow
        /// the roads or the node is not one of its junctions.
        /// </summary>
        static bool TrafficAt(EntityManager em, Entity node, out Simulation.Traffic.TrafficSystem traffic, out int junction)
        {
            traffic = em.World?.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            junction = lanes?.Nodes == null ? -1 : System.Array.IndexOf(lanes.Nodes, node);
            return traffic != null && traffic.FollowsRoads && junction >= 0 && junction < traffic.Sim.Network.Intersections.Count;
        }

        /// <summary>The turns through the junction, as traversables of the traffic network: what a line through it takes.</summary>
        static HashSet<int> TurnsAt(EntityManager em, Entity node)
        {
            var turns = new HashSet<int>();
            if (!TrafficAt(em, node, out Simulation.Traffic.TrafficSystem traffic, out int j)) return turns;
            Core.Traffic.TrafficNetwork network = traffic.Sim.Network;
            foreach (int t in network.Intersections[j].Turns)
            {
                if (!network.Turns[t].IsWalking) turns.Add(network.Lanes.Count + t);
            }

            return turns;
        }

        /// <summary>
        /// Each road coming in: how long vehicles waited on it before the junction let them
        /// through and how many came, since the roads last changed. A bar each, the worst
        /// named; the rest on mouse-over. Then each road's wait hour by hour over the last
        /// few days, kept in the save (<see cref="WaitsOverTime"/>).
        /// </summary>
        static void FillApproaches(EntityManager em, Entity node, float3 at, InspectView view)
        {
            if (!TrafficAt(em, node, out Simulation.Traffic.TrafficSystem traffic, out int j)) return;
            Core.Traffic.TrafficNetwork network = traffic.Sim.Network;
            Core.Traffic.ApproachWaits waits = traffic.Sim.Approaches;
            var lanesOf = new Dictionary<Entity, List<int>>();
            foreach (int t in network.Intersections[j].Turns)
            {
                Core.Traffic.Turn turn = network.Turns[t];
                if (turn.IsWalking) continue;
                Entity road = traffic.SegmentOfLane(turn.FromLane);
                if (road == Entity.Null || !em.Exists(road) || !em.HasComponent<RoadSegment>(road)) continue;
                if (!lanesOf.TryGetValue(road, out List<int> lanes)) lanesOf[road] = lanes = new List<int>();
                lanes.Add(turn.FromLane);
            }

            // Clockwise from north, so the bars read round the junction.
            var approaches = new List<(float bearing, string side, string name, int count, float wait, Entity road)>();
            foreach (KeyValuePair<Entity, List<int>> road in lanesOf)
            {
                (int count, float wait) = waits.Sum(road.Value);
                RoadSegment data = em.GetComponentData<RoadSegment>(road.Key);
                float3 away = data.Curve.Position(data.Start == node ? 0.25f : 0.75f) - at;
                float bearing = math.atan2(away.x, away.z);
                if (bearing < 0f) bearing += 2f * math.PI;
                approaches.Add((bearing, RoadInspector.Towards(away.x, away.z), StreetNameEditor.Get(em, road.Key), count, wait, road.Key));
            }

            if (approaches.Count < 2) return;
            approaches.Sort((a, b) => a.bearing.CompareTo(b.bearing));
            int through = 0, worst = -1;
            for (int i = 0; i < approaches.Count; i++)
            {
                through += approaches[i].count;
                if (approaches[i].count > 0 && (worst < 0 || approaches[i].wait > approaches[worst].wait)) worst = i;
            }

            if (through == 0)
            {
                WaitsOverTime(em, node, approaches, view);
                return;
            }

            view.Section(IconKind.Clock, Translations.T("Waits by road"));
            var labels = new string[approaches.Count];
            var titles = new string[approaches.Count];
            var seconds = new double[approaches.Count];
            for (int i = 0; i < approaches.Count; i++)
            {
                var (_, side, name, count, wait, _) = approaches[i];
                labels[i] = side;
                // TRANSLATORS: "{0}, from the {1}": A text in the junction inspector. {0} is a name; {1} is the side | "From the {0}": A text in the junction inspector. {0} is the side
                string road = name.Length > 0 ? Translations.T("{0}, from the {1}", name, side) : Translations.T("From the {0}", side);
                titles[i] = count > 0
                    // TRANSLATORS: A text in the junction inspector. {0} is the road; {1} is a number; {2} is the count
                    ? Translations.T("{0}: {1} s on average, {2} vehicles through", road, DisplayUnits.Number(wait, "0"), count)
                    // TRANSLATORS: A text in the junction inspector. {0} is the road
                    : Translations.T("{0}: no vehicles through yet", road);
                seconds[i] = count > 0 ? wait : double.NaN;
            }

            float worstWait = approaches[worst].wait;
            string worstFrom = approaches[worst].side;
            // TRANSLATORS: A row in a panel in the junction inspector, beside the traffic icon. {0} is the worst from; {1} is a number
            view.Row(IconKind.Traffic, Translations.T("Longest wait from the {0}: {1} s", worstFrom, DisplayUnits.Number(worstWait, "0")),
                // TRANSLATORS: A row in a panel in the junction inspector, beside the traffic icon. {0} is the through
                Translations.T("{0} vehicles through since the roads last changed", through),
                worstWait >= 60f ? FactTone.Bad : worstWait >= 30f ? FactTone.Warning : FactTone.Normal);
            var chart = new Chart { Format = v => DisplayUnits.Number(v, "0") };
            // TRANSLATORS: A text in the junction inspector. Short text: keep the translation short too
            chart.SetData(ChartKind.Bar, labels, titles, new ChartSeries("Seconds waited", seconds));
            view.Add(chart);
            WaitsOverTime(em, node, approaches, view);
        }

        /// <summary>
        /// Each road's mean wait, hour by hour over the last few days (#411,
        /// <see cref="Simulation.Traffic.WaitHistorySystem"/>, kept in the save): a line each,
        /// named by the side it comes from; the hour and the vehicles through on mouse-over.
        /// Nothing until a vehicle has come through.
        /// </summary>
        static void WaitsOverTime(EntityManager em, Entity node,
            List<(float bearing, string side, string name, int count, float wait, Entity road)> approaches, InspectView view)
        {
            Core.Traffic.WaitHistory<Entity> history = Simulation.Traffic.WaitHistorySystem.Of(em.World);
            if (history == null || history.NewestHour == long.MinValue) return;
            const int hours = Core.Traffic.WaitHistory<Entity>.Hours;
            var series = new List<ChartSeries>();
            var through = new int[hours];
            var vehicles = new int[hours];
            foreach (var approach in approaches)
            {
                var seconds = new double[hours];
                if (!history.Series(node, approach.road, seconds, vehicles)) continue;
                for (int i = 0; i < hours; i++) through[i] += vehicles[i];
                series.Add(new ChartSeries(approach.side, seconds));
            }

            if (series.Count == 0) return;
            var labels = new string[hours];
            var titles = new string[hours];
            long today = FloorDiv(history.NewestHour, 24);
            for (int i = 0; i < hours; i++)
            {
                long hour = history.NewestHour - (hours - 1) + i;
                int hourOfDay = (int)(hour - FloorDiv(hour, 24) * 24);
                string clock = hourOfDay.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ":00";
                long daysAgo = today - FloorDiv(hour, 24);
                // TRANSLATORS: A text in the junction inspector. {0} is the clock
                string when = daysAgo == 0 ? Translations.T("Today, {0}", clock)
                    // TRANSLATORS: A text in the junction inspector. {0} is the clock
                    : daysAgo == 1 ? Translations.T("Yesterday, {0}", clock)
                    // TRANSLATORS: A text in the junction inspector. {0} is the days ago; {1} is the clock
                    : Translations.T("{0} days ago, {1}", daysAgo, clock);
                labels[i] = clock;
                // TRANSLATORS: A text in the junction inspector. {0} is the when; {1} is the through
                titles[i] = Translations.T("{0}: {1} vehicles through", when, through[i]);
            }

            view.Section(IconKind.Clock, Translations.T("Waits over the last days"));
            var chart = new Chart { Format = v => DisplayUnits.Number(v, "0") };
            chart.SetData(ChartKind.Line, labels, titles, series.ToArray());
            view.Add(chart);
        }

        static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>The control in force: the one the lane network was built with, or what the player set.</summary>
        internal static IntersectionControl ControlInForce(EntityManager em, Entity node, JunctionSettings settings)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            if (lanes?.Nodes != null && lanes.Network != null)
            {
                int j = System.Array.IndexOf(lanes.Nodes, node);
                if (j >= 0 && j < lanes.Network.Junctions.Length) return lanes.Network.Junctions[j].Control;
            }

            return settings.Override ? settings.Control : IntersectionControl.None;
        }

        /// <summary>
        /// The mean wait of every road user let through at the node (trams,
        /// buses and the rest together) since the traffic was last rebuilt,
        /// seconds, and how many; false when the traffic does not follow the
        /// roads or the node is not a junction of the lane network.
        /// </summary>
        internal static bool MeanWait(EntityManager em, Entity node, out float seconds, out int vehicles)
        {
            seconds = 0f;
            vehicles = 0;
            Simulation.Traffic.TrafficSystem traffic = em.World?.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            int j = lanes?.Nodes == null ? -1 : System.Array.IndexOf(lanes.Nodes, node);
            if (traffic == null || !traffic.FollowsRoads || j < 0 || j >= traffic.Sim.Network.Intersections.Count) return false;
            double total = 0;
            foreach (Core.Traffic.DelayGroup group in new[] { Core.Traffic.DelayGroup.Tram, Core.Traffic.DelayGroup.Bus, Core.Traffic.DelayGroup.General })
            {
                (int count, float mean) = traffic.Sim.Delays.At(j, group);
                vehicles += count;
                total += (double)count * mean;
            }

            seconds = vehicles > 0 ? (float)(total / vehicles) : 0f;
            return true;
        }

        /// <summary>The name of a control, translated.</summary>
        internal static string ControlName(IntersectionControl control) => control switch
        {
            // TRANSLATORS: A text in the junction inspector. Short text: keep the translation short too
            IntersectionControl.Uncontrolled => Translations.T("No signs"),
            IntersectionControl.Priority => Translations.T("Priority road"),
            IntersectionControl.AllWayStop => Translations.T("Stop on every road"),
            // TRANSLATORS: A text in the junction inspector. Short text: keep the translation short too
            IntersectionControl.Signal => Translations.T("Traffic lights"),
            IntersectionControl.Roundabout => Translations.T("Roundabout"),
            // TRANSLATORS: A text in the junction inspector. Short text: keep the translation short too
            IntersectionControl.TollBarrier => Translations.T("Toll barrier"),
            // TRANSLATORS: A text in the junction inspector. Short text: keep the translation short too
            IntersectionControl.TollGantry => Translations.T("Electronic toll"),
            _ => Translations.T("No crossing traffic"),
        };
    }
}
