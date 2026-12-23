using System;
using System.Collections.Generic;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Puts the plazas into the walking network (#701; docs/SURFACES.md). A street corner or path
    /// end within <see cref="ReachMetres"/> of a plaza is an entrance to it; every two entrances are
    /// joined by one walkway, straight across or round the plaza's inner corners
    /// (<see cref="SurfaceGeometry.PathInside"/>). A walkway that would cross a carriageway or
    /// a track drawn over the plaza since is left out. Its lane is keyed by the plaza and the
    /// places of its two corners, so saved traffic finds it again. Plazas are taken by number,
    /// entrances by junction, so every machine builds the same network.
    /// </summary>
    public static class PlazaLinks
    {
        /// <summary>The high bits of a plaza lane's key (<see cref="Lane.RoadId"/>): "PLZA".</summary>
        public const ulong KeyTag = 0x504C_5A41UL << 32;

        /// <summary>How far from a plaza's rim a street corner may lie to be its entrance, metres: the breadth of a street and its pavement.</summary>
        public const float ReachMetres = 15f;

        /// <summary>The most entrances of one plaza, the nearest to it: 12 make 66 walkways.</summary>
        public const int MaxEntrances = 12;

        /// <summary>Whether a lane is a plaza's walkway.</summary>
        public static bool IsPlaza(Lane lane) => lane != null && lane.Kind == LaneKind.Sidewalk && unchecked(((ulong)lane.RoadId & 0xFFFF_FFFF_0000_0000UL) == KeyTag);

        struct Entrance
        {
            public int Junction;
            public float2 Corner, Rim;
            public float Off;
        }

        /// <summary>
        /// Adds the plazas to a traffic network being built from <paramref name="lanes"/>, whose
        /// intersection ids are junction indices; <paramref name="trafficLane"/> is the traffic lane
        /// of each lane-network lane (-1 for none). A walkway runs level between its corners' heights and is
        /// drawn on the ground (<see cref="Lane.OnSurface"/>), so its length, and the time across, never depend
        /// on ground shaped since. Returns the walkways added.
        /// </summary>
        public static int Add(TrafficNetworkBuilder builder, LaneNetwork lanes, int[] trafficLane, IReadOnlyList<SurfaceItem> plazas)
        {
            if (builder == null || lanes?.Junctions == null || lanes.Lanes == null || plazas == null || plazas.Count == 0) return 0;

            // Walkways at each junction, in lane order.
            var walkways = new List<int>[lanes.Junctions.Length];
            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                NetLane lane = lanes.Lanes[i];
                if (trafficLane[i] < 0 || !lane.Type.IsWalkable()) continue;
                Join(walkways, lane.FromJunction, trafficLane[i]);
                Join(walkways, lane.ToJunction, trafficLane[i]);
            }

            int added = 0;
            var keys = new HashSet<long>();
            foreach (SurfaceItem plaza in plazas)
            {
                if (plaza?.World == null || plaza.World.Length < 3) continue;
                List<Entrance> entrances = Entrances(lanes, walkways, plaza.World);
                if (entrances.Count < 2) continue;
                List<float2[]> driven = Driven(lanes, plaza);
                for (int a = 0; a < entrances.Count; a++)
                {
                    for (int b = a + 1; b < entrances.Count; b++)
                    {
                        if (Link(builder, lanes, walkways, plaza, entrances[a], entrances[b], driven, keys)) added++;
                    }
                }
            }

            return added;
        }

        static void Join(List<int>[] walkways, int junction, int lane)
        {
            if (junction < 0 || junction >= walkways.Length) return;
            walkways[junction] ??= new List<int>();
            if (!walkways[junction].Contains(lane)) walkways[junction].Add(lane);
        }

        /// <summary>The corners near enough to a plaza, by junction.</summary>
        static List<Entrance> Entrances(LaneNetwork lanes, List<int>[] walkways, float2[] ring)
        {
            var entrances = new List<Entrance>();
            for (int j = 0; j < walkways.Length; j++)
            {
                if (walkways[j] == null) continue;
                float2 at = lanes.Junctions[j].Position.xz;
                float off = SurfaceGeometry.DistanceToArea(ring, at);
                if (off > ReachMetres) continue;
                entrances.Add(new Entrance { Junction = j, Corner = at, Off = off, Rim = off <= 0f ? at : SurfaceGeometry.NearestOn(ring, true, at, out _) });
            }

            if (entrances.Count > MaxEntrances)
            {
                entrances.Sort((a, b) => a.Off != b.Off ? a.Off.CompareTo(b.Off) : a.Junction.CompareTo(b.Junction));
                entrances.RemoveRange(MaxEntrances, entrances.Count - MaxEntrances);
                entrances.Sort((a, b) => a.Junction.CompareTo(b.Junction));
            }

            return entrances;
        }

        /// <summary>The centre lines of the lanes vehicles use on the ground over a plaza.</summary>
        static List<float2[]> Driven(LaneNetwork lanes, SurfaceItem plaza)
        {
            var driven = new List<float2[]>();
            float4 box = plaza.Bounds();
            foreach (NetLane lane in lanes.Lanes)
            {
                if (lane.Tunnel || !(lane.Type.IsTrack() || lane.Type == LaneType.Driving || lane.Type == LaneType.Bus)) continue;
                float4 b = lane.Curve.BoundsXZ();
                if (b.x > box.z || b.z < box.x || b.y > box.w || b.w < box.y) continue;
                var line = new float2[9];
                for (int i = 0; i < line.Length; i++) line[i] = lane.Curve.Position(i / (float)(line.Length - 1)).xz;
                driven.Add(line);
            }

            return driven;
        }

        static bool Link(TrafficNetworkBuilder builder, LaneNetwork lanes, List<int>[] walkways, SurfaceItem plaza, Entrance a, Entrance b,
            List<float2[]> driven, HashSet<long> keys)
        {
            if (math.distance(a.Rim, b.Rim) < 1f) return false; // both at one spot of its rim: nothing of it to cross
            List<float2> across = SurfaceGeometry.PathInside(plaza.World, a.Rim, b.Rim);
            if (across == null) return false;
            foreach (float2[] line in driven)
            {
                for (int i = 1; i < across.Count; i++)
                {
                    for (int k = 1; k < line.Length; k++)
                    {
                        if (SurfaceGeometry.Crosses(across[i - 1], across[i], line[k - 1], line[k])) return false;
                    }
                }
            }

            float3 from = lanes.Junctions[a.Junction].Position, to = lanes.Junctions[b.Junction].Position;
            var path = new List<float3> { from };
            float whole = math.max(0.01f, SurfaceGeometry.Length(across)), gone = 0f;
            for (int i = 0; i < across.Count; i++)
            {
                if (i > 0) gone += math.distance(across[i - 1], across[i]);
                float2 p = across[i];
                float y = math.lerp(from.y, to.y, gone / whole);
                if (math.distance(path[path.Count - 1].xz, p) > 0.05f) path.Add(new float3(p.x, y, p.y));
            }

            if (math.distance(path[path.Count - 1].xz, to.xz) > 0.05f) path.Add(to);
            else path[path.Count - 1] = to;
            if (path.Count < 2) return false;
            long key = KeyOf(plaza.Id, a.Corner, b.Corner);
            while (!keys.Add(key)) key = unchecked((long)(KeyTag | (((ulong)key + 1UL) & 0xFFFF_FFFFUL)));
            int lane = builder.AddLane(LaneKind.Sidewalk, a.Junction, b.Junction, new Polyline(path.ToArray()), TrafficNetworkBuilder.WalkSpeedLimit, key);
            builder.SetOnSurface(lane);
            foreach (int w in walkways[a.Junction]) builder.AddWalkingTurn(a.Junction, lane, w, TurnKind.SidewalkCorner);
            foreach (int w in walkways[b.Junction]) builder.AddWalkingTurn(b.Junction, lane, w, TurnKind.SidewalkCorner);
            return true;
        }

        /// <summary>The road key of the walkway between two corners of a plaza, whichever comes first: the junctions' numbers change with every edit, their places do not.</summary>
        public static long KeyOf(uint plaza, float2 a, float2 b)
        {
            unchecked
            {
                static uint Place(float2 p)
                {
                    uint x = (uint)(int)math.round(p.x * 2f), z = (uint)(int)math.round(p.y * 2f);
                    return Mixed(x * 0x9E37_79B1u ^ Mixed(z + 0x85EB_CA77u));
                }

                return (long)(KeyTag | Mixed(plaza * 0xC2B2_AE3Du ^ (Place(a) + Place(b))));
            }
        }

        static uint Mixed(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x85EB_CA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2_AE35u;
                return h ^ (h >> 16);
            }
        }
    }
}
