using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What a drawn low-traffic neighbourhood would do: the filters it puts up, and why it cannot be made.</summary>
    public sealed class LowTrafficProposal
    {
        public LowTrafficStreets Streets;
        public List<PolicyFilter> Filters = new List<PolicyFilter>();

        /// <summary>Why the area makes no neighbourhood (English, marked for translation), or null.</summary>
        public string Reason;

        /// <summary>
        /// The neighbourhood of an area over <paramref name="streets"/> (which it marks). The command
        /// carries it out and the tool shows it first.
        /// </summary>
        public static LowTrafficProposal Of(TerrainMap map, LowTrafficStreets streets, IReadOnlyList<float2> points)
        {
            var proposal = new LowTrafficProposal { Streets = streets };
            var corners = new List<(float x, float z)>();
            foreach (float2 p in points) corners.Add((p.x, p.y));
            int inner = streets.Choose(p => LowTrafficScheme.Contains(corners, p.x, p.y));
            if (inner == 0)
            {
                proposal.Reason = Translations.Mark("There are no local streets of the municipality in this area.");
                return proposal;
            }

            for (int i = 0; i < streets.Streets.Count; i++)
            {
                if (!streets.Streets[i].Inner || map.LowTrafficSchemes.At(streets.Middles[i].x, streets.Middles[i].y) == null) continue;
                proposal.Reason = Translations.Mark("Some of these streets are in a low-traffic neighbourhood already.");
                return proposal;
            }

            proposal.Filters = LowTrafficPlan.Filters(streets.Streets);
            if (proposal.Filters.Count == 0) proposal.Reason = Translations.Mark("No through traffic crosses this area: it needs no filters.");
            else if (proposal.Filters.Count > LowTrafficSchemes.MaxFilters) proposal.Reason = Translations.Mark("This area is too large for one neighbourhood."); // more than a save takes back
            return proposal;
        }
    }

    /// <summary>
    /// Makes a low-traffic neighbourhood of an area drawn on the map (issue #735): modal filters
    /// (<see cref="LowTrafficPlan"/>) on its local streets, so that every street is still reached by
    /// car and none leads through. A traffic order of the municipality's traffic office, in force at
    /// once, as a single filter is; the same as a district's decided policy is <c>low_traffic</c>.
    /// The scheme is kept (<see cref="LowTrafficSchemes"/>) with the traffic its streets had, and
    /// <see cref="RemoveLowTrafficSchemeCommand"/> takes away what it put up.
    /// </summary>
    public sealed class PlaceLowTrafficSchemeCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The most streets named as taking a bus gate.</summary>
        public const int MaxBusStreets = 512;

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Points", Points, LowTrafficSchemes.MaxPoints, nullable: false),
            CommandLimits.Range("Points", Points?.Length ?? 0, LowTrafficSchemes.MinPoints, LowTrafficSchemes.MaxPoints),
            CommandLimits.Count("BusStreets", BusStreets, MaxBusStreets),
            Finite(Points) && Finite(BusStreets) ? null : "a point is not a number");

        /// <summary>The area's corners in order, world metres.</summary>
        public readonly float2[] Points;

        /// <summary>Bus gates on every filtered street; otherwise bollards, but for <see cref="BusStreets"/>.</summary>
        public readonly bool BusGates;

        /// <summary>
        /// The middles of the streets the bus lines use, which take a bus gate where the others take
        /// bollards. The sender works them out: how a line drives is not the simulation's to ask here.
        /// </summary>
        public readonly float2[] BusStreets;

        /// <summary>The scheme's number once applied; 0 when nothing was done.</summary>
        public int SchemeId { get; private set; }

        /// <summary>Why nothing was done (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public PlaceLowTrafficSchemeCommand(float2[] points, bool busGates, float2[] busStreets = null)
        {
            Points = points != null ? (float2[])points.Clone() : null;
            BusGates = busGates;
            BusStreets = busStreets != null ? (float2[])busStreets.Clone() : System.Array.Empty<float2>();
        }

        public void Apply(EntityManager em, ulong tick)
        {
            SchemeId = 0;
            Reason = null;
            if (!MapSession.HasMap)
            {
                Reason = Translations.Mark("There is no map.");
                return;
            }

            TerrainMap map = MapSession.Current;
            if (map.LowTrafficSchemes.All.Count >= LowTrafficSchemes.MaxSchemes)
            {
                Reason = Translations.Mark("There are too many low-traffic neighbourhoods already.");
                return;
            }

            LowTrafficProposal proposal = LowTrafficProposal.Of(map, LowTrafficStreets.Read(em), Points);
            if (proposal.Reason != null)
            {
                Reason = proposal.Reason;
                return;
            }

            var scheme = new LowTrafficScheme { Day = Today(em), Before = LowTrafficStreets.Flow(em, proposal.Streets) };
            foreach (float2 p in Points) scheme.Points.Add((p.x, p.y));
            foreach (PolicyFilter f in proposal.Filters)
            {
                Entity segment = proposal.Streets.ByKey[f.Road];
                Entity node = LowTrafficStreets.NodeOf(em, segment, f.AtStart);
                if (ModalFilterEditor.Get(em, node, segment) != VehicleMask.None) continue; // the city's own stays as it is
                bool gate = BusGates || IsBusStreet(em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f).xz);
                if (!ModalFilterEditor.Set(em, node, segment, MaskOf(gate), out _)) continue;
                scheme.Filters.Add(new LowTrafficFilter { Road = f.Road, AtStart = f.AtStart, Node = LaneNetworkSystem.SegmentKey(em, node), BusGate = gate });
            }

            map.LowTrafficSchemes.Add(scheme);
            SchemeId = scheme.Id;
        }

        bool IsBusStreet(float2 middle)
        {
            if (BusStreets == null) return false;
            foreach (float2 p in BusStreets)
            {
                if (math.distancesq(p, middle) < 1f) return true;
            }

            return false;
        }

        internal static VehicleMask MaskOf(bool busGate) => busGate ? ModalFilters.BusGate : ModalFilters.Bollards;

        static bool Finite(float2[] points)
        {
            foreach (float2 p in points ?? System.Array.Empty<float2>())
            {
                if (!math.all(math.isfinite(p))) return false;
            }

            return true;
        }

        static long Today(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return query.TryGetSingleton(out SimClock clock) ? clock.DayNumber : 0;
        }
    }

    /// <summary>
    /// Ends a low-traffic neighbourhood (issue #735): the filters it put up go, where they still
    /// stand as it left them; those the city put up or changed since stay.
    /// </summary>
    public sealed class RemoveLowTrafficSchemeCommand : ISimCommand, IValidatedCommand
    {
        public string Validate() => CommandLimits.Range("SchemeId", SchemeId, 1, int.MaxValue);

        public readonly int SchemeId;

        /// <summary>Whether there was such a neighbourhood.</summary>
        public bool Applied { get; private set; }

        public RemoveLowTrafficSchemeCommand(int schemeId) => SchemeId = schemeId;

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            LowTrafficScheme scheme = MapSession.HasMap ? MapSession.Current.LowTrafficSchemes.Find(SchemeId) : null;
            if (scheme == null) return;
            foreach ((Entity segment, Entity node, LowTrafficFilter filter) in Standing(em, scheme))
            {
                ModalFilterEditor.Set(em, node, segment, VehicleMask.None, out _);
            }

            Applied = MapSession.Current.LowTrafficSchemes.Remove(SchemeId);
        }

        /// <summary>
        /// The scheme's filters that still stand as it left them. One whose road a new junction has
        /// cut in two is found again at its own junction.
        /// </summary>
        public static List<(Entity Segment, Entity Node, LowTrafficFilter Filter)> Standing(EntityManager em, LowTrafficScheme scheme)
        {
            var found = new List<(Entity, Entity, LowTrafficFilter)>();
            var all = new List<(ulong road, ulong node, Entity segment, Entity at, VehicleMask stopped)>();
            foreach ((Entity segment, Entity node, VehicleMask stopped) in ModalFilterEditor.All(em))
            {
                all.Add((LaneNetworkSystem.SegmentKey(em, segment), LaneNetworkSystem.SegmentKey(em, node), segment, node, stopped));
            }

            all.Sort((a, b) => a.road != b.road ? a.road.CompareTo(b.road) : a.node.CompareTo(b.node));
            var mine = new HashSet<ulong>();
            foreach (LowTrafficFilter f in scheme.Filters) mine.Add(f.Road);
            var taken = new HashSet<Entity>();
            foreach (LowTrafficFilter f in scheme.Filters)
            {
                VehicleMask mask = ModalFilters.Normalize(PlaceLowTrafficSchemeCommand.MaskOf(f.BusGate));
                int at = all.FindIndex(x => x.road == f.Road && x.node == f.Node);
                // The road itself is gone: a piece of it, at the same junction, has the filter.
                if (at < 0 && !Exists(em, f.Road)) at = all.FindIndex(x => x.node == f.Node && x.stopped == mask && !mine.Contains(x.road) && !taken.Contains(x.segment));
                if (at < 0 || all[at].stopped != mask || !taken.Add(all[at].segment)) continue;
                found.Add((all[at].segment, all[at].at, f));
            }

            return found;
        }

        static bool Exists(EntityManager em, ulong road)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using Unity.Collections.NativeArray<Entity> segments = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity s in segments)
            {
                if (LaneNetworkSystem.SegmentKey(em, s) == road) return true;
            }

            return false;
        }
    }
}
