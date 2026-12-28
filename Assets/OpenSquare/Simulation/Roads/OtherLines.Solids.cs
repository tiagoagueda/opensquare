using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>A monorail's station or depot yard, or a cable car's station or tower: what of a line stands in the way as a building does.</summary>
    public struct OtherLineSolid
    {
        public OtherLineKind Kind;
        public Rect2 Foot;

        /// <summary>The heights it fills. What stands on the ground has no room below it.</summary>
        public float Bottom, Top;
    }

    public static partial class OtherLines
    {
        /// <summary>The slab under a monorail station's platforms, metres under the cars' floors, as <c>MonorailView</c> draws it.</summary>
        const float PlatformSlab = 0.8f;

        /// <summary>The top of a depot's shed over its stabling beams, metres, as <c>MonorailView</c> draws it.</summary>
        const float StraddleShed = 6f, SuspendedShed = 3f;

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsMonorailStation = Translations.Mark("A monorail's station or depot is in the way.");

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsCableCarTower = Translations.Mark("A cable car's station or tower is in the way.");

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsLinePier = Translations.Mark("A pier of a monorail's or funicular's bridge is in the way.");

        /// <summary>What a new road is told that runs into a station, depot or tower of a line of this kind.</summary>
        public static string RoadMeetsSolid(OtherLineKind kind) => kind switch
        {
            OtherLineKind.CanalBridge => RoadMeetsCanalBridgePier,
            OtherLineKind.BridgePier => RoadMeetsLinePier,
            OtherLineKind.CableCar => RoadMeetsCableCarTower,
            _ => RoadMeetsMonorailStation,
        };

        // ------------------------------------------------------------------ what there is

        /// <summary>The stations, depot yards and towers that come into a box on the map, in the lines' own order. A station below ground has none.</summary>
        public static List<OtherLineSolid> SolidsNear(EntityManager em, float4 box)
        {
            var solids = new List<OtherLineSolid>();
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null) continue;
                List<MonorailSupport> s = MonorailEditor.Supports(em, e);
                AddStations(type, s, 0, s.Count - 1, box, solids);
            }

            foreach ((Entity e, MonorailDepot depot) in MonorailDepotEditor.Depots(em))
            {
                MonorailDepotLayout layout = MonorailDepotEditor.Built(em, e);
                bool suspended = DepotType(em, depot)?.Suspended ?? false;
                Add(new OtherLineSolid
                {
                    Kind = OtherLineKind.Monorail,
                    Foot = MonorailDepotEditor.YardRect(layout),
                    Bottom = float.MinValue,
                    Top = layout.YardY + (suspended ? SuspendedShed : StraddleShed),
                }, box, solids);
            }

            foreach ((Entity e, CableCarLine line) in RopewayEditor.Lines(em))
            {
                RopewayType type = RopewayCatalog.Type(line.TypeId);
                if (type == null) continue;
                List<RopewaySupport> s = RopewayEditor.Supports(em, e);
                for (int i = 0; i < s.Count; i++)
                {
                    // Their heights as under a height limit (RopewayEditor.HeightRefusal).
                    var at = new float2(s[i].X, s[i].Z);
                    Add(new OtherLineSolid
                    {
                        Kind = OtherLineKind.CableCar,
                        Foot = s[i].Building ? RopewayEditor.BuildingFootprint(type, s, i) : new Rect2(at, new float2(0f, 1f), new float2(RopewayEditor.TowerFootprint, RopewayEditor.TowerFootprint) * 0.5f),
                        Bottom = float.MinValue,
                        Top = s[i].Building
                            ? Ground(at) + OverheadStructures.ModelHeight(type.StationAsset, type.StationRopeHeight + RopewayEditor.StationRoofAboveRope)
                            : s[i].Y - type.TowerHeight + math.max(type.TowerHeight, OverheadStructures.ModelHeight(type.TowerAsset, type.TowerHeight + RopewayEditor.TowerHeadAboveRope)),
                    }, box, solids);
                }
            }

            AddCanalBridgePiers(em, box, solids);

            // The piers and towers of the bridges that monorails and funiculars run on (#1765).
            foreach (Entity e in LineBridges.Lines(em))
            {
                List<(float, List<BridgeSpan>)> decks = LineBridges.Decks(LineBridges.Of(em, e));
                if (decks.Count > 0) AddPiers(LineBridges.DeckPath(em, e), decks, box, solids);
            }

            return solids;
        }

        /// <summary>The piers and towers of a line's bridges as planned, along the path of its deck.</summary>
        public static List<OtherLineSolid> PiersOf(BridgePath deck, LineBridgePlan bridges)
        {
            var solids = new List<OtherLineSolid>();
            if (bridges != null) AddPiers(deck, LineBridges.Decks(LineBridges.Of(bridges)), s_Everywhere, solids);
            return solids;
        }

        static void AddPiers(BridgePath path, List<(float, List<BridgeSpan>)> decks, float4 box, List<OtherLineSolid> solids)
        {
            var feet = new List<SupportBox>();
            foreach ((float half, List<BridgeSpan> spans) in decks) BridgeSupports.OfLine(path, spans, half, feet);
            foreach (SupportBox s in feet)
            {
                var foot = new Rect2(new float2(s.Plan.Centre.X, s.Plan.Centre.Y), new float2(s.Plan.Axis.X, s.Plan.Axis.Y), new float2(s.Plan.HalfAcross, s.Plan.HalfAlong));
                Add(new OtherLineSolid { Kind = OtherLineKind.BridgePier, Foot = foot, Bottom = float.MinValue, Top = s.Top }, box, solids);
            }
        }

        /// <summary>A planned monorail's own stations, from support <paramref name="first"/> to <paramref name="last"/>.</summary>
        public static List<OtherLineSolid> StationsOf(MonorailType type, List<MonorailSupport> supports, int first, int last)
        {
            var solids = new List<OtherLineSolid>();
            AddStations(type, supports, first, last, s_Everywhere, solids);
            return solids;
        }

        /// <summary>The beams that lead to the depots, as parts of a line.</summary>
        static void AddDepotBeams(EntityManager em, float4 box, List<OtherLinePart> parts)
        {
            foreach ((Entity e, MonorailDepot depot) in MonorailDepotEditor.Depots(em))
            {
                if (DepotType(em, depot) is MonorailType type) AddMonorail(type, MonorailDepotEditor.Built(em, e).Access, _ => false, null, box, parts);
            }
        }

        static MonorailType DepotType(EntityManager em, in MonorailDepot depot)
        {
            Entity line = MonorailEditor.FindLine(em, depot.Line);
            return line == Entity.Null ? null : MonorailCatalog.Type(em.GetComponentData<MonorailLine>(line).TypeId);
        }

        static void AddStations(MonorailType type, List<MonorailSupport> s, int first, int last, float4 box, List<OtherLineSolid> solids)
        {
            for (int i = first; i <= last; i++)
            {
                if (!s[i].Station || MonorailEditor.IsBelow(s[i])) continue;
                Add(new OtherLineSolid
                {
                    Kind = OtherLineKind.Monorail,
                    Foot = MonorailEditor.StationFootprint(type, s, i),
                    Bottom = MonorailEditor.StationPlatform(type, s[i]) - PlatformSlab,
                    Top = MonorailEditor.StationTop(type, s[i]),
                }, box, solids);
            }
        }

        static void Add(in OtherLineSolid solid, float4 box, List<OtherLineSolid> solids)
        {
            float4 b = solid.Foot.Bounds();
            if (b.z >= box.x && b.x <= box.z && b.w >= box.y && b.y <= box.w) solids.Add(solid);
        }

        // ------------------------------------------------------------------ against roads

        /// <summary>
        /// The kind of line whose station, depot or tower a road runs into at a point, or null: it passes clear under a
        /// station raised off the ground, or over what is there. As <see cref="RoadMeets(List{OtherLinePart}, float3, float, float, bool)"/>,
        /// what a bridge passes over is the bridge's to clear.
        /// </summary>
        public static OtherLineKind? RoadMeets(List<OtherLineSolid> solids, float3 p, float half, float needs, bool bridged)
        {
            foreach (OtherLineSolid s in solids)
            {
                float2 d = p.xz - s.Foot.Centre;
                if (math.abs(math.dot(d, s.Foot.Right)) >= s.Foot.HalfSize.x + half || math.abs(math.dot(d, s.Foot.Forward)) >= s.Foot.HalfSize.y + half) continue;
                if (p.y + needs <= s.Bottom + OverheadClearance.Tolerance) continue;
                if (p.y - (bridged ? 0f : RoadEngineering.DeckDepth) < s.Top) return s.Kind;
            }

            return null;
        }

        /// <summary>Why a new line's stations cannot stand where they are planned for the roads, railways and bridges there (English, marked for translation), or null.</summary>
        public static string RoadRefusal(EntityManager em, List<OtherLineSolid> solids)
        {
            var supports = new List<SupportBox>();
            foreach (OtherLineSolid s in solids)
            {
                PlanBox plan = OverheadStructures.Box(s.Foot);
                foreach ((Entity road, RoadSegment data) in RoadNetworkEditor.RoadsNear(em, s.Foot.Bounds(), 0f))
                {
                    float half = KeptBridges.DeckHalf(em, road, SegmentCrossSection.HalfWidth(em, road)), needs = SectionClearance.Over(SegmentCrossSection.Read(em, road));
                    supports.Clear();
                    BridgeSupports.Of(em, road, data, half, supports);
                    foreach (SupportBox box in supports)
                    {
                        if (s.Bottom < box.Top && PlanBox.Overlap(plan, box.Plan)) return LineMeetsPier;
                    }

                    int steps = math.max(1, (int)math.ceil(data.Length / 2f));
                    for (int k = 0; k <= steps; k++)
                    {
                        float t = k / (float)steps;
                        float3 c = data.Curve.Position(t);
                        float2 d = c.xz - s.Foot.Centre;
                        if (math.abs(math.dot(d, s.Foot.Right)) >= s.Foot.HalfSize.x + half || math.abs(math.dot(d, s.Foot.Forward)) >= s.Foot.HalfSize.y + half) continue;
                        float underside = KeptBridges.Covers(KeptBridges.Of(em, road), t) ? KeptBridges.LowestUnderside(em, road, data, t, 1f) : c.y - RoadEngineering.DeckDepth;
                        if (c.y + needs > s.Bottom + OverheadClearance.Tolerance && underside < s.Top - OverheadClearance.Tolerance) return LineMeetsRoad;
                    }
                }
            }

            return CanalBridgeRefusal(em, null, solids);
        }

        // ------------------------------------------------------------------ boats

        /// <summary>Under what keys the lines are on the boats' network: far from the segments' and with no gate.</summary>
        const long BeamKeys = long.MinValue / 2;

        /// <summary>The monorails (the depots' own beams too), funiculars, cable cars and canal bridges over water, as what boats pass under (#1765): the room under the beam or track, or under the cars and cabins that hang from it.</summary>
        public static void AddBeams(EntityManager em, TerrainMap map, List<WaterwayCrossing> into) => AddBeams(Near(em, s_Everywhere), map, into);

        /// <summary>As <see cref="AddBeams(EntityManager, TerrainMap, List{WaterwayCrossing})"/>, for these parts of lines.</summary>
        public static void AddBeams(List<OtherLinePart> parts, TerrainMap map, List<WaterwayCrossing> into)
        {
            long key = BeamKeys;
            foreach (OtherLinePart part in parts)
            {
                float room = float.PositiveInfinity;
                for (int k = 0; k <= 4; k++)
                {
                    float2 p = math.lerp(part.A.xz, part.B.xz, k * 0.25f);
                    float surface = map.WaterSurfaceAt(p);
                    // A canal bridge's cutting reaches the canal's own water: that is not under it.
                    if (part.Kind == OtherLineKind.CanalBridge && math.abs(surface - part.A.y) <= Core.Shipping.CanalTunnels.LevelApart) continue;
                    if (!float.IsNaN(surface) && map.WaterDepthAt(p) > 0.05f) room = math.min(room, part.Low - surface);
                }

                if (!float.IsPositiveInfinity(room)) into.Add(new WaterwayCrossing(key++, new Vector2(part.A.x, part.A.z), new Vector2(part.B.x, part.B.z), room));
            }
        }
    }
}
