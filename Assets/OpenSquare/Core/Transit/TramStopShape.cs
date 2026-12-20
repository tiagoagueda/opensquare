using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>A stop trams call at on a street, as the lanes are built with it: where it stands along and across.</summary>
    public struct StopOnStreet
    {
        /// <summary>Its persistent id: where two stops would move the same lanes, the one made first does.</summary>
        public ulong Id;

        /// <summary>Its place along the street's curve (the curve's parameter).</summary>
        public float T;

        /// <summary>Metres from the centre line, positive to the right.</summary>
        public float Across;

        /// <summary>Its platform's length, metres (#1322, <see cref="TramStops.PlatformLength"/>); 0 for a platform as long as its model.</summary>
        public float Length;

        /// <summary>The platform's length it is built with, metres.</summary>
        public float Platform => Length > 0f ? Length : TramStops.PlatformMetres;
    }

    /// <summary>
    /// How one street is rebuilt round the tram stops in it (#1286), from their layouts
    /// (<see cref="TramStops.Layout(CrossSection, TrafficSide, TrafficSide, float, out TramStopLayout)"/>):
    /// <list type="bullet">
    /// <item>past a <see cref="TramStopForm.Cape"/> the lanes it takes run over the track beside it: they
    /// merge onto it before the cape and leave it after. The street's strips stay, flat where the cars cross;
    /// bicycles keep to their lane, over the cape;</item>
    /// <item>round a <see cref="TramStopForm.SideIsland"/> and a <see cref="TramStopForm.CentralPlatform"/> the
    /// strips narrow, none below its least width, or the nearest lane is taken and its traffic merges onto the
    /// next; the tracks spread round a central platform.</item>
    /// </list>
    /// All strips a stop moves do so together, over a taper each side of it, and are back in place before the
    /// street's ends, so junctions, turns, lane numbers and saves know nothing of it. Where the street is too
    /// short for the tapers the lanes move over less of the platform, and not at all where nothing is left.
    /// Where the paths of lanes come closer than a vehicle's width they share the road
    /// (<see cref="Stretches"/>): the traffic there goes in turns (<c>TrafficSim.SharedStretches.cs</c>).
    /// Derived: from the street and its stops, the same on every machine. Metres run along the centre line
    /// from the street's start, junctions included.
    /// </summary>
    public sealed class TramStopShape
    {
        /// <summary>The bend the traffic takes onto the track and off it, and the tracks round a platform, at its tightest, metres.</summary>
        public const float LaneRadius = 40f, TrackRadius = 60f;

        /// <summary>Shortest taper where the street is short, metres.</summary>
        public const float LeastTaper = 10f;

        /// <summary>The lanes run straight this far beyond each end of the platform, metres.</summary>
        public const float Margin = 2f;

        /// <summary>The shortest platform the lanes still move for, metres.</summary>
        const float LeastZone = 4f;

        /// <summary>Two lanes whose middles are nearer than this cannot be used side by side, metres (a tram and a car with a hand's breadth).</summary>
        public const float Clearance = 2.5f;

        /// <summary>Lanes that run on the same path past a stop, from where they come too close together to where they are apart again.</summary>
        public sealed class Stretch
        {
            public int[] Strips;
            public float From, To;
        }

        /// <summary>One stop's part of the street: strips moved from From to To, over a taper before and after.</summary>
        sealed class Zone
        {
            public TramStopLayout Layout;
            public float From, To, In, Out;

            /// <summary>The strips it moves, flattens or shares.</summary>
            public bool[] Touches;

            /// <summary>How far each lane's path moves, and the strips' edges where it stands.</summary>
            public float[] Path, Left, Right;

            /// <summary>Raised strips the traffic crosses: laid flat.</summary>
            public bool[] Flat;

            /// <summary>The strips whose lanes run together, a list for each carriageway.</summary>
            public readonly List<List<int>> Shared = new List<List<int>>();
            public float Start => From - In;
            public float End => To + Out;

            public float Ramp(float s)
            {
                if (s <= Start || s >= End) return 0f;
                if (s < From) return Smooth((s - Start) / In);
                return s > To ? Smooth((End - s) / Out) : 1f;
            }
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        const int Samples = 64;
        readonly float[] m_Along = new float[Samples + 1];
        readonly float[] m_Left, m_Right;
        readonly List<Zone> m_Zones = new List<Zone>();
        readonly List<Stretch> m_Stretches = new List<Stretch>();

        /// <summary>The curve's parameters the street's lanes run between (its junctions' trims).</summary>
        public readonly float T0, T1;

        TramStopShape(CrossSection section, in Bezier3 curve, float t0, float t1)
        {
            T0 = t0;
            T1 = t1;
            float3 at = curve.Position(0f);
            for (int i = 1; i <= Samples; i++)
            {
                float3 next = curve.Position(i / (float)Samples);
                m_Along[i] = m_Along[i - 1] + math.distance(at, next);
                at = next;
            }

            int n = section.Lanes.Count;
            m_Left = new float[n];
            m_Right = new float[n];
            for (int i = 0; i < n; i++)
            {
                float2 edges = section.LaneEdges(i);
                m_Left[i] = edges.x;
                m_Right[i] = edges.y;
            }
        }

        /// <summary>
        /// The shape of a street with these stops, or null when none changes it. <paramref name="curve"/> is its centre
        /// line, its lanes running from <paramref name="t0"/> to <paramref name="t1"/> of it;
        /// <paramref name="keepStart"/> and <paramref name="keepEnd"/> are metres at each end the lanes must be in
        /// place along (turn pockets).
        /// </summary>
        public static TramStopShape Of(CrossSection section, in Bezier3 curve, float t0, float t1, IReadOnlyList<StopOnStreet> stops,
            TrafficSide road, TrafficSide tram, float keepStart = 0f, float keepEnd = 0f)
        {
            if (stops == null || stops.Count == 0 || section == null || !section.Has(LaneType.LightRail) || t1 <= t0) return null;
            var shape = new TramStopShape(section, curve, t0, t1);
            float low = shape.MetresAt(t0) + 1f + keepStart, high = shape.MetresAt(t1) - 1f - keepEnd;
            var order = new List<StopOnStreet>(stops);
            order.Sort((a, b) =>
            {
                int c = a.Id.CompareTo(b.Id);
                if (c == 0) c = a.T.CompareTo(b.T);
                return c != 0 ? c : a.Across.CompareTo(b.Across);
            });
            foreach (StopOnStreet stop in order)
            {
                if (TramStops.Layout(section, road, tram, stop.Across, out TramStopLayout layout))
                {
                    shape.Add(section, layout, shape.MetresAt(math.saturate(stop.T)), stop.Platform, low, high);
                }
            }

            if (shape.m_Zones.Count == 0) return null;
            foreach (Zone zone in shape.m_Zones)
            {
                foreach (List<int> together in zone.Shared) shape.AddStretch(zone, together);
            }

            return shape;
        }

        /// <summary>Metres along the centre line at a parameter of the street's curve.</summary>
        public float MetresAt(float t)
        {
            float x = math.saturate(t) * Samples;
            int i = math.min((int)x, Samples - 1);
            return math.lerp(m_Along[i], m_Along[i + 1], x - i);
        }

        /// <summary>The parameter of the street's curve so many metres along.</summary>
        public float ParameterAt(float metres)
        {
            int low = 0, high = Samples;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (m_Along[mid] <= metres) low = mid;
                else high = mid;
            }

            float step = m_Along[high] - m_Along[low];
            return math.saturate((low + (step > 1e-6f ? (metres - m_Along[low]) / step : 0f)) / Samples);
        }

        /// <summary>Where lanes share the road.</summary>
        public IReadOnlyList<Stretch> Stretches => m_Stretches;

        /// <summary>Whether a strip's lane or edges move anywhere.</summary>
        public bool Moves(int strip)
        {
            foreach (Zone z in m_Zones)
            {
                if (strip < z.Touches.Length && z.Touches[strip]) return true;
            }

            return false;
        }

        /// <summary>How far the path of strip <paramref name="strip"/>'s lane lies to the right of its usual line, so many metres along.</summary>
        public float PathShift(int strip, float metres)
        {
            float shift = 0f;
            foreach (Zone z in m_Zones)
            {
                if (strip < z.Path.Length && z.Path[strip] != 0f) shift += z.Path[strip] * z.Ramp(metres);
            }

            return shift;
        }

        /// <summary>Where a strip's lane runs aside of its usual line (#1322): metres along the centre line where it starts to bend, is clear, starts back and is back.</summary>
        public List<(float start, float from, float to, float end)> Bends(int strip)
        {
            var bends = new List<(float start, float from, float to, float end)>();
            foreach (Zone z in m_Zones)
            {
                if (strip < z.Path.Length && math.abs(z.Path[strip]) >= 0.01f) bends.Add((z.Start, z.From, z.To, z.End));
            }

            return bends;
        }

        /// <summary>
        /// The bends of a strip's lane off its usual line and back onto it (#1322): metres along the centre line and the
        /// radius at their tightest, where each taper starts and ends. In order along the street.
        /// </summary>
        public List<(float from, float to, float radius)> Tapers(int strip)
        {
            var tapers = new List<(float from, float to, float radius)>();
            foreach (Zone z in m_Zones)
            {
                float shift = strip < z.Path.Length ? math.abs(z.Path[strip]) : 0f;
                if (shift < 0.01f) continue;
                // The ramp 3x² - 2x³ over a taper of length L bends at most 6 shift / L².
                tapers.Add((z.Start, z.From, z.In * z.In / (6f * shift)));
                tapers.Add((z.To, z.End, z.Out * z.Out / (6f * shift)));
            }

            tapers.Sort((a, b) => a.from.CompareTo(b.from));
            return tapers;
        }

        /// <summary>The traffic has left a kerb lane's side once it is this much further from it, metres: nobody parks there (#1322).</summary>
        const float LeavesKerb = 1f;

        /// <summary>
        /// Where no car parks in a parking strip because of the stops (#1322): along a cape, which takes the strip, and beside
        /// the tapers once the lane next to it is away from it; and where an island or a platform leaves the strip narrower
        /// than a parked car. Metres along the centre line, in order, apart from each other.
        /// </summary>
        public List<float2> NoParking(int strip, float leastWidth)
        {
            var closed = new List<float2>();
            foreach (Zone z in m_Zones)
            {
                float away = 0f, gone = 1f; // the ramp at which it is closed
                if (z.Layout.Form == TramStopForm.Cape && strip < z.Path.Length && (strip > z.Layout.Track) == (z.Layout.Far > z.Layout.Near))
                {
                    foreach (float path in z.Path) away = math.max(away, math.abs(path));
                    gone = math.saturate(LeavesKerb / math.max(away, LeavesKerb));
                }
                else
                {
                    float usual = m_Right[strip] - m_Left[strip], left = z.Right[strip] - z.Left[strip];
                    if (left >= math.min(usual, leastWidth) - 1e-3f) continue;
                    gone = math.saturate((usual - leastWidth) / math.max(usual - left, 1e-3f));
                }

                float share = Unsmooth(gone);
                closed.Add(new float2(z.Start + z.In * share, z.End - z.Out * share));
            }

            closed.Sort((a, b) => a.x.CompareTo(b.x));
            for (int i = closed.Count - 1; i > 0; i--)
            {
                if (closed[i].x > closed[i - 1].y) continue;
                closed[i - 1] = new float2(closed[i - 1].x, math.max(closed[i - 1].y, closed[i].y));
                closed.RemoveAt(i);
            }

            return closed;
        }

        /// <summary>Strips of the street it was made for.</summary>
        public int StripCount => m_Left.Length;

        /// <summary>A strip's edges where no stop moves it, to the right of the centre line.</summary>
        public float2 Usual(int strip) => new float2(m_Left[strip], m_Right[strip]);

        /// <summary>A strip's edges so many metres along, to the right of the centre line.</summary>
        public float2 Edges(int strip, float metres)
        {
            float left = m_Left[strip], right = m_Right[strip];
            foreach (Zone z in m_Zones)
            {
                if (!z.Touches[strip]) continue;
                float ramp = z.Ramp(metres);
                left += (z.Left[strip] - m_Left[strip]) * ramp;
                right += (z.Right[strip] - m_Right[strip]) * ramp;
            }

            return new float2(left, right);
        }

        /// <summary>Whether a raised strip lies flat there, where traffic crosses it on its way onto the track and off it.</summary>
        public bool IsFlat(int strip, float metres)
        {
            foreach (Zone z in m_Zones)
            {
                if (strip < z.Flat.Length && z.Flat[strip] && metres > z.Start && metres < z.End) return true;
            }

            return false;
        }

        /// <summary>A number that changes with the shape, for what is drawn from it.</summary>
        public int Stamp
        {
            get
            {
                int h = unchecked((17 * 31 + m_Left.Length) * 31 + (int)math.round(m_Along[Samples] * 100f));
                foreach (Zone z in m_Zones)
                {
                    h = unchecked(h * 31 + (int)z.Layout.Form);
                    h = unchecked(h * 31 + (int)math.round(z.Layout.Offset * 100f));
                    h = unchecked(h * 31 + (int)math.round(z.From * 100f));
                    h = unchecked(h * 31 + (int)math.round(z.To * 100f));
                    h = unchecked(h * 31 + (int)math.round(z.In * 100f));
                    h = unchecked(h * 31 + (int)math.round(z.Out * 100f));
                }

                return h;
            }
        }

        void Add(CrossSection section, TramStopLayout layout, float at, float platform, float low, float high)
        {
            int n = m_Left.Length;
            var zone = new Zone
            {
                Layout = layout, Touches = new bool[n], Path = new float[n], Flat = new bool[n],
                Left = (float[])m_Left.Clone(), Right = (float[])m_Right.Clone(),
            };
            switch (layout.Form)
            {
                case TramStopForm.Cape: ShapeCape(section, zone); break;
                case TramStopForm.SideIsland: ShapeIsland(section, zone); break;
                case TramStopForm.CentralPlatform: ShapeCentral(section, zone); break;
                default: return;
            }

            // The tapers: as long as the furthest lane's bend needs, shorter where the street is.
            float taper = 0f;
            for (int i = 0; i < n; i++)
            {
                float radius = section.Lanes[i].Type.IsTrack() ? TrackRadius : LaneRadius;
                taper = math.max(taper, math.sqrt(6f * radius * math.abs(zone.Path[i])));
            }

            if (taper <= 0f) return; // nothing moves
            taper = math.max(taper, LeastTaper);
            float half = platform * 0.5f + Margin;
            zone.In = math.clamp(at - half - low, LeastTaper, taper);
            zone.Out = math.clamp(high - at - half, LeastTaper, taper);
            zone.From = math.max(at - half, low + zone.In);
            zone.To = math.min(at + half, high - zone.Out);
            if (zone.To - zone.From < LeastZone) return; // no room between the junctions: the lanes stay

            foreach (Zone other in m_Zones)
            {
                if (!Overlaps(zone, other)) continue;
                // Two stops alike one after the other (a platform each for two lines): one longer zone.
                bool alike = other.Layout.Form == layout.Form && math.abs(other.Layout.Near - layout.Near) < 0.01f && math.abs(other.Layout.Far - layout.Far) < 0.01f;
                if (!alike) return;
                float from = math.min(zone.From, other.From), to = math.max(zone.To, other.To);
                float intake = from == other.From ? other.In : zone.In, outlet = to == other.To ? other.Out : zone.Out;
                (zone.From, zone.To, zone.In, zone.Out) = (from, to, intake, outlet);
                foreach (Zone third in m_Zones)
                {
                    if (third != other && Overlaps(zone, third)) return;
                }

                m_Zones[m_Zones.IndexOf(other)] = zone;
                return;
            }

            m_Zones.Add(zone);
        }

        static bool Overlaps(Zone a, Zone b)
        {
            if (a.Start >= b.End || b.Start >= a.End) return false;
            for (int i = 0; i < a.Touches.Length; i++)
            {
                if (a.Touches[i] && b.Touches[i]) return true;
            }

            return false;
        }

        float Middle(int strip) => (m_Left[strip] + m_Right[strip]) * 0.5f;

        void ShapeCape(CrossSection section, Zone zone)
        {
            int track = zone.Layout.Track;
            int outer = track;
            var together = new List<int> { track };
            foreach (int lane in zone.Layout.Held)
            {
                if (!TramStops.TakesCars(section.Lanes[lane].Type)) continue;
                zone.Path[lane] = Middle(track) - Middle(lane);
                zone.Touches[lane] = true;
                together.Add(lane);
                if (math.abs(lane - track) > math.abs(outer - track)) outer = lane;
            }

            if (together.Count < 2) return;
            zone.Touches[track] = true;
            zone.Shared.Add(together);
            for (int i = math.min(track, outer) + 1; i < math.max(track, outer); i++)
            {
                zone.Touches[i] = true;
                zone.Flat[i] = true; // a kerb between the lanes and the track is laid flat where they cross
            }
        }

        void ShapeIsland(CrossSection section, Zone zone)
        {
            int side = zone.Layout.Facing < 0f ? 1 : -1;
            Narrow(section, zone, zone.Layout.Track, side);
        }

        void ShapeCentral(CrossSection section, Zone zone)
        {
            if (zone.Layout.TrackShift <= 0f) return;
            int left = -1, right = -1;
            for (int i = 0; i < m_Left.Length; i++)
            {
                if (section.Lanes[i].Type != LaneType.LightRail) continue;
                if (Middle(i) < zone.Layout.Offset) left = i;
                else if (right < 0) right = i;
            }

            if (left < 0 || right < 0) return;
            for (int i = left + 1; i < right; i++)
            {
                // What lay between the tracks fills the room under the platform.
                zone.Touches[i] = true;
                float share = m_Left[right] - m_Right[left];
                zone.Left[i] = zone.Layout.Near + (m_Left[i] - m_Right[left]) / share * (zone.Layout.Far - zone.Layout.Near);
                zone.Right[i] = zone.Layout.Near + (m_Right[i] - m_Right[left]) / share * (zone.Layout.Far - zone.Layout.Near);
            }

            foreach ((int track, int side) in new[] { (left, -1), (right, 1) })
            {
                float shift = side * zone.Layout.TrackShift;
                zone.Touches[track] = true;
                zone.Path[track] = shift;
                zone.Left[track] += shift;
                zone.Right[track] += shift;
                Narrow(section, zone, track, side);
            }
        }

        /// <summary>The strips beyond a track on one side at the widths the layout keeps, stacked from the kerb inwards; each lane's path to the middle of what is left of it, a taken lane's onto the next.</summary>
        void Narrow(CrossSection section, Zone zone, int track, int side)
        {
            int n = m_Left.Length;
            int last = side > 0 ? n - 1 : 0;
            float edge = side > 0 ? m_Right[last] : m_Left[last];
            for (int i = last; i != track; i -= side)
            {
                float width = m_Right[i] - m_Left[i];
                foreach ((int strip, float keeps) in zone.Layout.Narrowed)
                {
                    if (strip == i) width = keeps;
                }

                (zone.Left[i], zone.Right[i]) = side > 0 ? (edge - width, edge) : (edge, edge + width);
                edge -= side * width;
                float middle = (zone.Left[i] + zone.Right[i]) * 0.5f;
                zone.Path[i] = middle - Middle(i);
                zone.Touches[i] = zone.Left[i] != m_Left[i] || zone.Right[i] != m_Right[i];
            }

            // Lanes taken whole: their traffic merges onto the nearest lane going its way.
            for (int i = track + side; i >= 0 && i < n; i += side)
            {
                if (zone.Right[i] - zone.Left[i] > 0.01f || section.Lanes[i].Type.IsTrack() || !section.Lanes[i].Type.IsForMovingVehicles()) continue;
                for (int into = i + side; into >= 0 && into < n; into += side)
                {
                    LaneSpec lane = section.Lanes[into];
                    if (!TramStops.TakesCars(lane.Type) || lane.Direction != section.Lanes[i].Direction || zone.Right[into] - zone.Left[into] <= 0.01f) continue;
                    zone.Path[i] = (zone.Left[into] + zone.Right[into]) * 0.5f - Middle(i);
                    zone.Touches[into] = true;
                    List<int> together = zone.Shared.Find(g => g[0] == into);
                    if (together == null) zone.Shared.Add(together = new List<int> { into });
                    together.Add(i);
                    break;
                }
            }
        }

        /// <summary>The stretch where lanes that run together past a zone are too close to pass each other.</summary>
        void AddStretch(Zone zone, List<int> together)
        {
            together.Sort();
            // How far the tapers must be along before any two come too close.
            float ramp = 1f;
            for (int a = 0; a < together.Count; a++)
            {
                for (int b = a + 1; b < together.Count; b++)
                {
                    int p = together[a], q = together[b];
                    float apart = math.abs(Middle(p) - Middle(q));
                    float closes = apart - math.abs(Middle(p) + zone.Path[p] - Middle(q) - zone.Path[q]);
                    if (closes > 1e-3f) ramp = math.min(ramp, math.saturate((apart - Clearance) / closes));
                }
            }

            float share = Unsmooth(ramp);
            m_Stretches.Add(new Stretch { Strips = together.ToArray(), From = zone.Start + zone.In * share, To = zone.End - zone.Out * share });
        }

        /// <summary>How far along a taper its ramp reaches <paramref name="y"/>.</summary>
        static float Unsmooth(float y)
        {
            float low = 0f, high = 1f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) * 0.5f;
                if (Smooth(mid) < y) low = mid;
                else high = mid;
            }

            return (low + high) * 0.5f;
        }
    }
}
