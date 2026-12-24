using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The trains and lines of the rolling roads (#1363, 2.18), beside <see cref="RollingRoads"/>, which has a terminal's
    /// figures and the lorry's choice: which road vehicles may ride, the train a terminal sends, its line and how often
    /// that runs. Unity-free, whole numbers in fixed orders.
    /// </summary>
    public static class RollingRoadLines
    {
        /// <summary>A freight train's average between the terminal and the map edge, slow curves in it, metres a second.</summary>
        const float RunMetresPerSecond = 15f;

        /// <summary>A track's length over the straight line between its ends.</summary>
        const float Detour = 1.25f;

        /// <summary>Whether a road vehicle rides with its driver: rigid and articulated lorries, by name, so that a new kind of vehicle does not board by itself.</summary>
        public static bool MayRide(DeliveryVehicle vehicle) => vehicle == DeliveryVehicle.RigidLorry || vehicle == DeliveryVehicle.ArticulatedLorry;

        /// <summary>
        /// The train a terminal sends for lorries: the game's locomotive for the track before as many rolling-road wagons as
        /// its ramp tracks and the usual train have room for (<see cref="TerminalModel.RollingRoadFigures"/>). Null where no
        /// such wagon, or nothing to pull it, runs on the track or is on sale.
        /// </summary>
        public static TransitVehicleType Train(AssetCatalog catalog, YardTrack track, TerminalModel terminal, FreightTrackRules rules, long? calendarMs)
        {
            CatalogAsset wagon = FreightTrains.RollingRoadWagon(catalog, track, calendarMs);
            CatalogAsset loco = FreightTrains.LocomotiveFor(catalog, track, wagon, null, calendarMs);
            if (loco == null) return null;
            float locos = (float)(loco.Definition.DepthMetres * FreightTrains.LocomotivesOf(loco.Definition));
            return FreightTrains.Make(loco, wagon, terminal.RollingRoadFigures(rules, locos, (float)wagon.Definition.DepthMetres).Wagons);
        }

        /// <summary>The lorry places of a rolling road's train, wagon by wagon; null when it is no such train, or its wagon is gone.</summary>
        public static ShuttleTrain Places(AssetCatalog catalog, TransitVehicleType train)
        {
            if (catalog == null || train?.MiddleAssetId == null) return null;
            VehicleSpec wagon = catalog.Find(train.MiddleAssetId)?.Definition.Spec;
            return ShuttleTrain.Of(wagon, train.Cars - train.EndCars);
        }

        /// <summary>A terminal's figures with the train it sends (<see cref="RollingRoads.Figures"/>).</summary>
        public static RollingRoadFigures Figures(AssetCatalog catalog, TerminalModel terminal, TransitVehicleType train, ShuttleRules shuttles)
        {
            float loco = RailFreight.LocoMetres, wagon = RailFreight.WagonMetres;
            int wagons = train == null ? 0 : train.Cars - train.EndCars;
            CatalogAsset one = wagons > 0 && train.MiddleAssetId != null ? catalog?.Find(train.MiddleAssetId) : null;
            if (one != null)
            {
                wagon = (float)one.Definition.DepthMetres;
                loco = Math.Max(0f, train.LengthMetres - wagons * wagon);
            }

            return RollingRoads.Figures(terminal, null, null, shuttles, loco, wagon);
        }

        /// <summary>
        /// Seconds between a terminal's trains: an hour shared among them, but no more often than they come round again
        /// from the world beyond the map.
        /// </summary>
        public static int HeadwaySeconds(int trains, float metresToEdge, int outsideSeconds, int standSeconds)
        {
            trains = Math.Max(1, trains);
            double round = 2.0 * Math.Max(0f, metresToEdge) * Detour / RunMetresPerSecond + Math.Max(0, outsideSeconds) + Math.Max(0, standSeconds);
            return Math.Max(FreightRouting.HeadwaySeconds(trains), (int)Math.Ceiling(round / trains));
        }

        /// <summary>
        /// Adds a line for each terminal lorries can board at, from the nearest railway end that reaches its ramp, by the
        /// terminal's own number (<see cref="FreightRouting.LineOf"/>). No goods line changes for it.
        /// </summary>
        /// <param name="reaches">Whether the rolling road's train runs between a terminal's ramp and an end, by their keys.</param>
        public static void Add(List<FreightLinePlan> lines, IReadOnlyList<FreightPlace> yards, IReadOnlyList<(long id, MapPoint at)> ends, HashSet<int> used, Func<long, long, bool> reaches)
        {
            var open = new List<TerminalModel>();
            var keys = new HashSet<long>();
            foreach (FreightPlace y in yards)
            {
                if (y.Work == null || !y.Work.RollingRoadOpen) continue;
                open.Add(y.Work);
                keys.Add(y.Key);
            }

            if (open.Count == 0) return;
            // Their goods lines are made already: only the lorries' are wanted.
            foreach (TerminalService s in FreightRouting.Services(open, keys, ends, reaches))
            {
                if (s.Kind != TerminalServiceKind.RollingRoad || !used.Add(s.Line)) continue;
                lines.Add(new FreightLinePlan { Number = s.Line, Yard = s.Terminal, End = s.End, Trains = s.Trains, HeadwaySeconds = s.HeadwaySeconds, Service = TerminalServiceKind.RollingRoad });
            }
        }
    }
}
