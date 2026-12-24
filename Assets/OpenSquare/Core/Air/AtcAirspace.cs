using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>What a restricted area forbids (decision AX3; ICAO's P, R and D areas). Part of the save format (by value).</summary>
    public enum RestrictedAreaKind : byte
    {
        /// <summary>No flight at all (a palace, a nuclear plant).</summary>
        Prohibited = 0,

        /// <summary>Flight only with leave (a military range).</summary>
        Restricted = 1,

        /// <summary>A danger area: flight allowed, a hazard announced.</summary>
        Danger = 2,
    }

    /// <summary>One restricted area: a cylinder over the map, metres (the floor and ceiling above the ground), drawn by the player or a scenario.</summary>
    public sealed class RestrictedArea
    {
        public int Number;
        public RestrictedAreaKind Kind;
        public float X, Z, RadiusM, FloorM, CeilingM;
        public string Name = string.Empty;

        public bool Covers(double x, double z) => (x - X) * (x - X) + (z - Z) * (z - Z) <= (double)RadiusM * RadiusM;

        public override string ToString() => $"{Kind} #{Number} '{Name}' at ({X:0}, {Z:0}) r {RadiusM:0} m, {FloorM:0}–{CeilingM:0} m";
    }

    /// <summary>
    /// The city's restricted areas (issue #1418, decision AX3), by number:
    /// drawn by the player (<c>AddRestrictedAreaCommand</c>) or a scenario. The
    /// airport checks warn where an airport's approaches and climbs pass through
    /// one; helicopters and air taxis go round prohibited and restricted ones
    /// (<see cref="Transit.HeliAirspace.AddRestricted"/>). Saved by
    /// <see cref="Write"/> (section <c>air.restricted</c>).
    /// </summary>
    public sealed class RestrictedAreaSet
    {
        public const int SaveVersion = 1;
        public const int MaxAreas = 64;
        public const float MinRadiusM = 100f, MaxRadiusM = 50_000f;

        readonly SortedDictionary<int, RestrictedArea> m_Areas = new SortedDictionary<int, RestrictedArea>();

        public int NextNumber { get; private set; } = 1;

        /// <summary>Changes on every change, so the overlay and the helicopters look again.</summary>
        public int Revision { get; private set; }

        public int Count => m_Areas.Count;

        /// <summary>The areas in number order.</summary>
        public IEnumerable<RestrictedArea> All => m_Areas.Values;

        public RestrictedArea Find(int number) => m_Areas.TryGetValue(number, out RestrictedArea a) ? a : null;

        /// <summary>Adds an area, giving it the next number; 0 and a reason (English, translated when shown) when it may not be added.</summary>
        public int Add(RestrictedArea area, out string reason)
        {
            reason = null;
            if (area == null) throw new ArgumentNullException(nameof(area));
            // TRANSLATORS: Refusal of the restricted airspace tool: the city has drawn as many restricted areas as it may.
            if (m_Areas.Count >= MaxAreas) reason = Translations.Mark("There are as many restricted areas as a city may draw.");
            // TRANSLATORS: Refusal of the restricted airspace tool: the area drawn is too small or too large.
            else if (!(area.RadiusM >= MinRadiusM && area.RadiusM <= MaxRadiusM)) reason = Translations.Mark("A restricted area that small or that large may not be drawn.");
            // TRANSLATORS: Refusal of the restricted airspace tool: its ceiling must be above its floor.
            else if (!(area.CeilingM > area.FloorM && area.FloorM >= 0f)) reason = Translations.Mark("A restricted area's ceiling must be above its floor.");
            if (reason != null) return 0;
            area.Number = NextNumber++;
            area.Name ??= string.Empty;
            m_Areas[area.Number] = area;
            Revision++;
            return area.Number;
        }

        public bool Remove(int number)
        {
            if (!m_Areas.Remove(number)) return false;
            Revision++;
            return true;
        }

        /// <summary>The area at a point (the smallest that covers it), or null.</summary>
        public RestrictedArea At(float x, float z)
        {
            RestrictedArea best = null;
            foreach (RestrictedArea a in m_Areas.Values)
            {
                if (a.Covers(x, z) && (best == null || a.RadiusM < best.RadiusM)) best = a;
            }

            return best;
        }

        public void Clear()
        {
            m_Areas.Clear();
            NextNumber = 1;
            Revision++;
        }

        /// <summary>Writes the next number, then each area: number, kind, centre, radius, floor, ceiling, name.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(NextNumber);
            w.Write(m_Areas.Count);
            foreach (RestrictedArea a in m_Areas.Values)
            {
                w.Write(a.Number);
                w.Write((byte)a.Kind);
                w.Write(a.X);
                w.Write(a.Z);
                w.Write(a.RadiusM);
                w.Write(a.FloorM);
                w.Write(a.CeilingM);
                w.Write(a.Name ?? string.Empty);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote (version 1), replacing what is there.</summary>
        public void Read(BinaryReader r, int version)
        {
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"restricted areas: version {version} is newer than this game's {SaveVersion}");
            m_Areas.Clear();
            NextNumber = Math.Max(1, r.ReadInt32());
            int n = r.ReadInt32();
            if (n < 0 || n > MaxAreas) throw new InvalidDataException($"Restricted areas: {n} is not a count a save holds.");
            for (int i = 0; i < n; i++)
            {
                var a = new RestrictedArea
                {
                    Number = r.ReadInt32(),
                    Kind = (RestrictedAreaKind)Math.Min((byte)2, r.ReadByte()),
                    X = r.ReadSingle(),
                    Z = r.ReadSingle(),
                    RadiusM = r.ReadSingle(),
                    FloorM = r.ReadSingle(),
                    CeilingM = r.ReadSingle(),
                    Name = r.ReadString(),
                };
                m_Areas[a.Number] = a;
                NextNumber = Math.Max(NextNumber, a.Number + 1);
            }

            Revision++;
        }
    }

    /// <summary>What a shape of the airspace overlay is (decision AX3).</summary>
    public enum AirspaceShapeKind : byte
    {
        /// <summary>A control zone: a circle round the aerodrome and a stub along each final, from the ground to its top.</summary>
        ControlZone = 0,

        /// <summary>A terminal area: an approach or climb path widened either side.</summary>
        TerminalArea = 1,

        /// <summary>A restricted area (by its kind).</summary>
        Restricted = 2,
    }

    /// <summary>One shape of the overlay: a closed outline (<see cref="HalfWidthM"/> 0) or a path widened by it; heights above the ground, metres.</summary>
    public sealed class AirspaceShape
    {
        public AirspaceShapeKind Kind;
        public long AirfieldId;
        public RestrictedAreaKind Restriction;
        public readonly List<(float x, float z)> Points = new List<(float x, float z)>();
        public float HalfWidthM, FloorM, TopM;
    }

    /// <summary>
    /// The airspace as an overlay (issue #1418, decision AX3; docs/AVIATION.md
    /// "Airspace"): generated, never drawn by hand — each airport's control zone
    /// (a circle of <see cref="AtcRules.ControlZoneM"/> and a stub along each
    /// final), the terminal area (the airspace book's approach and climb paths,
    /// widened) — and the restricted areas. And the checks between airports:
    /// close together warns, finals crossing low refuses. Pure geometry, the same
    /// on every machine.
    /// </summary>
    public static class AtcAirspace
    {
        /// <summary>A final's stub of the control zone: this long out from the threshold and this wide either side, metres [E].</summary>
        public const float FinalStubM = 15_000f, FinalStubHalfM = 2_000f;

        /// <summary>Corners of a circle in the overlay.</summary>
        public const int CircleCorners = 48;

        /// <summary>One airport as the overlay and the checks see it: its id, runway and which ends are flown by instruments.</summary>
        public readonly struct Site
        {
            public readonly long Id;
            public readonly AirportRunway Runway;

            public Site(long id, in AirportRunway runway)
            {
                Id = id;
                Runway = runway;
            }
        }

        /// <summary>Every runway of the airports as a site, an airport's first runway first (issue #1447): what the overlay is built from.</summary>
        public static List<Site> SitesOf(IEnumerable<Airport> airports)
        {
            var sites = new List<Site>();
            foreach (Airport a in airports)
            {
                AirportLayout layout = a.WholeLayout;
                if (layout == null)
                {
                    sites.Add(new Site(a.Number, a.Runway));
                    continue;
                }

                foreach (LaidRunway r in layout.Runways) sites.Add(new Site(a.Number, r.Geometry));
            }

            return sites;
        }

        /// <summary>Builds the overlay: each airport's control zone (sites of one id are one airport's runways), the terminal area from <paramref name="book"/>'s paths (null: none), and every restricted area.</summary>
        public static List<AirspaceShape> Overlay(IReadOnlyList<Site> sites, AirspaceBook book, RestrictedAreaSet restricted, AtcRules rules = null)
        {
            AtcRules r = rules ?? AerodromeRules.Current.Atc;
            var shapes = new List<AirspaceShape>();
            if (sites != null)
            {
                var circled = new HashSet<long>();
                foreach (Site s in sites)
                {
                    // One circle an airport, round its first runway; a stub along each final of every runway.
                    if (circled.Add(s.Id))
                    {
                        var zone = new AirspaceShape { Kind = AirspaceShapeKind.ControlZone, AirfieldId = s.Id, TopM = (float)r.ControlZoneTopM };
                        Circle(zone.Points, s.Runway.CentreX, s.Runway.CentreZ, (float)r.ControlZoneM);
                        shapes.Add(zone);
                    }

                    for (int end = 0; end < 2; end++)
                    {
                        var stub = new AirspaceShape { Kind = AirspaceShapeKind.ControlZone, AirfieldId = s.Id, TopM = (float)r.ControlZoneTopM };
                        float outward = end == 0 ? -1f : 1f, from = s.Runway.LengthM * 0.5f;
                        foreach ((float a, float c) in new[] { (from, -FinalStubHalfM), (from + FinalStubM, -FinalStubHalfM), (from + FinalStubM, FinalStubHalfM), (from, FinalStubHalfM) })
                        {
                            s.Runway.ToWorld(a * outward, c, out float x, out float z);
                            stub.Points.Add((x, z));
                        }

                        shapes.Add(stub);
                    }
                }
            }

            if (book != null)
            {
                foreach (AirspacePath p in book.Paths)
                {
                    FlightPath path = p.Path ?? p.Raw;
                    if (path == null || path.Count < 2) continue;
                    var tma = new AirspaceShape
                    {
                        Kind = AirspaceShapeKind.TerminalArea, AirfieldId = p.Key.AirfieldId, HalfWidthM = (float)r.TerminalAreaHalfM,
                        FloorM = (float)Math.Min(200, r.TerminalAreaTopM), TopM = (float)r.TerminalAreaTopM,
                    };
                    // Every 500 m or so of the path is enough for a ribbon.
                    double step = Math.Max(1, path.Length / 200);
                    for (double d = 0; d < path.Length; d += Math.Max(500, step))
                    {
                        FlightPoint q = path.PointAt(d);
                        tma.Points.Add(((float)q.X, (float)q.Z));
                    }

                    tma.Points.Add(((float)path.End.X, (float)path.End.Z));
                    shapes.Add(tma);
                }
            }

            if (restricted != null)
            {
                foreach (RestrictedArea a in restricted.All)
                {
                    var shape = new AirspaceShape { Kind = AirspaceShapeKind.Restricted, Restriction = a.Kind, FloorM = a.FloorM, TopM = a.CeilingM };
                    Circle(shape.Points, a.X, a.Z, a.RadiusM);
                    shapes.Add(shape);
                }
            }

            return shapes;
        }

        static void Circle(List<(float x, float z)> into, float cx, float cz, float radius)
        {
            for (int i = 0; i < CircleCorners; i++)
            {
                double t = i * 2 * Math.PI / CircleCorners;
                into.Add((cx + radius * (float)Math.Sin(t), cz + radius * (float)Math.Cos(t)));
            }
        }

        /// <summary>
        /// The checks of an airport (<paramref name="site"/>) against the others and
        /// the restricted areas, added to <paramref name="found"/>: another airport
        /// closer than <see cref="AtcRules.AirportsCloseM"/> warns (their control
        /// zones overlap); a final approach crossing another's below
        /// <see cref="AtcRules.FinalsCrossBelowM"/> on both refuses; an approach or
        /// climb (the extended centre line, out to the final's stub) through a
        /// prohibited or restricted area below its ceiling warns.
        /// </summary>
        public static void Check(in Site site, IReadOnlyList<Site> others, RestrictedAreaSet restricted, List<AirportFinding> found, AtcRules rules = null)
        {
            AtcRules r = rules ?? AerodromeRules.Current.Atc;
            if (others != null)
            {
                foreach (Site o in others)
                {
                    if (o.Id == site.Id) continue;
                    double dx = o.Runway.CentreX - site.Runway.CentreX, dz = o.Runway.CentreZ - site.Runway.CentreZ;
                    if (Math.Sqrt(dx * dx + dz * dz) < r.AirportsCloseM)
                    {
                        // TRANSLATORS: A check of the airport tool: another airport is so close that their control zones overlap.
                        found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("Another airport is close: their control zones overlap."), 0));
                    }

                    if (FinalsCrossLow(site.Runway, o.Runway, r.FinalsCrossBelowM))
                    {
                        // TRANSLATORS: A check of the airport tool: its final approach crosses another airport's low down, which may not be.
                        found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("Its final approach crosses another airport's too low."), 0));
                    }
                }
            }

            if (restricted != null)
            {
                foreach (RestrictedArea a in restricted.All)
                {
                    if (a.Kind == RestrictedAreaKind.Danger) continue;
                    if (PathThrough(site.Runway, a))
                    {
                        // TRANSLATORS: A check of the airport tool: planes would fly through a restricted area drawn on the map; {0} is its name.
                        found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("Its approaches pass through a restricted area: {0}."), 0, a.Name.Length > 0 ? a.Name : "#" + a.Number));
                    }
                }
            }
        }

        /// <summary>Height of a final approach over the ground at <paramref name="fromThresholdM"/> out (the 3° glide slope to the aiming point).</summary>
        public static double FinalHeight(double fromThresholdM) => Math.Max(0, fromThresholdM + FlightPlans.AimPointM) * Math.Tan(FlightPlans.GlideSlopeDegrees * Math.PI / 180);

        /// <summary>Whether a final of one runway crosses a final of the other where both are below <paramref name="belowM"/>.</summary>
        public static bool FinalsCrossLow(in AirportRunway a, in AirportRunway b, double belowM)
        {
            for (int ea = 0; ea < 2; ea++)
            {
                Final(a, ea, out (double x, double z) a0, out (double x, double z) a1);
                for (int eb = 0; eb < 2; eb++)
                {
                    Final(b, eb, out (double x, double z) b0, out (double x, double z) b1);
                    if (!Intersect(a0, a1, b0, b1, out double ta, out double tb)) continue;
                    if (FinalHeight(ta * FlightPlans.FinalApproachM) < belowM && FinalHeight(tb * FlightPlans.FinalApproachM) < belowM) return true;
                }
            }

            return false;
        }

        /// <summary>A final approach on the ground: from the threshold (t 0) out to the final approach fix (t 1).</summary>
        static void Final(in AirportRunway rw, int end, out (double x, double z) threshold, out (double x, double z) fix)
        {
            float outward = end == 0 ? -1f : 1f;
            rw.ToWorld(outward * rw.LengthM * 0.5f, 0f, out float tx, out float tz);
            rw.ToWorld(outward * (rw.LengthM * 0.5f + (float)FlightPlans.FinalApproachM), 0f, out float fx, out float fz);
            threshold = (tx, tz);
            fix = (fx, fz);
        }

        static bool Intersect((double x, double z) p0, (double x, double z) p1, (double x, double z) q0, (double x, double z) q1, out double t, out double u)
        {
            t = u = 0;
            double rx = p1.x - p0.x, rz = p1.z - p0.z, sx = q1.x - q0.x, sz = q1.z - q0.z;
            double den = rx * sz - rz * sx;
            if (Math.Abs(den) < 1e-9) return false;
            double qpx = q0.x - p0.x, qpz = q0.z - p0.z;
            t = (qpx * sz - qpz * sx) / den;
            u = (qpx * rz - qpz * rx) / den;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }

        /// <summary>Whether the extended centre line, out to the control zone's stub at either end, passes through an area below its ceiling.</summary>
        static bool PathThrough(in AirportRunway rw, RestrictedArea a)
        {
            for (int end = 0; end < 2; end++)
            {
                float outward = end == 0 ? -1f : 1f;
                for (float d = 0; d <= FinalStubM; d += 250f)
                {
                    rw.ToWorld(outward * (rw.LengthM * 0.5f + d), 0f, out float x, out float z);
                    if (!a.Covers(x, z)) continue;
                    double h = FinalHeight(d);
                    if (h >= a.FloorM && h <= a.CeilingM) return true;
                }
            }

            return false;
        }
    }
}
