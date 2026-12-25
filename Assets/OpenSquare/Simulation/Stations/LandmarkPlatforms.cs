using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// A landmark moved with the platforms on its decks (#1524). A move takes its decks out and puts them in again where
    /// it now stands, which would take the platforms beside them; a player's own refuses the move
    /// (<see cref="PlatformGuard.DeckRemovalRefusal"/>), the landmark's (exempt, X1) go with it: taken off the track before
    /// the decks go (<see cref="TakeOff"/>) and put back beside the same deck, as far along it, once they stand again
    /// (<see cref="PutBack"/>). They stay the same platforms, so their station, its name and the lines calling there stay.
    /// </summary>
    public sealed class LandmarkPlatforms
    {
        /// <summary>How far from the deck's line a platform's ends may land and still stand beside it, m.</summary>
        const float Tolerance = 2f;

        struct Carried
        {
            public Entity Platform;
            public byte Deck;
            /// <summary>Its ends (From, To) on the track's line, before the move.</summary>
            public float3 From, To;
            public float OldFrom;
        }

        readonly List<Carried> m_Platforms = new List<Carried>();
        readonly List<Entity> m_Parts = new List<Entity>();
        readonly float3 m_From;
        readonly float m_FromYaw;
        readonly int m_AssetId;

        LandmarkPlatforms(int assetId, float3 from, float fromYaw)
        {
            m_AssetId = assetId;
            m_From = from;
            m_FromYaw = fromYaw;
        }

        /// <summary>
        /// Takes the platforms beside the decks of placed asset <paramref name="assetId"/> off their track, so its removal
        /// leaves them; the asset stands at <paramref name="origin"/> (its base's height) turned <paramref name="yaw"/>
        /// degrees. The parts on them go with them, and the rest of a station whose platforms all do.
        /// </summary>
        public static LandmarkPlatforms TakeOff(EntityManager em, int assetId, float3 origin, float yaw)
        {
            var taken = new LandmarkPlatforms(assetId, origin, yaw);
            if (!StationQueries.Any(em)) return taken;
            var mine = new HashSet<Entity>();
            foreach (Entity e in StationQueries.Platforms(em))
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (p.Segment == Entity.Null || !em.Exists(p.Segment) || !em.HasComponent<LandmarkDeck>(p.Segment)) continue;
                LandmarkDeck deck = em.GetComponentData<LandmarkDeck>(p.Segment);
                if (deck.AssetId != assetId) continue;
                Bezier3 curve = em.GetComponentData<RoadSegment>(p.Segment).Curve;
                var arc = new ArcLength(curve);
                taken.m_Platforms.Add(new Carried
                {
                    Platform = e, Deck = deck.Deck, From = curve.Position(arc.TAt(p.From)), To = curve.Position(arc.TAt(p.To)), OldFrom = p.From,
                });
                mine.Add(e);
                p.Segment = Entity.Null;
                em.SetComponentData(e, p);
            }

            var stations = new List<Entity>();
            foreach (Carried c in taken.m_Platforms)
            {
                Entity station = em.GetComponentData<Platform>(c.Platform).Station;
                if (stations.Contains(station)) continue;
                stations.Add(station);
                bool whole = StationQueries.PlatformsOf(em, station).TrueForAll(mine.Contains);
                foreach (Entity part in StationQueries.PartsOf(em, station))
                {
                    Entity on = em.GetComponentData<StationPart>(part).Platform;
                    if (on == Entity.Null ? whole : mine.Contains(on)) taken.m_Parts.Add(part);
                }
            }

            return taken;
        }

        /// <summary>
        /// Puts the platforms taken off beside the decks built again, the landmark now at <paramref name="origin"/> turned
        /// <paramref name="yaw"/> degrees, with their parts. One whose stretch of deck is no longer there (the deck cut off
        /// at the map's edge or where it runs into a hillside) goes. Returns how many stand again.
        /// </summary>
        public int PutBack(EntityManager em, float3 origin, float yaw)
        {
            if (m_Platforms.Count == 0) return 0;
            var turn = new PresetPose(origin.x, origin.z, yaw - m_FromYaw, false);
            float turned = math.radians(yaw - m_FromYaw);
            float3 Moved(float3 p)
            {
                float2 at = turn.Apply(p.x - m_From.x, p.z - m_From.z);
                return new float3(at.x, p.y - m_From.y + origin.y, at.y);
            }

            foreach (Entity part in m_Parts)
            {
                StationPart sp = em.GetComponentData<StationPart>(part);
                sp.Position = Moved(sp.Position);
                sp.Yaw += turned;
                em.SetComponentData(part, sp);
            }

            var lost = new List<Entity>();
            int put = 0;
            foreach (Carried c in m_Platforms)
            {
                if (!Land(em, c, Moved(c.From), Moved(c.To))) lost.Add(c.Platform);
                else put++;
            }

            foreach (Entity platform in lost) StationEditor.RemovePlatform(em, platform);
            StationPartPlacer.Touch();
            TransportEditor.Bump(em);
            return put;
        }

        bool Land(EntityManager em, in Carried c, float3 from, float3 to)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> segments = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestFar = Tolerance, tFrom = 0f, tTo = 0f;
            ulong bestId = 0;
            foreach (Entity s in segments)
            {
                LandmarkDeck deck = em.GetComponentData<LandmarkDeck>(s);
                if (deck.AssetId != m_AssetId || deck.Deck != c.Deck) continue;
                Bezier3 curve = em.GetComponentData<RoadSegment>(s).Curve;
                float a = curve.ClosestT(from), b = curve.ClosestT(to);
                float far = math.max(math.distance(curve.Position(a).xz, from.xz), math.distance(curve.Position(b).xz, to.xz));
                ulong id = PersistentIds.Of(em, s);
                if (far > bestFar || (far == bestFar && best != Entity.Null && id >= bestId)) continue;
                best = s;
                bestFar = far;
                bestId = id;
                tFrom = a;
                tTo = b;
            }

            if (best == Entity.Null) return false;
            Bezier3 track = em.GetComponentData<RoadSegment>(best).Curve;
            float raised = track.Position(tFrom).y - from.y; // the ground under the landmark may have changed since its decks were built
            var arc = new ArcLength(track);
            float mFrom = arc.DistanceAt(tFrom), mTo = arc.DistanceAt(tTo);
            Platform p = em.GetComponentData<Platform>(c.Platform);
            PresetFit.Span(mFrom, mTo, p.Side, out p.From, out p.To, out int side, out bool reversed);
            p.Side = (sbyte)side;
            p.Segment = best;
            em.SetComponentData(c.Platform, p);
            foreach (Entity part in m_Parts)
            {
                StationPart sp = em.GetComponentData<StationPart>(part);
                if (sp.Platform != c.Platform) continue;
                sp.Position.y += raised;
                em.SetComponentData(part, sp);
                if (!StationPartKinds.IsAlongPlatform(sp.Kind)) continue;
                float a = PresetFit.OnSegment(sp.From - c.OldFrom, p.From, p.To, reversed), b = PresetFit.OnSegment(sp.To - c.OldFrom, p.From, p.To, reversed);
                sp.From = math.min(a, b);
                sp.To = math.max(a, b);
                em.SetComponentData(part, sp);
            }

            StationBoxes.Fit(em, c.Platform);
            return true;
        }
    }
}
