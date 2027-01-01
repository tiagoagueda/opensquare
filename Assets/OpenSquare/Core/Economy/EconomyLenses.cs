using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Economy
{
    /// <summary>
    /// Things with a weight at points of the map, summed within <see cref="Radius"/> metres of a place:
    /// what the economy map modes paint and the legend's note reads (issues #723, #682, #753).
    /// Built on demand from the economy, never saved; answers come in the order things were added,
    /// so the same city gives the same map.
    /// </summary>
    public sealed class SpotMap<T>
    {
        /// <summary>Metres within which things count towards a place.</summary>
        public const float Radius = 150f;

        readonly SpotGrid<T> m_Grid = new SpotGrid<T>(Radius);
        readonly Func<T, float> m_Weight;

        public SpotMap(Func<T, float> weight) => m_Weight = weight ?? throw new ArgumentNullException(nameof(weight));

        public int Count => m_Grid.Count;

        /// <summary>The weight of everything added.</summary>
        public double Total { get; private set; }

        public void Add(float x, float z, T item)
        {
            m_Grid.Add(x, z, item);
            Total += m_Weight(item);
        }

        /// <summary>The weight of what lies within <see cref="Radius"/> metres of a point.</summary>
        public float WeightNear(float x, float z)
        {
            float sum = 0f;
            m_Grid.Within(x, z, Radius, item => sum += m_Weight(item));
            return sum;
        }

        /// <summary>What lies within <see cref="Radius"/> metres of a point, in the order it was added.</summary>
        public List<T> Near(float x, float z)
        {
            var list = new List<T>();
            m_Grid.Within(x, z, Radius, list.Add);
            return list;
        }

        /// <summary>Colours the cells near the things by the weight round them. Returns the cells coloured.</summary>
        public int Paint(NumberLayer layer) => m_Grid.PaintNear(layer, Radius, WeightNear);
    }

    /// <summary>The goods on their way (issue #723): tonnes leaving and arriving round each place, and the heaviest flows.</summary>
    public sealed class CargoLensMap
    {
        /// <summary>Tonnes of goods that start a trip here, and arrive here.</summary>
        public SpotMap<float> Leaving { get; } = new SpotMap<float>(t => t);
        public SpotMap<float> Arriving { get; } = new SpotMap<float>(t => t);

        /// <summary>Both ends of every trip, for the colours.</summary>
        public SpotMap<float> Touching { get; } = new SpotMap<float>(t => t);

        /// <summary>Every flow, heaviest first (<see cref="CargoFlows.Aggregate"/>).</summary>
        public List<CargoFlow> Flows { get; }

        /// <summary>
        /// Kilograms by <see cref="TransportMode"/>. The road's count the loads now on lorries to and from yards, ports and airports
        /// too (#1358), so goods on such a lorry are in both their carriers' figures: each says what that carrier has to do.
        /// </summary>
        public long[] KilosByMode { get; }

        /// <summary>The goods on their way before any filter (catalogue indexes), for the legend's choice of one.</summary>
        public List<int> GoodsOnTheWay { get; }

        /// <summary><see cref="KilosByMode"/> before any filter, for the legend's carrier toggles.</summary>
        public long[] KilosByModeUnfiltered { get; }

        /// <summary>What the map shows.</summary>
        public CargoFilter Filter { get; }

        /// <summary>Most flows drawn as straight lines, of those whose route is not known (issue #723).</summary>
        public const int MaxLines = 30;

        /// <summary>The shipments shown, by id.</summary>
        public IReadOnlyList<Shipment> Shown => m_Shown;

        /// <summary>The vans and lorries shown (#1358), drawn or not (#2131): of every shipment, also those on a leg to or from a train, a ship or a plane.</summary>
        public IReadOnlyList<CargoLorry> Lorries => m_Lorries;

        readonly List<Shipment> m_Shown = new List<Shipment>();
        readonly List<CargoLorry> m_Lorries = new List<CargoLorry>();
        readonly Dictionary<long, Shipment> m_ById = new Dictionary<long, Shipment>();
        readonly Func<string, int> m_GoodIndex;

        /// <param name="lorries">The vans and lorries with goods, loading or on the road.</param>
        /// <param name="goodIndex">A good's catalogue index by its id, or -1: for lorries whose shipment is not among <paramref name="shipments"/>.</param>
        public CargoLensMap(IEnumerable<Shipment> shipments, CargoFilter filter = default, IEnumerable<CargoLorry> lorries = null, Func<string, int> goodIndex = null)
        {
            Filter = filter;
            m_GoodIndex = goodIndex;
            var every = new List<Shipment>();
            if (shipments != null) every.AddRange(shipments);
            GoodsOnTheWay = CargoFlows.GoodsIn(every);
            KilosByModeUnfiltered = CargoFlows.MassByMode(CargoFlows.Aggregate(every));
            foreach (Shipment s in every)
            {
                m_ById[s.Id] = s;
                if (filter.Allows(s)) m_Shown.Add(s);
            }

            foreach (Shipment s in m_Shown)
            {
                float tonnes = Math.Max(0, s.MassKg) / 1000f;
                if (s.FromFirm >= 0)
                {
                    Leaving.Add(s.From.X, s.From.Z, tonnes);
                    Touching.Add(s.From.X, s.From.Z, tonnes);
                }

                if (s.ToFirm >= 0)
                {
                    Arriving.Add(s.To.X, s.To.Z, tonnes);
                    Touching.Add(s.To.X, s.To.Z, tonnes);
                }
            }

            Flows = CargoFlows.Aggregate(m_Shown);
            KilosByMode = CargoFlows.MassByMode(Flows);
            if (lorries == null) return;
            foreach (CargoLorry lorry in lorries)
            {
                // A road shipment's own lorries are in its weight already.
                bool leg = !m_ById.TryGetValue(lorry.Shipment, out Shipment s) || s.Mode != TransportMode.Road;
                if (leg) KilosByModeUnfiltered[(int)TransportMode.Road] += Math.Max(0, lorry.MassKg);
                if (!Shows(lorry.Shipment, lorry.Good, TransportMode.Road)) continue;
                // One of a loaded game no longer knows where it set off: straight by road, where its shipment did.
                m_Lorries.Add(leg || lorry.Drawn || lorry.From.HasValue ? lorry : new CargoLorry(lorry.Shipment, lorry.Good, lorry.MassKg, lorry.Vehicle, s.From, lorry.To));
                if (leg) KilosByMode[(int)TransportMode.Road] += Math.Max(0, lorry.MassKg);
            }
        }

        /// <summary>
        /// Whether a part of a shipment is shown while <paramref name="carrier"/> has it: the filter's good, by the shipment or, when
        /// the economy no longer knows that (sold beyond the map before the game was loaded), by the good's id.
        /// </summary>
        public bool Shows(long shipment, string good, TransportMode carrier) =>
            Filter.Allows(m_ById.TryGetValue(shipment, out Shipment s) ? s.Good : m_GoodIndex?.Invoke(good) ?? -1, carrier);

        /// <summary>The heaviest flows of the shipments <paramref name="which"/> takes as straight lines between squares, at most <see cref="MaxLines"/> (issue #723).</summary>
        public List<CargoLine> LinesOf(Predicate<Shipment> which) => CargoFlows.Lines(CargoFlows.Aggregate(m_Shown.FindAll(which)), MaxLines);

        /// <summary>Tonnes leaving and arriving within the radius: what the lens colours.</summary>
        public float TonnesNear(float x, float z) => Touching.WeightNear(x, z);

        /// <summary>Colours the places goods start from and go to. Returns the cells coloured.</summary>
        public int Paint(NumberLayer layer) => Touching.Paint(layer);
    }

    /// <summary>Residents working in the neighbouring regions (issue #682): where they live.</summary>
    public sealed class OutCommuterMap
    {
        /// <summary>One resident working outside: the region they work in.</summary>
        public readonly struct Home
        {
            public readonly int RegionId;
            public Home(int regionId) => RegionId = regionId;
        }

        public SpotMap<Home> Homes { get; } = new SpotMap<Home>(_ => 1f);

        /// <summary>By region, the most first (<see cref="EconomyWorld.OutCommutersByRegion"/>).</summary>
        public List<OutCommuterRegion> Regions { get; }

        /// <summary>Residents of the city working in other towns, in all.</summary>
        public int Total => Homes.Count;

        public OutCommuterMap(EconomyWorld world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            foreach (OutsideJob j in world.OutsideJobs.Workers) Homes.Add(j.Home.X, j.Home.Z, new Home(j.RegionId));
            Regions = world.OutCommutersByRegion();
        }

        /// <summary>The residents working outside who live within the radius of a point, by region, the most first.</summary>
        public List<(int regionId, int workers)> RegionsNear(float x, float z)
        {
            var counts = new Dictionary<int, int>();
            foreach (Home h in Homes.Near(x, z))
            {
                counts.TryGetValue(h.RegionId, out int n);
                counts[h.RegionId] = n + 1;
            }

            var list = new List<(int, int)>();
            foreach (KeyValuePair<int, int> kv in counts) list.Add((kv.Key, kv.Value));
            list.Sort((a, b) =>
            {
                int c = b.Item2.CompareTo(a.Item2);
                return c != 0 ? c : a.Item1.CompareTo(b.Item1);
            });
            return list;
        }
    }

    /// <summary>The firms short of workers, customers, inputs or utilities (issue #753): where they stand.</summary>
    public sealed class FirmNeedMap
    {
        /// <summary>Every need of every firm; a firm with two needs counts twice.</summary>
        public SpotMap<FirmNeed> Needs { get; } = new SpotMap<FirmNeed>(_ => 1f);

        public FirmNeedMap(EconomyWorld world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            foreach (FirmNeed n in world.FirmsInNeed(int.MaxValue)) Needs.Add(n.Firm.Position.X, n.Firm.Position.Z, n);
        }

        /// <summary>The needs near a point as counts by kind, indexed by <see cref="FirmNeedKind"/>.</summary>
        public int[] CountsNear(float x, float z)
        {
            var counts = new int[Enum.GetValues(typeof(FirmNeedKind)).Length];
            foreach (FirmNeed n in Needs.Near(x, z)) counts[(int)n.Kind]++;
            return counts;
        }

        /// <summary>The needs round a point, the worst first (most workers missing, then kind, then firm), at most <paramref name="max"/>.</summary>
        public List<FirmNeed> WorstNear(float x, float z, int max)
        {
            List<FirmNeed> list = Needs.Near(x, z);
            list.Sort((a, b) =>
            {
                int c = b.Missing.CompareTo(a.Missing);
                if (c != 0) return c;
                c = a.Kind.CompareTo(b.Kind);
                if (c != 0) return c;
                c = a.Firm.Id.CompareTo(b.Firm.Id);
                return c != 0 ? c : a.Good.CompareTo(b.Good);
            });
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }
    }
}
