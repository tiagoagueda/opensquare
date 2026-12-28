using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The sorting yards in the freight network (#1364, docs/TRANSIT.md "Single wagons and sorting yards"): their tracks and trains, whether trains
    /// run between them, the terminals and the railway ends, and the lines <see cref="WagonloadPlan"/> gives them.
    /// </summary>
    public sealed partial class TransportSystem
    {
        /// <summary>The sorting yards of one building of the lines.</summary>
        sealed class SortingWork
        {
            sealed class Place
            {
                public float2 At;
                public List<StandTrack> Tracks;

                /// <summary>Its own trains, by the power its track has, and those of the trips, which run off the wires too.</summary>
                public WagonloadTrains Trains, Diesel;
                public float Metres;
            }

            /// <summary>The terminals that are switched on, in the order of the models, and those with a train the player chose, by number.</summary>
            public readonly List<TerminalModel> Yards = new List<TerminalModel>();
            public readonly HashSet<int> Chosen = new HashSet<int>();

            /// <summary>Those that can work, as the lines know them, and what their wagons are.</summary>
            public readonly List<(SortingYard yard, WagonloadTrains trains)> Sorted = new List<(SortingYard, WagonloadTrains)>();

            readonly Dictionary<long, Place> m_At = new Dictionary<long, Place>();
            readonly Dictionary<(long yard, long end), WagonloadTrains> m_To = new Dictionary<(long, long), WagonloadTrains>();
            bool? m_Explosives;

            /// <summary>Finds the yards' tracks and trains. One without loading places joins <paramref name="info"/>, for the trains that stand there and its staff.</summary>
            public void Find(EntityManager em, TrafficSim sim, Dictionary<long, FreightYard> info)
            {
                if (Yards.Count == 0 || sim?.Network == null) return;
                long? year = TerminalTrains.YearStart(CalendarMsOf(em));
                foreach (TerminalModel yard in Yards)
                {
                    List<StandTrack> tracks = TerminalStands.YardTracks(yard, FreightTrackRules.Current);
                    if (yard.SortingMissing != null || !FreightQueries.TryYardStop(em, tracks, out float2 at)) continue;
                    YardTrack track = TrackNear(sim.Network, at);
                    if (track.OwnTrains) continue; // nothing couples wagons in a vacuum tube
                    WagonloadTrains diesel = WagonloadTrains.Of(AssetCatalog.Current, new YardTrack(track.GaugeMm, false, false), year);
                    SortingYard known = SortingYard.Of(yard, new MapPoint((int)math.round(at.x), (int)math.round(at.y)), diesel, FreightTrackRules.Current);
                    if (!known.Sorts) continue;
                    m_At[yard.Key] = new Place { At = at, Tracks = tracks, Trains = WagonloadTrains.Of(AssetCatalog.Current, track, year) ?? diesel, Diesel = diesel, Metres = known.TrainMetres };
                    Sorted.Add((known, diesel));
                    if (!info.ContainsKey(yard.Key)) info[yard.Key] = new FreightYard { TrainsHeld = known.TrainsHeld, SecondsPerWagon = RailFreight.SecondsPerWagon, Gate = known.At, Work = yard };
                }
            }

            /// <summary>The trains of a yard that run to a railway end and back: its own, or diesel ones where the wires do not reach; null for neither.</summary>
            public WagonloadTrains TrainsTo(TrafficSim sim, long yard, long end, float2 edge)
            {
                if (!m_At.TryGetValue(yard, out Place place)) return null;
                if (m_To.TryGetValue((yard, end), out WagonloadTrains known)) return known;
                bool Run(WagonloadTrains trains) => BusService.Reachable(sim, Through(place, trains, RailFreight.LineNumberFor(end), yard, edge, 1, RailFreight.HeadwaySeconds, place.Metres), out _, out _);
                return m_To[(yard, end)] = Run(place.Trains) ? place.Trains : Run(place.Diesel) ? place.Diesel : null;
            }

            /// <summary>Whether trips run between a terminal and a yard: both have tracks for the trains to stand on, clear of the line, and a way between them.</summary>
            public bool Trips(TrafficSim sim, TerminalModel terminal, float2 at, long yard)
            {
                if (!m_At.ContainsKey(yard) || !terminal.Connected || !TerminalStands.Tracks(terminal, FreightTrackRules.Current).Exists(t => t.Works(false))) return false;
                return BusService.Reachable(sim, Trip(terminal, at, new FreightLinePlan
                {
                    Number = WagonloadPlan.TripLineOf(terminal.Number), Yard = terminal.Key, End = yard, Trains = 1, HeadwaySeconds = RailFreight.HeadwaySeconds, TrainMetres = m_At[yard].Metres,
                }), out _, out _);
            }

            /// <summary>The classes whose wagons are too long for trips of a length to a yard, or for the yard's own trains (asked after <see cref="TrainsTo"/>).</summary>
            public uint TooLong(long yard, float metres)
            {
                if (!m_At.TryGetValue(yard, out Place place)) return 0;
                uint classes = place.Diesel.TooLong(metres);
                foreach (KeyValuePair<(long yard, long end), WagonloadTrains> to in m_To)
                {
                    if (to.Key.yard == yard && to.Value != null) classes |= to.Value.TooLong(place.Metres);
                }

                return classes;
            }

            /// <summary>
            /// Whether a terminal keeps the trains it has: the player chose what they are, or it is a siding for dangerous goods in a
            /// game with explosives, which no yard may sort. By the goods there are and not by what its firm needs now, so that a
            /// loaded game has the same lines before its firms are there.
            /// </summary>
            public bool StaysDirect(TerminalModel terminal)
            {
                if (Chosen.Contains(terminal.Number)) return true;
                if (terminal.Firm == 0 || !terminal.Places.Exists(p => (p.Flags & PlaceFlags.DangerousGoods) != 0)) return false;
                if (m_Explosives is bool known) return known;
                bool any = false;
                foreach (GoodDef good in EconomySession.Catalog?.Goods ?? (IReadOnlyList<GoodDef>)System.Array.Empty<GoodDef>()) any |= !WagonloadChoice.MaySort(good.UnClasses);
                m_Explosives = any;
                return any;
            }

            /// <summary>The line of a terminal's trips.</summary>
            public BusLineInput Trip(TerminalModel terminal, float2 at, in FreightLinePlan plan)
            {
                Place place = m_At[plan.End];
                BusLineInput input = Line(place.Diesel, plan.Number, plan.Yard, at, plan.Trains, plan.HeadwaySeconds, plan.TrainMetres, null);
                input.Leg = WagonloadLeg.Trip;
                input.Stops.Add((plan.End, place.At));
                input.Stands = TerminalStands.Tracks(terminal, FreightTrackRules.Current);
                input.FarStands = place.Tracks;
                return input;
            }

            /// <summary>The line of a yard's own trains to a railway end.</summary>
            public BusLineInput Through(TrafficSim sim, in FreightLinePlan plan, float2 edge)
            {
                Place place = m_At[plan.Yard];
                return Through(place, TrainsTo(sim, plan.Yard, plan.End, edge) ?? place.Diesel, plan.Number, plan.Yard, edge, plan.Trains, plan.HeadwaySeconds, plan.TrainMetres);
            }

            static BusLineInput Through(Place place, WagonloadTrains trains, int number, long yard, float2 edge, int count, int headway, float metres)
            {
                BusLineInput input = Line(trains, number, yard, place.At, count, headway, metres, edge);
                input.Leg = WagonloadLeg.Through;
                input.Stands = place.Tracks;
                return input;
            }

            static BusLineInput Line(WagonloadTrains trains, int number, long from, float2 at, int count, int headway, float metres, float2? edge)
            {
                BusLineInput input = FreightInput(number, from, at, trains.Usual(metres).Id, edge, count, headway);
                input.Wagonload = trains;
                input.TrainMetres = metres;
                return input;
            }
        }
    }
}
