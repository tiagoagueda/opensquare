using System;
using System.Collections.Generic;
using System.Threading;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>One piece of a terminal's paving (#2068).</summary>
    public sealed class PavedPatch
    {
        public string Surface;

        /// <summary>Its corners on the map (x, z).</summary>
        public float2[] Ring;

        /// <summary>How many others lie under it: each step lifts it a little, as in the surface layer.</summary>
        public int Level;

        /// <summary>Part of the lorries' way, not of a place or store.</summary>
        public bool Way;

        /// <summary>The height it is laid at, without its <see cref="Lift"/>.</summary>
        public Func<float2, float> Height;

        /// <summary>Its sides, a bit each from corner i to the next, that may stand over the ground and get an edge down to it.</summary>
        internal int Rims;

        /// <summary>The part or way it is a piece of: pieces of one never lie on each other.</summary>
        internal int Of;

        public float Lift => SurfaceMesher.GroundLift + Level * SurfaceMesher.LevelLift;

        /// <summary>Where its top is.</summary>
        public float Top(float2 p) => Height(p) + Lift;
    }

    /// <summary>A place where the lorries' way crosses a track on the level.</summary>
    public struct WayCrossing
    {
        public float2 At;

        /// <summary>Which way the lorries go over it.</summary>
        public float2 Along;

        /// <summary>Metres to each side of the track's middle that lie level, and the height there.</summary>
        public float Flat, Top;
    }

    /// <summary>
    /// The paved ground of a goods terminal (#2068): a surface under each part by its kind (<see cref="TerminalPaving"/>), the
    /// gate's up to its road, and the lorries' way from the gate to the loading places (<see cref="TerminalWays"/>). Laid by the
    /// surface layer's own <see cref="SurfaceMesher"/>, so it follows the ground as painted surfaces do and lies under the
    /// paving of roads and the ballast of tracks, 0.25 m up, and not in one plane with them. Unity-free; reads its site and
    /// writes only its own, so it is built and laid on a worker.
    /// </summary>
    public sealed class TerminalGround
    {
        /// <summary>How far the lowest surface lies over what it is laid on, which is what the models on it are lifted by.</summary>
        public const float Lift = SurfaceMesher.GroundLift;

        /// <summary>The most surfaces on one another: the topmost is still under the paving of a road.</summary>
        public const int MaxLevel = 8;

        /// <summary>The top of a crossing over the track's line: two centimetres under the top of its rails (the ballast 0.25 m up and rails of 0.16 m, as <c>RoadMeshBuilder</c> draws them).</summary>
        public const float CrossingTop = 0.39f;

        /// <summary>The width of the lorries' way, metres.</summary>
        public const float WayWidth = TerminalWays.Width;

        /// <summary>How steep the way climbs to a crossing or a raised place.</summary>
        public const float RampGrade = 0.1f;

        /// <summary>The most metres paved from a gate or dock to its road, as far as it may stand from it; and of ground behind a rolling road's track.</summary>
        const float RoadReach = 40f, ApronMetres = 16f;

        /// <summary>Places beside a track are paved in pieces about this long, metres.</summary>
        const float PieceMetres = 10f;

        public readonly List<PavedPatch> Patches = new List<PavedPatch>();

        /// <summary>The middle line of each stretch of the lorries' way, and the crossings on them.</summary>
        public readonly List<List<float2>> Ways = new List<List<float2>>();
        public readonly List<WayCrossing> Crossings = new List<WayCrossing>();

        /// <summary>The ground of the gates and of the docks by a road, and what is paved from them to it: where a lorry beside the road may stand on paving.</summary>
        public readonly List<Rect2> Fronts = new List<Rect2>();

        /// <summary>How many of the served parts no way reaches, those next to each other counted once.</summary>
        public int Unreached;

        /// <summary>Whether two sets of ways are the same to the point: then nothing that keeps off them has to be worked out again.</summary>
        public static bool SameWays(List<List<float2>> a, List<List<float2>> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Count != b[i].Count) return false;
                for (int k = 0; k < a[i].Count; k++)
                {
                    if (!a[i][k].Equals(b[i][k])) return false;
                }
            }

            return true;
        }

        // A piece of a place beside a track, at the track's height: the way climbs to it.
        struct Pad
        {
            public float2[] Ring;
            public Func<float2, float> Height;
            public float Raised;
        }

        readonly TerminalSite m_Site;
        readonly List<Pad> m_Pads = new List<Pad>();

        /// <summary>The site's parts, and the ground behind rolling roads' tracks.</summary>
        readonly List<PavedPart> m_Parts = new List<PavedPart>();
        readonly CancellationToken m_Stop;
        int m_Pieces;

        TerminalGround(TerminalSite site, CancellationToken stop)
        {
            m_Site = site;
            m_Stop = stop;
        }

        /// <exception cref="OperationCanceledException">When <paramref name="stop"/> says so.</exception>
        public static TerminalGround Build(TerminalSite site, CancellationToken stop = default)
        {
            var g = new TerminalGround(site, stop);
            g.m_Parts.AddRange(site.Parts);
            foreach (PavedPart p in site.Parts) Outline(p);
            foreach (PavedPart p in site.Parts)
            {
                if (p.Ramp && g.Apron(p) is PavedPart apron) g.m_Parts.Add(apron);
            }

            foreach (PavedPart p in g.m_Parts) g.Pave(p);
            foreach (Rect2 r in site.Gates)
            {
                g.Flat(r, TerminalPaving.Way);
                g.Fronts.Add(r);
                g.ToRoad(r);
            }

            new TerminalWays(site, g.m_Parts, g, stop).Find();
            g.Stack();
            return g;
        }

        /// <summary>The ground a part covers, in rectangles that follow its track's bends.</summary>
        static void Outline(PavedPart p)
        {
            p.Rects.Clear();
            p.HasApron = false;
            if (p.Track == null)
            {
                p.Rects.Add(p.Ground);
                return;
            }

            int n = PiecesOf(p);
            for (int i = 0; i < n; i++)
            {
                p.Rects.Add(LoadingPlaceChecks.StretchOf(p.Track, p.Track.Arc.TAt(math.lerp(p.From, p.To, i / (float)n)), p.Track.Arc.TAt(math.lerp(p.From, p.To, (i + 1) / (float)n)), p.Side, p.Width, p.Edge));
            }
        }

        static int PiecesOf(PavedPart p) => math.clamp((int)math.ceil((p.To - p.From) / PieceMetres), 1, 1_000);

        void Pave(PavedPart p)
        {
            if (p.Track != null)
            {
                Beside(p);
                return;
            }

            Flat(p.Ground, p.Surface);
            if (!p.FacesRoad) return;
            Fronts.Add(p.Ground);
            ToRoad(p.Ground);
        }

        void Flat(in Rect2 r, string surface)
        {
            if (!(r.HalfSize.x > 0f) || !(r.HalfSize.y > 0f)) return;
            Patches.Add(new PavedPatch { Surface = surface, Ring = RingOf(r), Height = m_Site.HeightAt, Of = ++m_Pieces });
        }

        static float2[] RingOf(in Rect2 r)
        {
            Span<float2> c = stackalloc float2[4];
            r.Corners(c);
            return c.ToArray();
        }

        /// <summary>
        /// A place beside a track lies at the track's height, where its machines and containers stand, or on the ground where
        /// that is higher. The track's own ballast lies on top of it, so it shows under a rolling road's ramp too.
        /// </summary>
        void Beside(PavedPart p)
        {
            PlatformTrack track = p.Track;
            if (!(p.To > p.From) || !(p.Width > 0f)) return;
            float edge = float.IsNaN(p.Edge) ? PlatformGeometry.TrackToEdge : p.Edge;
            float near = p.Side == 0 ? -p.Width * 0.5f : p.Side * edge, far = p.Side == 0 ? p.Width * 0.5f : p.Side * (edge + p.Width);
            int n = PiecesOf(p), of = ++m_Pieces;
            float3 a = default;
            float2 a0 = default, a1 = default;
            for (int i = 0; i <= n; i++)
            {
                float t = track.Arc.TAt(math.lerp(p.From, p.To, i / (float)n));
                float3 b = track.Curve.Position(t);
                float2 along = math.normalizesafe(track.Curve.Direction(t).xz, new float2(0f, 1f)), right = new float2(along.y, -along.x);
                float2 b0 = b.xz + right * near, b1 = b.xz + right * far;
                if (i > 0)
                {
                    float ya = a.y, yb = b.y;
                    float2 s0 = a0, s1 = a1, e0 = b0, e1 = b1;
                    // Between the two ends by how far it is from each, so that neighbouring pieces meet at one height.
                    float Height(float2 q)
                    {
                        float from = Off(s0, s1, q), to = Off(e0, e1, q);
                        return math.max(m_Site.HeightAt(q), math.lerp(ya, yb, from + to > 1e-4f ? from / (from + to) : 0f));
                    }

                    var ring = new[] { a0, a1, b1, b0 };
                    Patches.Add(new PavedPatch { Surface = p.Surface, Ring = ring, Height = Height, Of = of, Rims = (i == 1 ? 1 : 0) | 2 | (i == n ? 4 : 0) | 8 });
                    float raised = 0f;
                    foreach (float2 c in ring) raised = math.max(raised, Height(c) - m_Site.HeightAt(c));
                    if (raised > 0.02f) m_Pads.Add(new Pad { Ring = ring, Height = Height, Raised = raised });
                }

                a = b;
                a0 = b0;
                a1 = b1;
            }
        }

        /// <summary>Metres from the line through a and b.</summary>
        static float Off(float2 a, float2 b, float2 p)
        {
            float2 d = math.normalizesafe(b - a);
            return math.abs((p.x - a.x) * d.y - (p.y - a.y) * d.x);
        }

        /// <summary>The ground behind the end of a rolling road's track, where its lorries come from; null where something is there or the track runs on.</summary>
        PavedPart Apron(PavedPart ramp)
        {
            PlatformTrack track = ramp.Track;
            if (track == null || (!track.StartDeadEnd && !track.EndDeadEnd)) return null;
            bool atStart = track.StartDeadEnd && (!track.EndDeadEnd || ramp.From < track.Length - ramp.To);
            float t = atStart ? 0f : 1f;
            float2 end = track.Curve.Position(t).xz, away = math.normalizesafe(track.Curve.Direction(t).xz, new float2(0f, 1f)) * (atStart ? -1f : 1f);
            var ground = new Rect2(end + away * (ApronMetres * 0.5f + 0.5f), away, new float2(ramp.Width, ApronMetres) * 0.5f);
            foreach (PavedPart p in m_Parts)
            {
                if (Meets(p.Rects, ground)) return null;
            }

            if (!IsFree(ground)) return null;
            ramp.HasApron = true;   // the way comes to the ground behind it instead
            var apron = new PavedPart { Surface = ramp.Surface, Ground = ground, Open = true, Served = true };
            Outline(apron);
            return apron;
        }

        /// <summary>The ground between a front and its road, run on a little under the road's own paving.</summary>
        void ToRoad(in Rect2 r)
        {
            float2 front = r.Centre + r.Forward * r.HalfSize.y;
            for (float metres = 0f; metres <= RoadReach; metres += 0.5f)
            {
                float2 p = front + r.Forward * metres;
                bool there = false;
                foreach (SiteLine road in m_Site.Roads) there |= DistanceTo(road, p) < road.HalfWidth - 0.5f;
                if (!there) continue;
                if (metres < 0.1f) return;
                var ground = new Rect2(front + r.Forward * (metres * 0.5f), r.Forward, new float2(r.HalfSize.x, metres * 0.5f));
                foreach (Rect2 b in m_Site.Blocks)
                {
                    if (Rect2.Overlap(b, ground)) return;
                }

                foreach (SiteLine track in m_Site.Tracks)
                {
                    if (Meets(track, ground)) return;
                }

                foreach (PavedPart part in m_Parts)
                {
                    if (Meets(part.Rects, ground)) return;
                }

                Flat(ground, TerminalPaving.Way);
                Fronts.Add(ground);
                return;
            }
        }

        static bool Meets(List<Rect2> rects, in Rect2 r)
        {
            foreach (Rect2 o in rects)
            {
                if (Rect2.Overlap(o, r)) return true;
            }

            return false;
        }

        static bool Meets(SiteLine line, in Rect2 r)
        {
            for (int i = 1; i < line.Points.Length; i++)
            {
                if (Rect2.Overlap(Along(line, i), r)) return true;
            }

            return false;
        }

        /// <summary>The ground of the stretch of a road or track up to its point <paramref name="i"/>.</summary>
        static Rect2 Along(SiteLine line, int i)
        {
            float2 a = line.Points[i - 1].xz, b = line.Points[i].xz;
            return new Rect2((a + b) * 0.5f, b - a, new float2(line.HalfWidth, math.distance(a, b) * 0.5f));
        }

        internal static float DistanceTo(SiteLine line, float2 p)
        {
            float best = float.PositiveInfinity;
            for (int i = 1; i < line.Points.Length; i++) best = math.min(best, math.distance(p, SurfaceGeometry.Nearest(line.Points[i - 1].xz, line.Points[i].xz, p)));
            return best;
        }

        bool IsFree(in Rect2 r)
        {
            foreach (Rect2 b in m_Site.Blocks)
            {
                if (Rect2.Overlap(b, r)) return false;
            }

            foreach (Rect2 b in m_Site.Gates)
            {
                if (Rect2.Overlap(b, r)) return false;
            }

            foreach (SiteLine l in m_Site.Roads)
            {
                if (Meets(l, r)) return false;
            }

            foreach (SiteLine l in m_Site.Tracks)
            {
                if (Meets(l, r)) return false;
            }

            foreach (float2 c in RingOf(r))
            {
                if (m_Site.Closed != null && m_Site.Closed(c)) return false;
            }

            return true;
        }

        // ---- the lorries' way ----------------------------------------------------------------

        /// <summary>Lays a stretch of way along a line.</summary>
        internal void AddWay(List<float2> line)
        {
            Ways.Add(line);
            int of = ++m_Pieces;
            foreach (float2[] quad in SurfaceGeometry.Band(line, TerminalWays.Width))
            {
                Patches.Add(new PavedPatch { Surface = TerminalPaving.Way, Ring = quad, Way = true, Of = of, Rims = 2 | 8 });
            }
        }

        /// <summary>
        /// The height of the way at each piece, once every way and crossing is known: the ground's, a raised place's where it
        /// is on one, a crossing's over a track, and a ramp down from both.
        /// </summary>
        void Climb(PavedPatch patch)
        {
            float2 lo = patch.Ring[0], hi = lo;
            foreach (float2 c in patch.Ring)
            {
                lo = math.min(lo, c);
                hi = math.max(hi, c);
            }

            // Only what is near enough to raise it: every corner of the mesh asks.
            var pads = new List<Pad>();
            foreach (Pad p in m_Pads)
            {
                float2 min = p.Ring[0], max = min;
                foreach (float2 c in p.Ring)
                {
                    min = math.min(min, c);
                    max = math.max(max, c);
                }

                if (math.length(math.max(math.max(min - hi, lo - max), 0f)) <= p.Raised / RampGrade + 1f) pads.Add(p);
            }

            var crossings = new List<WayCrossing>();
            foreach (WayCrossing c in Crossings)
            {
                float reach = c.Flat + math.max(0f, c.Top - m_Site.HeightAt(c.At) + 1f) / RampGrade;
                if (math.length(math.max(math.max(c.At - hi, lo - c.At), 0f)) <= reach) crossings.Add(c);
            }

            float lift = patch.Lift;
            patch.Height = q =>
            {
                float h = m_Site.HeightAt(q);
                foreach (Pad p in pads)
                {
                    if (SurfaceGeometry.Contains(p.Ring, q))
                    {
                        h = math.max(h, p.Height(q));
                        continue;
                    }

                    float2 at = SurfaceGeometry.NearestOn(p.Ring, true, q, out float away);
                    h = math.max(h, p.Height(at) - away * RampGrade);
                }

                foreach (WayCrossing c in crossings) h = math.max(h, Over(c, q) - lift);
                return h;
            };
        }

        /// <summary>The height a crossing gives the way at a point near it: level over the track, then down.</summary>
        internal static float Over(in WayCrossing c, float2 q)
        {
            float2 d = q - c.At;
            float along = math.abs(math.dot(d, c.Along)) - c.Flat, across = math.abs(d.x * c.Along.y - d.y * c.Along.x) - TerminalWays.Width * 0.5f - 1f;
            return c.Top - math.max(0f, math.max(along, across)) * RampGrade;
        }

        /// <summary>Gives each piece a level over those it lies on, and the way its heights.</summary>
        void Stack()
        {
            var boxes = new float4[Patches.Count];
            for (int i = 0; i < Patches.Count; i++)
            {
                m_Stop.ThrowIfCancellationRequested();
                PavedPatch p = Patches[i];
                float2 lo = p.Ring[0], hi = lo;
                foreach (float2 c in p.Ring)
                {
                    lo = math.min(lo, c);
                    hi = math.max(hi, c);
                }

                boxes[i] = new float4(lo, hi);
                for (int k = 0; k < i; k++)
                {
                    PavedPatch under = Patches[k];
                    if (under.Of == p.Of || under.Level < p.Level || boxes[k].x >= hi.x || boxes[k].z <= lo.x || boxes[k].y >= hi.y || boxes[k].w <= lo.y) continue;
                    if (SurfaceGeometry.Overlap(under.Ring, p.Ring)) p.Level = math.min(MaxLevel, under.Level + 1);
                }

                if (p.Way) Climb(p);
            }
        }

        // ---- the mesh ------------------------------------------------------------------------

        /// <summary>The triangles of it all by material, relative to <paramref name="origin"/>.</summary>
        public SurfaceMesher Lay(float2 origin)
        {
            var frame = new PatchFrame();
            var mesher = new SurfaceMesher(frame, origin);
            foreach (PavedPatch p in Patches)
            {
                m_Stop.ThrowIfCancellationRequested();
                frame.Patch = p;
                mesher.Add(new SurfaceItem { Kind = SurfaceKind.Area, Material = p.Surface, Points = p.Ring, World = p.Ring, Level = p.Level });
                if (p.Rims != 0 && mesher.Surfaces.TryGetValue(p.Surface, out SurfaceMesh mesh)) Edges(p, origin, mesh);
            }

            return mesher;
        }

        /// <summary>The sides of a piece that stands over the ground, down to it: seen from both sides, for a corner may look either way.</summary>
        void Edges(PavedPatch p, float2 origin, SurfaceMesh mesh)
        {
            for (int i = 0; i < p.Ring.Length; i++)
            {
                if ((p.Rims & 1 << i) == 0) continue;
                float2 a = p.Ring[i], b = p.Ring[(i + 1) % p.Ring.Length];
                int n = math.max(1, (int)math.ceil(math.distance(a, b) / SurfaceMesher.FineMetres));
                for (int k = 0; k < n; k++)
                {
                    float2 from = math.lerp(a, b, k / (float)n), to = math.lerp(a, b, (k + 1) / (float)n);
                    float ha = m_Site.HeightAt(from), hb = m_Site.HeightAt(to), ta = p.Top(from), tb = p.Top(to);
                    if (ta - ha <= p.Lift + 0.02f && tb - hb <= p.Lift + 0.02f) continue;
                    int first = mesh.Positions.Count;
                    float run = math.distance(a, b) * k / n, next = math.distance(a, b) * (k + 1) / n;
                    void Corner(float2 at, float y, float u, float v)
                    {
                        mesh.Positions.Add(new float3(at.x - origin.x, y, at.y - origin.y));
                        mesh.Uvs.Add(new float2(u, v));
                        mesh.Gloss.Add(0f);
                    }

                    for (int side = 0; side < 2; side++)
                    {
                        Corner(from, ta, run, 0f);
                        Corner(to, tb, next, 0f);
                        Corner(to, math.min(hb - 0.1f, tb), next, tb - hb + 0.1f);
                        Corner(from, math.min(ha - 0.1f, ta), run, ta - ha + 0.1f);
                    }

                    foreach (int v in s_Front) mesh.Triangles.Add(first + v);
                    foreach (int v in s_Back) mesh.Triangles.Add(first + 4 + v);
                }
            }
        }

        static readonly int[] s_Front = { 0, 1, 2, 0, 2, 3 }, s_Back = { 0, 2, 1, 0, 3, 2 };

        /// <summary>Gives the mesher the height of the piece being laid instead of the ground's.</summary>
        sealed class PatchFrame : ISurfaceFrame
        {
            public PavedPatch Patch;

            public bool Has(SurfaceAnchor anchor) => true;
            public float2 ToWorld(SurfaceAnchor anchor, float2 point) => point;
            public float2 FromWorld(SurfaceAnchor anchor, float2 world) => world;
            public SurfaceAnchor RoadAt(float2 world) => SurfaceAnchor.Ground;
            public float HeadingAt(SurfaceAnchor anchor, float2 world) => 0f;
            public float HeightAt(SurfaceAnchor anchor, float2 world) => Patch.Height(world);
        }
    }
}
