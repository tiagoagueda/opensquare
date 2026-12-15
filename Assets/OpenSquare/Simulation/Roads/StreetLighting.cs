using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The city's street lighting as the simulation reads it (issues #435, #1146):
    /// which roads have their lamps on (<see cref="CrossSection.Lamps"/>, saved
    /// per segment), gathered into a <see cref="StreetLightMap"/> that crime
    /// and walking at night read. A road with automatic lamps is lit only along
    /// the stretches <see cref="LampCoverage"/> gives (<see cref="LitSpans"/>):
    /// through built or zoned land, near junctions and in tunnels. They are worked
    /// out again only when the roads, the buildings, the zoning or the rules change,
    /// never every tick. The map is null while every road is lit, so a city that never
    /// turns a lamp off pays nothing. Landmark decks are lit by their own model and
    /// count as lit. The lamps drawn (<c>StreetLampPresenter</c>) read the same
    /// stretches, so the picture and the crime effect agree.
    /// </summary>
    public static class StreetLighting
    {
        static StreetLightMap s_Map;
        static (ulong world, uint version, int segments, long revisions, uint coverage) s_Key = (ulong.MaxValue, 0, 0, 0, 0);

        // The automatic roads' lit stretches, by segment, and what they were worked out from.
        static Dictionary<Entity, LampCoverage.LitSpan[]> s_Spans = new Dictionary<Entity, LampCoverage.LitSpan[]>();
        static (ulong world, uint roads, uint buildings, TerrainMap map, uint zoning, LampRules rules, IReadOnlyList<ZoneRules> zones) s_CoverageKey;
        static bool s_CoverageKnown;
        static uint s_CoverageVersion;

        // Where the town is: zoned land and buildings, by 32 m cell.
        static BuiltLand s_Land;
        static (ulong world, uint buildings, TerrainMap map, uint zoning, IReadOnlyList<ZoneRules> zones) s_LandKey;
        static bool s_LandKnown;

        /// <summary>Where the streets are lit, or null when every road is.</summary>
        public static StreetLightMap Map(EntityManager em)
        {
            uint coverage = CoverageVersion(em);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            long revisions = 0;
            for (int i = 0; i < segments.Length; i++) revisions += segments[i].Revision;
            var key = (em.World != null ? em.World.SequenceNumber : 0ul, RoadNetworkEditor.GetVersion(em), segments.Length, revisions, coverage);
            if (key == s_Key) return s_Map;
            s_Key = key;

            var map = new StreetLightMap();
            for (int i = 0; i < segments.Length; i++)
            {
                if (!em.HasComponent<RoadCrossSectionInfo>(entities[i])) continue;
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                if (section.Lanes.Count == 0 || section.Network != TrackNetwork.Road) continue;
                bool landmark = RoadNetworkEditor.IsLandmarkDeck(em, entities[i]);
                bool lit = section.Lit || landmark;
                // An automatic road is lit only along its lit stretches.
                LampCoverage.LitSpan[] spans = !landmark && section.LampsAuto ? SpansOf(entities[i]) : null;
                RoadSegment road = segments[i];
                int pieces = math.max(1, (int)math.ceil(road.Length / StreetLightMap.SampleMetres));
                for (int p = 0; p < pieces; p++)
                {
                    float3 a = road.Curve.Position((float)p / pieces), b = road.Curve.Position((float)(p + 1) / pieces);
                    bool here = lit && LampCoverage.Covers(spans, (p + 0.5f) / pieces);
                    map.AddStretch(a.x, a.z, b.x, b.z, road.Length / pieces, here);
                }
            }

            s_Map = map.AnyUnlit ? map : null;
            return s_Map;
        }

        /// <summary>How dark the streets around a place are, 0 to 1, for crime (<c>CrimeSession.Darkness</c>'s stand-in); null when every road is lit.</summary>
        public static System.Func<float, float, float> Darkness(EntityManager em)
        {
            StreetLightMap map = Map(em);
            return map == null ? null : map.Darkness;
        }

        /// <summary>
        /// A number that changes when an automatic road's lit stretches change (issue #1146): views that
        /// draw the lamps rebuild then. Brings the stretches up to date first, which works them out again
        /// only when the roads, the buildings, the zoning or the rules changed.
        /// </summary>
        public static uint CoverageVersion(EntityManager em)
        {
            Refresh(em);
            return s_CoverageVersion;
        }

        /// <summary>
        /// Where a segment's street lamps stand, as fractions of its curve (0 at its start, 1 at its end):
        /// null when the road is as built the whole way (lamps the whole way, or none: read
        /// <see cref="CrossSection.Lit"/>), the lit stretches of a road with automatic lamps otherwise.
        /// </summary>
        public static IReadOnlyList<LampCoverage.LitSpan> LitSpans(EntityManager em, Entity segment)
        {
            Refresh(em);
            return SpansOf(segment);
        }

        /// <summary>The share of a segment its lamps light, 0 to 1: 1 for a road lit the whole way (or dark: then it has no lamps to share).</summary>
        public static float LitShare(EntityManager em, Entity segment) => LampCoverage.LitShare(LitSpans(em, segment));

        static LampCoverage.LitSpan[] SpansOf(Entity segment) => s_Spans.TryGetValue(segment, out LampCoverage.LitSpan[] spans) ? spans : null;

        /// <summary>Works out every automatic road's lit stretches again when what they depend on changed.</summary>
        static void Refresh(EntityManager em)
        {
            ulong world = em.World != null ? em.World.SequenceNumber : 0ul;
            TerrainMap map = MapSession.Current;
            CategoryLayer zoning = map?.Zoning;
            uint buildings = BuildingPlacement.Version(em);
            LampRules rules = LampRules.InForce;
            var key = (world, RoadNetworkEditor.GetVersion(em), buildings, map, zoning?.Revision ?? 0u, rules, ZoneCatalog.Zones);
            if (s_CoverageKnown && key == s_CoverageKey) return;
            bool otherWorld = !s_CoverageKnown || s_CoverageKey.world != world;
            s_CoverageKey = key;
            s_CoverageKnown = true;

            BuiltLand land = Land(em, world, buildings, map, zoning);
            var next = new Dictionary<Entity, LampCoverage.LitSpan[]>();
            bool changed = otherWorld;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadCrossSectionInfo>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            using (NativeArray<RoadCrossSectionInfo> infos = q.ToComponentDataArray<RoadCrossSectionInfo>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    if (infos[i].Lamps != LampChoice.Auto) continue;
                    Entity entity = entities[i];
                    CrossSection section = SegmentCrossSection.Read(em, entity);
                    if (!section.LampsAuto || RoadNetworkEditor.IsLandmarkDeck(em, entity)) continue;
                    LampCoverage.LitSpan[] spans = Compute(em, segments[i], land, rules.JunctionReach);
                    next[entity] = spans;
                    if (!changed && (!s_Spans.TryGetValue(entity, out LampCoverage.LitSpan[] was) || !LampCoverage.Same(was, spans))) changed = true;
                }
            }

            if (next.Count != s_Spans.Count) changed = true;
            s_Spans = next;
            if (changed) s_CoverageVersion++;
        }

        /// <summary>One automatic road's lit stretches: near built or zoned land, within the junction reach of a junction end, and in its tunnel.</summary>
        static LampCoverage.LitSpan[] Compute(EntityManager em, RoadSegment road, BuiltLand land, float reach)
        {
            // A tunnelled piece is lit the whole way, its portals and approach included: the tunnel's own lights
            // inside (the lamps drawn stop at the portal), lamps on the ramps. Read from the road alone, not the
            // ground over it, so a change of ground never changes the answer behind the simulation's back.
            System.Func<float, bool> inTunnel = road.Vertical.Tunnels() ? _ => true : (System.Func<float, bool>)null;

            return LampCoverage.Lit(road.Length, t =>
            {
                float3 p = road.Curve.Position(t);
                return (p.x, p.z);
            }, IsJunction(em, road.Start), IsJunction(em, road.End), inTunnel, land, reach);
        }

        /// <summary>A junction, for the lamps: a node where three roads or more meet (an interchange's slip roads too).</summary>
        static bool IsJunction(EntityManager em, Entity node) =>
            em.Exists(node) && em.HasBuffer<NodeSegment>(node) && em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length >= 3;

        /// <summary>
        /// Where the town is (<see cref="BuiltLand"/>): every cell of a zone that allows buildings, other than
        /// farmland, woodland and reserves, and every building's footprint other than a farm's. Kept until the
        /// buildings or the zoning change.
        /// </summary>
        static BuiltLand Land(EntityManager em, ulong world, uint buildings, TerrainMap map, CategoryLayer zoning)
        {
            var key = (world, buildings, map, zoning?.Revision ?? 0u, ZoneCatalog.Zones);
            if (s_LandKnown && key == s_LandKey && s_Land != null) return s_Land;
            s_LandKey = key;
            s_LandKnown = true;

            var town = new bool[256];
            for (int v = 1; v < town.Length; v++) town[v] = IsTown(ZoneCatalog.FromValue((byte)v));

            var land = new BuiltLand();
            if (zoning != null)
            {
                foreach (KeyValuePair<int2, byte[]> tile in zoning.Overrides)
                {
                    byte[] cells = tile.Value;
                    for (int index = 0; index < cells.Length; index++)
                    {
                        byte value = cells[index];
                        if (value == CategoryLayer.NotOverridden || !town[value]) continue;
                        int i = (tile.Key.x << HeightTile.Shift) + (index & HeightTile.Mask);
                        int j = (tile.Key.y << HeightTile.Shift) + (index >> HeightTile.Shift);
                        float2 p = zoning.CellPosition(0, i, j);
                        land.AddPoint(p.x, p.y);
                    }
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> all = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                for (int i = 0; i < all.Length; i++)
                {
                    Building b = all[i];
                    if (b.Zone != ZoningMap.NotZoned && !town[b.Zone]) continue; // a farm's barns and sheds
                    float r = math.length(b.Footprint.HalfSize);
                    float2 c = b.Footprint.Centre;
                    land.AddArea(c.x - r, c.y - r, c.x + r, c.y + r);
                }
            }

            s_Land = land;
            return land;
        }

        /// <summary>Whether a zone makes town for the lamps: it allows buildings and is not farmland, woodland or a reserve.</summary>
        static bool IsTown(ZoneRules zone) =>
            zone != null && zone.AllowsBuildings && zone.Group != "agricultural" && zone.Group != "natural" && zone.Group != "protected";

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Map = null;
            s_Key = (ulong.MaxValue, 0, 0, 0, 0);
            s_Spans = new Dictionary<Entity, LampCoverage.LitSpan[]>();
            s_CoverageKey = default;
            s_CoverageKnown = false;
            s_CoverageVersion = 0;
            s_Land = null;
            s_LandKey = default;
            s_LandKnown = false;
        }
    }
}
