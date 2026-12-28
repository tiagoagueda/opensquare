using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The utility lines one tunnel of a funicular or a monorail carries from end to end (#1763), by the rules of every
    /// tunnel (<see cref="BoreLines"/>). On the line's entity, one for each tunnel that has, or is being given, any.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LineTunnelService : IBufferElementData
    {
        /// <summary>The tunnel: the index of its first piece in the entity's <see cref="LineTunnel"/>s.</summary>
        public int First;

        public BoreLineSet Lines;

        /// <summary>Paid for and being laid; of those, the ones in the service bore, whose works close nothing.</summary>
        public BoreLineSet Pending, PendingApart;

        /// <summary>When the works in the service bore end; 0 for none.</summary>
        public long ApartDoneMs;
    }

    /// <summary>
    /// Another entrance, or another way to it, being built at one end of a tunnel piece (#1763); what runs on the line runs on.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LineTunnelEntranceWorks : IBufferElementData
    {
        public int Piece;
        public bool AtEnd;
        public TunnelPortalKind Kind;
        public long UntilMs;

        /// <summary>The way to it that is built, with what was paid for that, cents; Auto where only the entrance is rebuilt.</summary>
        public MouthApproach Approach;
        public long PaidCents;
    }

    /// <summary>
    /// Works on the lines of a funicular's or a monorail's tunnels that stop its cars or trains (#1763): all day until
    /// <see cref="DayUntilMs"/>, then only in the hours of the night until <see cref="UntilMs"/>.
    /// </summary>
    public struct LineTunnelClosure : IComponentData
    {
        public long DayUntilMs, UntilMs;

        /// <summary>The minutes of the day night works close it from and open it again at.</summary>
        public short NightFrom, NightTo;

        /// <summary>Whether it is closed now; kept by <see cref="LineTunnels.Work"/>.</summary>
        public bool Shut;

        public readonly long EndsMs => math.max(DayUntilMs, UntilMs);

        public readonly bool ClosedAt(long nowMs)
        {
            if (nowMs < DayUntilMs) return true;
            if (nowMs >= UntilMs) return false;
            int minute = (int)((nowMs - GameCalendar.FloorDiv(nowMs, GameCalendar.MsPerDay) * GameCalendar.MsPerDay) / 60_000L);
            return NightFrom <= NightTo ? minute >= NightFrom && minute < NightTo : minute >= NightFrom || minute < NightTo;
        }
    }

    public static partial class LineTunnels
    {
        /// <summary>One tunnel of a line: its pieces from one end to the other.</summary>
        public sealed class Tunnel
        {
            public Entity Line;

            /// <summary>Its pieces among the line's <see cref="LineTunnel"/>s.</summary>
            public int First, Count;

            public TunnelUse Use;
            public DigMethod Method;

            /// <summary>Its bores away from its passing loop and stations.</summary>
            public TunnelSection Section;

            public float Length;

            /// <summary>Its ends, on the running surface, and the entrance at each; <see cref="TunnelPortalKind.Auto"/> where it ends below ground.</summary>
            public float3 A, B;
            public TunnelPortalKind PortalA, PortalB;

            public BoreLineSite Site => LineTunnelLines.Site(Use, Section);
        }

        /// <summary>The tunnels of a line, in order along it.</summary>
        public static List<Tunnel> TunnelsOf(EntityManager em, Entity line)
        {
            var all = new List<Tunnel>();
            if (!em.HasBuffer<LineTunnel>(line)) return all;
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(line, true);
            DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(line, true);
            int first = 0;
            Tunnel t = null;
            for (int i = 0; i < pieces.Length; i++)
            {
                LineTunnel p = pieces[i];
                if (t == null || p.From - pieces[i - 1].To > 0.05f)
                {
                    all.Add(t = new Tunnel { Line = line, First = i, Use = p.Use, Method = p.Method, Section = MainSection(pieces, i), PortalA = p.PortalStart });
                    if (first < points.Length) t.A = points[first].At;
                }

                first += p.Points;
                t.Count++;
                t.Length += p.To - p.From;
                t.PortalB = p.PortalEnd;
                if (first > 0 && first <= points.Length) t.B = points[first - 1].At;
            }

            return all;
        }

        /// <summary>The bores of the tunnel a piece belongs to, away from its passing loop and stations; the piece's own where it is all one of those.</summary>
        static TunnelSection MainSection(DynamicBuffer<LineTunnel> pieces, int piece)
        {
            int a = piece, b = piece;
            while (a > 0 && pieces[a].From - pieces[a - 1].To <= 0.05f) a--;
            while (b + 1 < pieces.Length && pieces[b + 1].From - pieces[b].To <= 0.05f) b++;
            for (int i = a; i <= b; i++)
            {
                if (!pieces[i].Wide) return pieces[i].Section;
            }

            return pieces[piece].Use == TunnelUse.Monorail ? default : pieces[piece].Section;
        }

        /// <summary>The tunnel nearest a point on the map within so many metres, the older line's on a tie, or null.</summary>
        public static Tunnel Find(EntityManager em, float3 at, float radius)
        {
            Tunnel best = null;
            float nearest = radius;
            foreach (Entity e in Lines(em))
            {
                foreach (Tunnel t in TunnelsOf(em, e))
                {
                    float d = DistanceTo(em, t, at);
                    if (d > nearest || (best != null && d == nearest)) continue;
                    nearest = d;
                    best = t;
                }
            }

            return best;
        }

        /// <summary>Metres on the map from a point to a tunnel.</summary>
        public static float DistanceTo(EntityManager em, Tunnel t, float3 at)
        {
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(t.Line, true);
            DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(t.Line, true);
            int first = 0;
            float best = float.MaxValue;
            for (int i = 0; i < t.First + t.Count && i < pieces.Length; i++)
            {
                int n = pieces[i].Points;
                for (int k = first + 1; i >= t.First && k < first + n && k < points.Length; k++)
                {
                    best = math.min(best, FunicularLines.DistanceToSegment(at.xz, points[k - 1].At.xz, points[k].At.xz));
                }

                first += n;
            }

            return best;
        }

        // ---------------------------------------------------------------- the line outside its tunnels

        /// <summary>The running surface of a whole line, and half the width of its cuttings.</summary>
        struct LineSurface
        {
            public List<Vector3> Route;
            public float Half;
        }

        static LineSurface SurfaceOf(EntityManager em, Entity e)
        {
            var s = new LineSurface();
            if (em.HasComponent<Funicular>(e)) s.Route = FunicularLines.Surface(em, e, out s.Half);
            else if (em.HasComponent<MonorailLine>(e)) s.Route = MonorailEditor.Surface(em, e, out s.Half);
            else if (em.HasComponent<CanalTunnel>(e)) s.Route = CanalTunnelLines.Surface(em, e, out s.Half);
            return s;
        }

        /// <summary>The running surface of every line that is no road, with tunnels or without, and half the width it takes; not <paramref name="except"/>'s (#1763).</summary>
        internal static List<(Entity line, List<Vector3> route, float half)> Surfaces(EntityManager em, Entity except)
        {
            var all = new List<(Entity line, List<Vector3> route, float half)>();
            Add(ComponentType.ReadOnly<Funicular>());
            Add(ComponentType.ReadOnly<MonorailLine>());
            Add(ComponentType.ReadOnly<CanalTunnel>());
            return all;

            void Add(ComponentType type)
            {
                using EntityQuery query = em.CreateEntityQuery(type);
                using NativeArray<Entity> lines = query.ToEntityArray(Allocator.Temp);
                foreach (Entity e in lines)
                {
                    if (e == except) continue;
                    LineSurface s = SurfaceOf(em, e);
                    if (s.Route != null && s.Route.Count > 1) all.Add((e, s.Route, s.Half));
                }
            }
        }

        /// <summary>How far out from an entrance its approach is followed, metres, as a road's.</summary>
        const float ApproachReach = 250f;

        /// <summary>One end of a piece as it is drawn: closed where the tunnel goes on, else its entrance, the way up to it and what is being built there.</summary>
        static TunnelMouth Mouth(EntityManager em, Entity e, int piece, bool atEnd, in LineTunnel t, in LineSurface surface, DynamicBuffer<LineTunnel> pieces)
        {
            TunnelPortalKind kind = atEnd ? t.PortalEnd : t.PortalStart;
            if (kind == TunnelPortalKind.Auto) return default;
            TunnelMouth mouth = TunnelMouth.Opens(kind);
            mouth.Straight = (atEnd ? t.ApproachEnd : t.ApproachStart) == MouthApproach.Straight;
            if (em.HasBuffer<LineTunnelEntranceWorks>(e))
            {
                foreach (LineTunnelEntranceWorks w in em.GetBuffer<LineTunnelEntranceWorks>(e, true))
                {
                    if (w.Piece == piece && w.AtEnd == atEnd) mouth.Building = w.Kind;
                }
            }

            if ((kind != TunnelPortalKind.OpenBox && kind != TunnelPortalKind.StreetRamp) || surface.Route == null || surface.Route.Count < 2) return mouth;
            float[] along = LineTunnelPlanner.Along(surface.Route);
            // Out to the next tunnel, the line's end or where it comes out of the ground.
            float at = atEnd ? t.To : t.From, last = along[along.Length - 1];
            float to = atEnd ? math.min(last, at + ApproachReach) : math.max(0f, at - ApproachReach);
            if (atEnd && piece + 1 < pieces.Length) to = math.min(to, pieces[piece + 1].From);
            if (!atEnd && piece > 0) to = math.max(to, pieces[piece - 1].To);
            if (math.abs(to - at) < 1f) return mouth;
            List<Vector3> way = LineTunnelPlanner.Cut(surface.Route, along, math.min(at, to), math.max(at, to));
            if (!atEnd) way.Reverse();
            int keep = 1;
            while (keep < way.Count && way[keep].Y < Surface(way[keep].X, way[keep].Z)) keep++;
            keep = math.min(way.Count, keep + 1);
            if (keep < 2) return mouth;
            mouth.Approach = way.GetRange(0, keep).ToArray();
            mouth.ApproachHalf = surface.Half;
            return mouth;
        }

        // ---------------------------------------------------------------- entrances

        /// <summary>
        /// What building another entrance at one end of a tunnel costs and how long it takes, by the rules of every tunnel
        /// (<see cref="TunnelEntranceWorks"/>); works beside the line that close nothing. Returns why it cannot be, in
        /// English for the UI to translate, or null.
        /// </summary>
        public static string PriceEntrance(EntityManager em, Tunnel t, bool atEnd, TunnelPortalKind kind, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            if (UnderConstruction(em, t.Line)) return Translations.Mark("The tunnel is still being built.");
            TunnelPortalKind now = atEnd ? t.PortalB : t.PortalA;
            if (now == TunnelPortalKind.Auto) return Translations.Mark("There is no tunnel entrance there.");
            TunnelRules rules = TunnelRules.Current;
            if (TunnelEntranceWorks.Problem(t.Use, kind, 0f) is string problem) return problem;
            if (EntranceDaysLeft(em, t, atEnd) > 0) return Translations.Mark("This entrance is being rebuilt already.");
            if (now == kind) return Translations.Mark("The entrance is like that already.");
            cents = TunnelEntranceWorks.CostCents(rules, t.Use, now, 0f, kind, 0f, t.Section.TotalWidth);
            days = ConstructionSpeeds.NowDays(TunnelEntranceWorks.Days(rules, 0f, 0f));
            return null;
        }

        /// <summary>The whole days until the entrance being built at an end is done; 0 for none. <paramref name="kind"/> is what is built.</summary>
        public static int EntranceDaysLeft(EntityManager em, Tunnel t, bool atEnd, out TunnelPortalKind kind)
        {
            kind = TunnelPortalKind.Auto;
            if (!em.HasBuffer<LineTunnelEntranceWorks>(t.Line)) return 0;
            int piece = atEnd ? t.First + t.Count - 1 : t.First;
            foreach (LineTunnelEntranceWorks w in em.GetBuffer<LineTunnelEntranceWorks>(t.Line, true))
            {
                if (w.Piece != piece || w.AtEnd != atEnd) continue;
                kind = w.Kind;
                return math.max(1, DaysUntil(w.UntilMs, NowMs(em)));
            }

            return 0;
        }

        public static int EntranceDaysLeft(EntityManager em, Tunnel t, bool atEnd) => EntranceDaysLeft(em, t, atEnd, out _);

        static int DaysUntil(long untilMs, long nowMs) =>
            untilMs <= nowMs ? 0 : (int)((untilMs - nowMs + GameCalendar.MsPerDay - 1) / GameCalendar.MsPerDay);

        /// <summary>Starts the works priced by <see cref="PriceEntrance"/>; the caller paid. Done at once where works take no time.</summary>
        public static void ChangeEntrance(EntityManager em, Tunnel t, bool atEnd, TunnelPortalKind kind, int days, TerraformContext context)
        {
            int piece = atEnd ? t.First + t.Count - 1 : t.First;
            RoadWorksSystem.Schedule(em, context, days, out long start, out int worksDays);
            if (worksDays <= 0)
            {
                SetEntrance(em, t.Line, piece, atEnd, kind);
            }
            else
            {
                DynamicBuffer<LineTunnelEntranceWorks> works = em.HasBuffer<LineTunnelEntranceWorks>(t.Line)
                    ? em.GetBuffer<LineTunnelEntranceWorks>(t.Line) : em.AddBuffer<LineTunnelEntranceWorks>(t.Line);
                works.Add(new LineTunnelEntranceWorks { Piece = piece, AtEnd = atEnd, Kind = kind, UntilMs = start + worksDays * GameCalendar.MsPerDay });
            }

            Redraw(em, t.Line);
        }

        static void SetEntrance(EntityManager em, Entity line, int piece, bool atEnd, TunnelPortalKind kind)
        {
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(line);
            if (piece < 0 || piece >= pieces.Length) return;
            float width = MainSection(pieces, piece).TotalWidth;
            LineTunnel t = pieces[piece];
            TunnelRules rules = TunnelRules.Current;
            TunnelPortalKind was = atEnd ? t.PortalEnd : t.PortalStart;
            // Its upkeep goes with what stands there; what the line cost to build stays as it was.
            t.PortalsCents = math.max(0L, t.PortalsCents - TunnelEntranceWorks.PriceCents(rules, t.Use, was, 0f, width)) + TunnelEntranceWorks.PriceCents(rules, t.Use, kind, 0f, width);
            if (atEnd) t.PortalEnd = kind;
            else t.PortalStart = kind;
            pieces[piece] = t;
        }

        /// <summary>A line's tunnels look different: they are drawn again.</summary>
        static void Redraw(EntityManager em, Entity line)
        {
            s_Bores.Forget(UndergroundIndex.OwnerId(em, line));
            Touch();
        }

        // ---------------------------------------------------------------- utility lines

        /// <summary>
        /// Why a new line's tunnels cannot carry the lines asked for, whatever their room (English, for the UI to
        /// translate), or null: a pipe or cable the game's data has none of, or one the municipality may not lay.
        /// </summary>
        public static string LinesRefusal(EntityManager em, BoreLineSet lines, bool editor)
        {
            foreach (BoreLine line in BoreLines.In(lines))
            {
                if (LineRefusal(em, line, editor, false) is string why) return why;
            }

            return null;
        }

        /// <summary>The same for one line; <paramref name="asState"/>: the state is asked to lay what is its own.</summary>
        public static string LineRefusal(EntityManager em, BoreLine line, bool editor, bool asState)
        {
            if (!Enum.IsDefined(typeof(BoreLine), line) || !BoreLines.Offered(line)) return Translations.Mark("No such pipe or cable can be laid in this game.");
            return UtilityEditor.ModuleTypeRefusal(em, TypeOf(line), editor, asState);
        }

        /// <summary>The pipe or cable a line is in the utility catalogue, or null.</summary>
        public static Core.Utilities.LineType TypeOf(BoreLine line)
        {
            (Core.Networks.UtilityKind kind, ushort rating) = BoreLines.Module(line);
            return Core.Utilities.UtilityCatalog.ForModule(kind, rating);
        }

        static LineTunnelService ServiceOf(EntityManager em, Tunnel t)
        {
            if (em.HasBuffer<LineTunnelService>(t.Line))
            {
                foreach (LineTunnelService s in em.GetBuffer<LineTunnelService>(t.Line, true))
                {
                    if (s.First == t.First) return s;
                }
            }

            return new LineTunnelService { First = t.First };
        }

        static void Put(EntityManager em, Entity line, in LineTunnelService service)
        {
            DynamicBuffer<LineTunnelService> all = em.HasBuffer<LineTunnelService>(line) ? em.GetBuffer<LineTunnelService>(line) : em.AddBuffer<LineTunnelService>(line);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].First != service.First) continue;
                all[i] = service;
                return;
            }

            all.Add(service);
        }

        /// <summary>The lines a tunnel carries.</summary>
        public static BoreLineSet LinesOf(EntityManager em, Tunnel t) => ServiceOf(em, t).Lines;

        /// <summary>The lines being laid through it: paid for, carrying nothing until their works end.</summary>
        public static BoreLineSet LinesBeingLaid(EntityManager em, Tunnel t) => ServiceOf(em, t).Pending;

        /// <summary>The whole days until a line being laid carries; 0 for one that is not being laid.</summary>
        public static int LineDaysLeft(EntityManager em, Tunnel t, BoreLine line)
        {
            LineTunnelService s = ServiceOf(em, t);
            if (!s.Pending.Has(line)) return 0;
            long until = s.PendingApart.Has(line) ? s.ApartDoneMs : em.HasComponent<LineTunnelClosure>(t.Line) ? em.GetComponentData<LineTunnelClosure>(t.Line).EndsMs : 0;
            return DaysUntil(until, NowMs(em));
        }

        static void GiveLines(EntityManager em, Entity line, BoreLineSet lines)
        {
            foreach (Tunnel t in TunnelsOf(em, line))
            {
                if (LineTunnelLines.Carries(t.Use)) Put(em, line, new LineTunnelService { First = t.First, Lines = lines });
            }

            if (!UnderConstruction(em, line)) UtilityEditor.Bump(em);
        }

        /// <summary>
        /// What laying a line through a standing tunnel costs, or taking it out, the days of works and how they go, by the
        /// rules of every tunnel: closed for them, at night only with twin bores or a service bore, but for a line in the
        /// service bore. Returns why it cannot be, in English for the UI to translate, or null.
        /// </summary>
        public static string PriceLine(EntityManager em, Tunnel t, BoreLine line, bool on, out long cents, out int days, out BoreLineWorks works)
        {
            cents = 0;
            days = 0;
            works = BoreLineWorks.Closed;
            if (!LineTunnelLines.Carries(t.Use)) return Translations.Mark("A canal tunnel carries no pipes or cables.");
            if (UnderConstruction(em, t.Line)) return Translations.Mark("The tunnel is still being built.");
            LineTunnelService s = ServiceOf(em, t);
            if (s.Pending.Has(line))
            {
                return on ? Translations.Mark("That line is being laid in the tunnel already.") : Translations.Mark("That line is still being laid. Take it out when the works are done.");
            }

            if (s.Lines.Has(line) == on) return on ? Translations.Mark("The tunnel carries that line already.") : Translations.Mark("The tunnel does not carry that line.");
            BoreLineRules rules = TunnelRules.Current.Lines;
            BoreLineSet others = (s.Lines | s.Pending).With(line, false);
            if (on && BoreLines.RefusalToAdd(others, line, t.Site, rules) is string why) return why;
            works = BoreLines.Works(others, line, t.Site, rules);
            cents = LineTunnelLines.ChangeCents(line, on, t.Length, rules);
            days = ConstructionSpeeds.NowDays(BoreLines.ChangeDays(line, on, t.Length, rules, works));
            return null;
        }

        /// <summary>
        /// Lays a line through a tunnel or takes it out, priced by <see cref="PriceLine"/>; the caller paid. A line being laid
        /// carries nothing until its works end (<see cref="Work"/>); one taken out stops at once. Works follow those under way.
        /// </summary>
        public static void SetLine(EntityManager em, Tunnel t, BoreLine line, bool on, int days, BoreLineWorks works, TerraformContext context)
        {
            RoadWorksSystem.Schedule(em, context, days, out long nowMs, out int worksDays);
            LineTunnelService s = ServiceOf(em, t);
            if (on && worksDays > 0)
            {
                s.Pending = s.Pending.With(line);
                if (works == BoreLineWorks.Apart) s.PendingApart = s.PendingApart.With(line);
            }
            else
            {
                s.Lines = s.Lines.With(line, on);
                UtilityEditor.Bump(em);
            }

            if (worksDays > 0 && works == BoreLineWorks.Apart) s.ApartDoneMs = math.max(nowMs, s.ApartDoneMs) + worksDays * GameCalendar.MsPerDay;
            Put(em, t.Line, s);
            if (worksDays > 0 && works != BoreLineWorks.Apart) Close(em, t.Line, worksDays, nowMs, works == BoreLineWorks.Night);
            Redraw(em, t.Line);
        }

        static void Close(EntityManager em, Entity line, int days, long nowMs, bool night)
        {
            LineTunnelClosure c = em.HasComponent<LineTunnelClosure>(line) ? em.GetComponentData<LineTunnelClosure>(line) : default;
            long more = days * GameCalendar.MsPerDay;
            if (night)
            {
                BoreLineRules rules = TunnelRules.Current.Lines;
                c.UntilMs = math.max(nowMs, c.EndsMs) + more;
                (c.NightFrom, c.NightTo) = ((short)rules.NightWorksFromMinute, (short)rules.NightWorksToMinute);
            }
            else
            {
                // Closed for these first; night works under way go on after them.
                if (c.UntilMs > nowMs) c.UntilMs += more;
                c.DayUntilMs = math.max(nowMs, c.DayUntilMs) + more;
            }

            bool was = c.Shut;
            c.Shut = c.ClosedAt(nowMs);
            if (em.HasComponent<LineTunnelClosure>(line)) em.SetComponentData(line, c);
            else em.AddComponentData(line, c);
            if (was != c.Shut) Told(em, line, 0, opened: !c.Shut);
        }

        /// <summary>Whether nothing runs on the line for its tunnels: they are being dug, or closed for works on their lines.</summary>
        public static bool Shut(EntityManager em, Entity line) =>
            UnderConstruction(em, line) || (em.HasComponent<LineTunnelClosure>(line) && em.GetComponentData<LineTunnelClosure>(line).Shut);

        /// <summary>The whole days works on its lines still close a line, and whether at night only; 0 for none.</summary>
        public static int ClosedDaysLeft(EntityManager em, Entity line, out bool night)
        {
            night = false;
            if (!em.HasComponent<LineTunnelClosure>(line)) return 0;
            LineTunnelClosure c = em.GetComponentData<LineTunnelClosure>(line);
            long now = NowMs(em);
            night = now >= c.DayUntilMs;
            return DaysUntil(c.EndsMs, now);
        }

        /// <summary>What runs on the line stops, or starts again from its stations.</summary>
        static void Told(EntityManager em, Entity line, ulong tick, bool opened)
        {
            if (opened) FunicularLines.TunnelOpened(em, line, tick);
            else if (em.HasComponent<Funicular>(line)) FunicularLines.Touch();
            MonorailEditor.TunnelOpened(em, line);
        }

        /// <summary>
        /// Every second of the simulation: ends the works that are due on entrances and lines, and opens and closes lines under
        /// night works. Lines in persistent-id order, the same on every machine. With <paramref name="all"/> (the
        /// instant-construction cheat) all works end now.
        /// </summary>
        public static void Work(EntityManager em, in SimClock clock, bool all = false)
        {
            long now = clock.CalendarMs;
            foreach (Entity e in Lines(em))
            {
                bool redraw = false;
                if (em.HasBuffer<LineTunnelEntranceWorks>(e))
                {
                    DynamicBuffer<LineTunnelEntranceWorks> works = em.GetBuffer<LineTunnelEntranceWorks>(e);
                    for (int i = 0; i < works.Length; i++)
                    {
                        LineTunnelEntranceWorks w = works[i];
                        if (!all && now < w.UntilMs) continue;
                        if (w.Approach == MouthApproach.Auto)
                        {
                            SetEntrance(em, e, w.Piece, w.AtEnd, w.Kind);
                        }
                        else if (!FinishMouth(em, e, w, now))
                        {
                            w.UntilMs = now + GameCalendar.MsPerDay;
                            works = em.GetBuffer<LineTunnelEntranceWorks>(e);
                            works[i] = w;
                            continue;
                        }

                        works = em.GetBuffer<LineTunnelEntranceWorks>(e);
                        works.RemoveAt(i--);
                        redraw = true;
                    }

                    if (works.Length == 0) em.RemoveComponent<LineTunnelEntranceWorks>(e);
                }

                bool closing = false;
                if (em.HasComponent<LineTunnelClosure>(e))
                {
                    LineTunnelClosure c = em.GetComponentData<LineTunnelClosure>(e);
                    closing = !all && now < c.EndsMs;
                    bool shut = !all && c.ClosedAt(now), changed = shut != c.Shut;
                    c.Shut = shut;
                    if (closing) em.SetComponentData(e, c);
                    else em.RemoveComponent<LineTunnelClosure>(e);
                    if (changed) Told(em, e, clock.Tick, opened: !shut);
                }

                if (em.HasBuffer<LineTunnelService>(e))
                {
                    DynamicBuffer<LineTunnelService> services = em.GetBuffer<LineTunnelService>(e);
                    bool laid = false;
                    for (int i = 0; i < services.Length; i++)
                    {
                        LineTunnelService s = services[i];
                        BoreLineSet done = closing ? BoreLineSet.None : s.Pending & ~s.PendingApart;
                        bool apart = s.ApartDoneMs != 0 && (all || now >= s.ApartDoneMs);
                        if (apart) done |= s.PendingApart;
                        if (done == BoreLineSet.None && !apart) continue;
                        s.Lines |= done;
                        s.Pending &= ~done;
                        s.PendingApart &= ~done;
                        if (apart) s.ApartDoneMs = 0;
                        services[i] = s;
                        laid |= done != BoreLineSet.None;
                    }

                    if (laid) UtilityEditor.Bump(em);
                    redraw |= laid;
                }

                if (redraw) Redraw(em, e);
            }
        }

        /// <summary>
        /// The game's construction speed changed: the digging, and the works on entrances and lines, keep the share done and take
        /// the new speed for what is left. The age of the equipment is a date and stays.
        /// </summary>
        public static void Reschedule(EntityManager em, long now, ConstructionSpeed from, ConstructionSpeed to)
        {
            foreach (Entity e in Lines(em))
            {
                if (em.HasComponent<LineTunnelState>(e))
                {
                    LineTunnelState s = em.GetComponentData<LineTunnelState>(e);
                    if (s.UnderConstruction && s.OpensMs > now)
                    {
                        ConstructionSpeeds.Rescale(ref s.WorksStartMs, ref s.WorksDays, now, from, to);
                        em.SetComponentData(e, s);
                    }
                }

                if (em.HasBuffer<LineTunnelEntranceWorks>(e))
                {
                    DynamicBuffer<LineTunnelEntranceWorks> works = em.GetBuffer<LineTunnelEntranceWorks>(e);
                    for (int i = 0; i < works.Length; i++)
                    {
                        LineTunnelEntranceWorks w = works[i];
                        w.UntilMs = Ahead(w.UntilMs);
                        works[i] = w;
                    }
                }

                if (em.HasComponent<LineTunnelClosure>(e))
                {
                    LineTunnelClosure c = em.GetComponentData<LineTunnelClosure>(e);
                    (c.DayUntilMs, c.UntilMs) = (Ahead(c.DayUntilMs), Ahead(c.UntilMs));
                    em.SetComponentData(e, c);
                }

                if (!em.HasBuffer<LineTunnelService>(e)) continue;
                DynamicBuffer<LineTunnelService> services = em.GetBuffer<LineTunnelService>(e);
                for (int i = 0; i < services.Length; i++)
                {
                    LineTunnelService s = services[i];
                    s.ApartDoneMs = Ahead(s.ApartDoneMs);
                    services[i] = s;
                }
            }

            long Ahead(long until) => until > now ? ConstructionSpeeds.Rescale(until, now, from, to) : until;
        }

        /// <summary>A line with tunnels is going: its walls come down and its utility lines stop. Call before its entity goes.</summary>
        internal static void Removing(EntityManager em, Entity line)
        {
            if (!Has(em, line)) return;
            LineCuttings.RemoveWalls(em, line);
            if (em.HasBuffer<LineTunnelService>(line)) UtilityEditor.Bump(em);
        }
    }

    /// <summary>
    /// What changed on the tunnels of funiculars, monorails and canals since they were built, and the parts of their bores
    /// their own sections do not hold (#1763): utility lines and their works, entrances being built, service bores, how the line comes to each entrance. By the
    /// line's persistent id. A save without it (from before it, or a city with none) opens with none of these.
    /// </summary>
    [SaveSection]
    public sealed class LineTunnelSaveSection : SaveSection
    {
        public override string Id => "transport.line-tunnels";
        public override int Version => 1;

        /// <summary>After the monorails (163), the funiculars (166) and the canal tunnels (174), whose tunnels these are.</summary>
        public override int Order => 655;

        /// <summary>A city with no such tunnel saves to the bytes it did before this section.</summary>
        public override bool LeftOutWhenEmpty => true;

        const int MaxLines = 1 << 16;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> lines = LineTunnels.Lines(em);
            if (lines.Count == 0) return;
            w.Out.Write(lines.Count);
            foreach (Entity e in lines)
            {
                w.WriteOwned(e);
                bool closed = em.HasComponent<LineTunnelClosure>(e);
                w.Out.Write(closed);
                if (closed)
                {
                    LineTunnelClosure c = em.GetComponentData<LineTunnelClosure>(e);
                    w.Out.Write(c.DayUntilMs);
                    w.Out.Write(c.UntilMs);
                    w.Out.Write(c.NightFrom);
                    w.Out.Write(c.NightTo);
                    w.Out.Write(c.Shut);
                }

                int services = em.HasBuffer<LineTunnelService>(e) ? em.GetBuffer<LineTunnelService>(e, true).Length : 0;
                w.Out.Write(services);
                for (int i = 0; i < services; i++)
                {
                    LineTunnelService s = em.GetBuffer<LineTunnelService>(e, true)[i];
                    w.Out.Write(s.First);
                    w.Out.Write((ushort)s.Lines);
                    w.Out.Write((ushort)s.Pending);
                    w.Out.Write((ushort)s.PendingApart);
                    w.Out.Write(s.ApartDoneMs);
                }

                int works = em.HasBuffer<LineTunnelEntranceWorks>(e) ? em.GetBuffer<LineTunnelEntranceWorks>(e, true).Length : 0;
                w.Out.Write(works);
                for (int i = 0; i < works; i++)
                {
                    LineTunnelEntranceWorks x = em.GetBuffer<LineTunnelEntranceWorks>(e, true)[i];
                    w.Out.Write(x.Piece);
                    w.Out.Write(x.AtEnd);
                    w.Out.Write((byte)x.Kind);
                    w.Out.Write(x.UntilMs);
                    w.Out.Write((byte)x.Approach);
                    w.Out.Write(x.PaidCents);
                }

                DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(e, true);
                w.Out.Write(pieces.Length);
                foreach (LineTunnel t in pieces)
                {
                    w.Out.Write(t.Section.ArchRise);
                    w.Out.Write(t.Section.HasService);
                    w.Out.Write(t.Section.ServiceInner);
                    w.Out.Write(t.Section.ServiceOuter);
                    w.Out.Write(t.Section.ServiceOffset);
                    w.Out.Write(t.Section.ServiceCentreAbove);
                    w.Out.Write(t.Section.ServiceCell);
                    w.Out.Write((byte)t.ApproachStart);
                    w.Out.Write((byte)t.ApproachEnd);
                }
            }
        }

        static MouthApproach Approach(byte saved) => saved <= (byte)MouthApproach.Straight ? (MouthApproach)saved : MouthApproach.Auto;

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            const BoreLineSet known = (BoreLineSet)((1 << 12) - 1);
            int count = r.ReadCount(8 + 1 + 4 + 4 + 4, MaxLines, "lines with tunnels");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                bool there = e != Entity.Null && em.HasBuffer<LineTunnel>(e);
                if (r.In.ReadBoolean())
                {
                    var c = new LineTunnelClosure
                    {
                        DayUntilMs = r.In.ReadInt64(), UntilMs = r.In.ReadInt64(), NightFrom = r.In.ReadInt16(), NightTo = r.In.ReadInt16(), Shut = r.In.ReadBoolean(),
                    };
                    if (there) em.AddComponentData(e, c);
                }

                int services = r.ReadCount(4 + 2 + 2 + 2 + 8, MaxLines, "tunnels with utility lines");
                var lines = new LineTunnelService[services];
                for (int k = 0; k < services; k++)
                {
                    lines[k] = new LineTunnelService
                    {
                        First = r.In.ReadInt32(), Lines = (BoreLineSet)r.In.ReadUInt16() & known, Pending = (BoreLineSet)r.In.ReadUInt16() & known,
                        PendingApart = (BoreLineSet)r.In.ReadUInt16() & known, ApartDoneMs = r.In.ReadInt64(),
                    };
                }

                int works = r.ReadCount(4 + 1 + 1 + 8 + 1 + 8, MaxLines, "tunnel entrances being built");
                var entrances = new LineTunnelEntranceWorks[works];
                for (int k = 0; k < works; k++)
                {
                    entrances[k] = new LineTunnelEntranceWorks { Piece = r.In.ReadInt32(), AtEnd = r.In.ReadBoolean(), Kind = (TunnelPortalKind)r.In.ReadByte(), UntilMs = r.In.ReadInt64(),
                        Approach = Approach(r.In.ReadByte()), PaidCents = r.In.ReadInt64() };
                }

                int pieces = r.ReadCount(4 + 1 + 5 * 4 + 2, MaxLines, "tunnel pieces");
                for (int k = 0; k < pieces; k++)
                {
                    float rise = r.In.ReadSingle();
                    bool service = r.In.ReadBoolean();
                    float inner = r.In.ReadSingle(), outer = r.In.ReadSingle(), offset = r.In.ReadSingle(), centre = r.In.ReadSingle(), cell = r.In.ReadSingle();
                    MouthApproach start = Approach(r.In.ReadByte()), end = Approach(r.In.ReadByte());
                    if (!there || k >= em.GetBuffer<LineTunnel>(e, true).Length) continue;
                    DynamicBuffer<LineTunnel> tunnels = em.GetBuffer<LineTunnel>(e);
                    LineTunnel t = tunnels[k];
                    t.Section.ArchRise = rise;
                    t.Section.HasService = service;
                    (t.Section.ServiceInner, t.Section.ServiceOuter, t.Section.ServiceOffset) = (inner, outer, offset);
                    (t.Section.ServiceCentreAbove, t.Section.ServiceCell) = (centre, cell);
                    (t.ApproachStart, t.ApproachEnd) = (start, end);
                    tunnels[k] = t;
                }

                if (!there) continue;
                if (services > 0)
                {
                    DynamicBuffer<LineTunnelService> buffer = em.AddBuffer<LineTunnelService>(e);
                    foreach (LineTunnelService s in lines) buffer.Add(s);
                }

                if (works > 0)
                {
                    DynamicBuffer<LineTunnelEntranceWorks> buffer = em.AddBuffer<LineTunnelEntranceWorks>(e);
                    foreach (LineTunnelEntranceWorks w in entrances) buffer.Add(w);
                }
            }

            LineTunnels.Loaded();
        }
    }
}
