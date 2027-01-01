using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What the player set at one junction, copied before its roads are taken up (#1653): its settings, right of way,
    /// crossings and stop lines, signal stages, lane connections and turn bans.
    /// </summary>
    sealed class JunctionCopy
    {
        /// <summary>Which of a copy's settings found a place; all of them, or some were lost.</summary>
        public sealed class Kept
        {
            public bool Junction;
            public bool[] Arms, Movements, Rules;

            public bool All => Junction && System.Array.TrueForAll(Arms, k => k) && System.Array.TrueForAll(Movements, k => k) && System.Array.TrueForAll(Rules, k => k);
        }

        JunctionSettings m_Settings = JunctionSettings.Auto;
        List<JunctionArmSetting> m_Arms = new List<JunctionArmSetting>();
        List<JunctionSignalStage> m_Stages = new List<JunctionSignalStage>();
        List<JunctionStageMovement> m_Movements = new List<JunctionStageMovement>();
        List<JunctionLaneRule> m_Rules = new List<JunctionLaneRule>();

        /// <summary>Whether the player set anything there.</summary>
        public bool Any => !m_Settings.IsAuto || m_Arms.Count > 0 || m_Stages.Count > 0 || m_Rules.Count > 0;

        /// <summary>The settings at <paramref name="node"/> for the roads that meet it, and those in <paramref name="gone"/>.</summary>
        public static JunctionCopy Of(EntityManager em, Entity node, HashSet<Entity> gone = null)
        {
            var roads = gone != null ? new HashSet<Entity>(gone) : new HashSet<Entity>();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true)) roads.Add(s.Segment);
            var copy = new JunctionCopy { m_Settings = JunctionEditor.Get(em, node) };
            Read(em, node, copy.m_Arms, a => roads.Contains(a.Segment));
            Read(em, node, copy.m_Stages, s => true);
            Read(em, node, copy.m_Movements, m => m.Stage < copy.m_Stages.Count && roads.Contains(m.From) && roads.Contains(m.To));
            Read(em, node, copy.m_Rules, r => (r.FromSegment == Entity.Null || roads.Contains(r.FromSegment)) && (r.ToSegment == Entity.Null || roads.Contains(r.ToSegment)));
            return copy;
        }

        static void Read<T>(EntityManager em, Entity node, List<T> into, System.Predicate<T> wanted) where T : unmanaged, IBufferElementData
        {
            if (!em.HasBuffer<T>(node)) return;
            foreach (T element in em.GetBuffer<T>(node, isReadOnly: true))
            {
                if (wanted(element)) into.Add(element);
            }
        }

        /// <summary>For <see cref="Onto"/>, over one junction or several.</summary>
        public Kept Keeping() => new Kept
        {
            Junction = m_Settings.IsAuto && m_Stages.Count == 0,
            Arms = new bool[m_Arms.Count], Movements = new bool[m_Movements.Count], Rules = new bool[m_Rules.Count],
        };

        /// <summary>The settings once its roads were laid again; those with no road or lane in their place are left out.</summary>
        public JunctionCopy Onto(IReadOnlyList<RelaidRoad> relaid, Kept kept = null)
        {
            if (kept != null) kept.Junction = true;
            return new JunctionCopy
            {
                m_Settings = m_Settings,
                m_Arms = JunctionCarryOver.ArmsOnto(m_Arms, relaid, kept?.Arms),
                m_Stages = m_Stages,
                m_Movements = JunctionCarryOver.StageMovementsOnto(m_Movements, relaid, kept?.Movements),
                m_Rules = JunctionCarryOver.LaneRulesOnto(m_Rules, relaid, kept?.Rules),
            };
        }

        /// <summary>Makes these the junction's settings. The caller commits the node.</summary>
        public void PutOn(EntityManager em, Entity node)
        {
            if (!m_Settings.IsAuto)
            {
                var settings = new RoadJunctionSettings { Settings = m_Settings };
                if (em.HasComponent<RoadJunctionSettings>(node)) em.SetComponentData(node, settings);
                else em.AddComponentData(node, settings);
            }
            else if (em.HasComponent<RoadJunctionSettings>(node))
            {
                em.RemoveComponent<RoadJunctionSettings>(node);
            }

            Put(em, node, m_Arms);
            Put(em, node, m_Stages);
            Put(em, node, m_Movements);
            Put(em, node, m_Rules);
        }

        static void Put<T>(EntityManager em, Entity node, List<T> list) where T : unmanaged, IBufferElementData
        {
            if (list.Count == 0)
            {
                if (em.HasBuffer<T>(node)) em.RemoveComponent<T>(node);
                return;
            }

            DynamicBuffer<T> buffer = em.HasBuffer<T>(node) ? em.GetBuffer<T>(node) : em.AddBuffer<T>(node);
            buffer.Clear();
            foreach (T element in list) buffer.Add(element);
        }
    }

    /// <summary>
    /// The junctions of roads that are taken up and laid again (#1653, <see cref="Stations.IslandBuilds"/>): what the player
    /// set there names the roads by their entities, so it is handed to the road laid in each one's place. Note the roads
    /// before they go (<see cref="Of"/>), say what was laid for each (<see cref="Laid"/>), then <see cref="GiveBack"/>.
    /// A new road is one's place at a junction when it meets it there and leaves it the same way; where that is not
    /// one road for one, the settings of those roads go. A junction that went with its roads gets its settings back when
    /// the new ones make it again in the same place.
    /// </summary>
    public sealed class RelaidJunctions
    {
        /// <summary>A junction this near where one stood is that one again, m.</summary>
        const float SamePlace = 0.3f;

        /// <summary>The cosine of the most a road may turn at its junction and still be the one in the old one's place.</summary>
        const float SameWay = 0.7f;

        sealed class Road
        {
            public Entity Entity;
            public RoadSegment Data;
            public CrossSection Section;
            public IReadOnlyList<Entity> Laid;
        }

        readonly List<Road> m_Roads = new List<Road>();
        readonly List<(Entity node, float3 at, JunctionCopy copy)> m_Junctions = new List<(Entity, float3, JunctionCopy)>();

        /// <summary>Notes <paramref name="roads"/>, still built, and the junctions at their ends where the player set something.</summary>
        public static RelaidJunctions Of(EntityManager em, IEnumerable<Entity> roads)
        {
            var noted = new RelaidJunctions();
            var seen = new HashSet<Entity>();
            foreach (Entity e in roads)
            {
                if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(e);
                noted.m_Roads.Add(new Road { Entity = e, Data = data, Section = SegmentCrossSection.Read(em, e) });
                foreach (Entity node in new[] { data.Start, data.End })
                {
                    if (!seen.Add(node)) continue;
                    JunctionCopy copy = JunctionCopy.Of(em, node);
                    if (copy.Any) noted.m_Junctions.Add((node, em.GetComponentData<RoadNode>(node).Position, copy));
                }
            }

            return noted;
        }

        /// <summary>What was laid in the place of <paramref name="road"/>; nothing when this is not said.</summary>
        public void Laid(Entity road, IReadOnlyList<Entity> laid)
        {
            foreach (Road r in m_Roads)
            {
                if (r.Entity == road) r.Laid = laid;
            }
        }

        /// <summary>Hands the settings to the new roads. No setting at these junctions names a road that is gone afterwards.</summary>
        public void GiveBack(EntityManager em)
        {
            if (m_Junctions.Count == 0) return;
            var gone = new HashSet<Entity>();
            foreach (Road road in m_Roads) gone.Add(road.Entity);
            var changed = new HashSet<Entity>();
            foreach ((Entity node, float3 at, JunctionCopy copy) in m_Junctions)
            {
                // Where it still stands its settings are read again: the new roads may have split others that meet there.
                bool stands = em.Exists(node);
                Entity now = stands ? node : NodeAgain(em, node, at);
                if (now == Entity.Null) continue;
                (stands ? JunctionCopy.Of(em, node, gone) : copy).Onto(PlacesAt(em, node, now)).PutOn(em, now);
                changed.Add(now);
            }

            if (changed.Count > 0) RoadNetworkEditor.Touch(em, changed);
        }

        /// <summary>For each road that met <paramref name="node"/>, the one in its place at <paramref name="now"/>, that junction or the one made again there.</summary>
        List<RelaidRoad> PlacesAt(EntityManager em, Entity node, Entity now)
        {
            var places = new List<RelaidRoad>();
            foreach (Road road in m_Roads)
            {
                bool starts = road.Data.Start == node, ends = road.Data.End == node;
                if (!starts && !ends) continue;
                var place = new RelaidRoad { Road = road.Entity };
                if (starts != ends && road.Laid != null)
                {
                    int found = 0;
                    float2 way = math.normalizesafe(RoadGeometry.ArmDirection(road.Data.Curve, starts).xz);
                    foreach (Entity e in road.Laid)
                    {
                        if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                        RoadSegment s = em.GetComponentData<RoadSegment>(e);
                        if ((s.Start == now) == (s.End == now)) continue;
                        bool startsNow = s.Start == now;
                        if (math.dot(way, math.normalizesafe(RoadGeometry.ArmDirection(s.Curve, startsNow).xz)) < SameWay) continue;
                        found++;
                        place.Piece = e;
                        place.Lanes = JunctionCarryOver.LanesOnto(road.Section, SegmentCrossSection.Read(em, e), turned: startsNow != starts);
                    }

                    if (found > 1) place.Piece = Entity.Null; // two roads for one: neither is it
                }

                places.Add(place);
            }

            for (int i = 0; i < places.Count; i++)
            {
                Entity piece = places[i].Piece;
                if (piece == Entity.Null || places.FindAll(p => p.Piece == piece).Count < 2) continue;
                for (int k = i; k < places.Count; k++)
                {
                    if (places[k].Piece == piece) places[k] = new RelaidRoad { Road = places[k].Road }; // one road for two: it is neither
                }
            }

            return places;
        }

        /// <summary>The node the new roads made where <paramref name="node"/> stood, or null.</summary>
        Entity NodeAgain(EntityManager em, Entity node, float3 at)
        {
            foreach (Road road in m_Roads)
            {
                if (road.Laid == null || road.Data.Start != node && road.Data.End != node) continue;
                foreach (Entity e in road.Laid)
                {
                    if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    if (math.distance(em.GetComponentData<RoadNode>(s.Start).Position.xz, at.xz) <= SamePlace) return s.Start;
                    if (math.distance(em.GetComponentData<RoadNode>(s.End).Position.xz, at.xz) <= SamePlace) return s.End;
                }
            }

            return Entity.Null;
        }
    }
}
