using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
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
    /// <summary>What changing the way a funicular, a monorail or a canal comes to a built entrance would do (#1763), as <see cref="TunnelMouthChange"/> for a road.</summary>
    public sealed class LineMouthChange
    {
        /// <summary>Why it cannot be, an English text marked for translation; null when it can.</summary>
        public string Problem;

        /// <summary>Only not now: other works are in the way.</summary>
        public bool Busy;

        /// <summary>How the line comes to it now, will, and would if the game picked; Auto where that was not looked at.</summary>
        public MouthApproach From, To, Pick;

        /// <summary>Metres of tunnel built before the mouth, or taken down behind it.</summary>
        public float Metres;

        public TunnelPortalKind Kind;
        public long Cents;
        public int Days;

        /// <summary>The piece of the line's tunnels that ends at the mouth, which end, and where along the line it is and will be.</summary>
        internal int Piece;
        internal bool AtEnd;
        internal float Now, Then;

        /// <summary>The hillside to put back, and the way out of the mouth.</summary>
        internal TunnelMouthChange Hill;
    }

    /// <summary>
    /// The way a line that is not a road comes to a finished tunnel's mouths (#1763): placed, priced and built by the rules of
    /// every tunnel (<see cref="TunnelMouthPlacing"/>, <see cref="TunnelMouthWorks"/>).
    /// </summary>
    public static partial class LineTunnels
    {
        /// <summary>A tunnel is at least this long after works on its mouth, and a mouth moved by less than the second stays where it is, metres; as a road's.</summary>
        const float LeastTunnel = 12f, LeastMove = 3f;

        /// <summary>A road this much under the line leaves room for the works, metres.</summary>
        const float RoadUnder = 6f;

        /// <summary>What the works on a line's mouths go by, beside its running surface.</summary>
        struct LineSite
        {
            public LineSurface Surface;

            /// <summary>Metres dug out under the running surface, and how deep that is where the bore has its cover.</summary>
            public float Under, From;

            /// <summary>Its stations above ground, metres along.</summary>
            public List<(float from, float to)> Open;

            /// <summary>Its open ways are water: a canal.</summary>
            public bool Wet;
        }

        static LineSite SiteOf(EntityManager em, Entity e)
        {
            var site = new LineSite { Surface = SurfaceOf(em, e) };
            if (em.HasComponent<Funicular>(e))
            {
                Funicular f = em.GetComponentData<Funicular>(e);
                FunicularTrack track = FunicularLines.Track(em, e, f);
                List<Vector3> route = site.Surface.Route;
                Vector3 a = route[0], b = route[route.Count - 1];
                site.Under = FunicularLines.CuttingUnderM;
                site.From = FunicularTunnels.TunnelFrom(f.TypeInfo);
                site.Open = FunicularTunnels.InTheOpen(f.TypeInfo, track, Surface(a.X, a.Z) - a.Y, Surface(b.X, b.Z) - b.Y, site.From);
            }
            else if (em.HasComponent<MonorailLine>(e) && MonorailCatalog.Type(em.GetComponentData<MonorailLine>(e).TypeId) is MonorailType type)
            {
                site.Under = MonorailTunnels.CuttingUnder(type);
                site.From = MonorailTunnels.TunnelFrom(type);
                site.Open = MonorailTunnels.InTheOpen(type, MonorailEditor.Supports(em, e), 0f, Surface);
            }
            else if (em.HasComponent<CanalTunnel>(e))
            {
                CanalTunnel t = em.GetComponentData<CanalTunnel>(e);
                if (!CanalTunnels.IsClass(t.Boat)) return default;
                site.Under = TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[t.Boat]);
                site.From = CanalTunnels.TunnelFrom(t.Boat, t.TwoWay, t.Towpath);
                site.Wet = true;
            }

            return site;
        }

        /// <summary>
        /// Where a built line lies in a tunnel with all its cover over it, metres along: as <see cref="LineTunnelPlan.Buried"/> has it for one
        /// planned. What stands out of a hillside behind a straight mouth is in the way on the ground.
        /// </summary>
        public static List<(float from, float to)> BuriedParts(EntityManager em, Entity line)
        {
            var parts = new List<(float from, float to)>();
            if (!em.HasBuffer<LineTunnel>(line)) return parts;
            var bare = new List<(bool start, bool end)>();
            bool any = false;
            foreach (LineTunnel t in em.GetBuffer<LineTunnel>(line, true))
            {
                parts.Add((t.From, t.To));
                bare.Add((t.ApproachStart == MouthApproach.Straight, t.ApproachEnd == MouthApproach.Straight));
                any |= bare[bare.Count - 1].start || bare[bare.Count - 1].end;
            }

            if (!any || !MapSession.HasMap) return parts;
            LineSite site = SiteOf(em, line);
            List<Vector3> route = site.Surface.Route;
            if (route == null || route.Count < 2) return parts;
            float[] along = LineTunnelPlanner.Along(route);
            bool Covered(float s)
            {
                Vector3 v = LineTunnelPlanner.At(route, along, s);
                return Surface(v.X, v.Z) - v.Y >= site.From - 0.05f;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                (float from, float to) = parts[i];
                while (bare[i].start && from < to && !Covered(from)) from += 0.5f;
                while (bare[i].end && to > from && !Covered(to)) to -= 0.5f;
                parts[i] = (from, math.max(from, to));
            }

            return parts;
        }

        /// <summary>Whether one of these parts holds a place along the line.</summary>
        public static bool Within(List<(float from, float to)> parts, float along)
        {
            foreach ((float from, float to) in parts)
            {
                if (along >= from && along <= to) return true;
            }

            return false;
        }

        /// <summary>How the line comes to an entrance as built: straight, or in a cutting.</summary>
        public static MouthApproach ApproachOf(EntityManager em, Tunnel t, bool atEnd)
        {
            LineTunnel p = em.GetBuffer<LineTunnel>(t.Line, true)[atEnd ? t.First + t.Count - 1 : t.First];
            return (atEnd ? p.ApproachEnd : p.ApproachStart) == MouthApproach.Straight ? MouthApproach.Straight : MouthApproach.Cutting;
        }

        /// <summary>
        /// What changing the way the line comes to a built mouth would do, cost and take; <see cref="MouthApproach.Auto"/> asks for what
        /// the game picks for the ground. The tunnel is built on through the cutting to the hill's foot and the earth put back, or its
        /// first metres are taken down and a cutting is dug to where the bore has its cover. <paramref name="working"/>: its own works are ending.
        /// </summary>
        public static LineMouthChange PlanMouth(EntityManager em, Tunnel t, bool atEnd, MouthApproach asked, bool working = false)
        {
            var change = new LineMouthChange { AtEnd = atEnd, Piece = atEnd ? t.First + t.Count - 1 : t.First };
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(t.Line, true);
            LineTunnel p = pieces[change.Piece];
            change.Kind = atEnd ? p.PortalEnd : p.PortalStart;
            change.From = change.To = ApproachOf(em, t, atEnd);
            change.Now = change.Then = atEnd ? p.To : p.From;
            bool straight = change.From == MouthApproach.Straight;
            void Refused(string why, bool busy = false)
            {
                change.Problem = why;
                change.Busy = busy;
            }

            LineSite line = SiteOf(em, t.Line);
            List<Vector3> route = line.Surface.Route;
            if (!MapSession.HasMap) Refused(Translations.Mark("There is no map."));
            else if (UnderConstruction(em, t.Line)) Refused(Translations.Mark("The tunnel is still being built."), busy: true);
            else if (change.Kind == TunnelPortalKind.Auto || route == null || route.Count < 2) Refused(Translations.Mark("There is no tunnel entrance there."));
            else if (!working && EntranceDaysLeft(em, t, atEnd) > 0) Refused(Translations.Mark("This entrance is being rebuilt already."), busy: true);
            if (change.Problem != null) return change;

            TerrainMap map = MapSession.Current;
            TunnelRules rules = TunnelRules.Current;
            float[] along = LineTunnelPlanner.Along(route);
            float mouth = change.Now, half = line.Surface.Half;
            int outwards = atEnd ? 1 : -1;
            Vector3 at = LineTunnelPlanner.At(route, along, mouth), behind = LineTunnelPlanner.At(route, along, mouth - outwards * 4f);
            float2 origin = new float2(at.X, at.Z), way = math.normalizesafe(origin - new float2(behind.X, behind.Z), new float2(0f, 1f));
            Func<float2, float> natural = RoadNetworkEditor.NaturalGround(map, origin, way, half, math.max(line.From, map.HeightAt(origin) - at.Y), at.Y - line.Under, straight);
            change.Hill = new TunnelMouthChange { Way = way, CoverFrom = line.From, Natural = natural };
            var site = new MouthSite
            {
                Route = route, Along = along, Mouth = mouth, Outwards = outwards, Limit = atEnd ? along[along.Length - 1] : 0f, OpenLimit = line.Wet, From = line.From, Method = t.Method,
                Surface = (x, z) => natural(new float2(x, z)), Water = line.Wet ? (Func<float, float, float>)null : UndergroundTunnels.WaterAt,
            };
            int next = change.Piece + outwards;
            if (next >= 0 && next < pieces.Length)
            {
                site.Limit = atEnd ? math.max(mouth, pieces[next].From - TunnelMouthPlacing.LeastGap) : math.min(mouth, pieces[next].To + TunnelMouthPlacing.LeastGap);
                site.OpenLimit = false;
            }

            TunnelMouthPlacing.Keep(ref site, line.Open);
            if (straight)
            {
                // Where its cutting would end: the bore has its cover.
                float s = mouth, far = atEnd ? p.From : p.To;
                while ((s - far) * outwards > 0f && Depth(s) < line.From) s -= outwards * 0.5f;
                if ((s - far) * outwards < LeastTunnel)
                {
                    Refused(asked == MouthApproach.Straight ? Translations.Mark("The entrance is like that already.") : Translations.Mark("Too little of the tunnel would be left for a cutting there."));
                    return change;
                }

                site.Mouth = s;
            }

            float Depth(float s)
            {
                Vector3 v = LineTunnelPlanner.At(route, along, s);
                return natural(new float2(v.X, v.Z)) - v.Y;
            }

            MouthPlace place = TunnelMouthPlacing.Place(site, asked, rules.Mouths);
            change.Pick = asked == MouthApproach.Auto ? place.Approach : TunnelMouthPlacing.Place(site, MouthApproach.Auto, rules.Mouths).Approach;
            if (place.Problem != null && !straight)
            {
                Refused(place.Problem);
                return change;
            }

            if (straight ? asked == MouthApproach.Straight || place.Approach == MouthApproach.Straight : place.Approach != MouthApproach.Straight)
            {
                Refused(Translations.Mark("The entrance is like that already."));
                return change;
            }

            change.To = place.Approach;
            float metres = straight ? math.abs(mouth - site.Mouth) : math.max(0f, (place.Along - mouth) * outwards);
            if (metres < LeastMove) metres = 0f;
            change.Metres = change.Hill.Along = metres;
            change.Then = mouth + (straight ? -metres : metres) * outwards;
            Vector3 there = LineTunnelPlanner.At(route, along, change.Then);
            change.Hill.Reach = math.dot(new float2(there.X, there.Z) - origin, way);
            List<Vector3> stretch = metres > 0f ? Between(route, along, mouth, change.Then) : new List<Vector3>();
            var works = new MouthWorks { Straight = !straight, Stretch = new List<float3>(), Under = line.Under, Half = half, Bores = t.Section, Line = t.Line };
            foreach (Vector3 p1 in stretch) works.Stretch.Add(At(p1));
            long moved = 0;
            string steep = null;
            if (!straight && metres > 0f)
            {
                // A line's own limit holds for its whole length; only a ruleset can give its tunnels a lower one.
                List<Vector3> inside = Between(route, along, atEnd ? pieces[t.First].From : pieces[t.First + t.Count - 1].To, mouth), added = Between(route, along, mouth, change.Then);
                if (!atEnd)
                {
                    inside.Reverse();
                    added.Reverse();
                }

                steep = RoadNetworkEditor.SlopeBuiltOn(TunnelGrades.For(t.Use, 0f, rules), inside, added, t.Use);
            }

            if ((steep ?? InTheWay(em, route, along, mouth, change.Then, half) ?? RoadNetworkEditor.CheckMouthGround(em, map, change.Hill, origin, works, out moved)) is string stop)
            {
                Refused(stop);
                return change;
            }

            // The entrance at the new mouth: the one it has, where it can stand there.
            bool moves = straight ? change.Kind == TunnelPortalKind.CliffFace : change.Kind == TunnelPortalKind.Sloped || TunnelPortals.OnRamp(change.Kind);
            if (moves)
            {
                float2 inside = origin - way * 3f;
                bool cliff = !straight && place.FaceSlope >= TunnelPortals.CliffSlope && GroundModel.Current.DigClassAt(inside.x, inside.y, 3f) != DigClass.Soil;
                change.Kind = cliff ? TunnelPortalKind.CliffFace : TunnelPortalKind.Headwall;
            }

            double earth = metres <= 0f ? 0.0
                : straight ? LineCuttings.Open(stretch, line.Under, half, apply: false)
                : RoadNetworkEditor.Refill(change.Hill, map, origin, half, apply: false).Cost * 100.0;
            change.Cents = moved + TunnelMouthWorks.CostCents(rules, DigRates.Current, t.Use, !straight, metres, t.Section.TotalWidth, t.Section.OuterHeight,
                (long)math.round(earth), TunnelEntranceWorks.PriceCents(rules, t.Use, change.Kind, 0f, t.Section.TotalWidth));
            change.Days = ConstructionSpeeds.NowDays(TunnelMouthWorks.Days(rules, metres));
            return change;
        }

        /// <summary>The hillside over a mouth at some metres along a route; <paramref name="inwards"/>: 1 where the tunnel goes on towards the route's end, else -1.</summary>
        internal static HillOverMouth HillOver(IReadOnlyList<Vector3> route, float[] along, float mouth, int inwards)
        {
            Vector3 at = LineTunnelPlanner.At(route, along, mouth), inside = LineTunnelPlanner.At(route, along, math.clamp(mouth + inwards * 4f, 0f, along[along.Length - 1]));
            float2 into = math.normalizesafe(new float2(inside.X - at.X, inside.Z - at.Z), new float2(0f, 1f));
            return new HillOverMouth(at.X, at.Z, into.x, into.y);
        }

        static List<Vector3> Between(List<Vector3> route, float[] along, float a, float b) => LineTunnelPlanner.Cut(route, along, math.min(a, b), math.max(a, b));

        /// <summary>The road or track that crosses a mouth's works, or null; what else they touch, <see cref="RoadNetworkEditor.CheckMouthGround"/> finds.</summary>
        static string InTheWay(EntityManager em, List<Vector3> route, float[] along, float a, float b, float half)
        {
            if (math.abs(a - b) < LeastMove) return null;
            var points = new List<Vector3>();
            for (float s = math.min(a, b); s < math.max(a, b); s += 3f) points.Add(LineTunnelPlanner.At(route, along, s));
            foreach (Vector3 p in points)
            {
                var at = new float3(p.X, p.Y, p.Z);
                Entity road = RoadNetworkEditor.FindSegment(em, at, half + 4f, out float t);
                if (road != Entity.Null && em.GetComponentData<RoadSegment>(road).Curve.Position(t).y > at.y - RoadUnder)
                {
                    return Translations.Mark("Another road or track crosses there: it is in the way of the works.");
                }
            }

            return null;
        }

        /// <summary>Starts the works <see cref="PlanMouth"/> found; the caller paid. The line runs on over the old way until they are done. Done at once where works take no time.</summary>
        public static void ChangeApproach(EntityManager em, Tunnel t, LineMouthChange change, int days, long paidCents, TerraformContext context)
        {
            RoadWorksSystem.Schedule(em, context, days, out long start, out int worksDays);
            if (worksDays <= 0)
            {
                ChangeMouth(em, t.Line, change);
                return;
            }

            DynamicBuffer<LineTunnelEntranceWorks> works = em.HasBuffer<LineTunnelEntranceWorks>(t.Line)
                ? em.GetBuffer<LineTunnelEntranceWorks>(t.Line) : em.AddBuffer<LineTunnelEntranceWorks>(t.Line);
            works.Add(new LineTunnelEntranceWorks
            {
                Piece = change.Piece, AtEnd = change.AtEnd, Kind = change.Kind, Approach = change.To, PaidCents = paidCents, UntilMs = start + worksDays * GameCalendar.MsPerDay,
            });
            Redraw(em, t.Line);
        }

        /// <summary>Moves a mouth as planned: the end piece grows or shrinks, with its share of the equipment, and the ground is put back or opened.</summary>
        static void ChangeMouth(EntityManager em, Entity line, LineMouthChange change)
        {
            LineSite site = SiteOf(em, line);
            List<Vector3> route = site.Surface.Route;
            float[] along = LineTunnelPlanner.Along(route);
            LineTunnel p = em.GetBuffer<LineTunnel>(line, true)[change.Piece];
            bool toStraight = change.To == MouthApproach.Straight;
            if (change.Metres > 0f)
            {
                List<Vector3> stretch = Between(route, along, change.Now, change.Then);
                Vector3 old = LineTunnelPlanner.At(route, along, change.Now);
                if (toStraight)
                {
                    BuryWalls(em, line, change, new float2(old.X, old.Z));
                    RoadNetworkEditor.Refill(change.Hill, MapSession.Current, new float2(old.X, old.Z), site.Surface.Half, apply: true);
                }
                else
                {
                    LineCuttings.Open(stretch, site.Under, site.Surface.Half, apply: true);
                }

                float length = math.max(1f, p.To - p.From);
                if (change.AtEnd) p.To = change.Then;
                else p.From = change.Then;
                float share = (p.To - p.From) / length;
                p.EquipmentCents = (long)math.round(p.EquipmentCents * (double)share);
                p.LoadKw *= share;
                p.Points = MoveEnd(em, line, change, p.Points, stretch, toStraight);
            }

            if (change.AtEnd) p.ApproachEnd = change.To;
            else p.ApproachStart = change.To;
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(line);
            pieces[change.Piece] = p;
            SetEntrance(em, line, change.Piece, change.AtEnd, change.Kind);
            if (em.HasBuffer<LineTunnelService>(line)) UtilityEditor.Bump(em);   // its lines come out elsewhere
            if (em.HasComponent<Funicular>(line)) FunicularLines.Touch();
            MonorailEditor.TunnelOpened(em, line);
            CanalTunnelLines.TunnelOpened(em, line);
            Redraw(em, line);
        }

        /// <summary>Carries a piece's points on to its new end, or back to it; returns how many it has now.</summary>
        static int MoveEnd(EntityManager em, Entity line, LineMouthChange change, int count, List<Vector3> stretch, bool longer)
        {
            DynamicBuffer<LineTunnel> pieces = em.GetBuffer<LineTunnel>(line, true);
            int first = 0;
            for (int i = 0; i < change.Piece; i++) first += pieces[i].Points;
            DynamicBuffer<LineTunnelPoint> points = em.GetBuffer<LineTunnelPoint>(line);
            var way = new List<float3>();
            for (int k = first; k < first + count && k < points.Length; k++) way.Add(points[k].At);
            count = way.Count;
            if (!change.AtEnd) way.Reverse();   // outwards from here on
            if (longer)
            {
                // The stretch runs along the line: outwards from the old mouth it is turned round at a tunnel's start.
                if (!change.AtEnd) stretch.Reverse();
                for (int k = 1; k < stretch.Count; k++) way.Add(At(stretch[k]));
            }
            else
            {
                float left = change.Metres;
                while (way.Count > 2)
                {
                    float step = math.distance(way[way.Count - 1].xz, way[way.Count - 2].xz);
                    if (step > left) break;
                    left -= step;
                    way.RemoveAt(way.Count - 1);
                }

                way[way.Count - 1] = At(change.AtEnd ? stretch[0] : stretch[stretch.Count - 1]);
            }

            if (!change.AtEnd) way.Reverse();
            points.RemoveRange(first, count);
            for (int k = 0; k < way.Count; k++) points.Insert(first + k, new LineTunnelPoint { At = way[k] });
            return way.Count;
        }

        /// <summary>The walls of the cutting that is filled in come down; those further out stay.</summary>
        static void BuryWalls(EntityManager em, Entity line, LineMouthChange change, float2 origin)
        {
            Waterworks works = WaterworksSession.Current;
            ulong own = OpenSquare.Core.Saving.PersistentIds.Of(em, line), gone = own | 1UL << 62;
            if (works == null || own == 0 || works.RoadWallsOf(own).Count == 0) return;
            float2 way = change.Hill.Way;
            works.SplitRoadWalls(own, new[] { own, gone }, (x, z) =>
            {
                float outside = math.dot(new float2(x, z) - origin, way), beside = math.abs(math.dot(new float2(x, z) - origin, new float2(way.y, -way.x)));
                return outside > -4f && outside < change.Metres && beside < 30f ? gone : own;
            });
            works.RemoveRoadWalls(gone, forget: true);
        }

        /// <summary>The works on the way to a mouth are due: planned again on the ground as it is now. What cannot be any more is given up and paid back. False: they wait a day.</summary>
        static bool FinishMouth(EntityManager em, Entity line, in LineTunnelEntranceWorks w, long nowMs)
        {
            Tunnel t = null;
            foreach (Tunnel each in TunnelsOf(em, line))
            {
                if (w.Piece == (w.AtEnd ? each.First + each.Count - 1 : each.First)) t = each;
            }

            if (t == null) return true;
            LineMouthChange change = PlanMouth(em, t, w.AtEnd, w.Approach, working: true);
            if (change.Busy) return false;
            float3 at = w.AtEnd ? t.B : t.A;
            if (change.Problem != null)
            {
                if (w.PaidCents > 0) EconomySession.Current?.Budget?.Receive(t.Use == TunnelUse.Canal ? "refund:utilities" : "refund:transport", w.PaidCents);
                TunnelOperationsSystem.PostGivenUp(nowMs, change.Problem, w.PaidCents, at);
                return true;
            }

            ChangeMouth(em, line, change);
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Tunnel entrance finished"), null, at);
            return true;
        }
    }
}
