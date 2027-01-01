using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>The ground of a ready-made terminal in its own axes (#2128): x along its tracks, z to the railway. Its gate looks to -z.</summary>
    public sealed class PresetOutline
    {
        internal struct Piece
        {
            public float2 Centre, Half;

            /// <summary>Which of its tracks it is, from 0; -1 for a part.</summary>
            public int Track;
        }

        internal readonly List<Piece> Pieces = new List<Piece>();

        /// <summary>The middles of the sides that need a road: of its gates and its docks for lorries.</summary>
        internal readonly List<float2> Fronts = new List<float2>();

        /// <summary>The ends of its tracks, -x and +x.</summary>
        internal readonly List<(float2 from, float2 to)> Tracks = new List<(float2, float2)>();

        /// <summary>The corners of it all.</summary>
        public float2 Min { get; private set; } = float.PositiveInfinity;
        public float2 Max { get; private set; } = float.NegativeInfinity;

        /// <summary>The middle of its gate's front.</summary>
        internal float2 Gate;

        /// <summary>How far anything of it is from its middle, metres.</summary>
        public float Radius => math.length(math.max(math.abs(Min), math.abs(Max)));

        /// <param name="parts">What is built of it: kinds the rules do not have are left out.</param>
        public static PresetOutline Of(IReadOnlyList<DeclaredPart> parts)
        {
            var outline = new PresetOutline();
            bool gate = false;
            foreach (DeclaredPart p in parts)
            {
                var centre = new float2(p.X, p.Z);
                if (p.IsTrack)
                {
                    var end = new float2(p.Length / 2f, 0f);
                    outline.Add(centre, new float2(p.Length / 2f, PlatformGeometry.TrackToEdge), outline.Tracks.Count);
                    outline.Tracks.Add((centre - end, centre + end));
                    continue;
                }

                if (!p.IsGate && p.Place == LoadingPlaceKind.None && p.Store == FreightStorageKind.None) continue;
                double turn = p.Yaw * Math.PI / 180.0;
                var looks = new float2(-(float)Math.Sin(turn), -(float)Math.Cos(turn));
                var drawn = new Rect2(centre, looks, new float2(p.Length, p.Width) / 2f);
                Rect2 ground = p.IsGate ? FreightPartChecks.GateGround(centre, looks, math.max(1, p.Count)) : FreightPartChecks.GroundOf(p.Store, p.Size, drawn);
                float4 b = ground.Bounds();
                outline.Add(centre, (b.zw - b.xy) / 2f, -1);
                if (!p.IsGate && (p.Place == LoadingPlaceKind.None || p.Track > 0)) continue;
                float2 front = centre + looks * ground.HalfSize.y;
                outline.Fronts.Add(front);
                if (!gate) outline.Gate = front;
                gate |= p.IsGate;
            }

            return outline;
        }

        void Add(float2 centre, float2 half, int track)
        {
            Pieces.Add(new Piece { Centre = centre, Half = half, Track = track });
            Min = math.min(Min, centre - half);
            Max = math.max(Max, centre + half);
        }
    }

    /// <summary>What lies on the ground where a ready-made terminal is pointed at (#2128).</summary>
    public sealed class PresetSurroundings
    {
        /// <summary>Roads a gate may face.</summary>
        public readonly List<SiteLine> Roads = new List<SiteLine>();

        /// <summary>Roads it may not: motorways, and paths and streets without lorries.</summary>
        public readonly List<SiteLine> Barriers = new List<SiteLine>();

        /// <summary>Railways, each as wide as its trains' room.</summary>
        public readonly List<SiteLine> Tracks = new List<SiteLine>();

        /// <summary>The parts of other terminals.</summary>
        public readonly List<Rect2> Blocks = new List<Rect2>();

        /// <summary>The free ends of track its own can run on from, and the way each points on.</summary>
        public readonly List<(float2 at, float2 way)> Ends = new List<(float2, float2)>();

        /// <summary>How near the middle of a road a front must be, and how far a new track keeps from the middle of another, metres.</summary>
        public float RoadReach = 40f, TrackSpacing = 4.5f;
    }

    /// <summary>Where a ready-made terminal lies for the pointer.</summary>
    public struct TerminalPose
    {
        public float2 At;

        /// <summary>The way its front looks, the side of its tracks; the gate looks the other way.</summary>
        public float2 Forward;

        /// <summary>It lies clear of roads, railways and other terminals with its gate at a road.</summary>
        public bool Fits;

        /// <summary>Its tracks run on from a free end.</summary>
        public bool RunsOn;
    }

    /// <summary>
    /// Puts a ready-made terminal where it can be built near the pointer (#2128): its tracks running on from a free end, else
    /// its gate turned to a road and just off it, however that bends and however wide it is. Unity-free; nothing here refuses.
    /// </summary>
    public static class TerminalPresetPlacing
    {
        /// <summary>How far from the pointer it may come to lie, metres.</summary>
        public const float Reach = 60f;

        /// <summary>How near a place where it does not fit it still snaps to a track's end, metres.</summary>
        const float NearEnd = 20f;

        /// <summary>Metres between tries along a road, and the room left to what it lies beside.</summary>
        const float Slide = 15f, Gap = 0.5f;

        /// <summary>The most places tried along the roads near: in a dense town it fits nowhere, and the pointer must not wait for that.</summary>
        const int MostTries = 32;

        struct Try
        {
            public float2 At, Forward;
            public float Off;
        }

        /// <param name="otherwise">The way its front looks where there is neither.</param>
        public static TerminalPose At(PresetOutline outline, PresetSurroundings around, float2 pointer, float2 otherwise)
        {
            if (RunOn(outline, around, pointer, out TerminalPose end) && end.Fits) return end;
            bool road = BesideRoad(outline, around, pointer, out TerminalPose beside);
            if (road && beside.Fits) return beside;
            return end.RunsOn ? end : road ? beside : new TerminalPose { At = pointer, Forward = otherwise };
        }

        // The nearest place where a track runs on from a free end and all of it fits; else the nearest of all, if near.
        static bool RunOn(PresetOutline outline, PresetSurroundings around, float2 pointer, out TerminalPose pose)
        {
            pose = default;
            TerminalPose loose = default;
            float best = Reach, nearest = NearEnd;
            foreach ((float2 end, float2 way) in around.Ends)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // Its right is along its tracks: from their left ends on, or from their right ends back.
                    float2 right = way * sign, looks = new float2(-right.y, right.x);
                    for (int i = 0; i < outline.Tracks.Count; i++)
                    {
                        float2 joins = sign > 0 ? outline.Tracks[i].from : outline.Tracks[i].to, at = end - right * joins.x - looks * joins.y;
                        float off = math.distance(at, pointer);
                        if (off >= best) continue;
                        if (Fits(outline, around, at, looks, i, end))
                        {
                            best = off;
                            pose = new TerminalPose { At = at, Forward = looks, Fits = true, RunsOn = true };
                        }
                        else if (off < nearest)
                        {
                            nearest = off;
                            loose = new TerminalPose { At = at, Forward = looks, RunsOn = true };
                        }
                    }
                }
            }

            if (!pose.Fits) pose = loose;
            return pose.RunsOn;
        }

        /// <summary>Whether it lies clear with its gate at a road where it is put.</summary>
        /// <param name="track">Which of its tracks runs on from <paramref name="end"/>; -1 for none.</param>
        public static bool Fits(PresetOutline outline, PresetSurroundings around, float2 at, float2 forward, int track = -1, float2 end = default)
        {
            return FirstFree(outline, around, at, forward, 0f, 0.05f, track, end, new List<float2>()) <= 0f && Faces(outline, around, at, forward);
        }

        static bool BesideRoad(PresetOutline outline, PresetSurroundings around, float2 pointer, out TerminalPose pose)
        {
            pose = default;
            var tries = new List<Try>();
            foreach (SiteLine road in around.Roads) AddTries(outline, road, pointer, tries);
            if (tries.Count == 0) return false;
            tries.Sort((a, b) => a.Off.CompareTo(b.Off));
            var tried = new List<Try>();
            var ahead = new List<float2>();
            foreach (Try t in tries)
            {
                // Two pieces of one street meet at a point: the same place twice.
                if (tried.Exists(o => math.distancesq(o.At, t.At) < 4f && math.dot(o.Forward, t.Forward) > 0.999f)) continue;
                if (tried.Count == MostTries) break;
                tried.Add(t);
                float back = FirstFree(outline, around, t.At, t.Forward, around.RoadReach, Gap, -1, default, ahead);
                if (back > around.RoadReach) continue;
                float2 at = t.At + t.Forward * back;
                if (!Faces(outline, around, at, t.Forward)) continue;
                pose = new TerminalPose { At = at, Forward = t.Forward, Fits = true };
                return true;
            }

            // Shown where it would be: what is in the way is red.
            pose = new TerminalPose { At = tries[0].At, Forward = tries[0].Forward };
            return true;
        }

        // With its gate at the nearest point of a road and at some to both sides along it, on the pointer's side; on the other only where that is near.
        static void AddTries(PresetOutline outline, SiteLine road, float2 pointer, List<Try> tries)
        {
            float3[] points = road.Points;
            if (points == null || points.Length < 2) return;
            float nearest = float.PositiveInfinity, along = 0f, whole = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                float2 a = points[i - 1].xz, d = points[i].xz - a;
                float length = math.length(d);
                if (length < 1e-4f) continue;
                float on = math.clamp(math.dot(pointer - a, d) / length, 0f, length), off = math.distancesq(a + d / length * on, pointer);
                if (off < nearest) (nearest, along) = (off, whole + on);
                whole += length;
            }

            float from = road.HalfWidth + Gap;
            if (whole <= 0f || math.sqrt(nearest) > from - outline.Gate.y + Reach) return;
            for (int step = 0; step <= 8; step++)
            {
                float there = along + ((step & 1) == 0 ? step / 2 : -(step + 1) / 2) * Slide;
                if (there < -0.01f || there > whole + 0.01f) continue;
                (float2 origin, float2 way) = PointAt(points, there);
                var across = new float2(way.y, -way.x);
                if (math.dot(pointer - origin, across) < 0f) across = -across;
                for (int side = 1; side >= -1; side -= 2)
                {
                    float2 forward = across * side, right = new float2(forward.y, -forward.x), at = origin + forward * (from - outline.Gate.y) - right * outline.Gate.x, off = pointer - at;
                    bool near = side > 0 ? math.dot(off, forward) <= Reach && math.abs(math.dot(off, right)) <= Reach + Slide : math.length(off) <= Reach;
                    // Where the road is under its gate: how far back from there it must stand is found when it is tried.
                    if (near) tries.Add(new Try { At = at, Forward = forward, Off = math.length(off) });
                }
            }
        }

        static (float2 at, float2 way) PointAt(float3[] points, float along)
        {
            float2 at = points[0].xz, way = default;
            for (int i = 1; i < points.Length; i++)
            {
                float2 a = points[i - 1].xz, d = points[i].xz - a;
                float length = math.length(d);
                if (length < 1e-4f) continue;
                way = d / length;
                at = a + way * math.clamp(along, 0f, length);
                if (along <= length) break;
                along -= length;
            }

            return (at, way);
        }

        /// <summary>
        /// How far along its front's way it must be moved from where it is to lie clear, metres; more than <paramref name="most"/> where
        /// it cannot. Each thing on the ground is in the way of each of its pieces over one stretch, so the nearest free place is found
        /// without trying them all, and in a town the first street across it says that there is none.
        /// </summary>
        /// <param name="ahead">Room to work in.</param>
        static float FirstFree(PresetOutline outline, PresetSurroundings around, float2 at, float2 forward, float most, float gap, int track, float2 end, List<float2> ahead)
        {
            var right = new float2(forward.y, -forward.x);
            float back = 0f;
            ahead.Clear();

            void Thing(float2 p, float2 half, bool rail, bool joined)
            {
                float2 d = p - at;
                float x = math.dot(d, right), z = math.dot(d, forward);
                float2 reach = half + gap + (rail ? around.TrackSpacing : 0f);
                if (x < outline.Min.x - reach.x || x > outline.Max.x + reach.x || z < outline.Min.y - reach.y || z > outline.Max.y + reach.y + most) return;
                foreach (PresetOutline.Piece piece in outline.Pieces)
                {
                    if (joined && piece.Track == track) continue;
                    float2 room = half;
                    if (rail && piece.Track >= 0) room = math.max(room, around.TrackSpacing - piece.Half.y);
                    room += piece.Half + gap;
                    if (math.abs(x - piece.Centre.x) >= room.x) continue;
                    float from = z - piece.Centre.y - room.y, to = z - piece.Centre.y + room.y;
                    if (to <= back || from > most) continue;
                    if (from < back) back = to;
                    else ahead.Add(new float2(from, to));
                }
            }

            // False once it has no place.
            bool Clear(List<SiteLine> lines, bool rail)
            {
                foreach (SiteLine line in lines)
                {
                    bool joined = rail && track >= 0 && (math.distancesq(line.Points[0].xz, end) < 1f || math.distancesq(line.Points[line.Points.Length - 1].xz, end) < 1f);
                    foreach (float3 p in line.Points)
                    {
                        Thing(p.xz, line.HalfWidth, rail, joined);
                        if (back > most) return false;
                    }
                }

                return true;
            }

            if (!Clear(around.Roads, false) || !Clear(around.Barriers, false) || !Clear(around.Tracks, true)) return back;
            foreach (Rect2 r in around.Blocks)
            {
                float2 across = math.abs(new float2(math.dot(r.Right, right), math.dot(r.Right, forward))), along = math.abs(new float2(math.dot(r.Forward, right), math.dot(r.Forward, forward)));
                Thing(r.Centre, across * r.HalfSize.x + along * r.HalfSize.y, false, false);
            }

            // What was ahead may be in the way of where it has been moved to.
            for (bool moved = true; moved && back <= most;)
            {
                moved = false;
                foreach (float2 t in ahead)
                {
                    if (t.x >= back || t.y <= back) continue;
                    back = t.y;
                    moved = true;
                }
            }

            return back;
        }

        // Every side that needs a road has one near.
        static bool Faces(PresetOutline outline, PresetSurroundings around, float2 at, float2 forward)
        {
            var right = new float2(forward.y, -forward.x);
            float reach = around.RoadReach - 1f;
            foreach (float2 front in outline.Fronts)
            {
                float2 p = at + right * front.x + forward * front.y;
                bool any = false;
                foreach (SiteLine road in around.Roads)
                {
                    foreach (float3 q in road.Points)
                    {
                        if (any = math.distancesq(q.xz, p) <= reach * reach) break;
                    }

                    if (any) break;
                }

                if (!any) return false;
            }

            return true;
        }
    }
}
