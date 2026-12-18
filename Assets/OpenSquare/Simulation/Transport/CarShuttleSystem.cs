using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car shuttles in service (#1197, docs/TRANSIT.md "Car shuttles"): every two-way rail line
    /// whose trains have vehicle carriers (wagons with <c>carries_vehicles</c>,
    /// <see cref="ShuttleTrain"/>) is a car shuttle between the terminals at its two ends. Car
    /// trips book onto it when it beats the road (<see cref="QuoteCar"/>, from
    /// <see cref="TransitDemandSystem"/>); the vehicles check in and queue at the terminal, and
    /// while one of the line's trains stands there those bound here drive off and the queue
    /// drives on (<see cref="CarShuttles.Work"/>), so its carriers' load parts show the vehicles
    /// really aboard. Runs after the trains have moved, every half second, from the lines and the
    /// clock alone, so every machine does the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TransportSystem))]
    public sealed partial class CarShuttleSystem : SystemBase
    {
        /// <summary>Ticks between two looks at the shuttles' trains (half a second).</summary>
        public const int StepTicks = SimConstants.TicksPerSecond / 2;

        /// <summary>A drive this short needs no road (from the terminal's gate to its check-in), metres.</summary>
        const float NoRoadNeededMetres = 50f;

        /// <summary>The queues, the vehicles aboard and the totals (saved, <see cref="CarShuttleSaveSection"/>).</summary>
        public CarShuttles Shuttles { get; } = new CarShuttles();

        // Each train type's carriers, by type id (looked up, never walked through); null for a type with none.
        readonly Dictionary<string, ShuttleTrain> m_Trains = new Dictionary<string, ShuttleTrain>();
        int m_CatalogGeneration = -1;
        bool m_Loaded;

        public static CarShuttleSystem Of(World world) => world?.GetExistingSystemManaged<CarShuttleSystem>();

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            ulong now = SystemAPI.GetSingleton<SimClock>().Tick;
            if (m_Loaded)
            {
                // Kept while the lines are built again after a load.
                Shuttles.SeeAll(now);
                m_Loaded = false;
            }

            if (now % (ulong)StepTicks != 0)
            {
                return;
            }

            BusService buses = TransportSystem.Of(World)?.Buses;
            if (buses != null)
            {
                Step(buses, now);
            }
        }

        /// <summary>A game was loaded: the lines read are kept until the trains run again.</summary>
        public void Loaded() => m_Loaded = true;

        /// <summary>The carriers of a train type, or null when it has none.</summary>
        public ShuttleTrain TrainOf(TransitVehicleType type)
        {
            if (type?.Id == null) return null;
            if (AssetCatalog.Generation != m_CatalogGeneration)
            {
                m_Trains.Clear();
                m_CatalogGeneration = AssetCatalog.Generation;
            }

            if (!m_Trains.TryGetValue(type.Id, out ShuttleTrain train))
            {
                train = ShuttleTrain.Of(AssetCatalog.Current, type);
                m_Trains[type.Id] = train;
            }

            return train;
        }

        // The shuttle lines among the lines, in the lines' order, and the work at their terminals.
        void Step(BusService buses, ulong now)
        {
            int tps = SimConstants.TicksPerSecond;
            foreach (BusService.Line line in buses.Lines)
            {
                if (line.Travel != Core.Traffic.TravelMode.Train || line.Freight || line.Def == null || line.Def.Shape != LineShape.TwoWay
                    || line.Termini == null || line.Termini.Count < 2 || line.Round.Count < 2)
                {
                    continue;
                }

                ShuttleTrain train = TrainOf(line.Type);
                if (train == null)
                {
                    continue;
                }

                int first = line.Termini[0], far = line.Termini[1];
                if (first < 0 || far <= first || far >= line.Round.Count)
                {
                    continue;
                }

                float total = 0f, outward = 0f;
                for (int i = 0; i < line.LegSeconds.Count; i++)
                {
                    total += line.LegSeconds[i];
                    if (i >= first && i < far) outward += line.LegSeconds[i];
                }

                long key0 = line.Round[first].Key, key1 = line.Round[far].Key;
                float2 p0 = line.Round[first].Position, p1 = line.Round[far].Position;
                ShuttleLine shuttle = Shuttles.Keep(line.Number, train, p0.x, p0.y, p1.x, p1.y, outward, total - outward, line.Suspended ? 0 : line.HeadwayNow, now);
                shuttle.TrimRuns(line.Runs.Count);
                for (int i = 0; i < line.Runs.Count; i++)
                {
                    BusService.Run run = line.Runs[i];
                    // Standing at a platform with its doors open: not on the way, short of its stop, waiting for a bay or away beyond the map.
                    if (run.Agent >= 0 || run.At < 0 || run.At >= line.Round.Count || run.ShortLeg || run.WaitingForBay || line.IsAway(run))
                    {
                        continue;
                    }

                    long key = line.Round[run.At].Key;
                    int end = key == key0 ? 0 : key == key1 ? 1 : -1;
                    if (end < 0)
                    {
                        continue;
                    }

                    // A mixed fleet's train is of its own type, with its own carriers.
                    ShuttleTrain own = TrainOf(line.TypeOf(run));
                    if (own == null)
                    {
                        continue;
                    }

                    shuttle.Train = own;
                    Shuttles.Work(shuttle, i, end, now, tps);
                    shuttle.Train = train;
                }
            }

            Shuttles.CloseGone(now, tps);
        }

        /// <summary>
        /// The best car trip with a car shuttle from one point to another, on the roads as
        /// traffic sees them, for <paramref name="count"/> cars leaving now: among the shuttles
        /// running whose terminals are on the way and have room in their lanes. Not Ok when there is none.
        /// </summary>
        public ShuttleQuote QuoteCar(float3 from, float3 to, int count, TrafficTravelTimes driving, long valueOfTimeCentsPerHour, ulong nowTick)
        {
            if (Shuttles.Lines.Count == 0 || driving == null)
            {
                return new ShuttleQuote { From = -1 };
            }

            float Drive(float ax, float az, float bx, float bz)
            {
                float dx = bx - ax, dz = bz - az;
                if (dx * dx + dz * dz <= NoRoadNeededMetres * NoRoadNeededMetres)
                {
                    return 0f;
                }

                int s = driving.DriveSeconds(new MapPoint((int)math.round(ax), (int)math.round(az)), new MapPoint((int)math.round(bx), (int)math.round(bz)));
                return s > 0 ? s : -1f;
            }

            return Shuttles.BestTrip(from.x, from.z, to.x, to.z, ShuttleVehicle.Car, count, Drive, valueOfTimeCentsPerHour, nowTick, SimConstants.TicksPerSecond, onTheWay: true);
        }

        /// <summary>Books the cars of a quote onto its shuttle, reaching the terminal after the drive there; false when it no longer has room.</summary>
        public bool TakeCar(in ShuttleQuote quote, int count, ulong nowTick)
        {
            if (!quote.Ok) return false;
            ulong arrives = nowTick + (ulong)math.max(0, (long)math.round(quote.DriveThereSeconds * SimConstants.TicksPerSecond));
            return Shuttles.Book(quote.Line, quote.From, ShuttleVehicle.Car, count, arrives, SimConstants.TicksPerSecond);
        }

        // Reused for the view's loads (main thread only).
        float[] m_Fill = System.Array.Empty<float>();

        /// <summary>
        /// For the view: how full each carrier of a line's run is, front to back of its formation,
        /// from the vehicles really aboard (<see cref="ShuttleRun.Fill"/>; all empty for a run that has
        /// carried nothing yet); null when the line is no car shuttle. The array is reused: read it at once.
        /// </summary>
        public float[] CarrierFill(int lineNumber, int run, TransitVehicleType type, out int carriers)
        {
            carriers = 0;
            ShuttleLine line = Shuttles.Find(lineNumber);
            ShuttleTrain train = line == null ? null : TrainOf(type);
            if (train == null) return null;
            if (m_Fill.Length < train.Carriers) m_Fill = new float[train.Carriers];
            ShuttleRun r = line.FindRun(run);
            if (r == null)
            {
                for (int c = 0; c < train.Carriers; c++) m_Fill[c] = 0f;
                carriers = train.Carriers;
                return m_Fill;
            }

            carriers = r.Fill(train, m_Fill);
            return m_Fill;
        }
    }
}
