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

        /// <summary>A stretch of road to grade where it is drawn: its bed, and the lasting key (<see cref="OrderKey"/>) of the road it belongs to.</summary>
        public sealed class DrawnStrip
        {
            public KeptBeds.Strip Bed;
            public ulong Road;
        }

        /// <summary>The side of the squares <see cref="PlanDrawnBeds"/> orders its stretches by, metres: those graded at once lie together.</summary>
        const float DrawnTile = 256f;

        /// <summary>How many stretches are graded at once when all of them are.</summary>
        public const int DrawnAtOnce = 60;

        /// <summary>Grades the ground under the imported motorways and trunk roads where they are drawn beyond their beds, all in one go. Returns the stretches graded.</summary>
        public static int GradeDrawnBeds(EntityManager em)
        {
            List<DrawnStrip> strips = PlanDrawnBeds(em);
            for (int from = 0; from < strips.Count; from += DrawnAtOnce)
            {
                GradeDrawnBeds(em, strips.GetRange(from, math.min(DrawnAtOnce, strips.Count - from)), strips);
            }

            return strips.Count;
        }

        /// <summary>
        /// The stretches of imported motorway and trunk road drawn beyond their beds, with the height of the ground on each
        /// road's own line, neighbours together. To call once all the import's roads stand, and before any of these is graded.
        /// </summary>
        public static List<DrawnStrip> PlanDrawnBeds(EntityManager em)
        {
            var strips = new List<DrawnStrip>();
            if (!MapSession.HasMap) return strips;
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

            if (laid.Count == 0 || !layout.Read()) return strips;
            layout.Lay(others);
            // All laid at once, so in one network.
            MotorwayRibbons ribbons = null;
            var segmentOf = new Dictionary<int, Entity>();
            foreach (int i in laid)
            {
                if (layout.TryRoad(i, out MotorwayRibbons owner, out int piece)) segmentOf[piece] = all[i];
                ribbons ??= owner;
            }

            if (ribbons == null) return strips;
            // Every height read before any ground is moved; each bed then keeps off the others.
            foreach (MotorwayRibbons.DrawnBed bed in ribbons.DrawnBeds())
            {
                KeptBeds.Strip strip = bed.Strip((x, z) => map.HeightAt(new float2(x, z)), ribbons.Pieces[bed.Piece].Section.Link);
                strips.Add(new DrawnStrip { Bed = strip.Thinned(), Road = OrderKey(em, segmentOf[bed.Piece]) });
            }

            foreach (int i in laid) AddOpenStretches(em, map, all[i], strips);
            return Together(strips);
        }

        /// <summary>How far off the ground an elevated road's stretch on its embankment or in its cutting may be and not be graded again, metres.</summary>
        const float OpenStretchOff = 0.25f;

        /// <summary>
        /// The stretches of an elevated or tunnelled road off its spans and out of its tunnels (<see cref="StripsOf"/>) whose ground is
        /// not at its height, graded again with the drawn beds (#1238). Its own grading was done when it was built, and what came
        /// after could leave it standing in the air or under the ground: the beds of the roads beside it graded later, or a stretch
        /// on its spans then that is not now. Graded last, beside the others as they stand, it lies on its embankment again.
        /// </summary>
        static void AddOpenStretches(EntityManager em, TerrainMap map, Entity segment, List<DrawnStrip> strips)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            // A road between retaining walls (#571) keeps them: graded with slopes, its cutting would open up behind them.
            if (!data.Vertical.Elevates() || IsLandmarkDeck(em, segment) || em.HasComponent<SharedStructure>(segment) || IsWalled(em, segment)) return;
            if (!em.HasComponent<RoadCrossSectionInfo>(segment)) return;
            foreach (KeptBeds.Strip strip in StripsOf(em, segment, data, em.GetComponentData<RoadCrossSectionInfo>(segment).HalfWidth))
            {
                if (!strip.Deck && StandsOffTheGround(map, strip)) strips.Add(new DrawnStrip { Bed = strip.Thinned(), Road = OrderKey(em, segment) });
            }
        }

        static bool StandsOffTheGround(TerrainMap map, KeptBeds.Strip strip)
        {
            for (int k = 0; k < strip.X.Length; k++)
            {
                if (math.abs(map.HeightAt(new float2(strip.X[k], strip.Z[k])) - strip.Y[k]) > OpenStretchOff) return true;
            }

            return false;
        }

        /// <summary>The stretches by the square of the map their middle lies in, row by row, else in their order.</summary>
        static List<DrawnStrip> Together(List<DrawnStrip> strips)
        {
            var keys = new List<(int z, int x, int i)>(strips.Count);
            for (int i = 0; i < strips.Count; i++)
            {
                KeptBeds.Strip bed = strips[i].Bed;
                int middle = bed.X.Length / 2;
                keys.Add(((int)math.floor(bed.Z[middle] / DrawnTile), (int)math.floor(bed.X[middle] / DrawnTile), i));
            }

            keys.Sort();
            var sorted = new List<DrawnStrip>(strips.Count);
            foreach ((int _, int _, int i) in keys) sorted.Add(strips[i]);
            return sorted;
        }

        /// <summary>The stretches of <paramref name="all"/> whose beds or slopes may meet those of <paramref name="strips"/>, in order and those included.</summary>
        public static List<DrawnStrip> DrawnBeside(IReadOnlyList<DrawnStrip> all, IReadOnlyList<DrawnStrip> strips)
        {
            var grid = new RoadSpatialGrid();
            for (int b = 0; b < strips.Count; b++)
            {
                float4 box = BoxOf(strips[b].Bed, strips[b].Bed.HalfWidth + Terraformer.MaxEmbankmentWidth + KeptBeds.Margin);
                grid.Add(b, box.x, box.y, box.z, box.w);
            }

            var beside = new List<DrawnStrip>();
            var found = new List<int>();
            foreach (DrawnStrip strip in all)
            {
                float4 box = BoxOf(strip.Bed, strip.Bed.HalfWidth);
                found.Clear();
                grid.Query(box.x, box.y, box.z, box.w, found);
                if (found.Count > 0) beside.Add(strip);
            }

            return beside;
        }

        /// <summary>
        /// Grades some of the planned stretches (<see cref="PlanDrawnBeds"/>) and commits the ground once, beside the roads that
        /// stand and the other stretches in <paramref name="beside"/> (theirs included or not). Reads nothing but the network and the ground,
        /// so every machine given the same stretches does the same.
        /// </summary>
        public static void GradeDrawnBeds(EntityManager em, IReadOnlyList<DrawnStrip> strips, IReadOnlyList<DrawnStrip> beside)
        {
            if (!MapSession.HasMap || strips.Count == 0) return;
            TerrainMap map = MapSession.Current;
            long clock = ImportPhases.Start();
            List<DrawnStrip> others = DrawnBeside(beside, strips);
            var grid = new RoadSpatialGrid();
            for (int b = 0; b < others.Count; b++)
            {
                float4 box = BoxOf(others[b].Bed, others[b].Bed.HalfWidth);
                grid.Add(b, box.x, box.y, box.z, box.w);
            }

            var read = new Dictionary<Entity, List<KeptBeds.Strip>>();
            var beds = new List<Terraformer.Bed>(strips.Count);
            var found = new List<int>();
            var near = new List<KeptBeds.Strip>();
            foreach (DrawnStrip strip in strips)
            {
                float4 box = BoxOf(strip.Bed, strip.Bed.HalfWidth + Terraformer.MaxEmbankmentWidth + KeptBeds.Margin);
                found.Clear();
                near.Clear();
                grid.Query(box.x, box.y, box.z, box.w, found);
                found.Sort();
                foreach (int other in found)
                {
                    if (others[other].Road != strip.Road) near.Add(others[other].Bed);
                }

                beds.Add(BedOf(map, strip.Bed, KeptBeside(em, strip.Bed, near, all: true, selfKey: strip.Road, read: read)));
            }

            ImportPhases.Stop("grading: roads beside the drawn beds read", clock);
            Terraformer.GradeBeds(map, beds);
        }

        /// <summary>A bed to grade beside what <paramref name="keep"/> holds. A bridge's ends stand on the banks, so the bed's slopes fall towards the water: they never fill it.</summary>
        static Terraformer.Bed BedOf(TerrainMap map, KeptBeds.Strip strip, KeptBeds keep)
        {
            keep.Wet = (x, z) => map.IsWater(new float2(x, z));
            var line = new float3[strip.X.Length];
            for (int k = 0; k < line.Length; k++) line[k] = new float3(strip.X[k], strip.Y[k], strip.Z[k]);
            return new Terraformer.Bed { Line = line, HalfWidth = strip.HalfWidth, Keep = keep };
        }

        /// <summary>
        /// Grades one such bed beside what <paramref name="keep"/> holds. A bridge's ends stand on the banks, so the bed's
        /// slopes fall towards the water: they never fill it, nor the ground under the bridge.
        /// </summary>
        public static void GradeDrawnBed(TerrainMap map, KeptBeds.Strip strip, KeptBeds keep)
        {
            Terraformer.GradeBeds(map, new[] { BedOf(map, strip, keep) });
        }
    }
}
