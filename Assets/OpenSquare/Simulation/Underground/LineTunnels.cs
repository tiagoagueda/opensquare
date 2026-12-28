using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// A tunnel piece of a line that is not a road (#1679): a funicular, a monorail, a canal. On the line's
    /// entity, saved with it (<see cref="LineTunnels.Write"/>); once built only its entrances, and how the line comes to them, change (#1763). Its running
    /// surface is in <see cref="LineTunnelPoint"/>, the utility lines it carries in <see cref="LineTunnelService"/>.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LineTunnel : IBufferElementData
    {
        /// <summary>Metres along the line, on the ground plane.</summary>
        public float From, To;

        public TunnelUse Use;
        public DigMethod Method;
        public TunnelPortalKind PortalStart, PortalEnd;

        /// <summary>How the line comes to each entrance (#1763); Auto where there is none, and on a tunnel from before there was a choice: in a cutting. Saved in <see cref="LineTunnelSaveSection"/>.</summary>
        public MouthApproach ApproachStart, ApproachEnd;

        public bool Wide;

        /// <summary>Its bores as dug, kept so that later rules never move the walls.</summary>
        public TunnelSection Section;

        public long CostCents, EquipmentCents, PortalsCents;
        public float LoadKw, UnderWaterShare;

        /// <summary>How many of the entity's <see cref="LineTunnelPoint"/>s are this piece's, after those of the pieces before it.</summary>
        public int Points;
    }

    /// <summary>A point of a tunnel piece's running surface, world metres.</summary>
    [InternalBufferCapacity(0)]
    public struct LineTunnelPoint : IBufferElementData
    {
        public float3 At;
    }

    /// <summary>The works and the age of a line's tunnels. A line with tunnels does not run while they are dug.</summary>
    public struct LineTunnelState : IComponentData
    {
        /// <summary>When the works began and how many days they take; 0 days once they are done.</summary>
        public long WorksStartMs;
        public int WorksDays;

        /// <summary>The day the equipment was new or last renewed (<see cref="GameCalendar.DayNumber"/>); 0 counts as new.</summary>
        public long EquipmentDay;

        public readonly bool UnderConstruction => WorksDays > 0;
        public readonly long OpensMs => WorksStartMs + WorksDays * GameCalendar.MsPerDay;
    }

    /// <summary>
    /// Tunnels of the lines the road network does not carry (#1679): checked, priced, kept on the line's entity,
    /// given to the underground index, the tunnel view and the budget. Main thread only.
    /// </summary>
    public static partial class LineTunnels
    {
        /// <summary>Changes whenever a line with tunnels is built, taken up or loaded.</summary>
        public static uint Version { get; private set; }

        static LineTunnels()
        {
            UndergroundIndex.Register("57 line tunnels", AddVolumes, UndergroundKind.Tunnel);
            TunnelBoreRegistry.Register(s_Bores);
        }

        /// <summary>Makes sure the index and the tunnel view know of these tunnels.</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            UndergroundIndex.Register("57 line tunnels", AddVolumes, UndergroundKind.Tunnel);
            TunnelBoreRegistry.Register(s_Bores);
        }

        public static void Touch() => Version++;

        // ---------------------------------------------------------------- planning

        /// <summary>
        /// Plans a line's tunnels on the map (<see cref="LineTunnelPlanner"/>) and checks them against what lies below
        /// ground: pipes and cables in the way are moved at a price, anything else is a problem.
        /// </summary>
        public static LineTunnelPlan Plan(EntityManager em, IReadOnlyList<Vector3> route, TunnelUse use, float speedKmh, float from,
            TunnelDesigner.SectionFor sections, IReadOnlyList<LineTunnelPlanner.Wide> wides, LineTunnelWish wish = default, Entity except = default,
            IReadOnlyList<(float from, float to)> open = null)
        {
            LineTunnelPlan plan = LineTunnelPlanner.Plan(route, use, speedKmh, from, sections, wides, null, GroundModel.Current, Surface, UndergroundTunnels.WaterAt, wish: wish, open: open);
            if (plan.Pieces.Count == 0 || plan.Problem != null) return plan;
            var volumes = new List<UndergroundVolume>();
            var owner = new UndergroundOwner(UndergroundKind.Tunnel, -1);
            foreach (LineTunnelPiece p in plan.Pieces)
            {
                for (int k = 1; k < p.Route.Count; k++) UndergroundTunnels.Volumes(owner, At(p.Route[k - 1]), At(p.Route[k]), p.Section, volumes);
            }

            List<UndergroundVolume> there = UndergroundIndex.Collect(em);
            if (except != Entity.Null)
            {
                long own = UndergroundIndex.OwnerId(em, except);
                there.RemoveAll(v => v.Kind == UndergroundKind.Tunnel && v.Owner.Id == own);
            }

            ClashResolution clash = ClashCheck.Resolve(volumes, there, Surface, RoadEngineering.TunnelMinCover);
            if (clash.Clear) return plan;
            if (clash.CanRelocate)
            {
                plan.CostCents += clash.RelocateCents;
                plan.Pieces[0].CostCents += clash.RelocateCents;
                return plan;
            }

            foreach (Clash c in ClashCheck.Find(volumes, there))
            {
                if (c.Owner.Kind == UndergroundKind.UtilityLine) continue;
                plan.Problem = UndergroundIndex.BlockedText(c.Owner);
                break;
            }

            return plan;
        }

        static float Surface(float x, float z) => MapSession.GroundHeight(x, z);
        static float3 At(Vector3 v) => new float3(v.X, v.Y, v.Z);

        // ---------------------------------------------------------------- the line's entity

        /// <summary>Puts a plan's tunnels on a line just built, their works started (none in the scenario editor).</summary>
        public static void Build(EntityManager em, Entity line, LineTunnelPlan plan, bool editor)
        {
            if (plan == null || plan.Pieces.Count == 0) return;
            DynamicBuffer<LineTunnel> tunnels = em.AddBuffer<LineTunnel>(line);
            foreach (LineTunnelPiece p in plan.Pieces)
            {
                tunnels.Add(new LineTunnel
                {
                    From = p.From, To = p.To, Use = p.Use, Method = p.Method, PortalStart = p.PortalStart, PortalEnd = p.PortalEnd, Wide = p.Wide,
                    ApproachStart = p.ApproachStart, ApproachEnd = p.ApproachEnd,
                    Section = p.Section, CostCents = editor ? 0 : p.CostCents, EquipmentCents = p.EquipmentCents, PortalsCents = p.PortalsCents,
                    LoadKw = p.LoadKw, UnderWaterShare = p.UnderWaterShare, Points = p.Route.Count,
                });
            }

            DynamicBuffer<LineTunnelPoint> points = em.AddBuffer<LineTunnelPoint>(line);
            foreach (LineTunnelPiece p in plan.Pieces)
            {
                foreach (Vector3 v in p.Route) points.Add(new LineTunnelPoint { At = At(v) });
            }

            TunnelConstructionSystem.Schedule(em, editor ? TerraformContext.ScenarioEditor : TerraformContext.Game, plan.Days, out long start, out int days);
            em.AddComponentData(line, new LineTunnelState { WorksStartMs = start, WorksDays = days, EquipmentDay = Today(em) });
            if (plan.Wish.Lines != BoreLineSet.None) GiveLines(em, line, plan.Wish.Lines);
            Touch();
        }

        static long Today(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.IsEmpty ? 0 : GameCalendar.DayNumber(q.GetSingleton<SimClock>().CalendarMs);
        }

        /// <summary>The calendar's time now; 0 without a clock.</summary>
        public static long NowMs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.IsEmpty ? 0 : q.GetSingleton<SimClock>().CalendarMs;
        }

        /// <summary>Whether the line's tunnels are still being dug, so nothing runs on it.</summary>
        public static bool UnderConstruction(EntityManager em, Entity line) =>
            em.HasComponent<LineTunnelState>(line) && em.GetComponentData<LineTunnelState>(line).UnderConstruction;

        public static bool Has(EntityManager em, Entity line) => em.HasBuffer<LineTunnel>(line) && em.GetBuffer<LineTunnel>(line, true).Length > 0;

        /// <summary>Whether a line is in one of its tunnels at <paramref name="along"/> metres on the ground plane.</summary>
        public static bool Holds(EntityManager em, Entity line, float along)
        {
            if (!em.HasBuffer<LineTunnel>(line)) return false;
            foreach (LineTunnel t in em.GetBuffer<LineTunnel>(line, true))
            {
                if (along >= t.From && along <= t.To) return true;
            }

            return false;
        }

        /// <summary>Metres of line in tunnel, and of that the digging, equipment and entrances' price.</summary>
        public static (float metres, long cents) Total(EntityManager em, Entity line)
        {
            float metres = 0f;
            long cents = 0;
            if (em.HasBuffer<LineTunnel>(line))
            {
                foreach (LineTunnel t in em.GetBuffer<LineTunnel>(line, true))
                {
                    metres += t.To - t.From;
                    cents += t.CostCents;
                }
            }

            return (metres, cents);
        }

        /// <summary>
        /// What the line's tunnels cost a year, cents: inspection and upkeep by use, traffic and age
        /// (<see cref="TunnelUpkeep"/>), and the electricity of lamps, pumps and fans. The line books it with its own upkeep.
        /// </summary>
        public static long YearCents(EntityManager em, Entity line, double perDay)
        {
            if (!em.HasBuffer<LineTunnel>(line)) return 0;
            LineTunnelState state = em.HasComponent<LineTunnelState>(line) ? em.GetComponentData<LineTunnelState>(line) : default;
            double age = state.EquipmentDay > 0 ? math.max(0L, Today(em) - state.EquipmentDay) / 365.25 : 0.0;
            long cents = 0;
            foreach (LineTunnel t in em.GetBuffer<LineTunnel>(line, true))
            {
                var brief = new TunnelUpkeepBrief
                {
                    Use = t.Use, BoreLength = LineTunnelPiece.BoreMetres(t.Section, t.To - t.From), UnderWaterShare = t.UnderWaterShare, PerDay = perDay,
                    EquipmentCents = t.EquipmentCents, PortalsCents = t.PortalsCents, EquipmentAge = age,
                };
                cents += TunnelUpkeep.PerYearCents(brief, TunnelRules.Current.For(t.Use));
                cents += (long)math.round(t.LoadKw * 24.0 * 365.0 * EnergyPrices.ElectricityCentsPerKwh);
            }

            return cents;
        }

        /// <summary>What renewing the equipment costs now, cents, and whether it is due by the rules.</summary>
        public static bool RenewalDue(EntityManager em, Entity line, long today, out long cents)
        {
            cents = 0;
            LineTunnelState state = em.GetComponentData<LineTunnelState>(line);
            if (state.UnderConstruction || state.EquipmentDay <= 0 || !em.HasBuffer<LineTunnel>(line)) return false;
            bool due = false;
            foreach (LineTunnel t in em.GetBuffer<LineTunnel>(line, true))
            {
                TunnelUseRules rules = TunnelRules.Current.For(t.Use);
                due |= rules.RenewalYears > 0 && today - state.EquipmentDay >= (long)(rules.RenewalYears * 365.25);
                cents += (long)math.round(t.EquipmentCents * (rules.RenewalShareBp / 10_000.0));
            }

            return due;
        }

        // ---------------------------------------------------------------- the underground

        /// <summary>Every line with tunnels, in persistent-id order.</summary>
        public static List<Entity> Lines(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LineTunnel>());
            if (query.IsEmpty) return new List<Entity>();
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            return UndergroundIndex.InOrder(em, entities);
        }

        /// <summary>The clearance envelopes of every line's tunnels.</summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            foreach (Entity e in Lines(em))
            {
                var owner = new UndergroundOwner(UndergroundKind.Tunnel, UndergroundIndex.OwnerId(em, e));
                DynamicBuffer<LineTunnel> tunnels = em.GetBuffer<LineTunnel>(e, true);
                DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(e, true);
                int first = 0;
                foreach (LineTunnel t in tunnels)
                {
                    for (int k = first + 1; k < first + t.Points && k < points.Length; k++) UndergroundTunnels.Volumes(owner, points[k - 1].At, points[k].At, t.Section, into);
                    first += t.Points;
                }
            }
        }

        // ---------------------------------------------------------------- the view (look lane's registry)

        static readonly BoreSource s_Bores = new BoreSource();

        /// <summary>The bores as <see cref="TunnelBoreRegistry"/> wants them: the same object for as long as the line stands.</summary>
        sealed class BoreSource : ITunnelBores
        {
            readonly Dictionary<long, List<TunnelBore>> m_Made = new Dictionary<long, List<TunnelBore>>();
            readonly List<long> m_Gone = new List<long>();
            World m_World;

            public uint BoresVersion => Version;

            public void Forget() => m_Made.Clear();

            public void Forget(long id) => m_Made.Remove(id);

            public void AddBores(List<TunnelBore> into)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                if (world != m_World) m_Made.Clear();
                m_World = world;
                if (world == null || !world.IsCreated) return;
                EntityManager em = world.EntityManager;
                var standing = new HashSet<long>();
                foreach (Entity e in Lines(em))
                {
                    long id = UndergroundIndex.OwnerId(em, e);
                    standing.Add(id);
                    if (!m_Made.TryGetValue(id, out List<TunnelBore> bores)) m_Made.Add(id, bores = BoresOf(em, e, id));
                    into.AddRange(bores);
                }

                m_Gone.Clear();
                foreach (long id in m_Made.Keys)
                {
                    if (!standing.Contains(id)) m_Gone.Add(id);
                }

                foreach (long id in m_Gone) m_Made.Remove(id);
            }
        }

        static List<TunnelBore> BoresOf(EntityManager em, Entity e, long id)
        {
            var bores = new List<TunnelBore>();
            DynamicBuffer<LineTunnel> tunnels = em.GetBuffer<LineTunnel>(e, true);
            DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(e, true);
            int first = 0;
            // A monorail's stations below ground are rooms its bore runs through (StationRooms), not a wider bore.
            MonorailType monorail = em.HasComponent<MonorailLine>(e) ? MonorailCatalog.Type(em.GetComponentData<MonorailLine>(e).TypeId) : null;
            var halls = new List<StationHall>();
            LineSurface surface = SurfaceOf(em, e);
            List<Tunnel> whole = TunnelsOf(em, e);
            int piece = -1;
            foreach (LineTunnel t in tunnels)
            {
                piece++;
                var route = new List<Vector3>(t.Points);
                for (int k = first; k < first + t.Points && k < points.Length; k++) route.Add(new Vector3(points[k].At.x, points[k].At.y, points[k].At.z));
                first += t.Points;
                if (route.Count < 2) continue;
                TunnelSection section = t.Section;
                if (t.Wide && monorail != null)
                {
                    halls.Add(LineTunnelBores.MonorailHall(section, route, monorail.Suspended, MonorailPlatforms.EdgeOffset(monorail)));
                    // The bores of the tunnel either side go on through it; a tunnel that is all station has the plain one.
                    TunnelSection beside = MainSection(tunnels, piece);
                    section = beside.Bores > 0 ? beside : MonorailTunnels.Bore(monorail)(TunnelProfiles.ShapeOf(t.Method), DigClass.Soil);
                }

                int number = whole.FindIndex(w => piece >= w.First && piece < w.First + w.Count);
                BoreLineSet lines = number >= 0 ? LinesOf(em, whole[number]) : BoreLineSet.None;
                TunnelMouth start = Mouth(em, e, piece, false, t, surface, tunnels), end = Mouth(em, e, piece, true, t, surface, tunnels);
                // Tubes side by side share a number: this line's, and which of its tunnels.
                long shared = section.Bores > 1 || section.HasService ? 1L << 61 | (id + 1) << 8 | (uint)(number & 255) : 0;
                LineTunnelBores.Add(t.Use, section, t.Method, route, start, end, lines, monorail?.BeamGaugeM ?? 0f, shared, bores);
            }

            if (halls.Count > 0) bores.AddRange(StationRooms.Cut(bores, halls));
            return bores;
        }

        // ---------------------------------------------------------------- saving, inside the line's own section

        public static void Write(SaveWriter w, Entity e)
        {
            EntityManager em = w.EntityManager;
            int n = em.HasBuffer<LineTunnel>(e) ? em.GetBuffer<LineTunnel>(e, true).Length : 0;
            w.Out.Write(n);
            if (n == 0) return;
            LineTunnelState state = em.HasComponent<LineTunnelState>(e) ? em.GetComponentData<LineTunnelState>(e) : default;
            w.Out.Write(state.WorksStartMs);
            w.Out.Write(state.WorksDays);
            w.Out.Write(state.EquipmentDay);
            foreach (LineTunnel t in em.GetBuffer<LineTunnel>(e, true))
            {
                w.Out.Write(t.From);
                w.Out.Write(t.To);
                w.Out.Write((byte)t.Use);
                w.Out.Write((byte)t.Method);
                w.Out.Write((byte)t.PortalStart);
                w.Out.Write((byte)t.PortalEnd);
                w.Out.Write(t.Wide);
                w.Out.Write((byte)t.Section.Shape);
                w.Out.Write((byte)t.Section.Bores);
                w.Out.Write((byte)t.Section.PerBore);
                w.Out.Write(t.Section.InnerWidth);
                w.Out.Write(t.Section.InnerHeight);
                w.Out.Write(t.Section.Lining);
                w.Out.Write(t.Section.OuterWidth);
                w.Out.Write(t.Section.OuterHeight);
                w.Out.Write(t.Section.CentreAbove);
                w.Out.Write(t.Section.BoreSpacing);
                w.Out.Write(t.Section.FreeArea);
                w.Out.Write(t.CostCents);
                w.Out.Write(t.EquipmentCents);
                w.Out.Write(t.PortalsCents);
                w.Out.Write(t.LoadKw);
                w.Out.Write(t.UnderWaterShare);
                w.Out.Write(t.Points);
            }

            DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(e, true);
            w.Out.Write(points.Length);
            foreach (LineTunnelPoint p in points) w.Write(p.At);
        }

        public static void Read(SaveReader r, Entity e)
        {
            int n = r.In.ReadInt32();
            if (n == 0) return;
            EntityManager em = r.EntityManager;
            em.AddComponentData(e, new LineTunnelState { WorksStartMs = r.In.ReadInt64(), WorksDays = r.In.ReadInt32(), EquipmentDay = r.In.ReadInt64() });
            DynamicBuffer<LineTunnel> tunnels = em.AddBuffer<LineTunnel>(e);
            for (int i = 0; i < n; i++)
            {
                var t = new LineTunnel
                {
                    From = r.In.ReadSingle(), To = r.In.ReadSingle(), Use = (TunnelUse)r.In.ReadByte(), Method = (DigMethod)r.In.ReadByte(),
                    PortalStart = (TunnelPortalKind)r.In.ReadByte(), PortalEnd = (TunnelPortalKind)r.In.ReadByte(), Wide = r.In.ReadBoolean(),
                };
                t.Section = new TunnelSection
                {
                    Shape = (TunnelShape)r.In.ReadByte(), Bores = r.In.ReadByte(), PerBore = r.In.ReadByte(), InnerWidth = r.In.ReadSingle(), InnerHeight = r.In.ReadSingle(),
                    Lining = r.In.ReadSingle(), OuterWidth = r.In.ReadSingle(), OuterHeight = r.In.ReadSingle(), CentreAbove = r.In.ReadSingle(),
                    BoreSpacing = r.In.ReadSingle(), FreeArea = r.In.ReadSingle(),
                };
                t.CostCents = r.In.ReadInt64();
                t.EquipmentCents = r.In.ReadInt64();
                t.PortalsCents = r.In.ReadInt64();
                t.LoadKw = r.In.ReadSingle();
                t.UnderWaterShare = r.In.ReadSingle();
                t.Points = r.In.ReadInt32();
                tunnels.Add(t);
            }

            DynamicBuffer<LineTunnelPoint> points = em.AddBuffer<LineTunnelPoint>(e);
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++) points.Add(new LineTunnelPoint { At = r.ReadFloat3() });
        }

        /// <summary>After a section with lines was read: the bores of the game before are forgotten.</summary>
        public static void Loaded()
        {
            s_Bores.Forget();
            Touch();
        }
    }

    /// <summary>
    /// Opens lines whose tunnels are finished and renews old equipment (#1679). What runs on the line asks
    /// <see cref="LineTunnels.UnderConstruction"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    public partial class LineTunnelSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate<LineTunnelState>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay && clock.Tick % SimConstants.TicksPerSecond != 0) return;
            CompleteDependency();
            bool instant = GameSetup.Current.Has(Cheats.InstantConstruction);   // turned on mid-game: everything under way is done
            Open(EntityManager, clock, instant);
            LineTunnels.Work(EntityManager, clock, instant);
            if (clock.StartedNewDay) Renew(EntityManager, GameCalendar.DayNumber(clock.CalendarMs), EconomySession.Current?.Budget);
        }

        /// <summary>Opens the lines whose tunnels are dug, or every one with <paramref name="all"/>. Returns how many.</summary>
        public static int Open(EntityManager em, in SimClock clock, bool all = false)
        {
            int opened = 0;
            foreach (Entity e in LineTunnels.Lines(em))
            {
                LineTunnelState s = em.GetComponentData<LineTunnelState>(e);
                if (!s.UnderConstruction || (!all && clock.CalendarMs < s.OpensMs)) continue;
                s.WorksDays = 0;
                s.EquipmentDay = GameCalendar.DayNumber(clock.CalendarMs);
                em.SetComponentData(e, s);
                if (em.HasBuffer<LineTunnelService>(e)) Utilities.UtilityEditor.Bump(em);   // its lines carry from now on
                Transport.FunicularLines.TunnelOpened(em, e, clock.Tick);
                Transport.MonorailEditor.TunnelOpened(em, e);
                Shipping.CanalTunnelLines.TunnelOpened(em, e);
                DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(e, true);
                float3? at = points.Length > 0 ? points[points.Length / 2].At : (float3?)null;
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.Transport, Importance.Info,
                    // TRANSLATORS: Title of a message: the tunnel of a funicular, monorail or canal is finished.
                    Translations.T("Tunnel finished"),
                    // TRANSLATORS: Message: the tunnel of a funicular, monorail or canal is finished and the line starts running.
                    Translations.T("The line through it is open."), at);
                opened++;
            }

            return opened;
        }

        public static void Renew(EntityManager em, long today, MunicipalBudget budget)
        {
            foreach (Entity e in LineTunnels.Lines(em))
            {
                if (!LineTunnels.RenewalDue(em, e, today, out long cents)) continue;
                LineTunnelState s = em.GetComponentData<LineTunnelState>(e);
                s.EquipmentDay = today;
                em.SetComponentData(e, s);
                if (cents > 0) budget?.Pay(TunnelOperationsSystem.RepairsLine, cents);
            }
        }
    }
}
