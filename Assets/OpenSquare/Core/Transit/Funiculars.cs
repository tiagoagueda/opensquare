using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>A kind of funicular the player builds (<see cref="Funiculars"/>).</summary>
    public sealed class FunicularType
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>The first year it can be built, or 0 for any (the HUD greys the tool before it; see <see cref="Transport.TransportEra"/>).</summary>
        public int FirstYear;

        /// <summary>The group its tool is listed in (issue #610); left out, its kind's.</summary>
        public Transport.TransportGroup Group;

        /// <summary>
        /// True: the track is laid in the street and follows the ground, as
        /// Lisbon's ascensores do; false: it runs on its own formation on one
        /// steady grade from station to station, over embankments and short
        /// viaducts or through cuttings.
        /// </summary>
        public bool Street;

        public int GaugeMm;

        /// <summary>Places in each of the two cars, seated and standing.</summary>
        public int CarPlaces;

        /// <summary>Length of a car, metres (drawn, and kept clear at the stations).</summary>
        public float CarLengthM;

        /// <summary>
        /// The car's and the station's models, as &lt;package id&gt;/&lt;asset id&gt;:
        /// drawn tilted to the track, +Z uphill, the origin on the track at rail
        /// level (the car's middle; the middle of the berth where a car stands at
        /// the station). Boxes are drawn until they exist.
        /// </summary>
        public string CarAsset;
        public string StationAsset;

        /// <summary>Top speed on the cable, m/s, and how fast it gets there, m/s².</summary>
        public float SpeedMs;
        public float AccelerationMs2;

        /// <summary>Seconds both cars stand at their stations between trips (doors, boarding, the signal to go).</summary>
        public int DwellSeconds;

        /// <summary>Average gradient the line may have, percent: gentler lines are for trams; steeper ones the cars cannot take.</summary>
        public float MinGradientPct;
        public float MaxGradientPct;

        /// <summary>Length along the slope the haulage takes, metres.</summary>
        public float MinLengthM;
        public float MaxLengthM;

        /// <summary>Furthest the track of an own-formation line may stand above or below the ground, metres.</summary>
        public float MaxEarthworksM;

        /// <summary>
        /// Least radius the track may curve round in plan, metres (issue #1144):
        /// a street line follows its street round tighter bends than a hill line
        /// on its own formation, whose long cars need gentler ones.
        /// </summary>
        public float MinRadiusM = 50f;

        /// <summary>Building: track (cable pulleys, conduit or formation) per metre along the slope, each station, each car, cents.</summary>
        public long TrackCentsPerMetre;
        public long StationCents;
        public long CarCents;

        /// <summary>Crew aboard each car (the brakeman of a Lisbon ascensor), and the haulage's electricity per kilometre the cable moves, kWh.</summary>
        public int CrewPerCar = 1;
        public float EnergyKwhPerKm;
    }

    /// <summary>
    /// The shape of a funicular as surveyed: along the slope, across the map,
    /// how far up, and how steep. Bottom station first.
    /// </summary>
    public struct FunicularProfile
    {
        /// <summary>Length of track along the slope, metres.</summary>
        public float LengthM;

        /// <summary>Distance between the stations across the map, metres.</summary>
        public float HorizontalM;

        /// <summary>Height from the bottom station to the top one, metres.</summary>
        public float RiseM;

        /// <summary>Rise over horizontal distance, percent.</summary>
        public float AverageGradientPct;

        /// <summary>The steepest stretch, percent (the average for an own-formation line).</summary>
        public float SteepestGradientPct;

        /// <summary>The steepest fall on the way up, percent (0 when it climbs all the way; street lines only).</summary>
        public float DipPct;

        /// <summary>Own formation: the furthest and the average height of the track above (or below) the ground, metres.</summary>
        public float MaxEarthworksM;
        public float MeanEarthworksM;

        /// <summary>Of <see cref="MeanEarthworksM"/>, what lies below the ground (a line with heights of its own only).</summary>
        public float MeanCutM;

        /// <summary>The cuttings were surveyed and priced as dug, cents (#1763): they then count here and not in the track's price.</summary>
        public bool CuttingsPriced;
        public long CuttingCents;

        /// <summary>Metres of it in tunnel, what the tunnels cost with their stations below ground, cents, and the days they take to dig (#1679).</summary>
        public float TunnelM;
        public long TunnelCents;
        public int TunnelDays;

        /// <summary>Metres of it on bridges and viaducts, along the ground plane, and what they cost, cents (#1765).</summary>
        public float BridgeM;
        public long BridgeCents;
    }

    /// <summary>
    /// How a funicular on its own formation goes into the ground (#1679): how deep its stations lie, and at which
    /// depth it passes each bend, so its grade may change there. Where it runs deep enough it is a tunnel.
    /// </summary>
    public struct FunicularDig
    {
        /// <summary>False: a line laid on the ground, as before.</summary>
        public bool Tunnel;

        /// <summary>Metres of the rails below the ground at the bottom and the top station.</summary>
        public float BottomDepth, TopDepth;

        /// <summary>Metres below the ground at each bend, from the bottom; NaN or left out keeps one even grade past it.</summary>
        public float[] BendDepths;

        /// <summary>The design of its bridges (#1765); the game's own pick when left out. It counts for a line on the ground too.</summary>
        public Roads.Bridges.BridgeAsk Bridges;

        /// <summary>The same line named from its other end.</summary>
        public readonly FunicularDig Turned()
        {
            var d = new FunicularDig { Tunnel = Tunnel, BottomDepth = TopDepth, TopDepth = BottomDepth, Bridges = Bridges };
            if (BendDepths != null)
            {
                d.BendDepths = (float[])BendDepths.Clone();
                Array.Reverse(d.BendDepths);
            }

            return d;
        }
    }

    /// <summary>
    /// A funicular's track in plan (issue #1144), bottom station first:
    /// straight legs between the points the player picked, round each bend on
    /// an arc of the type's least radius, with a straight berth at each
    /// station. <see cref="S"/> is the horizontal distance from the bottom
    /// station to each point. The cars still pass half way along it, so the
    /// passing loop stays at the middle of the length however it bends.
    /// Deterministic: the same points give the same track.
    /// </summary>
    public sealed class FunicularTrack
    {
        /// <summary>The sharpest turn at a bend, radians: more and the track doubles back on itself.</summary>
        public const float MaxBendTurn = (float)(Math.PI / 2.0);

        /// <summary>The angle between points drawn along a curve, radians.</summary>
        public const float ArcStep = (float)(Math.PI / 36.0);

        public readonly List<float> X = new List<float>();
        public readonly List<float> Z = new List<float>();
        public readonly List<float> S = new List<float>();

        /// <summary>Metres along the ground plane to each point the player picked: 0, the middle of each bend, the length.</summary>
        public readonly List<float> PointS = new List<float>();

        /// <summary>
        /// Where the grade changes, and the rails' height there (#1679): metres along the ground plane, the height,
        /// metres along the track. Empty for one even grade, or a street line on the ground.
        /// </summary>
        public readonly List<float> GradeS = new List<float>(), GradeY = new List<float>(), GradeAlong = new List<float>();

        /// <summary>Its heights are its own (<see cref="GradeS"/>).</summary>
        public bool Graded => GradeS.Count >= 2;

        /// <summary>Sets where the grade changes, both ends included, in order.</summary>
        public void SetGrades(IReadOnlyList<(float s, float y)> points)
        {
            GradeS.Clear();
            GradeY.Clear();
            GradeAlong.Clear();
            foreach ((float s, float y) in points)
            {
                int last = GradeS.Count - 1;
                if (last >= 0 && s - GradeS[last] < 0.01f) continue;
                float ds = last >= 0 ? s - GradeS[last] : 0f, dy = last >= 0 ? y - GradeY[last] : 0f;
                GradeAlong.Add(last >= 0 ? GradeAlong[last] + (float)Math.Sqrt(ds * ds + dy * dy) : 0f);
                GradeS.Add(s);
                GradeY.Add(y);
            }
        }

        static float Between(List<float> from, List<float> to, float at)
        {
            for (int i = 1; i < from.Count; i++)
            {
                if (at <= from[i] || i == from.Count - 1)
                {
                    float span = from[i] - from[i - 1];
                    return to[i - 1] + (to[i] - to[i - 1]) * (span > 1e-6f ? Math.Max(0f, Math.Min(1f, (at - from[i - 1]) / span)) : 0f);
                }
            }

            return to.Count > 0 ? to[0] : 0f;
        }

        /// <summary>The rails' height <paramref name="horizontal"/> metres along the ground plane (a graded track's).</summary>
        public float HeightAt(float horizontal) => Between(GradeS, GradeY, horizontal);

        /// <summary>Metres along the track as metres along the ground plane, and back (a graded track's).</summary>
        public float HorizontalAt(float along) => Between(GradeAlong, GradeS, along);
        public float AlongAt(float horizontal) => Between(GradeS, GradeAlong, horizontal);

        /// <summary>The track's running line, points at most <paramref name="step"/> metres apart, every corner and change of grade among them (a graded track's).</summary>
        public List<System.Numerics.Vector3> Route(float step)
        {
            var at = new List<float>(S);
            at.AddRange(GradeS);
            at.Sort();
            var route = new List<System.Numerics.Vector3>();
            float before = 0f;
            for (int i = 0; i < at.Count; i++)
            {
                float s = Math.Min(at[i], HorizontalM);
                if (i > 0 && s - before < 0.05f) continue;
                int pieces = i == 0 ? 1 : Math.Max(1, (int)Math.Ceiling((s - before) / step));
                for (int k = 1; k <= pieces; k++)
                {
                    float d = before + (s - before) * k / pieces;
                    At(d, out float x, out float z);
                    route.Add(new System.Numerics.Vector3(x, HeightAt(d), z));
                }

                before = s;
            }

            return route;
        }

        /// <summary>Why it cannot be laid (English, marked for translation), or null.</summary>
        public string Problem;

        public bool Ok => Problem == null;

        public int Count => X.Count;

        /// <summary>Horizontal length from station to station, metres.</summary>
        public float HorizontalM => S.Count > 0 ? S[S.Count - 1] : 0f;

        /// <summary>The sharpest bend the player asked for, degrees (0 for a straight line).</summary>
        public float SharpestBendDegrees;

        void Add(float x, float z)
        {
            float s = 0f;
            if (X.Count > 0)
            {
                float dx = x - X[X.Count - 1], dz = z - Z[Z.Count - 1];
                float step = (float)Math.Sqrt(dx * dx + dz * dz);
                if (step < 0.01f)
                {
                    return;
                }

                s = S[S.Count - 1] + step;
            }

            X.Add(x);
            Z.Add(z);
            S.Add(s);
        }

        /// <summary>A track as built, from its points in order (no arcs worked out again).</summary>
        public static FunicularTrack Of(IReadOnlyList<(float x, float z)> points)
        {
            var track = new FunicularTrack();
            if (points != null)
            {
                foreach ((float x, float z) in points) track.Add(x, z);
            }

            return track;
        }

        /// <summary>
        /// Lays the track through <paramref name="points"/>: the bottom
        /// station, the bends in order, the top station. Always returns a
        /// track; check <see cref="Problem"/>.
        /// </summary>
        public static FunicularTrack Plan(FunicularType type, IReadOnlyList<(float x, float z)> points)
        {
            var track = new FunicularTrack();
            if (type == null || points == null || points.Count < 2)
            {
                // TRANSLATORS: why a funicular cannot be built, shown by the cursor in the funicular tool when it cannot be built there.
                track.Problem = Translations.Mark("A funicular needs two stations.");
                return track;
            }

            int n = points.Count;
            var length = new float[n - 1];
            var ux = new float[n - 1];
            var uz = new float[n - 1];
            for (int i = 0; i + 1 < n; i++)
            {
                float dx = points[i + 1].x - points[i].x, dz = points[i + 1].z - points[i].z;
                length[i] = (float)Math.Sqrt(dx * dx + dz * dz);
                if (length[i] < 1f)
                {
                    // TRANSLATORS: why a funicular cannot be built: two points clicked at the same place; shown by the cursor in the funicular tool when it cannot be built there.
                    track.Problem = Translations.Mark("Two points of the line are on top of each other.");
                    return track;
                }

                ux[i] = dx / length[i];
                uz[i] = dz / length[i];
            }

            var turn = new float[n];
            var tangent = new float[n];
            float radius = Math.Max(1f, type.MinRadiusM);
            for (int i = 1; i + 1 < n; i++)
            {
                float dot = Math.Max(-1f, Math.Min(1f, ux[i - 1] * ux[i] + uz[i - 1] * uz[i]));
                turn[i] = (float)Math.Acos(dot);
                track.SharpestBendDegrees = Math.Max(track.SharpestBendDegrees, (float)(turn[i] * 180.0 / Math.PI));
                if (turn[i] > MaxBendTurn + 1e-4f)
                {
                    // TRANSLATORS: why a funicular cannot be built: a bend turns more than a right angle; shown by the cursor in the funicular tool when it cannot be built there.
                    track.Problem = Translations.Mark("The track turns back on itself: a funicular bends a right angle at most.");
                    return track;
                }

                tangent[i] = turn[i] < 1e-3f ? 0f : radius * (float)Math.Tan(turn[i] * 0.5f);
            }

            // A car stands at each station on a straight berth.
            float berth = type.CarLengthM;
            for (int i = 0; i + 1 < n; i++)
            {
                float need = tangent[i] + tangent[i + 1] + (i == 0 && tangent[i + 1] > 0f ? berth : 0f) + (i + 1 == n - 1 && tangent[i] > 0f ? berth : 0f);
                if (need > length[i] + 0.01f)
                {
                    // TRANSLATORS: why a funicular cannot be built: the points are too close for its track to curve round the bend; shown by the cursor in the funicular tool when it cannot be built there.
                    track.Problem = Translations.Mark("A bend is too tight for this funicular: move the points further apart.");
                    return track;
                }
            }

            track.Add(points[0].x, points[0].z);
            track.PointS.Add(0f);
            for (int i = 1; i + 1 < n; i++)
            {
                if (tangent[i] < 0.01f)
                {
                    track.Add(points[i].x, points[i].z);
                    track.PointS.Add(track.HorizontalM);
                    continue;
                }

                // Round the bend: from the tangent point on the leg in, about the centre on the inside.
                float t = tangent[i];
                float ax = points[i].x - ux[i - 1] * t, az = points[i].z - uz[i - 1] * t;
                float dot = ux[i - 1] * ux[i] + uz[i - 1] * uz[i];
                float px = ux[i] - ux[i - 1] * dot, pz = uz[i] - uz[i - 1] * dot;
                float pl = (float)Math.Sqrt(px * px + pz * pz);
                px /= pl;
                pz /= pl;
                float cx = ax + px * radius, cz = az + pz * radius;
                int m = Math.Max(2, (int)Math.Ceiling(turn[i] / ArcStep));
                float arcFrom = track.S[track.Count - 1] + Distance(track.X[track.Count - 1], track.Z[track.Count - 1], ax, az);
                for (int k = 0; k <= m; k++)
                {
                    double phi = turn[i] * k / m;
                    float c = (float)Math.Cos(phi), sn = (float)Math.Sin(phi);
                    track.Add(cx + (ax - cx) * c + ux[i - 1] * radius * sn, cz + (az - cz) * c + uz[i - 1] * radius * sn);
                }

                track.PointS.Add((arcFrom + track.HorizontalM) * 0.5f);
            }

            track.Add(points[n - 1].x, points[n - 1].z);
            track.PointS.Add(track.HorizontalM);
            return track;
        }

        static float Distance(float ax, float az, float bx, float bz) => (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));

        /// <summary>The point <paramref name="horizontal"/> metres along the track from the bottom station, in plan.</summary>
        public void At(float horizontal, out float x, out float z)
        {
            x = z = 0f;
            if (Count == 0)
            {
                return;
            }

            for (int i = 1; i < Count; i++)
            {
                if (S[i] >= horizontal)
                {
                    float span = S[i] - S[i - 1];
                    float f = span > 0f ? Math.Max(0f, (horizontal - S[i - 1]) / span) : 0f;
                    x = X[i - 1] + (X[i] - X[i - 1]) * f;
                    z = Z[i - 1] + (Z[i] - Z[i - 1]) * f;
                    return;
                }
            }

            x = X[Count - 1];
            z = Z[Count - 1];
        }

        /// <summary>The heading of the track at an end, a unit vector pointing up the line (bottom: away from the bottom station; top: into the top one).</summary>
        public void EndDirection(bool top, out float dx, out float dz)
        {
            dx = 0f;
            dz = 1f;
            if (Count < 2)
            {
                return;
            }

            int a = top ? Count - 2 : 0, b = top ? Count - 1 : 1;
            float x = X[b] - X[a], z = Z[b] - Z[a];
            float l = (float)Math.Sqrt(x * x + z * z);
            if (l > 1e-4f)
            {
                dx = x / l;
                dz = z / l;
            }
        }

        /// <summary>Shortest distance from a point to the track in plan, metres.</summary>
        public float DistanceTo(float x, float z)
        {
            if (Count == 0)
            {
                return float.MaxValue;
            }

            float best = float.MaxValue;
            for (int i = 0; i < Math.Max(1, Count - 1); i++)
            {
                int j = Math.Min(Count - 1, i + 1);
                best = Math.Min(best, SegmentDistance(x, z, X[i], Z[i], X[j], Z[j]));
            }

            return best;
        }

        /// <summary>Shortest distance from (px, pz) to the segment a-b, metres.</summary>
        public static float SegmentDistance(float px, float pz, float ax, float az, float bx, float bz)
        {
            float abx = bx - ax, abz = bz - az;
            float len2 = abx * abx + abz * abz;
            float t = len2 > 0f ? Math.Max(0f, Math.Min(1f, ((px - ax) * abx + (pz - az) * abz) / len2)) : 0f;
            float dx = px - (ax + abx * t), dz = pz - (az + abz * t);
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>Where the two cars are at a moment (<see cref="Funiculars.StateAt"/>).</summary>
    public struct FunicularState
    {
        /// <summary>Distance of each car from the bottom station along the track, metres; they always add up to the length.</summary>
        public float CarA;
        public float CarB;

        /// <summary>True while the cable runs; false while both cars stand at the stations.</summary>
        public bool Moving;

        /// <summary>True when car A is going up on this trip (or, standing, about to).</summary>
        public bool CarAUp;

        /// <summary>Trips completed since the line opened.</summary>
        public long Trips;
    }

    /// <summary>
    /// Funiculars (issue #197; docs/TRANSIT.md, "Funiculars"): two cars on
    /// one cable over a pulley at the top, so one goes up as the other comes
    /// down and each balances the other. They meet half way, at the passing
    /// loop, and stand at the stations together. The model is Lisbon's
    /// ascensores (Glória, Bica, Lavra: street track at 11 to 23 %) and hill
    /// funiculars on their own formation. Pure arithmetic: where the cars are
    /// at any second (so nothing about them needs saving), capacity, the
    /// line in the journey planner's network, and running costs. The simulation places and runs them
    /// (Simulation/Transport/FunicularLines.cs).
    /// </summary>
    public static class Funiculars
    {
        /// <summary>Survey step along the line, metres.</summary>
        public const float SampleStepM = 10f;

        /// <summary>A street line may fall this much between survey points before it counts as a dip, metres.</summary>
        public const float DipToleranceM = 0.25f;

        /// <summary>Service hours: from 07:00 to 23:00.</summary>
        public const int FirstHour = 7;
        public const int LastHour = 23;

        /// <summary>Electricity for the haulage, cents per kWh: the ruleset's one traction price (#1373, <see cref="EnergyPrices"/>).</summary>
        public static long EnergyCentsPerKwh => EnergyPrices.ElectricityCentsPerKwh;

        /// <summary>The crew, cents an hour with overheads (as a bus driver).</summary>
        public const long CrewCentsPerHour = 2_800;

        /// <summary>Yearly upkeep of the track, stations, cable and cars, basis points of what they cost to build.</summary>
        public const int UpkeepBpPerYear = 200;

        /// <summary>The types in play: package data (issue #79, <see cref="OpenSquare.Core.Transport.TransportContent"/>), the base game's in <c>core.transport/transport/funiculars.toml</c>.</summary>
        static IReadOnlyList<FunicularType> s_Types => OpenSquare.Core.Transport.TransportContent.Current.Funiculars.All;

        public static IReadOnlyList<FunicularType> Types => s_Types;

        public static FunicularType Type(string id)
        {
            foreach (FunicularType t in s_Types)
            {
                if (string.Equals(t.Id, id, StringComparison.Ordinal))
                {
                    return t;
                }
            }

            return null;
        }

        // ------------------------------------------------------------ survey

        /// <summary>
        /// The profile of a line whose ground was surveyed at evenly spaced
        /// points from the bottom station (first) to the top one (last),
        /// <paramref name="horizontalM"/> apart end to end. A street line
        /// follows the ground; an own-formation line runs on one grade between
        /// the stations' ground.
        /// </summary>
        public static FunicularProfile Profile(FunicularType type, IReadOnlyList<float> ground, float horizontalM)
        {
            var p = new FunicularProfile { HorizontalM = Math.Max(0f, horizontalM) };
            if (type == null || ground == null || ground.Count < 2)
            {
                return p;
            }

            int n = ground.Count;
            float step = p.HorizontalM / (n - 1);
            p.RiseM = ground[n - 1] - ground[0];
            p.AverageGradientPct = p.HorizontalM > 0f ? p.RiseM / p.HorizontalM * 100f : 0f;
            if (type.Street)
            {
                double length = 0;
                for (int i = 1; i < n; i++)
                {
                    float dh = ground[i] - ground[i - 1];
                    length += Math.Sqrt((double)step * step + (double)dh * dh);
                    if (step > 0f)
                    {
                        float g = dh / step * 100f;
                        p.SteepestGradientPct = Math.Max(p.SteepestGradientPct, g);
                        if (dh < -DipToleranceM)
                        {
                            p.DipPct = Math.Max(p.DipPct, -g);
                        }
                    }
                }

                p.LengthM = (float)length;
                return p;
            }

            p.LengthM = (float)Math.Sqrt((double)p.HorizontalM * p.HorizontalM + (double)p.RiseM * p.RiseM);
            p.SteepestGradientPct = p.AverageGradientPct;
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                float grade = ground[0] + p.RiseM * i / (n - 1);
                float off = Math.Abs(grade - ground[i]);
                p.MaxEarthworksM = Math.Max(p.MaxEarthworksM, off);
                sum += off;
            }

            p.MeanEarthworksM = (float)(sum / n);
            return p;
        }

        /// <summary>
        /// The profile of a line with heights of its own (<see cref="FunicularTrack.SetGrades"/>, #1679) over ground
        /// surveyed at evenly spaced points: its earthworks are counted only where it is less than
        /// <paramref name="tunnelFrom"/> below the ground, deeper being a tunnel.
        /// </summary>
        public static FunicularProfile Profile(FunicularTrack track, IReadOnlyList<float> ground, float tunnelFrom)
        {
            var p = new FunicularProfile { HorizontalM = track.HorizontalM };
            int n = track.GradeS.Count;
            p.RiseM = track.GradeY[n - 1] - track.GradeY[0];
            p.LengthM = track.GradeAlong[n - 1];
            p.AverageGradientPct = p.HorizontalM > 0f ? p.RiseM / p.HorizontalM * 100f : 0f;
            for (int i = 1; i < n; i++)
            {
                float g = (track.GradeY[i] - track.GradeY[i - 1]) / Math.Max(0.01f, track.GradeS[i] - track.GradeS[i - 1]) * 100f;
                p.SteepestGradientPct = Math.Max(p.SteepestGradientPct, g);
                if (g < 0f) p.DipPct = Math.Max(p.DipPct, -g);
            }

            double sum = 0, cut = 0;
            for (int i = 0; i < ground.Count; i++)
            {
                float under = ground[i] - track.HeightAt(p.HorizontalM * i / (ground.Count - 1));
                if (under >= tunnelFrom) continue;
                p.MaxEarthworksM = Math.Max(p.MaxEarthworksM, Math.Abs(under));
                sum += Math.Abs(under);
                cut += Math.Max(0f, under);
            }

            p.MeanCutM = (float)(cut / ground.Count);

            p.MeanEarthworksM = (float)(sum / ground.Count);
            return p;
        }

        /// <summary>
        /// Counts a line's earthworks again without what stands on its bridges (#1765): <paramref name="ground"/> as surveyed at
        /// evenly spaced points, <paramref name="heightAt"/> the rails' height at a distance along the ground plane, and
        /// <paramref name="off"/> whether it is on a bridge or in a tunnel there.
        /// </summary>
        public static void OnlyEarthworks(ref FunicularProfile p, IReadOnlyList<float> ground, Func<float, float> heightAt, Func<float, bool> off)
        {
            double sum = 0, cut = 0;
            p.MaxEarthworksM = 0f;
            for (int i = 0; i < ground.Count; i++)
            {
                float s = p.HorizontalM * i / (ground.Count - 1);
                if (off(s)) continue;
                float under = ground[i] - heightAt(s), by = Math.Abs(under);
                p.MaxEarthworksM = Math.Max(p.MaxEarthworksM, by);
                sum += by;
                cut += Math.Max(0f, under);
            }

            p.MeanCutM = (float)(cut / ground.Count);
            p.MeanEarthworksM = (float)(sum / ground.Count);
        }

        /// <summary>The width of a bridge for its one track, metres: a car and a walkway each side as wide as its cuttings leave.</summary>
        public static float BridgeWidth(FunicularType type) => CarWidth(type) + 2f * 1.5f;

        /// <summary>Metres between the two tracks of a passing loop: room for two cars side by side.</summary>
        public static float LoopSpacing(FunicularType type) => Math.Max(type.GaugeMm / 1000f + 1f, CarWidth(type) + 0.4f);

        /// <summary>Width of a car, metres, as the game's stand-in draws it.</summary>
        public static float CarWidth(FunicularType type) => type.Street ? 2.1f : OpenSquare.Core.Underground.TunnelLineProfiles.FunicularCarWidth;

        /// <summary>Length of the passing loop with its switches, metres: half of it lies to each side of the middle.</summary>
        public static float LoopLength(FunicularType type) => type.CarLengthM * 4.5f;

        /// <summary>Why a line of this type cannot have this profile (untranslated), or null when it can.</summary>
        public static string Check(FunicularType type, in FunicularProfile p)
        {
            if (type == null)
            {
                return Translations.Mark("Unknown funicular type.");
            }

            if (p.LengthM < type.MinLengthM)
            {
                return Translations.Mark("Too short for a funicular.");
            }

            if (p.LengthM > type.MaxLengthM)
            {
                return Translations.Mark("Too long for this funicular.");
            }

            if (p.AverageGradientPct < type.MinGradientPct)
            {
                return Translations.Mark("Not steep enough for a funicular: a tram would do.");
            }

            if (p.DipPct > 0f)
            {
                return type.Street
                    ? Translations.Mark("The street must climb all the way up.")
                    // TRANSLATORS: why a funicular cannot be built: its track, cut into the hill or in a tunnel, would go down somewhere on the way up.
                    : Translations.Mark("The track must climb all the way up.");
            }

            if (p.SteepestGradientPct > type.MaxGradientPct)
            {
                return Translations.Mark("Too steep for this funicular.");
            }

            if (!type.Street && p.MaxEarthworksM > type.MaxEarthworksM)
            {
                return Translations.Mark("The ground is too uneven for one steady grade.");
            }

            return null;
        }

        /// <summary>What building the line costs, cents: the track (dearer the more it is raised or cut into the ground), two stations and two cars.</summary>
        public static long BuildCostCents(FunicularType type, in FunicularProfile p)
        {
            if (type == null)
            {
                return 0;
            }

            double raised = p.CuttingsPriced ? p.MeanEarthworksM - p.MeanCutM : p.MeanEarthworksM;
            double earthworks = type.Street ? 1.0 : 1.0 + 0.15 * raised;
            long track = (long)Math.Round(type.TrackCentsPerMetre * (double)p.LengthM * earthworks);
            return track + 2 * type.StationCents + 2 * type.CarCents + p.TunnelCents + p.BridgeCents + (p.CuttingsPriced ? p.CuttingCents : 0);
        }

        // ------------------------------------------------------------ motion

        /// <summary>Seconds a trip takes from one station to the other: speeding up, at speed, slowing down (or never reaching speed on a short line).</summary>
        public static double TripSeconds(FunicularType type, float lengthM)
        {
            if (type == null || lengthM <= 0f)
            {
                return 0;
            }

            double v = type.SpeedMs, a = type.AccelerationMs2;
            return lengthM >= v * v / a ? lengthM / v + v / a : 2 * Math.Sqrt(lengthM / a);
        }

        /// <summary>How far a car has gone <paramref name="seconds"/> into a trip, metres.</summary>
        public static double DistanceAt(FunicularType type, float lengthM, double seconds)
        {
            double total = TripSeconds(type, lengthM);
            if (seconds <= 0 || total <= 0)
            {
                return 0;
            }

            if (seconds >= total)
            {
                return lengthM;
            }

            double v = type.SpeedMs, a = type.AccelerationMs2;
            double ramp = Math.Min(v / a, total / 2);
            double top = a * ramp;
            if (seconds <= ramp)
            {
                return 0.5 * a * seconds * seconds;
            }

            if (seconds <= total - ramp)
            {
                return 0.5 * a * ramp * ramp + top * (seconds - ramp);
            }

            double left = total - seconds;
            return lengthM - 0.5 * a * left * left;
        }

        /// <summary>Seconds from one departure to the next: a dwell at the stations and a trip.</summary>
        public static double HalfCycleSeconds(FunicularType type, float lengthM) => type == null ? 0 : type.DwellSeconds + TripSeconds(type, lengthM);

        /// <summary>
        /// Where the cars are <paramref name="seconds"/> after the line opened.
        /// Car A starts at the bottom, car B at the top; both stand for the
        /// dwell, then the cable runs and they swap ends, meeting at the
        /// passing loop half way. Then again the other way.
        /// </summary>
        public static FunicularState StateAt(FunicularType type, float lengthM, double seconds)
        {
            double half = HalfCycleSeconds(type, lengthM);
            if (half <= 0 || seconds < 0)
            {
                return new FunicularState { CarA = 0f, CarB = Math.Max(0f, lengthM), CarAUp = true };
            }

            long k = (long)Math.Floor(seconds / half);
            double into = seconds - k * half;
            bool up = (k & 1) == 0;
            bool moving = into >= type.DwellSeconds;
            double s = moving ? DistanceAt(type, lengthM, into - type.DwellSeconds) : 0;
            float a = (float)(up ? s : lengthM - s);
            return new FunicularState { CarA = a, CarB = lengthM - a, Moving = moving, CarAUp = up, Trips = k };
        }

        /// <summary>Riders the line can carry an hour, both directions together (one car up, one down each trip).</summary>
        public static int CapacityPerHour(FunicularType type, float lengthM)
        {
            double half = HalfCycleSeconds(type, lengthM);
            return half <= 0 ? 0 : (int)Math.Floor(2.0 * type.CarPlaces * 3600.0 / half);
        }

        // ------------------------------------------------------------ journeys and money

        /// <summary>Whether the line runs in this hour of the day (07:00 to 23:00).</summary>
        public static bool InService(int hour) => hour >= FirstHour && hour < LastHour;

        /// <summary>
        /// Seconds between departures from each station in this hour of the
        /// day: a car leaves each end every trip (one up, one down), so a dwell
        /// and a trip; 0 outside service hours.
        /// </summary>
        public static int HeadwaySeconds(FunicularType type, float lengthM, int hour) =>
            type == null || !InService(hour) ? 0 : Math.Max(1, (int)Math.Ceiling(HalfCycleSeconds(type, lengthM)));

        /// <summary>
        /// The line in the journey planner's network (<see cref="IPeopleMover"/>):
        /// there and back between its two stations, a trip each way.
        /// </summary>
        public static TransitGraph.Line GraphLine(int lineId, FunicularType type, float lengthM, long bottomKey, long topKey, int headwaySeconds)
        {
            var def = new TransitLine { Id = lineId, Mode = TransitMode.Funicular, Shape = LineShape.TwoWay, VehicleType = type?.Id };
            def.Outbound.Add(bottomKey);
            def.Outbound.Add(topKey);
            float ride = (float)TripSeconds(type, lengthM);
            return TransitGraph.Line.Of(def, new[] { ride, ride }, new[] { lengthM, lengthM }, headwaySeconds);
        }

        /// <summary>What an hour of service costs, cents: the crew of both cars, the haulage's electricity, and the hour's share of the yearly upkeep.</summary>
        public static long HourCostCents(FunicularType type, float lengthM, long buildCostCents)
        {
            if (type == null)
            {
                return 0;
            }

            double half = HalfCycleSeconds(type, lengthM);
            double trips = half > 0 ? 3600.0 / half : 0;
            double energy = trips * lengthM / 1000.0 * type.EnergyKwhPerKm * EnergyCentsPerKwh;
            long crew = 2L * type.CrewPerCar * CrewCentsPerHour;
            double upkeep = buildCostCents * (UpkeepBpPerYear / 10_000.0) / (365.0 * (LastHour - FirstHour));
            return crew + (long)Math.Round(energy + upkeep);
        }
    }
}
