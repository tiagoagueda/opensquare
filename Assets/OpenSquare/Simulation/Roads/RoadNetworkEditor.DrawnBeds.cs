using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The beds of imported motorways and trunk roads where they are drawn beside their own line (#1205, #1207,
    /// <see cref="MotorwayRibbons.DrawnBeds"/>): graded once, after the import's last road stands, as only then it is known which
    /// roads meet where. All other roads' and railways' ground stays as it is.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// The cross-section of a road that is laid as a ribbon (an imported motorway or trunk road, <see cref="MotorwayRibbons"/>), or of
        /// a landmark's deck such roads are led to; null for any other.
        /// </summary>
        public static CrossSection RibbonSection(EntityManager em, Entity segment)
        {
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (IsLandmarkDeck(em, segment)) return MotorwayRibbons.IsTwoWayDeck(section) ? section : null;
            return section.Id == OsmStreetSections.Id && (MotorwayForks.OneWayCarriageway(section, out _, out _) || MotorwayRibbons.IsTwoWay(section)) &&
                   !RoundaboutDesign.IsRing(section) ? section : null;
        }

        /// <summary>Fills in where a road laid as a ribbon lies; its nodes' numbers are the caller's.</summary>
        public static void FillRibbonRoad(EntityManager em, MotorwayRibbonLayout.Road road, in RoadSegment data, CrossSection section)
        {
            road.StartAt = em.GetComponentData<RoadNode>(data.Start).Position;
            road.EndAt = em.GetComponentData<RoadNode>(data.End).Position;
            bool landmark = section.Id != OsmStreetSections.Id;
            road.Piece = new MotorwayRibbons.Piece
            {
                Fixed = landmark,
                Curve = data.Curve, Length = math.max(0.1f, data.Length), Section = section, OffGround = landmark || data.Vertical.Elevates() || data.Vertical.Tunnels(),
                Deck = landmark || data.Vertical.Elevates(), StartTrim = data.StartTrim, EndTrim = data.EndTrim,
            };
        }

        /// <summary>Grades the ground under the imported motorways and trunk roads where they are drawn beyond their beds. Returns the stretches graded.</summary>
        public static int GradeDrawnBeds(EntityManager em)
        {
            if (!MapSession.HasMap) return 0;
            TerrainMap map = MapSession.Current;
            var all = new List<Entity>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++) all.Add(entities[i]);
            }

            all.Sort((a, b) => CompareOrder(em, a, b));
            // Numbered in their lasting order, the same on every machine.
            var numbers = new Dictionary<Entity, long>();
            long Number(Entity node)
            {
                if (!numbers.TryGetValue(node, out long number)) numbers[node] = number = numbers.Count;
                return number;
            }

            var layout = new MotorwayRibbonLayout { Side = GameSetup.Current?.TrafficSides.Road ?? TrafficSide.Right };
            var others = new List<long>();
            var laid = new List<int>();
            layout.Begin();
            for (int i = 0; i < all.Count; i++)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(all[i]);
                CrossSection section = RibbonSection(em, all[i]);
                if (section == null)
                {
                    others.Add(Number(data.Start));
                    others.Add(Number(data.End));
                    continue;
                }

                layout.Add(i, data.Revision, out MotorwayRibbonLayout.Road road);
                road.Start = Number(data.Start);
                road.End = Number(data.End);
                FillRibbonRoad(em, road, data, section);
                laid.Add(i);
            }

            if (laid.Count == 0 || !layout.Read()) return 0;
            layout.Lay(others);
            // All laid at once, so in one network.
            MotorwayRibbons ribbons = null;
            var segmentOf = new Dictionary<int, Entity>();
            foreach (int i in laid)
            {
                if (layout.TryRoad(i, out MotorwayRibbons owner, out int piece)) segmentOf[piece] = all[i];
                ribbons ??= owner;
            }

            if (ribbons == null) return 0;
            // Every height read before any ground is moved; each bed then keeps off the others.
            List<MotorwayRibbons.DrawnBed> beds = ribbons.DrawnBeds();
            var strips = new List<KeptBeds.Strip>(beds.Count);
            foreach (MotorwayRibbons.DrawnBed bed in beds)
            {
                strips.Add(bed.Strip((x, z) => map.HeightAt(new float2(x, z)), ribbons.Pieces[bed.Piece].Section.Link));
            }

            var grid = new RoadSpatialGrid();
            for (int b = 0; b < strips.Count; b++)
            {
                float4 box = BoxOf(strips[b], strips[b].HalfWidth + Terraformer.MaxEmbankmentWidth);
                grid.Add(b, box.x, box.y, box.z, box.w);
            }

            var found = new List<int>();
            var near = new List<KeptBeds.Strip>();
            for (int b = 0; b < beds.Count; b++)
            {
                KeptBeds.Strip strip = strips[b];
                float4 box = BoxOf(strip, strip.HalfWidth);
                found.Clear();
                near.Clear();
                grid.Query(box.x, box.y, box.z, box.w, found);
                foreach (int other in found)
                {
                    if (beds[other].Piece != beds[b].Piece) near.Add(strips[other]);
                }

                KeptBeds keep = KeptBeside(em, strip, near, segmentOf[beds[b].Piece], all: true);
                GradeDrawnBed(map, strip, keep);
            }

            return beds.Count;
        }

        /// <summary>
        /// Grades one such bed beside what <paramref name="keep"/> holds. A bridge's ends stand on the banks, so the bed's
        /// slopes fall towards the water: they never fill it, nor the ground under the bridge.
        /// </summary>
        public static void GradeDrawnBed(TerrainMap map, KeptBeds.Strip strip, KeptBeds keep)
        {
            keep.Wet = (x, z) => map.IsWater(new float2(x, z));
            var line = new float3[strip.X.Length];
            for (int k = 0; k < line.Length; k++) line[k] = new float3(strip.X[k], strip.Y[k], strip.Z[k]);
            RoadGrading.GradeProfile(map, line, null, strip.HalfWidth, TerraformContext.ScenarioEditor, apply: true, keep: keep);
        }
    }
}
