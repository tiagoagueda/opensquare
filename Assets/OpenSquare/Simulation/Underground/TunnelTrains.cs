using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Trains too big for the tunnel they run through (#1763): a car shuttle in a bore dug for ordinary trains, a
    /// double-stack train in a tunnel from an older save. The game says so on the tunnel's card and in the lines panel;
    /// it does not stop the line, which the player may have run for years. Reads only; for the screen, not the simulation.
    /// </summary>
    public static class TunnelTrains
    {
        /// <summary>
        /// Whether a body fits the bores of a built railway tunnel. True for what is no main line's tunnel, and for a
        /// body of unknown size (0). <paramref name="width"/> and <paramref name="height"/> are what the tunnel takes, metres.
        /// </summary>
        public static bool Fits(CrossSection section, in RoadTunnel how, double bodyWidth, double bodyHeight, out float width, out float height)
        {
            width = height = 0f;
            RailCrossSection rail = section != null && section.Network == TrackNetwork.Rail ? RailSections.RailOf(section) : null;
            if (rail == null || !TunnelProfiles.TakesLoadingGauge(rail.Kind)) return true;
            TunnelProfiles.LargestTrain(rail, (how.Fittings & TunnelFittings.WideShuttles) != 0, how.Dug.Pinned, out width, out height);
            return TunnelProfiles.Takes(width, height, bodyWidth, bodyHeight);
        }

        /// <summary>The trains a line runs, its own type first.</summary>
        static List<TransitVehicleType> TypesOf(BusService.Line line)
        {
            var types = new List<TransitVehicleType>();
            if (line.Type != null) types.Add(line.Type);
            foreach (BusService.Run run in line.Runs)
            {
                TransitVehicleType type = line.TypeOf(run);
                if (type != null && !types.Contains(type)) types.Add(type);
            }

            return types;
        }

        /// <summary>
        /// What to say of a line whose trains are too big for a tunnel on its way, translated, or null.
        /// With <paramref name="only"/> the tunnel of those segments alone, else every tunnel on the line's way.
        /// </summary>
        public static string TooBig(EntityManager em, BusService service, BusService.Line line, ICollection<Entity> only = null)
        {
            TrafficSystem traffic = em.World?.GetExistingSystemManaged<TrafficSystem>();
            if (service == null || line == null || traffic?.Sim == null || !traffic.FollowsRoads) return null;
            List<TransitVehicleType> types = TypesOf(line);
            types.RemoveAll(t => TrainRoutes.KindOf(t.Mode) == null);
            if (types.Count == 0) return null;
            var seen = new HashSet<Entity>();
            foreach (int t in service.WayOf(line))
            {
                if (traffic.Sim.Network.IsTurnTraversable(t)) continue;
                Entity segment = traffic.SegmentOfLane(t);
                if (segment == Entity.Null || !seen.Add(segment) || (only != null && !only.Contains(segment)) || !UndergroundTunnels.IsInTunnel(em, segment)) continue;
                CrossSection section = SegmentCrossSection.Read(em, segment);
                RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
                foreach (TransitVehicleType type in types)
                {
                    TransitVehicleCatalog.BodySize(type, out double w, out double h);
                    if (Fits(section, how, w, h, out float width, out float height)) continue;
                    // TRANSLATORS: A warning on a railway tunnel's card and in the lines panel. {0} is a train's name; {1} and {2} are how wide and how tall it is; {3} and {4} the widest and tallest train the tunnel is dug for (lengths with their units)
                    return Translations.T("Too big for the tunnel: {0} is {1} wide and {2} tall, the tunnel is for trains of {3} by {4}.", Translations.T(type.Name),
                        DisplayUnits.Length(w), DisplayUnits.Length(h), DisplayUnits.Length(width), DisplayUnits.Length(height));
                }
            }

            return null;
        }

        /// <summary>The same for a tunnel: the first of the lines through it, in their order, with a train too big for it; null for none.</summary>
        public static string TooBigFor(EntityManager em, IReadOnlyList<Entity> tunnel)
        {
            BusService service = TransportSystem.Of(em.World)?.Buses;
            if (service == null || tunnel == null || tunnel.Count == 0) return null;
            var only = new HashSet<Entity>(tunnel);
            foreach (BusService.Line line in service.Lines)
            {
                if (TooBig(em, service, line, only) is string why) return why;
            }

            return null;
        }
    }
}
