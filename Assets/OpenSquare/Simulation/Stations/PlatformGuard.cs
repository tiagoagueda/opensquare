using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// The track editor's guard for platforms (#1388; A8, X2, A7): an edit that would break a platform is refused, and the
    /// player removes the platform first; track under an exempt platform (a landmark's or an import's) cannot change at
    /// all along its length. <c>RoadNetworkEditor.Plan</c> asks <see cref="SplitRefusal"/> for every junction a new road
    /// makes on a segment and for an end on a segment's middle, and <see cref="NodeRefusal"/> for an end on a node;
    /// <c>SetCrossSection</c> asks <see cref="SectionRefusal"/> (a raised speed limit makes a platform too narrow, A8);
    /// <c>Bulldoze</c> asks <see cref="RemovalRefusal"/>. Each answers null (allowed) or the reason, an English text
    /// marked for translation. A city without platforms pays one empty query.
    /// </summary>
    public static class PlatformGuard
    {
        /// <summary>
        /// Why removing a segment is refused: a platform stands beside it (A8: remove the platform first).
        /// </summary>
        public static string RemovalRefusal(EntityManager em, Entity segment)
        {
            if (!StationQueries.Any(em)) return null;
            var platforms = StationQueries.PlatformsOn(em, segment);
            if (platforms.Count == 0) return null;
            return platforms.Exists(p => em.GetComponentData<Platform>(p).Exempt) ? ExemptTrack : PlatformOnTrack;
        }

        /// <summary>
        /// Why a junction (a new road joining, crossing or branching) at <paramref name="t"/> on a segment is refused: it
        /// falls on a platform or within a switch's length of one (A7). Grade-separated crossings never ask.
        /// </summary>
        public static string SplitRefusal(EntityManager em, Entity segment, float t)
        {
            if (segment == Entity.Null || !StationQueries.Any(em) || !em.HasComponent<RoadSegment>(segment)) return null;
            var platforms = StationQueries.PlatformsOn(em, segment);
            if (platforms.Count == 0) return null;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            float along = new ArcLength(data.Curve).DistanceAt(t);
            float clear = PlatformTrack.SwitchClear(SegmentCrossSection.Read(em, segment));
            foreach (Entity e in platforms)
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (along > p.From - clear && along < p.To + clear) return p.Exempt ? ExemptTrack : JunctionAtPlatform;
            }

            return null;
        }

        /// <summary>
        /// Why a new road ending on <paramref name="node"/> is refused: the node would become a junction (it has two arms or
        /// more already) within a switch's length of a platform beside one of its segments (A7).
        /// </summary>
        public static string NodeRefusal(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !StationQueries.Any(em) || StationQueries.Arms(em, node) < 2) return null;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, true))
            {
                if (!em.HasComponent<RoadSegment>(s.Segment)) continue;
                var platforms = StationQueries.PlatformsOn(em, s.Segment);
                if (platforms.Count == 0) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                float length = new ArcLength(data.Curve).Length;
                float clear = PlatformTrack.SwitchClear(SegmentCrossSection.Read(em, s.Segment));
                foreach (Entity e in platforms)
                {
                    Platform p = em.GetComponentData<Platform>(e);
                    bool near = data.Start == node ? p.From < clear : p.To > length - clear;
                    if (near) return p.Exempt ? ExemptTrack : JunctionAtPlatform;
                }
            }

            return null;
        }

        /// <summary>
        /// Why rebuilding a segment as <paramref name="section"/> is refused: a platform beside it would break a limit it
        /// keeps now (the edge moved, a tighter or steeper rule, a raised speed limit making it too narrow, A8), the track
        /// becomes another kind or goes, or the platform is exempt and the track would change at all (X2). A change of
        /// buried lines alone is never refused.
        /// </summary>
        public static string SectionRefusal(EntityManager em, Entity segment, CrossSection section)
        {
            if (segment == Entity.Null || section == null || !StationQueries.Any(em)) return null;
            var platforms = StationQueries.PlatformsOn(em, segment);
            if (platforms.Count == 0) return null;
            CrossSection old = SegmentCrossSection.Read(em, segment);
            if (SameTrack(old, section)) return null;
            PlatformTrack track = StationQueries.Track(em, segment);
            track.Section = section;
            float clear = PlatformTrack.SwitchClear(section);
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            track.StartClear = math.max(clear, data.StartTrim);
            track.EndClear = math.max(clear, data.EndTrim);
            bool hasTrack = section.Network != TrackNetwork.Road;
            PlatformKind kind = PlatformTrack.KindOf(section);
            foreach (Entity e in platforms)
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (p.Exempt) return ExemptTrack;
                if (!hasTrack || float.IsNaN(PlatformGeometry.EdgeOffset(section, p.Side))) return PlatformOnTrack;
                if (kind != p.Kind) return KindUnderPlatform;
                PlatformPlan now = PlatformPlan.Check(track, p.From, p.To, p.Side, p.Width, p.Kind, track.SpeedKmh, StationQueries.OptionsOf(p));
                if (now.Refusal is PlatformJudgement j) return j.Judgement.Reason;
            }

            return null;
        }

        /// <summary>
        /// Why raising the speed trains pass a segment at to <paramref name="speedKmh"/> is refused (A8: a line's top speed,
        /// for the lines lane): a platform beside it becomes too narrow for that speed.
        /// </summary>
        public static string SpeedRefusal(EntityManager em, Entity segment, float speedKmh, bool mixedTraffic = false)
        {
            if (!StationQueries.Any(em)) return null;
            return StationQueries.TooNarrowAt(em, segment, speedKmh, mixedTraffic).Count > 0 ? PlatformPlan.TooNarrow : null;
        }

        /// <summary>Whether two sections lay the same track at the same speed (only buried lines or modules differ).</summary>
        public static bool SameTrack(CrossSection a, CrossSection b)
        {
            if (a == null || b == null) return ReferenceEquals(a, b);
            if (a.Id != b.Id || a.Lanes.Count != b.Lanes.Count || math.abs(a.SpeedLimit - b.SpeedLimit) > 1e-3f || a.TrackGaugeMm != b.TrackGaugeMm) return false;
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                if (!a.Lanes[i].Equals(b.Lanes[i])) return false;
            }

            return true;
        }

        public static readonly string PlatformOnTrack = Translations.Mark("A platform stands beside this track: remove the platform first.");
        public static readonly string JunctionAtPlatform = Translations.Mark("This would put a switch or a crossing at a platform: remove the platform first, or join further along.");
        public static readonly string ExemptTrack = Translations.Mark("The track under this station's platforms cannot be changed.");
        public static readonly string KindUnderPlatform = Translations.Mark("A platform stands beside this track: it cannot become another kind of track until the platform is removed.");
    }
}
