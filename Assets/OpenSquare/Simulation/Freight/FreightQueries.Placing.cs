using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Where a ready-made terminal goes for the pointer (#2128): what <see cref="TerminalPresetPlacing"/> needs, read from the city.</summary>
    public static partial class FreightQueries
    {
        /// <summary>The roads and tracks are read again when the pointer is this far from where they were, metres.</summary>
        const float PlacingStep = 50f;

        // What lies round the pointer, kept while it moves about there: an edit of the roads or the terminals counts up its version.
        static (ulong world, uint roads, int version, TerrainMap map, uint ground, FreightTrackRules rules, int places, int stores, int parts) s_PlacingKey;
        static float2 s_PlacingAt;
        static float s_PlacingReach;
        static PresetSurroundings s_Placing;

        /// <summary>
        /// Where a ready-made terminal lies for the pointer: its tracks running on from a free end of track near where it fits,
        /// else its gate to a road near and just off it, else its front to the nearest railway, else to the north; its yaw in degrees.
        /// </summary>
        /// <param name="turn">Degrees the player turned it from there; then it lies where the pointer is.</param>
        public static (float2 at, float yaw) PresetAt(EntityManager em, string facilityType, float2 p, float turn)
        {
            PresetOutline outline = PresetOutline.Of(Drawn(TerminalLayouts.Preset(TransportCatalog.Type(facilityType))));
            TerminalPose pose = TerminalPresetPlacing.At(outline, PlacingAt(em, p, outline.Radius + TerminalPresetPlacing.Reach * 2f), p, ToRailway(em, p));
            return math.abs(turn) > 0.01f ? (p, Within(FreightDrawing.YawOf(pose.Forward) + turn)) : (pose.At, Within(FreightDrawing.YawOf(pose.Forward)));
        }

        /// <summary>The parts of a list that are built: kinds the rules do not have are left out. Tracks stay, and so does the order.</summary>
        static List<DeclaredPart> Drawn(IReadOnlyList<DeclaredPart> parts)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            var drawn = new List<DeclaredPart>();
            foreach (DeclaredPart p in parts)
            {
                if (p.IsTrack || p.IsGate || (p.Place != LoadingPlaceKind.None ? rules.Of(p.Place)?.Enabled == true : p.Store != FreightStorageKind.None && rules.Of(p.Store)?.Enabled == true)) drawn.Add(p);
            }

            return drawn;
        }

        static float2 ToRailway(EntityManager em, float2 p)
        {
            Entity rail = RoadNetworkEditor.FindSegment(em, new float3(p.x, 0f, p.y), 150f, out float t, TrackNetwork.Rail);
            if (rail == Entity.Null) return new float2(0f, 1f);
            Bezier3 curve = em.GetComponentData<RoadSegment>(rail).Curve;
            float2 along = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f)), across = new float2(along.y, -along.x);
            return math.dot(across, curve.Position(t).xz - p) < 0f ? -across : across;
        }

        static PresetSurroundings PlacingAt(EntityManager em, float2 p, float reach)
        {
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            var key = (em.World.SequenceNumber, RoadNetworkEditor.GetVersion(em), Version, map, map?.DeltaRevision ?? 0u, FreightTrackRules.Current,
                em.GetComponentOrderVersion<LoadingPlace>(), em.GetComponentOrderVersion<FreightStorage>(), em.GetComponentOrderVersion<TerminalPart>());
            if (s_Placing != null && key.Equals(s_PlacingKey) && s_PlacingReach >= reach && math.distance(p, s_PlacingAt) <= PlacingStep) return s_Placing;
            s_PlacingKey = key;
            s_PlacingAt = p;
            s_PlacingReach = reach;
            var around = new PresetSurroundings { RoadReach = TransportEditor.EntranceReach, TrackSpacing = FreightTrackRules.Current.Spacing.Hard };
            float far = reach + PlacingStep;
            var box = new float4(p - far, p + far);
            var near = new List<Entity>();
            if (!RoadNetworkEditor.NearSegments(em, box, near))
            {
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                using NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    float4 b = em.GetComponentData<RoadSegment>(e).Curve.BoundsXZ();
                    if (b.z >= box.x && b.x <= box.z && b.w >= box.y && b.y <= box.w) near.Add(e);
                }
            }

            var ends = new HashSet<Entity>();
            foreach (Entity e in near)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                CrossSection section = SegmentCrossSection.Read(em, e);
                bool road = section.Network == TrackNetwork.Road;
                float half = RoomOf(section, SegmentCrossSection.HalfWidth(em, e));
                AddPlacingLine(em, e, s, half, road && section.Class != RoadClass.Motorway ? around.Roads : road ? around.Barriers : around.Tracks);
                if (section.Network != TrackNetwork.Rail) continue;
                foreach (Entity node in new[] { s.Start, s.End })
                {
                    if (node != Entity.Null && ends.Add(node) && FreeWay(em, node, out float2 way)) around.Ends.Add((em.GetComponentData<RoadNode>(node).Position.xz, way));
                }
            }

            GroundNear(em, p, far, Entity.Null, around.Blocks);
            return s_Placing = around;
        }

        // The stretches of a road or track on the ground: what is on a bridge or in a tunnel is not in the way, and no gate faces it.
        static void AddPlacingLine(EntityManager em, Entity segment, in RoadSegment s, float half, List<SiteLine> into)
        {
            const float step = 3f;
            bool flat = !s.Vertical.Elevates() && !s.Vertical.Tunnels() && !em.HasComponent<LandmarkDeck>(segment) && !em.HasBuffer<RoadBridgeSpan>(segment);
            float tunnel = flat ? 0f : UndergroundTunnels.TunnelFrom(em, segment);
            int n = math.clamp((int)math.ceil(s.Length / step), 1, 2_000);
            var points = new List<float3>();
            void End()
            {
                if (points.Count > 1) into.Add(new SiteLine { Points = points.ToArray(), HalfWidth = half });
                points.Clear();
            }

            for (int k = 0; k <= n; k++)
            {
                float t = k / (float)n;
                float3 at = s.Curve.Position(t);
                if (flat || (!OverheadStructures.OnDeck(em, segment, t) && !s.InTunnelAt(t, MapSession.GroundHeight(at.x, at.z), tunnel))) points.Add(at);
                else End();
            }

            End();
        }
    }
}
