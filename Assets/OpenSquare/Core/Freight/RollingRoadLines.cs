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

        /// <summary>Whether a terminal has a lorry ramp and nothing else that works trains, so that no goods trains are to be expected.</summary>
        public static bool OnlyRamp(TerminalModel terminal) => terminal != null && terminal.HasRamp && !terminal.HasGoodsPlaces;

        /// <summary>What a terminal's goods trains still need, or a sorting yard's (#1364); null too where only lorries are to board.</summary>
        public static string GoodsMissing(TerminalModel terminal) => terminal == null || OnlyRamp(terminal) ? null : terminal.IsYard ? terminal.SortingMissing : terminal.Missing;

        /// <summary>
        /// Where a ramp stands on a track drawn at <paramref name="along"/>: its least length at the nearer dead end, whatever
        /// the pointer's place, for it stands nowhere else (<see cref="LoadingPlaceChecks.OnTrack"/>). False without a dead end.
        /// </summary>
        public static bool AtEnd(PlatformTrack track, float along, PlaceRule rule, out float from, out float to)
        {
            from = to = 0f;
            if (track == null || rule == null || (!track.StartDeadEnd && !track.EndDeadEnd)) return false;
            float length = Math.Min(rule.MinLength, track.Length);
            bool atStart = track.StartDeadEnd && (!track.EndDeadEnd || along < track.Length / 2f);
            from = atStart ? 0f : track.Length - length;
            to = atStart ? length : track.Length;
            return true;
        }

        /// <summary>The lorries booked at a line's end: those that have come, and those still driving there.</summary>
        public static (int here, int coming) Queue(ShuttleTerminal end, ulong now)
        {
            int here = 0, coming = 0;
            foreach (ShuttleArrival a in end.Waiting)
            {
                if (a.ArrivesTick <= now) here += a.Count;
                else coming += a.Count;
            }

            return (here, coming);
        }

        /// <summary>The bays of all a terminal's lorry parks.</summary>
        public static int Bays(TerminalModel terminal)
        {
            int bays = 0;
            foreach (TerminalStore s in terminal.Stores)
            {
                if (s.Kind == FreightStorageKind.LorryPark) bays += Math.Max(0, s.Bays);
            }

            return bays;
        }

        /// <summary>How full a lorry park looks, in the steps of <see cref="FreightPartPoses.FillSteps"/>: any lorry shows, and as many as its bays fill it.</summary>
        public static int ParkFill(int lorries, int bays) =>
            lorries <= 0 ? 0 : bays <= 0 ? FreightPartPoses.FillSteps
            : Math.Max(1, Math.Min(FreightPartPoses.FillSteps, (int)Math.Round(lorries / (double)bays * FreightPartPoses.FillSteps)));

        /// <summary>Puts a waiting lorry on the first bays among a lorry park's pieces, on <paramref name="fill"/> of them.</summary>
        public static void Park(List<PartPiece> pieces, float fill)
        {
            int bays = pieces.Count, taken = bays == 0 || fill <= 0f ? 0 : Math.Max(1, Math.Min(bays, (int)Math.Round(bays * fill)));
            for (int i = 0; i < taken; i++)
            {
                PartPiece bay = pieces[i];
                pieces.Add(new PartPiece
                {
                    Id = Deliveries.AssetId(DeliveryVehicle.ArticulatedLorry), Across = bay.Across, Up = bay.Up, Along = bay.Along, Turn = bay.Turn, ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f,
                });
            }
        }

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
        /// Seconds a lorry rides, the same out and in: between the terminal and the map edge, and half of the train's trip
        /// beyond (<paramref name="outsideSeconds"/> is there and back), which the way by road counts too.
        /// </summary>
        public static float RideSeconds(float metresToEdge, int outsideSeconds) => Math.Max(0f, metresToEdge) * Detour / RunMetresPerSecond + Math.Max(0, outsideSeconds) * 0.5f;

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
        /// terminal's own number (<see cref="FreightRouting.LineOf"/>). No goods line changes for it, but where a terminal has both they share its trains.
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
