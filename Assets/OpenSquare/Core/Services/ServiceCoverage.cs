using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// A place where people live, as coverage sees it: every household at the
    /// same home position together (a residential building), with how many of
    /// each kind of client it has.
    /// </summary>
    public struct ServiceSite
    {
        /// <summary><see cref="KeyOf"/> of the position.</summary>
        public long Key;
        public float X;
        public float Z;

        /// <summary>Whether the door stands on a deck or in a tunnel (issue #824), so people reach it by the walkways at <see cref="DeckHeight"/>, not by the street under or over it.</summary>
        public bool OnDeck;

        /// <summary>The height of the door, metres, when <see cref="OnDeck"/>.</summary>
        public float DeckHeight;

        public int Residents;
        public int Households;
        public int Pupils;
        public int Students;

        /// <summary>Of <see cref="Pupils"/>, those in basic education (6 to 14); the rest are in upper secondary (issue #292).</summary>
        public int PrimaryPupils;

        /// <summary>Of <see cref="Pupils"/>, those in upper secondary (15 to 17).</summary>
        public int SecondaryPupils;

        /// <summary>Infants who go to day care.</summary>
        public int Infants;

        /// <summary>The position to the decimetre, packed: homes at the same spot are one site.</summary>
        public static long KeyOf(float x, float z)
        {
            long xi = (long)Math.Round(x * 10.0, MidpointRounding.AwayFromZero);
            long zi = (long)Math.Round(z * 10.0, MidpointRounding.AwayFromZero);
            return (xi << 32) ^ (zi & 0xffffffffL);
        }

        public readonly int DemandFor(ServiceDemand demand)
        {
            switch (demand)
            {
                case ServiceDemand.Households: return Households;
                case ServiceDemand.Pupils: return Pupils;
                case ServiceDemand.Students: return Students;
                case ServiceDemand.PrimaryPupils: return PrimaryPupils;
                case ServiceDemand.SecondaryPupils: return SecondaryPupils;
                case ServiceDemand.Infants: return Infants;
                case ServiceDemand.Cases:
                case ServiceDemand.Inmates: return 0; // city-wide justice (issue #286): no home is a client
                case ServiceDemand.Graves:
                case ServiceDemand.Cremations: return 0; // city-wide deathcare (issue #291): hearses, not homes
                case ServiceDemand.Mail: return 0; // city-wide sorting (issue #296)
                case ServiceDemand.Waste: return 0; // city-wide waste facilities (issue #284)
                case ServiceDemand.Evacuees: return 0; // emergency shelters (issue #358): the evacuation fills them, not homes
                default: return Residents;
            }
        }
    }

    /// <summary>A service building as coverage sees it: a snapshot of the ECS entity (<c>Simulation.Services.ServiceBuilding</c>).</summary>
    public struct ServicePoint
    {
        /// <summary>The building's service id, never reused.</summary>
        public int Id;

        /// <summary><see cref="ServiceType.Key"/>.</summary>
        public uint TypeKey;
        public float X;
        public float Z;

        /// <summary>Share of its staff at work, 0 to 10 000: scales its capacity and its effects.</summary>
        public int StaffingBp;

        /// <summary>Closed buildings serve nobody and cost nothing.</summary>
        public bool Open;

        /// <summary>Extensions built on (issue #740, <see cref="ServiceGrowth"/>): its capacity, staff, beds and upkeep grow with them.</summary>
        public int Wings;
    }

    /// <summary>
    /// How far a service building reaches. The framework's one seam for
    /// distance: <see cref="TravelTimeReach"/> (travel time over the networks,
    /// issue #280) in the game, <see cref="StraightLineReach"/> without networks.
    /// </summary>
    public interface IServiceReach
    {
        /// <summary>
        /// Whether <paramref name="building"/> reaches the place at (x, z).
        /// <paramref name="strengthBp"/> is how much of its effect arrives there
        /// (0 to 10 000); <paramref name="order"/> ranks the buildings a place
        /// can reach, lower first (nearer, quicker).
        /// </summary>
        bool TryReach(ServiceType type, in ServicePoint building, float x, float z, out int strengthBp, out long order);
    }

    /// <summary>
    /// Straight-line distance: a building reaches places within its type's
    /// range, at full strength up to half the range and fading to half
    /// strength at its edge. Orders by distance in centimetres.
    /// </summary>
    public sealed class StraightLineReach : IServiceReach
    {
        public static readonly StraightLineReach Instance = new StraightLineReach();

        public bool TryReach(ServiceType type, in ServicePoint building, float x, float z, out int strengthBp, out long order)
        {
            double dx = x - (double)building.X, dz = z - (double)building.Z;
            double d = Math.Sqrt(dx * dx + dz * dz);
            double range = type.RangeMetres;
            order = (long)Math.Round(d * 100.0);
            if (d > range)
            {
                strengthBp = 0;
                return false;
            }

            double half = range / 2;
            strengthBp = d <= half ? EconomyMath.BasisPoints : (int)Math.Round(EconomyMath.BasisPoints * (1.0 - 0.5 * (d - half) / half));
            return true;
        }
    }

    /// <summary>One way homes use a category's buildings: for an effect, or (<see cref="Effect"/> empty) only as its clients.</summary>
    readonly struct ServiceUse
    {
        public readonly string Category;
        public readonly string Effect;

        public ServiceUse(string category, string effect)
        {
            Category = category;
            Effect = effect;
        }

        public bool Is(string category, string effect) => Category == category && Effect == effect;

        /// <summary>
        /// The uses of every category, in the registry's order of categories.
        /// Within one, what it is for comes first and is given its places first:
        /// its strongest effect, then the others (ties by name), then quality of
        /// life, which almost everything adds to. A type without effects has
        /// clients all the same, so its category ends with the use without one.
        /// </summary>
        public static ServiceUse[] Of(ServiceRegistry registry)
        {
            var uses = new List<ServiceUse>();
            var effects = new List<(string key, int points)>();
            foreach (ServiceCategory category in registry.Categories)
            {
                effects.Clear();
                bool plain = false;
                foreach (ServiceType t in registry.TypesOf(category.Id))
                {
                    if (!CoveragePreview.ComesFromHomes(t.Demand)) continue;
                    bool any = false;
                    foreach (ServiceEffect e in t.Effects)
                    {
                        // Green space is the building's own grounds, not something homes have from it.
                        if (e.Points <= 0 || e.Key == ServiceEffects.GreenSpace) continue;
                        any = true;
                        int i = effects.FindIndex(k => k.key == e.Key);
                        if (i < 0) effects.Add((e.Key, t.PointsOf(e.Key)));
                        else effects[i] = (e.Key, Math.Max(effects[i].points, t.PointsOf(e.Key)));
                    }

                    plain |= !any;
                }

                effects.Sort((a, b) =>
                {
                    int c = (a.key == ServiceEffects.Quality).CompareTo(b.key == ServiceEffects.Quality);
                    if (c == 0) c = b.points.CompareTo(a.points);
                    return c != 0 ? c : string.CompareOrdinal(a.key, b.key);
                });
                foreach ((string key, int _) in effects) uses.Add(new ServiceUse(category.Id, key));
                if (plain || effects.Count == 0) uses.Add(new ServiceUse(category.Id, string.Empty));
            }

            return uses.ToArray();
        }
    }

    /// <summary>Why a home has no building of a category (<see cref="ServiceCoverageMap.GapAt"/>).</summary>
    public enum ServiceGap : byte
    {
        /// <summary>It has one, nobody there needs one, or it gets one when places are next given out.</summary>
        None,

        /// <summary>An open, staffed building reaches it, but had no place left for it.</summary>
        Full,

        /// <summary>No open, staffed building reaches it.</summary>
        OutOfReach,
    }

    /// <summary>
    /// Who is served by what, worked out once a month (<see cref="Assign"/>):
    /// for each home site, each <see cref="ServiceCategory"/> and each effect
    /// its buildings have, the building that gives the home most of it among
    /// those with room (or none), and each building's load. So a home beside a
    /// playground still has the big park it can walk to. Effects at a home
    /// (<see cref="Score"/>) follow from the buildings serving it, their
    /// staffing and their reach. Places that were not homes at the last
    /// assignment (a building finished this month, a query from the inspector)
    /// get an estimate from the best building in reach, without capacity.
    /// Deterministic: sites and buildings are taken in a fixed order.
    /// </summary>
    public sealed class ServiceCoverageMap
    {
        readonly ServiceRegistry m_Registry;
        readonly IServiceReach m_Reach;
        readonly Dictionary<long, int[]> m_Served;
        readonly Dictionary<int, int> m_Load;
        readonly List<ServicePoint> m_Points = new List<ServicePoint>();
        readonly Dictionary<int, int> m_PointIndex = new Dictionary<int, int>();

        /// <summary>What the columns of <see cref="m_Served"/> are.</summary>
        ServiceUse[] m_Uses;

        /// <summary>The type of each of <see cref="m_Points"/>, looked up once a registry version.</summary>
        ServiceType[] m_Types = Array.Empty<ServiceType>();
        int m_TypesVersion = -1;

        ServiceCoverageMap(ServiceRegistry registry, IServiceReach reach, ServiceUse[] uses, Dictionary<long, int[]> served, Dictionary<int, int> load, IReadOnlyList<ServicePoint> points)
        {
            m_Registry = registry ?? ServiceRegistry.Current;
            m_Reach = reach ?? StraightLineReach.Instance;
            m_Uses = uses;
            m_Served = served;
            m_Load = load;
            SetPoints(points);
        }

        public ServiceRegistry Registry => m_Registry;
        public IServiceReach Reach => m_Reach;

        /// <summary>The buildings, by id.</summary>
        public IReadOnlyList<ServicePoint> Points => m_Points;

        /// <summary>Home sites the last assignment looked at.</summary>
        public int SiteCount => m_Served.Count;

        /// <summary>No assignment yet: every place gets the estimate.</summary>
        public static ServiceCoverageMap Empty(ServiceRegistry registry = null, IReadOnlyList<ServicePoint> points = null, IServiceReach reach = null)
        {
            registry ??= ServiceRegistry.Current;
            return new ServiceCoverageMap(registry, reach, ServiceUse.Of(registry), new Dictionary<long, int[]>(), new Dictionary<int, int>(), points);
        }

        void SetPoints(IReadOnlyList<ServicePoint> points)
        {
            m_Points.Clear();
            m_PointIndex.Clear();
            m_TypesVersion = -1;
            if (points == null) return;
            m_Points.AddRange(points);
            m_Points.Sort((a, b) => a.Id.CompareTo(b.Id));
            for (int i = 0; i < m_Points.Count; i++) m_PointIndex[m_Points[i].Id] = i;
        }

        ServiceType TypeAt(int point)
        {
            FollowRegistry();
            return m_Types[point];
        }

        void FollowRegistry()
        {
            if (m_TypesVersion == m_Registry.Version) return;
            m_TypesVersion = m_Registry.Version;
            m_Types = new ServiceType[m_Points.Count];
            for (int i = 0; i < m_Types.Length; i++) m_Types[i] = m_Registry.Find(m_Points[i].TypeKey);
            if (m_Served.Count == 0) m_Uses = ServiceUse.Of(m_Registry); // nothing assigned by the old ones
        }

        /// <summary>
        /// The same assignment over a new snapshot of the buildings (one was
        /// built, closed or removed during the month): homes keep the building
        /// that serves them until the next assignment; a removed building
        /// serves nobody.
        /// </summary>
        public ServiceCoverageMap WithPoints(IReadOnlyList<ServicePoint> points) =>
            new ServiceCoverageMap(m_Registry, m_Reach, m_Uses, m_Served, m_Load, points);

        static long Staffing(in ServicePoint p) => Math.Max(0, Math.Min(EconomyMath.BasisPoints, p.StaffingBp));

        /// <summary>Points of an effect that arrive at a place: the type's, times how much of it reaches the place, times the building's staffing.</summary>
        static int Arriving(int points, int strengthBp, in ServicePoint p) =>
            (int)EconomyMath.MulDiv(EconomyMath.MulDiv(points, strengthBp, EconomyMath.BasisPoints), Staffing(p), EconomyMath.BasisPoints);

        /// <summary>What a building is worth to a place for a use: the effect's points there, or how well it is reached for the use without one.</summary>
        static int Worth(ServiceType type, string effect, int strengthBp, in ServicePoint p) =>
            effect.Length == 0 ? strengthBp : Arriving(type.PointsOf(effect), strengthBp, p);

        /// <summary>Whether homes go to a building of this type for the use: it has the effect, or has none at all for the use without one.</summary>
        static bool Gives(ServiceType type, string effect)
        {
            if (effect.Length > 0) return type.Has(effect);
            foreach (ServiceEffect e in type.Effects)
            {
                if (e.Points > 0 && e.Key != ServiceEffects.GreenSpace) return false;
            }

            return true;
        }

        /// <summary>
        /// Shares the buildings' capacity out between the home sites, category
        /// by category and, within one, effect by effect (the category's main
        /// one first). For each effect a site wants the building in reach that
        /// gives it most of it (ties: one it already uses, then the nearest),
        /// and a building that more want than it has room for takes the nearest
        /// sites; those left over go to their next best. All of a site's
        /// clients take a place in every building it uses, one place each,
        /// whatever the number of effects they have from it: a building's load
        /// is the clients of the homes it serves. A building's room is its
        /// capacity times its staffing. While the buildings have room for
        /// everyone they reach, a new building never takes anything from a home.
        /// </summary>
        public static ServiceCoverageMap Assign(ServiceRegistry registry, IReadOnlyList<ServiceSite> sites, IReadOnlyList<ServicePoint> points, IServiceReach reach = null)
        {
            registry ??= ServiceRegistry.Current;
            reach ??= StraightLineReach.Instance;
            ServiceUse[] uses = ServiceUse.Of(registry);
            var served = new Dictionary<long, int[]>();
            var load = new Dictionary<int, int>();
            var orderedSites = new List<ServiceSite>(sites ?? Array.Empty<ServiceSite>());
            orderedSites.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (ServiceSite s in orderedSites)
            {
                if (!served.ContainsKey(s.Key)) served[s.Key] = new int[uses.Length];
            }

            var map = new ServiceCoverageMap(registry, reach, uses, served, load, points);
            map.FollowRegistry();
            for (int from = 0, to; from < uses.Length; from = to)
            {
                to = from + 1;
                while (to < uses.Length && uses[to].Category == uses[from].Category) to++;
                map.AssignCategory(from, to, orderedSites);
            }

            return map;
        }

        /// <summary>A building in reach of a site.</summary>
        struct Offer
        {
            /// <summary>Index into the category's buildings.</summary>
            public int Building;
            public int StrengthBp;
            public long Order;
        }

        /// <summary>A building of the category being shared out.</summary>
        sealed class Candidate
        {
            public ServicePoint Point;
            public ServiceType Type;
            public long Room;

            /// <summary>Whether it has room for every site that could want it, so none is ever turned away.</summary>
            public bool Ample;

            /// <summary>Clients the sites it reaches have.</summary>
            public long InReach;

            /// <summary>Places taken for the use being shared out, and the sites that took them, the farthest on top.</summary>
            public long Taken;
            public readonly List<(long order, int site)> Sites = new List<(long order, int site)>();
        }

        /// <summary>Most rounds of giving out the places that are left once every site has its building.</summary>
        const int LeftOverRounds = 4;

        void AssignCategory(int from, int to, List<ServiceSite> sites)
        {
            // The open buildings of the category, by id, and the room each has.
            var buildings = new List<Candidate>();
            for (int i = 0; i < m_Points.Count; i++)
            {
                ServicePoint p = m_Points[i];
                if (!p.Open || m_Types[i] == null || m_Types[i].CategoryId != m_Uses[from].Category) continue;
                ServiceType grown = ServiceGrowth.Of(m_Types[i], p.Wings);
                long room = EconomyMath.MulDiv(grown.Capacity, Staffing(p), EconomyMath.BasisPoints);
                if (room <= 0 || !CoveragePreview.ComesFromHomes(grown.Demand)) continue;
                buildings.Add(new Candidate { Point = p, Type = m_Types[i], Room = room });
            }

            if (buildings.Count == 0 || sites.Count == 0) return;

            // Each site's buildings in reach: offers[first[s]] to offers[first[s + 1]].
            var offers = new List<Offer>();
            var first = new int[sites.Count + 1];
            for (int s = 0; s < sites.Count; s++)
            {
                first[s] = offers.Count;
                for (int b = 0; b < buildings.Count; b++)
                {
                    Candidate c = buildings[b];
                    int demand = sites[s].DemandFor(c.Type.Demand);
                    if (demand <= 0 || !m_Reach.TryReach(c.Type, c.Point, sites[s].X, sites[s].Z, out int strength, out long order)) continue;
                    offers.Add(new Offer { Building = b, StrengthBp = strength, Order = order });
                    c.InReach += demand;
                }
            }

            first[sites.Count] = offers.Count;
            if (offers.Count == 0) return;
            var rows = new int[sites.Count][];
            for (int s = 0; s < sites.Count; s++) rows[s] = m_Served[sites[s].Key];

            var chosen = new int[sites.Count];
            var worth = new int[offers.Count];
            var held = new bool[offers.Count];
            for (int u = from; u < to; u++) AssignUse(u, from, sites, buildings, offers, first, rows, chosen, worth, held);
        }

        void AssignUse(int u, int from, List<ServiceSite> sites, List<Candidate> buildings, List<Offer> offers, int[] first, int[][] rows, int[] chosen, int[] worth, bool[] held)
        {
            string effect = m_Uses[u].Effect;
            var gives = new bool[buildings.Count];
            for (int b = 0; b < buildings.Count; b++)
            {
                Candidate c = buildings[b];
                gives[b] = Gives(c.Type, effect);
                c.Ample = c.Room >= c.InReach;
                c.Taken = 0;
                c.Sites.Clear();
            }

            // What each offer is worth; less than nothing for one that does not count.
            for (int s = 0; s < sites.Count; s++)
            {
                chosen[s] = -1;
                bool served = false;
                for (int v = from; v < u; v++) served |= rows[s][v] != 0;
                for (int k = first[s]; k < first[s + 1]; k++)
                {
                    Candidate c = buildings[offers[k].Building];
                    held[k] = false;
                    for (int v = from; v < u && !held[k]; v++) held[k] = rows[s][v] == c.Point.Id;
                    worth[k] = gives[offers[k].Building] ? Worth(c.Type, effect, offers[k].StrengthBp, c.Point) : -1;
                    // No second building for nothing, nor one without effects beside one with them.
                    if (served && !held[k] && (worth[k] == 0 || effect.Length == 0)) worth[k] = -1;
                }
            }

            // Whether a site would rather have offer a than b.
            bool Better(int a, int b)
            {
                if (worth[a] != worth[b]) return worth[a] > worth[b];
                if (held[a] != held[b]) return held[a];
                if (offers[a].Order != offers[b].Order) return offers[a].Order < offers[b].Order;
                return offers[a].Building < offers[b].Building; // by building id
            }

            // Every site asks its best building; one turned away, then or later by a nearer one, asks its next best.
            var waiting = new Stack<int>();
            for (int next = 0; next < sites.Count; next++)
            {
                waiting.Push(next);
                while (waiting.Count > 0)
                {
                    int s = waiting.Pop();
                    int last = chosen[s] < 0 ? -1 : chosen[s];
                    int best = -1;
                    for (int k = first[s]; k < first[s + 1]; k++)
                    {
                        if (worth[k] < 0 || last >= 0 && !Better(last, k) || best >= 0 && !Better(k, best)) continue;
                        best = k;
                    }

                    if (best < 0)
                    {
                        chosen[s] = int.MaxValue; // none has room for it
                        continue;
                    }

                    chosen[s] = best;
                    if (held[best]) continue; // its places are taken already
                    Candidate c = buildings[offers[best].Building];
                    c.Taken += sites[s].DemandFor(c.Type.Demand);
                    if (c.Ample) continue;
                    Push(c.Sites, (offers[best].Order, s));
                    while (c.Taken > c.Room)
                    {
                        int away = Pop(c.Sites).site;
                        c.Taken -= sites[away].DemandFor(c.Type.Demand);
                        waiting.Push(away);
                    }
                }
            }

            for (int s = 0; s < sites.Count; s++)
            {
                if (chosen[s] == int.MaxValue) chosen[s] = -1;
            }

            GiveLeftOver(sites, buildings, offers, first, chosen, worth, held, Better);

            for (int s = 0; s < sites.Count; s++)
            {
                if (chosen[s] < 0) continue;
                Candidate c = buildings[offers[chosen[s]].Building];
                rows[s][u] = c.Point.Id;
                if (held[chosen[s]]) continue;
                int demand = sites[s].DemandFor(c.Type.Demand);
                c.Room -= demand;
                c.InReach -= demand;
                m_Load.TryGetValue(c.Point.Id, out int l);
                m_Load[c.Point.Id] = l + demand;
            }
        }

        /// <summary>
        /// A big site turned away can leave room for a smaller one farther off:
        /// the nearest sites that would rather have such a building move to it.
        /// </summary>
        static void GiveLeftOver(List<ServiceSite> sites, List<Candidate> buildings, List<Offer> offers, int[] first, int[] chosen, int[] worth, bool[] held, Func<int, int, bool> better)
        {
            bool full = false;
            foreach (Candidate c in buildings) full |= !c.Ample;
            if (!full) return;
            var wanting = new List<(long order, int site, int offer)>();
            for (int round = 0; round < LeftOverRounds; round++)
            {
                bool Fits(int s, int k)
                {
                    Candidate c = buildings[offers[k].Building];
                    return worth[k] >= 0 && !held[k] && !c.Ample && c.Room - c.Taken >= sites[s].DemandFor(c.Type.Demand)
                        && (chosen[s] < 0 || better(k, chosen[s]));
                }

                wanting.Clear();
                for (int s = 0; s < sites.Count; s++)
                {
                    for (int k = first[s]; k < first[s + 1]; k++)
                    {
                        if (Fits(s, k)) wanting.Add((offers[k].Order, s, k));
                    }
                }

                if (wanting.Count == 0) return;
                wanting.Sort();
                foreach ((long _, int s, int k) in wanting)
                {
                    if (!Fits(s, k)) continue;
                    if (chosen[s] >= 0 && !held[chosen[s]])
                    {
                        Candidate old = buildings[offers[chosen[s]].Building];
                        old.Taken -= sites[s].DemandFor(old.Type.Demand);
                    }

                    Candidate c = buildings[offers[k].Building];
                    c.Taken += sites[s].DemandFor(c.Type.Demand);
                    chosen[s] = k;
                }
            }
        }

        // A heap with the farthest site on top (ties: the later key).
        static void Push(List<(long order, int site)> heap, (long order, int site) item)
        {
            heap.Add(item);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heap[parent].CompareTo(heap[i]) >= 0) break;
                (heap[parent], heap[i]) = (heap[i], heap[parent]);
                i = parent;
            }
        }

        static (long order, int site) Pop(List<(long order, int site)> heap)
        {
            (long order, int site) top = heap[0];
            int end = heap.Count - 1;
            heap[0] = heap[end];
            heap.RemoveAt(end);
            for (int i = 0; ;)
            {
                int child = 2 * i + 1;
                if (child >= end) break;
                if (child + 1 < end && heap[child + 1].CompareTo(heap[child]) > 0) child++;
                if (heap[i].CompareTo(heap[child]) >= 0) break;
                (heap[i], heap[child]) = (heap[child], heap[i]);
                i = child;
            }

            return top;
        }

        /// <summary>Clients a building took at the last assignment, counted as its type's demand says.</summary>
        public int Load(int buildingId) => m_Load.TryGetValue(buildingId, out int l) ? l : 0;

        bool TryPoint(int id, out ServicePoint point, out ServiceType type)
        {
            type = null;
            point = default;
            if (id == 0 || !m_PointIndex.TryGetValue(id, out int i)) return false;
            point = m_Points[i];
            type = TypeAt(i);
            return type != null && point.Open;
        }

        /// <summary>The building a place has for a use, 0 for none: the assigned one for a home site, else the best open one in reach.</summary>
        int BuildingFor(int use, int[] assigned, float x, float z) =>
            assigned == null ? BestInReach(x, z, m_Uses[use]) : TryPoint(assigned[use], out _, out _) ? assigned[use] : 0;

        int[] AssignedAt(float x, float z)
        {
            FollowRegistry();
            return m_Served.TryGetValue(ServiceSite.KeyOf(x, z), out int[] row) ? row : null;
        }

        /// <summary>
        /// The building of a category that serves the place, 0 for none: for
        /// what the category is mainly for, else for anything else. The
        /// assigned one for a home site, else the best open one in reach.
        /// </summary>
        public int ServedBy(float x, float z, string categoryId)
        {
            int[] assigned = AssignedAt(x, z);
            for (int u = 0; u < m_Uses.Length; u++)
            {
                if (m_Uses[u].Category != categoryId) continue;
                int id = BuildingFor(u, assigned, x, z);
                if (id != 0) return id;
            }

            return 0;
        }

        /// <summary>Whether one of these buildings serves the place, for whatever it gives.</summary>
        public bool ServedByAnyOf(float x, float z, ICollection<int> ids)
        {
            if (ids == null || ids.Count == 0) return false;
            int[] assigned = AssignedAt(x, z);
            for (int u = 0; u < m_Uses.Length; u++)
            {
                int id = BuildingFor(u, assigned, x, z);
                if (id != 0 && ids.Contains(id)) return true;
            }

            return false;
        }

        int BestInReach(float x, float z, in ServiceUse use)
        {
            int best = 0, bestWorth = -1;
            long bestOrder = long.MaxValue;
            for (int i = 0; i < m_Points.Count; i++)
            {
                ServicePoint p = m_Points[i];
                ServiceType t = m_Types[i];
                if (!p.Open || t == null || t.CategoryId != use.Category || !CoveragePreview.ComesFromHomes(t.Demand) || !Gives(t, use.Effect)) continue;
                if (!m_Reach.TryReach(t, p, x, z, out int strength, out long order)) continue;
                int worth = Worth(t, use.Effect, strength, p);
                if (worth < bestWorth || worth == bestWorth && order >= bestOrder) continue;
                best = p.Id;
                bestWorth = worth;
                bestOrder = order;
            }

            return best;
        }

        int PointsAt(int id, float x, float z, string effect, out ServicePoint building)
        {
            if (!TryPoint(id, out building, out ServiceType t)) return 0;
            int points = t.PointsOf(effect);
            return points == 0 || !m_Reach.TryReach(t, building, x, z, out int strength, out _) ? 0 : Arriving(points, strength, building);
        }

        /// <summary>
        /// An effect at a place, 0 to 100: the sum over the categories of the
        /// points of the building that serves it for that effect, times how
        /// much of it reaches the place and the building's staffing.
        /// </summary>
        public int Score(float x, float z, string effect)
        {
            long sum = 0;
            int[] assigned = AssignedAt(x, z);
            for (int u = 0; u < m_Uses.Length; u++)
            {
                if (m_Uses[u].Effect == effect) sum += PointsAt(BuildingFor(u, assigned, x, z), x, z, effect, out _);
            }

            return (int)Math.Min(100, sum);
        }

        /// <summary>The building the place has most of an effect from, over every category, if any.</summary>
        public bool TryServing(float x, float z, string effect, out ServicePoint building)
        {
            building = default;
            int best = -1;
            int[] assigned = AssignedAt(x, z);
            for (int u = 0; u < m_Uses.Length; u++)
            {
                if (m_Uses[u].Effect != effect) continue;
                int id = BuildingFor(u, assigned, x, z);
                if (id == 0) continue;
                int points = PointsAt(id, x, z, effect, out ServicePoint p);
                if (points <= best) continue;
                best = points;
                building = p;
            }

            return best >= 0;
        }

        /// <summary>
        /// The open, staffed school serving the place for someone of
        /// <paramref name="level"/> (<see cref="Schooling.Serves"/>), and its type.
        /// </summary>
        public bool TrySchool(float x, float z, SchoolLevel level, out ServicePoint school, out ServiceType type)
        {
            string effect = Schooling.EffectOf(level);
            int[] assigned = AssignedAt(x, z);
            for (int u = 0; u < m_Uses.Length; u++)
            {
                if (m_Uses[u].Effect != effect) continue;
                if (TryPoint(BuildingFor(u, assigned, x, z), out school, out type) && school.StaffingBp > 0 && Schooling.Serves(type.Demand, level)) return true;
            }

            school = default;
            type = null;
            return false;
        }

        /// <summary>
        /// Why a home has no building of a category: none reaches it, or those that do have no place left for it.
        /// <see cref="ServiceGap.None"/> too when one has: a building put up since places were last given out, which
        /// takes the home in at the next month's start.
        /// </summary>
        public ServiceGap GapAt(in ServiceSite site, string categoryId)
        {
            if (ServedBy(site.X, site.Z, categoryId) != 0) return ServiceGap.None;
            ServiceDemand? clients = Goals.ServedShares.DemandOf(m_Registry, categoryId);
            if (clients == null || site.DemandFor(clients.Value) <= 0) return ServiceGap.None;
            bool reached = false;
            for (int i = 0; i < m_Points.Count; i++)
            {
                ServicePoint p = m_Points[i];
                ServiceType t = m_Types[i];
                if (!p.Open || p.StaffingBp <= 0 || t == null || t.CategoryId != categoryId || t.Capacity <= 0 || site.DemandFor(t.Demand) <= 0) continue;
                if (!m_Reach.TryReach(t, p, site.X, site.Z, out _, out _)) continue;
                reached = true;
                long room = EconomyMath.MulDiv(ServiceGrowth.Of(t, p.Wings).Capacity, Staffing(p), EconomyMath.BasisPoints);
                if (Load(p.Id) + (long)site.DemandFor(t.Demand) <= room) return ServiceGap.None;
            }

            return reached ? ServiceGap.Full : ServiceGap.OutOfReach;
        }

        /// <summary>Whether any open building has the effect: until one does, the stand-in answers for it.</summary>
        public bool AnyWith(string effect)
        {
            for (int i = 0; i < m_Points.Count; i++)
            {
                if (m_Points[i].Open && TypeAt(i) is ServiceType t && t.Has(effect)) return true;
            }

            return false;
        }

        // ---------- Saves (part of the services.buildings section) ----------

        /// <summary>The assignment and loads, in key and id order. The buildings are the ECS entities' and are not written.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Uses.Length);
            foreach (ServiceUse use in m_Uses)
            {
                w.Write(use.Category);
                w.Write(use.Effect);
            }

            var keys = new List<long>(m_Served.Keys);
            keys.Sort();
            w.Write(keys.Count);
            foreach (long key in keys)
            {
                w.Write(key);
                foreach (int id in m_Served[key]) w.Write(id);
            }

            var ids = new List<int>(m_Load.Keys);
            ids.Sort();
            w.Write(ids.Count);
            foreach (int id in ids)
            {
                w.Write(id);
                w.Write(m_Load[id]);
            }
        }

        /// <summary>
        /// Reads <see cref="Write"/>. Categories and effects the registry no
        /// longer has are dropped; new ones serve nobody until the next
        /// assignment. With <paramref name="byCategory"/> (saves from before
        /// #1864) the homes have one building a category: it gives them every
        /// effect it has, as it did then, until the next assignment.
        /// </summary>
        public static ServiceCoverageMap Read(BinaryReader r, ServiceRegistry registry, IReadOnlyList<ServicePoint> points, IServiceReach reach = null, bool byCategory = false)
        {
            registry ??= ServiceRegistry.Current;
            ServiceUse[] uses = ServiceUse.Of(registry);
            int savedCount = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 1, 65536, "the service categories");
            var saved = new ServiceUse[savedCount];
            for (int i = 0; i < savedCount; i++)
            {
                string category = r.ReadString();
                saved[i] = new ServiceUse(category, byCategory ? string.Empty : r.ReadString());
            }

            // The columns of now each saved one fills.
            var columns = new List<int>[savedCount];
            for (int i = 0; i < savedCount; i++)
            {
                columns[i] = new List<int>();
                for (int u = 0; u < uses.Length; u++)
                {
                    if (byCategory ? uses[u].Category == saved[i].Category : uses[u].Is(saved[i].Category, saved[i].Effect)) columns[i].Add(u);
                }
            }

            var types = new Dictionary<int, ServiceType>();
            foreach (ServicePoint p in points ?? Array.Empty<ServicePoint>()) types[p.Id] = registry.Find(p.TypeKey);
            var served = new Dictionary<long, int[]>();
            int sites = r.ReadInt32();
            for (int s = 0; s < sites; s++)
            {
                long key = r.ReadInt64();
                var row = new int[uses.Length];
                for (int i = 0; i < savedCount; i++)
                {
                    int id = r.ReadInt32();
                    if (id == 0) continue;
                    foreach (int u in columns[i])
                    {
                        // A building whose package is missing keeps the home; it serves again when the package is back.
                        if (!byCategory || !types.TryGetValue(id, out ServiceType t) || t == null || Gives(t, uses[u].Effect)) row[u] = id;
                    }
                }

                served[key] = row;
            }

            var load = new Dictionary<int, int>();
            int loads = r.ReadInt32();
            for (int i = 0; i < loads; i++) load[r.ReadInt32()] = r.ReadInt32();
            return new ServiceCoverageMap(registry, reach, uses, served, load, points);
        }
    }

    /// <summary>Staff and upkeep of service buildings, for the budget.</summary>
    public static class ServiceUpkeep
    {
        /// <summary>
        /// What the town pays a month for one building, cents: what the budget books for it
        /// (<see cref="MonthlyByCategory"/>, the city's share, at the game's upkeep scale), for
        /// the cards that show it (issue #1868). A category's line adds its buildings up before
        /// rounding, so it may differ from their sum by a cent or two.
        /// </summary>
        public static long CityMonthlyCents(ServiceRegistry registry, ServicePoint building, ServiceLevels levels = null, Func<int, long> staffWages = null)
        {
            long cents = 0;
            foreach ((ServiceCategory _, long c) in MonthlyByCategory(registry, new[] { building }, levels, cityShareOnly: true, staffWages: staffWages)) cents += c;
            return Core.Setup.Difficulty.Upkeep(cents);
        }

        /// <summary>
        /// <see cref="CityMonthlyCents"/> of a building not yet placed, once it has all the staff
        /// its service level pays for, hired at today's wages (<paramref name="departmentBp"/>:
        /// the services department's level). Without an economy, the declared upkeep.
        /// </summary>
        public static long PlannedMonthlyCents(ServiceRegistry registry, ServiceType type, ServiceLevels levels, int departmentBp, EconomyWorld economy)
        {
            if (type == null) return 0;
            Func<int, long> wages = null;
            if (economy != null)
            {
                int levelBp = levels?.StaffingBp(type.CategoryId, departmentBp) ?? departmentBp;
                long month = ServiceStaffing.WagesCents(type, levelBp, economy);
                wages = _ => month;
            }

            return CityMonthlyCents(registry, new ServicePoint { TypeKey = type.Key, Open = true }, levels, wages);
        }

        /// <summary>Workers at a building running at <paramref name="staffingBp"/> of its staff.</summary>
        public static int Staffed(ServiceType type, int staffingBp) =>
            type == null ? 0 : (int)EconomyMath.MulDiv(type.Staff, Math.Max(0, Math.Min(EconomyMath.BasisPoints, staffingBp)), EconomyMath.BasisPoints);

        /// <summary>
        /// Each category's monthly upkeep, in cents, in registry order, zeros
        /// included (so the budget's cost goes when the last building does):
        /// the full upkeep of every open building, times its category's
        /// service level when <paramref name="levels"/> is given. Closed ones cost nothing.
        /// With <paramref name="cityShareOnly"/>, only what the city pays
        /// (<see cref="ServiceOwnership.CityCost"/>): nothing for a state-run
        /// or private service, the municipal share of a shared one.
        /// With <paramref name="staffWages"/> (issue #299: staff hired from the
        /// labour market), a building costs its running costs apart from wages
        /// (<see cref="ServiceStaffing.RunningCostCents"/>, at the service level)
        /// plus the wages of the people it employs, a month, by building id.
        /// </summary>
        public static List<(ServiceCategory category, long cents)> MonthlyByCategory(ServiceRegistry registry, IEnumerable<ServicePoint> points, ServiceLevels levels = null, bool cityShareOnly = false,
            Func<int, long> staffWages = null)
        {
            registry ??= ServiceRegistry.Current;
            var sums = new long[registry.Categories.Count];
            var wages = new long[registry.Categories.Count];
            foreach (ServicePoint p in points)
            {
                ServiceType t = ServiceGrowth.Of(registry.Find(p.TypeKey), p.Wings);
                if (t == null || !p.Open) continue;
                int c = registry.CategoryIndex(t.CategoryId);
                if (c < 0) continue;
                if (staffWages == null)
                {
                    sums[c] += t.UpkeepCentsPerMonth;
                }
                else
                {
                    sums[c] += ServiceStaffing.RunningCostCents(t);
                    wages[c] += Math.Max(0, staffWages(p.Id));
                }
            }

            var list = new List<(ServiceCategory, long)>(sums.Length);
            for (int c = 0; c < sums.Length; c++)
            {
                ServiceCategory category = registry.Categories[c];
                long cents = (levels == null ? sums[c] : levels.Upkeep(category.Id, sums[c])) + wages[c];
                list.Add((category, cityShareOnly ? ServiceOwnership.CityCost(category.Id, cents) : cents));
            }

            return list;
        }
    }
}
