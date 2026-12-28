using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A kind of monorail (issue #199): trains running on a beam held up on
    /// piers above the streets, two beams side by side, one each way. Figures
    /// from straddle-beam lines (Tokyo Haneda, Chongqing, Las Vegas, the ALWEG
    /// type) and suspended ones (Wuppertal's Schwebebahn, Chiba, Dortmund's
    /// H-Bahn).
    /// </summary>
    public sealed class MonorailType
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>The first year it can be built, or 0 for any (the HUD greys the tool before it; see <see cref="Transport.TransportEra"/>).</summary>
        public int FirstYear;

        /// <summary>The group its tool is listed in (issue #610); left out, its kind's.</summary>
        public Transport.TransportGroup Group;

        /// <summary>True: the cars hang under the beam; false: they sit astride it.</summary>
        public bool Suspended;

        /// <summary>Places in each car, seated and standing, and cars in a train.</summary>
        public int CarPlaces;
        public int CarsPerTrain;

        /// <summary>Length of a car, metres.</summary>
        public float CarLengthM;

        /// <summary>Top speed, m/s, and how fast a train speeds up and slows down, m/s².</summary>
        public float TopSpeedMs;
        public float AccelerationMs2;

        /// <summary>Seconds a train stands at a station on the way, and at the end of the line before it crosses to the other beam and sets off back.</summary>
        public int DwellSeconds;
        public int TurnbackSeconds;

        /// <summary>
        /// Usual height of the running surface (the top of the beam; the rail
        /// in it for a suspended line) above the highest ground near each pier,
        /// metres: enough for lorries under a straddling train or under a
        /// hanging car.
        /// </summary>
        public float BeamHeightM;

        /// <summary>Tallest a pier may stand above the ground (or water) at its foot, metres.</summary>
        public float MaxPierHeightM;

        /// <summary>Longest span from pier to pier, metres (one precast beam).</summary>
        public float MaxSpanM;

        /// <summary>Steepest the beam may climb, rise over run.</summary>
        public float MaxGradient;

        /// <summary>Tightest curve of the beam, metres of radius.</summary>
        public float MinCurveRadiusM;

        /// <summary>Metres between the two beams' centres.</summary>
        public float BeamGaugeM;

        /// <summary>A station's footprint, metres: along the line and across it.</summary>
        public float StationLength;
        public float StationWidth;

        /// <summary>Stations of a line stand at least this far apart along the beam, metres.</summary>
        public float MinStationSpacing;

        /// <summary>Stations a line may have, both ends included.</summary>
        public int MaxStations;

        /// <summary>Opening hours, minutes after midnight, every day.</summary>
        public int OpenMinute;
        public int CloseMinute;

        /// <summary>Seconds between trains a new line is given trains for, and the closest the signalling lets them run.</summary>
        public int DefaultHeadwaySeconds;
        public int MinHeadwaySeconds;

        /// <summary>Building, cents: per metre of line (both beams), per pier and per metre of its height, per station, per train.</summary>
        public long BeamCentsPerMetre;
        public long PierCents;
        public long PierCentsPerMetre;
        public long StationCents;
        public long TrainCents;

        /// <summary>Upkeep a year, cents: per metre of line, per station (staff, power for the stations, inspections).</summary>
        public long UpkeepPerMetreYearCents;
        public long StationUpkeepYearCents;

        /// <summary>Traction electricity per train-kilometre, kWh, and the crew aboard each train (0: driverless).</summary>
        public float EnergyKwhPerTrainKm;
        public int CrewPerTrain;

        /// <summary>
        /// A train's own maintenance (#1374): cents per train-kilometre run (inspection, running gear and tyres) and per train a year
        /// whether it runs or not (cleaning, checks), both new; the beam's and the stations' upkeep is separate.
        /// </summary>
        public long TrainMaintenanceCentsPerKm;
        public long TrainMaintenanceYearCents;

        /// <summary>
        /// A beam switch (issue #1145): the section of beam that slides or
        /// flexes sideways to line up with another (a straddle line), or the
        /// tongue inside the hanging rail (a suspended one). Its price built,
        /// cents, and a year's upkeep; the seconds it takes to throw; its
        /// length, metres; and the speed trains take it at, m/s. A crossover
        /// at a terminus and a branch's junction are two switches each.
        /// </summary>
        public long SwitchCents = 300_000_000;
        public long SwitchUpkeepYearCents = 6_000_000;
        public float SwitchThrowSeconds = 20f;
        public float SwitchLengthM = 25f;
        public float SwitchSpeedMs = 7f;

        /// <summary>Radius of the loop a suspended line turns its trains round at each end (as Wuppertal), metres.</summary>
        public float LoopRadiusM = 15f;

        /// <summary>
        /// Its depot (issue #1145, <see cref="MonorailDepots"/>): how trains get from the access beam to their
        /// stabling beams (<c>depot_form</c>: "traverser", a transfer table carrying a section of beam sideways,
        /// or "fan", a fan of switches in the hanging rail), the trains it holds, its price built and a year's
        /// upkeep (yard, shed, workshop and staff), cents, and how high its stabling beams' running surface
        /// stands over the yard, metres (low plinths under a straddle beam; portals tall enough for cars that
        /// hang under a suspended rail).
        /// </summary>
        public string DepotForm = "traverser";
        public int DepotBays = 8;
        public long DepotCents = 1_800_000_000;
        public long DepotUpkeepYearCents = 50_000_000;
        public float DepotRunningHeightM = 1.2f;

        /// <summary>The form of <see cref="DepotForm"/>.</summary>
        public MonorailDepotForm DepotFormOf => DepotForm == "fan" ? MonorailDepotForm.Fan : MonorailDepotForm.Traverser;

        /// <summary>
        /// Models the line is drawn with, full asset ids (<c>package/asset</c>);
        /// null draws simple shapes. A car's origin is its middle on the
        /// running surface (the beam's top, or the rail of a suspended line),
        /// one model a car, its material <c>line_livery</c> drawn in the line's
        /// colour; a station's is the ground under it with its platforms 7.5 m
        /// up, a pier's the ground with the running surface
        /// <see cref="BeamHeightM"/> up, and the view stands them so the
        /// platforms meet the cars and the pier the beams (<c>MonorailView</c>).
        /// </summary>
        public string CarAsset;
        public string StationAsset;
        public string PierAsset;

        public int TrainPlaces => CarPlaces * CarsPerTrain;

        public float TrainLengthM => CarLengthM * CarsPerTrain;

        /// <summary>Whether trains run at a minute of the day.</summary>
        public bool OpenAt(int minuteOfDay) => minuteOfDay >= OpenMinute && minuteOfDay < CloseMinute;
    }

    /// <summary>The monorails of the base game. Package data (issue #79): see <see cref="Types"/>.</summary>
    public static class MonorailCatalog
    {
        public const string Straddle = "monorail.straddle";
        public const string Suspended = "monorail.suspended";

        /// <summary>The types in play, in catalogue order: package data (issue #79, <see cref="OpenSquare.Core.Transport.TransportContent"/>), the base game's in <c>core.transport/transport/monorails.toml</c>.</summary>
        public static IReadOnlyList<MonorailType> Types => OpenSquare.Core.Transport.TransportContent.Current.Monorails.All;

        public static MonorailType Type(string id)
        {
            foreach (MonorailType t in Types)
            {
                if (t.Id == id)
                {
                    return t;
                }
            }

            return null;
        }
    }

    /// <summary>A point the player picks for a monorail: a station, or a bend the beam curves round.</summary>
    public struct MonorailWaypoint
    {
        public float X;
        public float Z;
        public bool Station;

        public MonorailWaypoint(float x, float z, bool station)
        {
            X = x;
            Z = z;
            Station = station;
        }
    }

    /// <summary>
    /// A point of a monorail's beam as built, in order along it: a station, a
    /// pier, or a point of a curve between piers. <see cref="Y"/> is the
    /// running surface's height there.
    /// </summary>
    public struct MonorailSupport
    {
        public float X;
        public float Y;
        public float Z;
        public bool Station;
        public bool Pier;

        public MonorailSupport(float x, float y, float z, bool station, bool pier)
        {
            X = x;
            Y = y;
            Z = z;
            Station = station;
            Pier = pier || station;
        }
    }

    /// <summary>
    /// Where a monorail's beam and piers go, from its stations and bends and
    /// the ground: straight between the points, round each bend on an arc of
    /// the type's least radius, a pier at every station and at even spacing
    /// no longer than a beam may span, each pier tall enough to keep the beam
    /// its height over the highest ground of the spans either side, then
    /// raised where needed so no span is steeper than the trains may climb.
    /// Deterministic: the same points on the same ground give the same beam.
    /// </summary>
    public sealed class MonorailLayout
    {
        /// <summary>Metres between ground samples.</summary>
        public const float Step = 5f;

        /// <summary>Longest a line may be between two stations, metres.</summary>
        public const float MaxSectionMetres = 6000f;

        /// <summary>The sharpest turn at a bend, radians (more turns the line back on itself).</summary>
        public const float MaxBendTurn = (float)(2.0 * Math.PI / 3.0);

        /// <summary>The angle between points drawn along a curve, radians.</summary>
        public const float ArcStep = (float)(Math.PI / 36.0);

        /// <summary>Stations, piers and points of curves, in order along the line.</summary>
        public readonly List<MonorailSupport> Supports = new List<MonorailSupport>();

        /// <summary>Metres of beam (one way) from each station to the next.</summary>
        public readonly List<float> SectionMetres = new List<float>();

        /// <summary>Total height of the piers between the stations, metres (as planned; 0 for a layout read back with <see cref="Of"/>).</summary>
        public float PierMetres;

        /// <summary>Its bridges as planned (#1765), whoever plans it on the map sets them; null for none or for a layout read back.</summary>
        public Roads.Bridges.LineBridgePlan Bridges;

        /// <summary>Its tunnels as planned (#1679), whoever plans it on the map sets them; null for none or for a layout read back.</summary>
        public Underground.LineTunnelPlan Tunnels;

        /// <summary>The stairs and lifts down to its stations below ground, cents (#1679).</summary>
        public long AccessCents;

        /// <summary>The open cuttings that lead into its tunnels, cents.</summary>
        public long CuttingCents;

        /// <summary>Why it cannot be built (English, marked for translation), or null.</summary>
        public string Problem;

        /// <summary>The section (from station i to i + 1) the problem is in, or -1.</summary>
        public int ProblemSection = -1;

        public bool Ok => Problem == null;

        /// <summary>
        /// What it may be built with but should not have (English, marked for translation; #1400): a station on a tighter
        /// curve than the monorail kind's platforms should have (A16). Each named once.
        /// </summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>
        /// Supports at the start that are another line's (issue #1145): the
        /// station it starts at and the beam to where its own leaves (the
        /// support after them, <c>Supports[Shared]</c>, is on that line's beam
        /// too). 0 for a line on its own beams.
        /// </summary>
        public int Shared;

        /// <summary><see cref="MonorailJunctions.JoinSwitch"/> and <see cref="MonorailJunctions.SharesCrossover"/>, for a line that starts on another.</summary>
        public byte JoinFlags;

        /// <summary>The number of the line it starts on, or 0 (set by whoever found that line).</summary>
        public int Host;

        /// <summary>
        /// Supports at the end that are another line's (issue #1145): from
        /// where its own beam joins that line's (<c>Supports[Count - 1 - EndShared]</c>,
        /// on that line's beam) on to the station its trains end at. 0 for a
        /// line that ends on its own beam.
        /// </summary>
        public int EndShared;

        /// <summary><see cref="MonorailJunctions.JoinSwitch"/>, <see cref="MonorailJunctions.SharesCrossover"/> and <see cref="MonorailJunctions.JoinThreeWay"/> for its end.</summary>
        public byte EndJoinFlags;

        /// <summary>The number of the line it ends on, or 0.</summary>
        public int EndHost;

        /// <summary>The index of the last support of its own: where it joins the line it ends on, or its last station.</summary>
        public int OwnLast => Supports.Count - 1 - EndShared;

        public int Stations
        {
            get
            {
                int n = 0;
                foreach (MonorailSupport s in Supports) if (s.Station) n++;
                return n;
            }
        }

        /// <summary>Piers between the stations (the stations stand on their own).</summary>
        public int Piers
        {
            get
            {
                int n = 0;
                foreach (MonorailSupport s in Supports) if (s.Pier && !s.Station) n++;
                return n;
            }
        }

        /// <summary>Metres of line, one way.</summary>
        public float BeamMetres
        {
            get
            {
                float m = 0f;
                foreach (float s in SectionMetres) m += s;
                return m;
            }
        }

        /// <summary>Metres of it on other lines' beams (<see cref="Shared"/>, <see cref="EndShared"/>).</summary>
        public float SharedMetres
        {
            get
            {
                float m = 0f;
                for (int i = 1; i <= Shared && i < Supports.Count; i++) m += Distance(Supports[i - 1], Supports[i]);
                for (int i = Math.Max(1, OwnLast + 1); i < Supports.Count && EndShared > 0; i++) m += Distance(Supports[i - 1], Supports[i]);
                return m;
            }
        }

        /// <summary>Its own beam, piers and stations: what is not another line's.</summary>
        public float OwnBeamMetres => Math.Max(0f, BeamMetres - SharedMetres);

        public int OwnPiers
        {
            get
            {
                int n = 0;
                for (int i = Shared; i <= OwnLast && i < Supports.Count; i++) if (Supports[i].Pier && !Supports[i].Station) n++;
                return n;
            }
        }

        public int OwnStations => Stations - (Shared > 0 ? 1 : 0) - (EndShared > 0 ? 1 : 0);

        /// <summary>Its switches, crossovers and loops (issue #1145), where they are drawn.</summary>
        public List<MonorailSwitch> Switches(MonorailType type) => MonorailJunctions.Switches(type, Supports, Shared, JoinFlags, EndShared, EndJoinFlags);

        /// <summary>How many beam switches it has (a crossover and a branch's junction are two each) and how many turning loops.</summary>
        public void CountSwitches(MonorailType type, out int switches, out int loops)
        {
            switches = 0;
            loops = 0;
            foreach (MonorailSwitch w in Switches(type))
            {
                if (w.Kind == MonorailSwitchKind.Loop) loops++;
                else switches += 2;
            }
        }

        /// <summary>The branch switches its own trains take where it leaves other lines (issue #1145): one at each end that does, at most two.</summary>
        public int BranchSwitches =>
            (Shared > 0 && Shared < Supports.Count && (JoinFlags & MonorailJunctions.JoinSwitch) != 0 ? 1 : 0)
            + (EndShared > 0 && OwnLast > 0 && (EndJoinFlags & MonorailJunctions.JoinSwitch) != 0 ? 1 : 0);

        /// <summary>Seconds a train takes to go out and back, slowed through its branch switch each way (<see cref="Monorails.CycleSeconds(MonorailType, IReadOnlyList{float}, int)"/>).</summary>
        public double CycleSeconds(MonorailType type) => Monorails.CycleSeconds(type, SectionMetres, BranchSwitches);

        /// <summary>What building it with this many trains costs, cents: its own beam, piers and stations, its switches and loops, and the trains.</summary>
        public long BuildCents(MonorailType type, int trains)
        {
            CountSwitches(type, out int switches, out int loops);
            return (long)Math.Round(OwnBeamMetres) * type.BeamCentsPerMetre + OwnPiers * type.PierCents + (long)Math.Round(PierMetres) * type.PierCentsPerMetre
                + OwnStations * type.StationCents + switches * type.SwitchCents + loops * MonorailJunctions.TerminusCents(type)
                + Math.Max(0, trains) * type.TrainCents + (Tunnels?.CostCents ?? 0) + CuttingCents + AccessCents + (Bridges?.CostCents ?? 0);
        }

        /// <summary>What it costs to keep a year, cents (the trains' running costs come on top, by the hour).</summary>
        public long UpkeepYearCents(MonorailType type)
        {
            CountSwitches(type, out int switches, out int loops);
            return (long)Math.Round(OwnBeamMetres) * type.UpkeepPerMetreYearCents + OwnStations * type.StationUpkeepYearCents
                + switches * type.SwitchUpkeepYearCents + loops * MonorailJunctions.TerminusUpkeepYearCents(type);
        }

        /// <summary>The layout of a line as built, from its supports in order, starting on another line's beam as given (issue #1145).</summary>
        public static MonorailLayout Of(IReadOnlyList<MonorailSupport> supports, int shared, byte joinFlags) => Of(supports, shared, joinFlags, 0, 0);

        /// <summary>As built, starting and ending on other lines' beams as given (issue #1145).</summary>
        public static MonorailLayout Of(IReadOnlyList<MonorailSupport> supports, int shared, byte joinFlags, int endShared, byte endJoinFlags)
        {
            MonorailLayout layout = Of(supports);
            layout.Shared = Math.Max(0, Math.Min(shared, supports.Count));
            layout.JoinFlags = layout.Shared > 0 ? joinFlags : (byte)0;
            layout.EndShared = Math.Max(0, Math.Min(endShared, supports.Count - 1 - layout.Shared));
            layout.EndJoinFlags = layout.EndShared > 0 ? endJoinFlags : (byte)0;
            return layout;
        }

        /// <summary>The layout of a line as built, from its supports in order.</summary>
        public static MonorailLayout Of(IReadOnlyList<MonorailSupport> supports)
        {
            var layout = new MonorailLayout();
            float metres = 0f;
            for (int i = 0; i < supports.Count; i++)
            {
                layout.Supports.Add(supports[i]);
                if (i == 0)
                {
                    continue;
                }

                metres += Distance(supports[i - 1], supports[i]);
                if (supports[i].Station)
                {
                    layout.SectionMetres.Add(metres);
                    metres = 0f;
                }
            }

            return layout;
        }

        static float Distance(MonorailSupport a, MonorailSupport b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        void Fail(string problem, int section)
        {
            Problem = problem;
            ProblemSection = section;
        }

        /// <summary>
        /// Where piers stand between two stations: evenly, no further apart than the beam reaches; with
        /// <paramref name="gaps"/> at both ends of each, none inside, and evenly between them.
        /// </summary>
        static List<float> PierPlaces(float s0, float s1, float most, IReadOnlyList<Roads.Bridges.LineGap> gaps)
        {
            var places = new List<float>();
            void Evenly(float a, float b)
            {
                int count = Math.Max(1, (int)Math.Ceiling((b - a) / most - 1e-4f));
                for (int j = 1; j < count; j++) places.Add(a + (b - a) * j / count);
            }

            float at = s0;
            for (int i = 0; gaps != null && i < gaps.Count; i++)
            {
                float from = Math.Max(at, gaps[i].From), to = Math.Min(s1, gaps[i].To);
                if (to - from < 1f) continue;
                if (from > at + 0.01f)
                {
                    Evenly(at, from);
                    places.Add(from);
                }

                if (to < s1 - 0.01f) places.Add(to);
                at = to;
            }

            if (at < s1 - 0.01f) Evenly(at, s1);
            return places;
        }

        /// <summary>Whether a pier holds the end of a bridge under the beams, which has piers as tall as it needs.</summary>
        static bool AtBridge(IReadOnlyList<Roads.Bridges.LineGap> gaps, float s)
        {
            for (int i = 0; gaps != null && i < gaps.Count; i++)
            {
                if (gaps[i].Deck && s >= gaps[i].From - 0.6f && s <= gaps[i].To + 0.6f) return true;
            }

            return false;
        }

        // A point of the centre line on the map, s metres along it.
        struct PathPoint
        {
            public float X;
            public float Z;
            public float S;
            public bool Station;
            public int Section;
        }

        // A support being planned.
        struct Entry
        {
            public float S;
            public float X;
            public float Z;
            public float Y;
            public bool Station;
            public bool Pier;
            public bool Start;
            public bool Low;
            public int Section;
            public int Order;
        }

        /// <summary>
        /// Lays a line out through points (stations and bends, in order; the
        /// first and last must be stations) over the ground
        /// (<paramref name="ground"/>: height at x, z; pass the water surface
        /// where it is higher). Always returns a layout; check <see cref="Problem"/>.
        /// </summary>
        public static MonorailLayout Plan(MonorailType type, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground) =>
            Plan(type, points, ground, float.NaN);

        /// <summary>
        /// Lays out a line that starts on another's beam (issue #1145): the
        /// shared stretch of <paramref name="join"/>, then its own beam from
        /// where it leaves, at the other's height there, round the type's least
        /// radius off it and on through <paramref name="points"/> (the first,
        /// where the player started it on the other line, is left out: the
        /// join stands for it).
        /// </summary>
        public static MonorailLayout Plan(MonorailType type, MonorailJoin join, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground) =>
            Plan(type, join, null, points, ground);

        /// <summary>
        /// Lays out a line that starts on another's beam (<paramref name="join"/>),
        /// ends on another's (<paramref name="end"/>, issue #1145), or both:
        /// each joined end is that line's shared stretch, and its own beam
        /// from where it leaves at the other's height, round the type's least
        /// radius off it. A joined end's point (the first, or the last) is
        /// left out: the join stands for it. Either join may be null.
        /// </summary>
        public static MonorailLayout Plan(MonorailType type, MonorailJoin join, MonorailJoin end, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground)
        {
            var layout = new MonorailLayout();
            if (join == null && end == null)
            {
                return Plan(type, points, ground);
            }

            foreach (MonorailJoin j in new[] { join, end })
            {
                if (type == null || (j != null && (!j.Ok || j.Shared.Count == 0)) || points == null || points.Count < 2)
                {
                    layout.Problem = j != null && !j.Ok ? j.Problem : Translations.Mark("A monorail needs at least two stations.");
                    return layout;
                }
            }

            int n = points.Count;
            var own = new List<MonorailWaypoint>();
            if (join != null)
            {
                own.Add(new MonorailWaypoint(join.X, join.Z, false));
                float tx = n > 2 || end == null ? points[1].X : end.X, tz = n > 2 || end == null ? points[1].Z : end.Z;
                string problem = MonorailJunctions.Departure(type, join.X, join.Z, join.DirX, join.DirZ, tx, tz, out bool bend, out float bx, out float bz);
                if (problem != null)
                {
                    layout.Problem = problem;
                    layout.ProblemSection = 0;
                    return layout;
                }

                if (bend) own.Add(new MonorailWaypoint(bx, bz, false));
            }
            else
            {
                own.Add(points[0]);
            }

            for (int i = 1; i < n - 1; i++) own.Add(points[i]);
            if (end != null)
            {
                // Its end: the bend onto the other's beam, taken from where it joins, back toward the points before.
                float tx = n > 2 || join == null ? points[n - 2].X : join.X, tz = n > 2 || join == null ? points[n - 2].Z : join.Z;
                string problem = MonorailJunctions.Departure(type, end.X, end.Z, end.DirX, end.DirZ, tx, tz, out bool bend, out float bx, out float bz);
                if (problem != null)
                {
                    layout.Problem = problem;
                    layout.ProblemSection = Math.Max(0, n - 2);
                    return layout;
                }

                if (bend) own.Add(new MonorailWaypoint(bx, bz, false));
                own.Add(new MonorailWaypoint(end.X, end.Z, false));
            }
            else
            {
                own.Add(points[n - 1]);
            }

            MonorailLayout planned = Plan(type, own, ground, join != null ? join.Y : float.NaN, end != null ? end.Y : float.NaN);
            if (!planned.Ok)
            {
                return planned;
            }

            if (join != null) layout.Supports.AddRange(join.Shared);
            layout.Supports.AddRange(planned.Supports);
            if (end != null)
            {
                for (int i = end.Shared.Count - 1; i >= 0; i--) layout.Supports.Add(end.Shared[i]);
            }

            layout.Shared = join != null ? join.Shared.Count : 0;
            layout.JoinFlags = join != null ? join.Flags : (byte)0;
            layout.EndShared = end != null ? end.Shared.Count : 0;
            layout.EndJoinFlags = end != null ? end.Flags : (byte)0;
            layout.SectionMetres.AddRange(Of(layout.Supports).SectionMetres);
            layout.PierMetres = planned.PierMetres;
            int last = layout.SectionMetres.Count - 1;
            foreach (int k in new[] { join != null ? 0 : -1, end != null ? last : -1 })
            {
                if (k < 0 || k > last) continue;
                if (layout.SectionMetres[k] < type.MinStationSpacing)
                {
                    layout.Fail(Translations.Mark("Two stations are too close together."), k);
                    break;
                }

                if (layout.SectionMetres[k] > MaxSectionMetres)
                {
                    layout.Fail(Translations.Mark("Two stations are too far apart."), k);
                    break;
                }
            }

            return layout;
        }

        // startY a number: the first point is not a station but where the beam leaves another line's, at that height; its section starts at the station before.
        // endY a number: the last point is not a station but where the beam joins another line's, at that height; its section ends at the station after.
        static MonorailLayout Plan(MonorailType type, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground, float startY) =>
            Plan(type, points, ground, startY, float.NaN);

        /// <summary>
        /// Lays out a line that goes into the ground between its stations (#1679, <see cref="MonorailTunnels"/>).
        /// <paramref name="depths"/>, for each pair of stations (the last counts for the rest): NaN stays above ground, 0 goes
        /// straight on through a hill, more dives so many metres under the lowest ground between them. It stands on beams of its own.
        /// <paramref name="stationDepths"/>, for each station: NaN stands above ground, else metres below it (<see cref="MonorailTunnels.StationDepth"/>).
        /// <paramref name="ramp"/>: how steep its ways down are, of the steepest the type climbs (#1763).
        /// </summary>
        public static MonorailLayout Plan(MonorailType type, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground, IReadOnlyList<float> depths,
            IReadOnlyList<float> stationDepths = null, float ramp = 1f) =>
            Plan(type, points, ground, float.NaN, float.NaN, depths, stationDepths, ramp: ramp);

        /// <summary>The same with stretches no pier may stand in (#1765, <see cref="MonorailBridges"/>), in order along the line.</summary>
        public static MonorailLayout Plan(MonorailType type, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground, IReadOnlyList<float> depths,
            IReadOnlyList<float> stationDepths, IReadOnlyList<Roads.Bridges.LineGap> gaps, float ramp = 1f) =>
            Plan(type, points, ground, float.NaN, float.NaN, depths, stationDepths, gaps, ramp);

        static MonorailLayout Plan(MonorailType type, IReadOnlyList<MonorailWaypoint> points, Func<float, float, float> ground, float startY, float endY, IReadOnlyList<float> depths = null,
            IReadOnlyList<float> stationDepths = null, IReadOnlyList<Roads.Bridges.LineGap> gaps = null, float ramp = 1f)
        {
            var layout = new MonorailLayout();
            if (type == null)
            {
                layout.Problem = Translations.Mark("Unknown monorail type.");
                return layout;
            }

            bool open = !float.IsNaN(startY), openEnd = !float.IsNaN(endY);
            int stations = 0;
            if (points != null)
            {
                foreach (MonorailWaypoint p in points) if (p.Station) stations++;
            }

            // The other line's station counts as this one's first (and the line it ends on, its last).
            int total = stations + (open ? 1 : 0) + (openEnd ? 1 : 0);
            if (points == null || points.Count < 2 || total < 2)
            {
                layout.Problem = Translations.Mark("A monorail needs at least two stations.");
                return layout;
            }

            if ((!open && !points[0].Station) || (!openEnd && !points[points.Count - 1].Station))
            {
                layout.Problem = Translations.Mark("A monorail line starts and ends at a station.");
                return layout;
            }

            if (total > type.MaxStations)
            {
                layout.Problem = Translations.Mark("Too many stations for this monorail.");
                return layout;
            }

            int n = points.Count;
            var section = new int[n];
            for (int i = 1; i < n; i++)
            {
                section[i] = section[i - 1] + (points[i - 1].Station && i - 1 > 0 ? 1 : 0);
            }

            // The legs between the points, and how much of each a bend at either end takes.
            var length = new float[n - 1];
            var ux = new float[n - 1];
            var uz = new float[n - 1];
            for (int i = 0; i + 1 < n; i++)
            {
                float dx = points[i + 1].X - points[i].X, dz = points[i + 1].Z - points[i].Z;
                length[i] = (float)Math.Sqrt(dx * dx + dz * dz);
                if (length[i] < 1f)
                {
                    layout.Fail(Translations.Mark("Two points of the line are on top of each other."), section[i + 1]);
                    return layout;
                }

                ux[i] = dx / length[i];
                uz[i] = dz / length[i];
            }

            var turn = new float[n];
            var tangent = new float[n];
            // A station where the beam turns stands on its own arc over its length (#1400, A16: the platforms' radius limit decides).
            var stationArc = new bool[n];
            for (int i = 1; i + 1 < n; i++)
            {
                float dot = Math.Max(-1f, Math.Min(1f, ux[i - 1] * ux[i] + uz[i - 1] * uz[i]));
                turn[i] = (float)Math.Acos(dot);
                if (points[i].Station)
                {
                    Judgement judged = MonorailPlatforms.JudgeTurn(type, turn[i]);
                    if (judged.IsRefused)
                    {
                        layout.Fail(judged.Reason, section[i + 1]);
                        return layout;
                    }

                    if (judged.IsWarning && !layout.Warnings.Contains(judged.Reason)) layout.Warnings.Add(judged.Reason);
                    stationArc[i] = turn[i] > 1e-4f;
                    continue;
                }

                if (turn[i] > MaxBendTurn + 1e-4f)
                {
                    layout.Fail(Translations.Mark("The line turns back on itself."), section[i]);
                    return layout;
                }

                tangent[i] = type.MinCurveRadiusM * (float)Math.Tan(turn[i] * 0.5f);
            }

            float halfStation = type.StationLength * 0.5f;
            for (int i = 0; i + 1 < n; i++)
            {
                float need = tangent[i] + tangent[i + 1] + (points[i].Station && (tangent[i + 1] > 0f || stationArc[i]) ? halfStation : 0f)
                    + (points[i + 1].Station && (tangent[i] > 0f || stationArc[i + 1]) ? halfStation : 0f);
                if (need > length[i] + 0.01f)
                {
                    layout.Fail(Translations.Mark("A bend is too tight for the monorail: move the points further apart."), section[i + 1]);
                    return layout;
                }
            }

            // The centre line: straight legs, an arc round each bend.
            var path = new List<PathPoint>();
            void Add(float x, float z, bool station, int sec)
            {
                float s = 0f;
                if (path.Count > 0)
                {
                    PathPoint last = path[path.Count - 1];
                    float dx = x - last.X, dz = z - last.Z;
                    float step = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (step < 0.01f && !station)
                    {
                        // A curve that begins where the line does (leaving another's beam): one point, not two.
                        return;
                    }

                    s = last.S + step;
                }

                path.Add(new PathPoint { X = x, Z = z, S = s, Station = station, Section = sec });
            }

            Add(points[0].X, points[0].Z, !open, 0);
            for (int i = 1; i + 1 < n; i++)
            {
                MonorailWaypoint p = points[i];
                if (stationArc[i])
                {
                    // The station's arc, tangent to both legs half its length from the point; the station at its middle.
                    float st = halfStation, sr = MonorailPlatforms.StationRadius(type.StationLength, turn[i]);
                    float sax = p.X - ux[i - 1] * st, saz = p.Z - uz[i - 1] * st;
                    float sdot = ux[i - 1] * ux[i] + uz[i - 1] * uz[i];
                    float spx = ux[i] - ux[i - 1] * sdot, spz = uz[i] - uz[i - 1] * sdot;
                    float spl = (float)Math.Sqrt(spx * spx + spz * spz);
                    spx /= spl;
                    spz /= spl;
                    float scx = sax + spx * sr, scz = saz + spz * sr;
                    int sm = 2 * Math.Max(1, (int)Math.Ceiling(turn[i] / (2f * ArcStep)));
                    for (int k = 0; k <= sm; k++)
                    {
                        double phi = turn[i] * k / sm;
                        float c = (float)Math.Cos(phi), sn = (float)Math.Sin(phi);
                        Add(scx + (sax - scx) * c + ux[i - 1] * sr * sn, scz + (saz - scz) * c + uz[i - 1] * sr * sn, k == sm / 2, k <= sm / 2 ? section[i] : section[i + 1]);
                    }

                    continue;
                }

                if (p.Station || tangent[i] < 0.01f)
                {
                    Add(p.X, p.Z, p.Station, section[i]);
                    continue;
                }

                float t = tangent[i], r = type.MinCurveRadiusM;
                float ax = p.X - ux[i - 1] * t, az = p.Z - uz[i - 1] * t;
                float dot = ux[i - 1] * ux[i] + uz[i - 1] * uz[i];
                float px = ux[i] - ux[i - 1] * dot, pz = uz[i] - uz[i - 1] * dot;
                float pl = (float)Math.Sqrt(px * px + pz * pz);
                px /= pl;
                pz /= pl;
                float cx = ax + px * r, cz = az + pz * r;
                int m = Math.Max(2, (int)Math.Ceiling(turn[i] / ArcStep));
                for (int k = 0; k <= m; k++)
                {
                    double phi = turn[i] * k / m;
                    float c = (float)Math.Cos(phi), sn = (float)Math.Sin(phi);
                    Add(cx + (ax - cx) * c + ux[i - 1] * r * sn, cz + (az - cz) * c + uz[i - 1] * r * sn, false, section[i]);
                }
            }

            if (openEnd)
            {
                // Where it joins the other line's beam: the end of a bend may already be there.
                PathPoint last = path[path.Count - 1];
                float jx = points[n - 1].X - last.X, jz = points[n - 1].Z - last.Z;
                if (jx * jx + jz * jz >= 1e-4f) Add(points[n - 1].X, points[n - 1].Z, false, section[n - 1]);
            }
            else
            {
                Add(points[n - 1].X, points[n - 1].Z, true, total - 2);
            }

            var stationAt = new List<int>();
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i].Station) stationAt.Add(i);
            }

            for (int k = 0; k + 1 < stationAt.Count; k++)
            {
                float metres = path[stationAt[k + 1]].S - path[stationAt[k]].S;
                if (metres < type.MinStationSpacing)
                {
                    layout.Fail(Translations.Mark("Two stations are too close together."), k + (open ? 1 : 0));
                    return layout;
                }

                if (metres > MaxSectionMetres)
                {
                    layout.Fail(Translations.Mark("Two stations are too far apart."), k + (open ? 1 : 0));
                    return layout;
                }
            }

            // Piers stand evenly between the stations, and from where an open start leaves the other line to the first.
            var anchors = new List<int>(stationAt);
            if (open)
            {
                anchors.Insert(0, 0);
            }

            if (openEnd)
            {
                anchors.Add(path.Count - 1);
            }

            (float x, float z) PointAt(float s)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    if (path[i].S >= s)
                    {
                        float span = path[i].S - path[i - 1].S;
                        float f = span > 0f ? (s - path[i - 1].S) / span : 0f;
                        return (path[i - 1].X + (path[i].X - path[i - 1].X) * f, path[i - 1].Z + (path[i].Z - path[i - 1].Z) * f);
                    }
                }

                PathPoint end = path[path.Count - 1];
                return (end.X, end.Z);
            }

            // The supports: every point of the centre line, and piers evenly between the stations.
            var entries = new List<Entry>();
            foreach (PathPoint p in path)
            {
                // Where it leaves or joins another line's beam: at that beam's height, on that line's pier.
                bool start = (open && entries.Count == 0) || (openEnd && entries.Count == path.Count - 1);
                entries.Add(new Entry { S = p.S, X = p.X, Z = p.Z, Station = p.Station, Pier = p.Station || start, Start = start, Section = p.Section, Order = entries.Count });
            }

            for (int k = 0; k + 1 < anchors.Count; k++)
            {
                float s0 = path[anchors[k]].S, s1 = path[anchors[k + 1]].S;
                foreach (float s in PierPlaces(s0, s1, type.MaxSpanM, gaps))
                {
                    int near = -1;
                    for (int e = 0; e < entries.Count; e++)
                    {
                        if (!entries[e].Station && Math.Abs(entries[e].S - s) < 0.5f)
                        {
                            near = e;
                            break;
                        }
                    }

                    if (near >= 0)
                    {
                        Entry hit = entries[near];
                        hit.Pier = true;
                        entries[near] = hit;
                        continue;
                    }

                    (float x, float z) = PointAt(s);
                    entries.Add(new Entry { S = s, X = x, Z = z, Pier = true, Section = path[anchors[k + 1]].Section, Order = entries.Count });
                }
            }

            entries.Sort((a, b) => a.S != b.S ? a.S.CompareTo(b.S) : a.Order.CompareTo(b.Order));

            // The piers' heights: over the highest ground of the half spans either side, then no span too steep.
            var piers = new List<int>();
            for (int e = 0; e < entries.Count; e++)
            {
                if (entries[e].Pier) piers.Add(e);
            }

            // In a section with a tunnel the beam need be no higher than its way down (#1679).
            MonorailDive dive = null;
            if (((depths != null && depths.Count > 0) || (stationDepths != null && stationDepths.Count > 0)) && !open && !openEnd)
            {
                var stops = new List<float>();
                foreach (int i in stationAt) stops.Add(path[i].S);
                dive = MonorailDive.Of(type, depths, stops, s =>
                {
                    (float x, float z) = PointAt(s);
                    float past = s - path[path.Count - 1].S;
                    if (past > 0f && path.Count > 1)   // straight on past the line's end: a station's hall reaches there
                    {
                        PathPoint a = path[path.Count - 2], b = path[path.Count - 1];
                        float f = past / Math.Max(0.01f, b.S - a.S);
                        (x, z) = (b.X + (b.X - a.X) * f, b.Z + (b.Z - a.Z) * f);
                    }

                    return ground(x, z);
                }, MonorailTunnels.TunnelFrom(type), stationDepths, ramp);
                if (dive.Problem != null)
                {
                    layout.Fail(dive.Problem, dive.ProblemSection);
                    return layout;
                }
            }

            float Under(float s, float x, float z)
            {
                float under = dive == null ? ground(x, z) : Math.Min(ground(x, z), dive.At(s) - type.BeamHeightM);
                for (int i = 0; gaps != null && i < gaps.Count; i++)
                {
                    if (s >= gaps[i].From - 0.01f && s <= gaps[i].To + 0.01f) under = Math.Max(under, gaps[i].Least - type.BeamHeightM);
                }

                return under;
            }

            var y = new float[piers.Count];
            for (int j = 0; j < piers.Count; j++)
            {
                float s = entries[piers[j]].S;
                float lo = j > 0 ? (entries[piers[j - 1]].S + s) * 0.5f : s;
                float hi = j + 1 < piers.Count ? (entries[piers[j + 1]].S + s) * 0.5f : s;
                float highest = float.MinValue;
                for (float q = lo; ; q += Step)
                {
                    float at = Math.Min(q, hi);
                    (float x, float z) = PointAt(at);
                    highest = Math.Max(highest, Under(at, x, z));
                    if (at >= hi)
                    {
                        break;
                    }
                }

                y[j] = highest + type.BeamHeightM;
            }

            // An open start is where the other line's beam is.
            if (open)
            {
                y[0] = startY;
            }

            if (openEnd)
            {
                y[piers.Count - 1] = endY;
            }

            bool stuck = false;

            // Along a station the beam climbs no steeper than its platforms may (#1400: the monorail kind's platform grade).
            var spanGrade = new float[piers.Count];
            float stationGrade = MonorailPlatforms.StationGrade(type) * 0.99f; // a hair inside, so the platforms' own check (float sums) agrees
            for (int j = 1; j < piers.Count; j++)
            {
                float a = entries[piers[j - 1]].S, b = entries[piers[j]].S;
                spanGrade[j] = type.MaxGradient;
                foreach (int at in stationAt)
                {
                    float sAt = path[at].S;
                    if (b > sAt - halfStation + 0.01f && a < sAt + halfStation - 0.01f) spanGrade[j] = stationGrade;
                }
            }

            // Raising only: forwards then backwards, so the lower end of every span too steep comes up.
            void Ease()
            {
                for (int j = 1; j < piers.Count; j++)
                {
                    y[j] = Math.Max(y[j], y[j - 1] - spanGrade[j] * (entries[piers[j]].S - entries[piers[j - 1]].S));
                }

                for (int j = piers.Count - 2; j >= 0; j--)
                {
                    y[j] = Math.Max(y[j], y[j + 1] - spanGrade[j + 1] * (entries[piers[j + 1]].S - entries[piers[j]].S));
                }
            }

            Ease();

            // Between two piers the beam runs straight; where it would come lower over the ground than its height, both piers go up.
            for (int pass = 0; pass < 16; pass++)
            {
                bool raised = false;
                for (int j = 1; j < piers.Count; j++)
                {
                    float s0 = entries[piers[j - 1]].S, s1 = entries[piers[j]].S;
                    int samples = Math.Max(2, (int)Math.Ceiling((s1 - s0) / (Step * 0.5f)));
                    float worst = 0f, worstAt = 1f;
                    for (int k = 1; k < samples; k++)
                    {
                        float f = k / (float)samples;
                        (float x, float z) = PointAt(s0 + (s1 - s0) * f);
                        float low = Under(s0 + (s1 - s0) * f, x, z) + type.BeamHeightM - (y[j - 1] + (y[j] - y[j - 1]) * f);
                        if (low > worst)
                        {
                            worst = low;
                            worstAt = f;
                        }
                    }

                    if (worst > 0f)
                    {
                        if (open && j == 1 && openEnd && j == piers.Count - 1)
                        {
                            // Both ends held at the other beams' heights, with nothing between to raise.
                            stuck = true;
                            continue;
                        }

                        if (open && j == 1)
                        {
                            // The open start stays where the other beam is: only the far end goes up, enough to lift the lowest point.
                            y[j] += worst / Math.Max(0.05f, worstAt) + 0.01f;
                        }
                        else if (openEnd && j == piers.Count - 1)
                        {
                            // So does an open end: only the near end goes up.
                            y[j - 1] += worst / Math.Max(0.05f, 1f - worstAt) + 0.01f;
                        }
                        else
                        {
                            y[j - 1] += worst + 0.01f;
                            y[j] += worst + 0.01f;
                        }

                        raised = true;
                    }
                }

                if (!raised)
                {
                    break;
                }

                Ease();
            }

            if (stuck || (open && y[0] > startY + 0.01f) || (openEnd && y[piers.Count - 1] > endY + 0.01f))
            {
                layout.Fail(Translations.Mark("The new line cannot leave the beam here: the ground ahead rises too steeply."), 0);
                return layout;
            }

            float pierMetres = 0f;
            for (int j = 0; j < piers.Count; j++)
            {
                Entry e = entries[piers[j]];
                if (e.Start)
                {
                    e.Y = y[j];
                    entries[piers[j]] = e;
                    continue;
                }

                float height = y[j] - ground(e.X, e.Z);
                if (height > type.MaxPierHeightM + 0.01f && !AtBridge(gaps, e.S))
                {
                    layout.Fail(Translations.Mark("The beam would stand too high here: the ground falls away too far or too steeply."), e.Section);
                    return layout;
                }

                if (dive != null && !e.Station && height < MonorailTunnels.PiersFrom(type))
                {
                    e.Low = true;   // on a footing, in a cutting or in a tunnel
                }
                else if (!e.Station)
                {
                    pierMetres += height;
                }

                e.Y = y[j];
                entries[piers[j]] = e;
            }

            // Points of curves between piers carry the beam as it runs from one pier to the next.
            int before = 0;
            for (int e = 0; e < entries.Count; e++)
            {
                if (entries[e].Pier)
                {
                    continue;
                }

                while (before + 1 < piers.Count && piers[before + 1] < e) before++;
                Entry a = entries[piers[before]], b = entries[piers[Math.Min(piers.Count - 1, before + 1)]];
                Entry here = entries[e];
                float f = b.S > a.S ? (here.S - a.S) / (b.S - a.S) : 0f;
                here.Y = a.Y + (b.Y - a.Y) * f;
                entries[e] = here;
            }

            foreach (Entry e in entries)
            {
                layout.Supports.Add(new MonorailSupport(e.X, e.Y, e.Z, e.Station, e.Pier && !e.Start && !e.Low));
            }

            MonorailLayout built = Of(layout.Supports);
            layout.SectionMetres.AddRange(built.SectionMetres);
            layout.PierMetres = pierMetres;
            return layout;
        }
    }

    /// <summary>The arithmetic of running a monorail: trips, the round, trains, the line in the journey planner, and costs.</summary>
    public static class Monorails
    {
        /// <summary>Traction electricity, cents per kWh: the ruleset's one traction price (#1373, <see cref="EnergyPrices"/>).</summary>
        public static long EnergyCentsPerKwh => EnergyPrices.ElectricityCentsPerKwh;

        /// <summary>A driver, cents an hour with overheads (as a bus driver).</summary>
        public const long CrewCentsPerHour = 2_800;

        /// <summary>Seconds a train takes from one station to the next: speeding up, at speed, slowing down (or never reaching speed on a short section).</summary>
        public static double TripSeconds(MonorailType type, float lengthM)
        {
            if (type == null || lengthM <= 0f)
            {
                return 0;
            }

            double v = type.TopSpeedMs, a = type.AccelerationMs2;
            return lengthM >= v * v / a ? lengthM / v + v / a : 2 * Math.Sqrt(lengthM / a);
        }

        /// <summary>How far a train has gone <paramref name="seconds"/> into a trip, metres.</summary>
        public static double DistanceAt(MonorailType type, float lengthM, double seconds)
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

            double v = type.TopSpeedMs, a = type.AccelerationMs2;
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

        /// <summary>
        /// Seconds a train takes to go out to the far end and back: every
        /// section both ways, a dwell at each station on the way, and the
        /// turn back at either end over its crossover or round its loop
        /// (<see cref="MonorailJunctions.TerminusSeconds"/>).
        /// </summary>
        public static double CycleSeconds(MonorailType type, IReadOnlyList<float> sectionMetres)
        {
            if (type == null || sectionMetres == null || sectionMetres.Count == 0)
            {
                return 0;
            }

            double trips = 0;
            foreach (float m in sectionMetres) trips += TripSeconds(type, m);
            return 2 * trips + 2.0 * (sectionMetres.Count - 1) * type.DwellSeconds + 2.0 * MonorailJunctions.TerminusSeconds(type);
        }

        /// <summary>
        /// As <see cref="CycleSeconds(MonorailType, IReadOnlyList{float})"/>,
        /// for a line with <paramref name="branchSwitches"/> branch switches
        /// its trains take onto the branch: each slowed through on the way out
        /// and on the way back (<see cref="MonorailJunctions.BranchSlowSeconds"/>, issue #1145).
        /// </summary>
        public static double CycleSeconds(MonorailType type, IReadOnlyList<float> sectionMetres, int branchSwitches)
        {
            double cycle = CycleSeconds(type, sectionMetres);
            return cycle > 0 && branchSwitches > 0 ? cycle + 2.0 * branchSwitches * MonorailJunctions.BranchSlowSeconds(type) : cycle;
        }

        /// <summary>Most trains a line can run: one every <see cref="MonorailJunctions.MinHeadwaySeconds"/> (the signalling, and the crossovers' throw) round the cycle, at least one.</summary>
        public static int MaxTrains(MonorailType type, double cycleSeconds)
        {
            double headway = MonorailJunctions.MinHeadwaySeconds(type);
            return headway <= 0 ? 1 : Math.Max(1, (int)Math.Floor(cycleSeconds / headway + 1e-9));
        }

        /// <summary>The trains a new line gets: enough for a train every <see cref="MonorailType.DefaultHeadwaySeconds"/> or better.</summary>
        public static int DefaultTrains(MonorailType type, double cycleSeconds) =>
            type == null || type.DefaultHeadwaySeconds <= 0 ? 1 : ClampTrains(type, cycleSeconds, Math.Max(1, (int)Math.Ceiling(cycleSeconds / type.DefaultHeadwaySeconds)));

        /// <summary>A number of trains the line can run (0 or less: the default).</summary>
        public static int ClampTrains(MonorailType type, double cycleSeconds, int trains) =>
            trains <= 0 ? DefaultTrains(type, cycleSeconds) : Math.Min(Math.Max(1, trains), MaxTrains(type, cycleSeconds));

        /// <summary>Seconds between trains at a station with this many trains on the line.</summary>
        public static int HeadwaySeconds(double cycleSeconds, int trains) =>
            trains <= 0 || cycleSeconds <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(cycleSeconds / trains));

        /// <summary>Riders the line can carry an hour each way.</summary>
        public static int CapacityPerHour(MonorailType type, int headwaySeconds) =>
            type == null || headwaySeconds <= 0 ? 0 : type.TrainPlaces * 3600 / headwaySeconds;

        /// <summary>What an hour of service costs, cents: the trains' electricity (each runs the line both ways once a cycle) and their crews.</summary>
        public static long HourCostCents(MonorailType type, float beamMetres, double cycleSeconds, int trains)
        {
            if (type == null || trains <= 0 || cycleSeconds <= 0)
            {
                return 0;
            }

            double kmPerTrain = 2.0 * beamMetres / 1000.0 * 3600.0 / cycleSeconds;
            double energy = trains * kmPerTrain * type.EnergyKwhPerTrainKm * EnergyCentsPerKwh;
            return (long)trains * type.CrewPerTrain * CrewCentsPerHour + (long)Math.Round(energy);
        }

        /// <summary>What an hour of service costs in the trains' maintenance, cents: their per-km part, run both ways once a cycle (#1374). The per-year part is in <see cref="TrainMaintenanceYearCents"/>.</summary>
        public static long MaintenanceHourCents(MonorailType type, float beamMetres, double cycleSeconds, int trains)
        {
            if (type == null || trains <= 0 || cycleSeconds <= 0)
            {
                return 0;
            }

            double kmPerTrain = 2.0 * beamMetres / 1000.0 * 3600.0 / cycleSeconds;
            return (long)Math.Round(trains * kmPerTrain * type.TrainMaintenanceCentsPerKm);
        }

        /// <summary>What the line's trains cost to maintain whether they run or not, a year, cents (#1374).</summary>
        public static long TrainsYearCents(MonorailType type, int trains) =>
            type == null ? 0 : Math.Max(0, trains) * type.TrainMaintenanceYearCents;

        /// <summary>
        /// The line as passengers see it: out through the stations and back
        /// (a two-way line), each section its trip plus the dwell at the
        /// station at its end.
        /// </summary>
        public static TransitGraph.Line GraphLine(int lineId, MonorailType type, IReadOnlyList<long> stationKeys, IReadOnlyList<float> sectionMetres, int headwaySeconds)
        {
            var def = new TransitLine { Id = lineId, Mode = TransitMode.Monorail, Shape = LineShape.TwoWay, VehicleType = type?.Id };
            def.Outbound.AddRange(stationKeys);
            var seconds = new List<float>();
            var metres = new List<float>();
            int n = sectionMetres.Count;
            for (int i = 0; i < n; i++)
            {
                metres.Add(sectionMetres[i]);
            }

            for (int i = n - 1; i >= 0; i--)
            {
                metres.Add(sectionMetres[i]);
            }

            foreach (float m in metres)
            {
                seconds.Add((float)TripSeconds(type, m) + (type?.DwellSeconds ?? 0));
            }

            return TransitGraph.Line.Of(def, seconds, metres, headwaySeconds);
        }
    }

    /// <summary>
    /// A monorail in motion: its trains go out along one beam, stopping at
    /// every station, cross to the other beam at the far end and come back,
    /// evenly spaced round the cycle, so where each is follows from the clock
    /// alone (nothing to save).
    /// </summary>
    public sealed class MonorailRun
    {
        struct Piece
        {
            public int Path; // the polyline it runs along, or -1 when standing
            public float Seconds;
            public float Length;
            public float FromX, FromY, FromZ, ToX, ToY, ToZ;
            public float Yaw;
        }

        sealed class Polyline
        {
            public readonly List<float> X = new List<float>();
            public readonly List<float> Y = new List<float>();
            public readonly List<float> Z = new List<float>();
            public readonly List<float> S = new List<float>();
            public float Length => S.Count == 0 ? 0f : S[S.Count - 1];
        }

        readonly List<Polyline> m_Paths = new List<Polyline>();
        readonly List<Piece> m_Pieces = new List<Piece>();
        readonly MonorailType m_Type;

        /// <summary>Seconds lost each way through branch switches, spent at the turn back.</summary>
        readonly double m_BranchSeconds;

        /// <summary>Seconds for a train to go out and back.</summary>
        public double CycleSeconds { get; }

        /// <summary>Trains on the line.</summary>
        public int Trains { get; }

        /// <summary>Seconds between trains at each station.</summary>
        public int HeadwaySeconds => Monorails.HeadwaySeconds(CycleSeconds, Trains);

        /// <summary>The line's run with <paramref name="trains"/> trains (0 or less: the default for its length).</summary>
        public MonorailRun(MonorailType type, IReadOnlyList<MonorailSupport> supports, int trains) : this(type, supports, trains, 0)
        {
        }

        /// <summary>
        /// As <see cref="MonorailRun(MonorailType, IReadOnlyList{MonorailSupport}, int)"/>, its
        /// trains taking <paramref name="branchSwitches"/> branch switches each way (issue #1145):
        /// the time lost slowing through them is spent at each end's turn back, so the cycle is the line's.
        /// </summary>
        public MonorailRun(MonorailType type, IReadOnlyList<MonorailSupport> supports, int trains, int branchSwitches)
        {
            m_BranchSeconds = branchSwitches > 0 ? branchSwitches * MonorailJunctions.BranchSlowSeconds(type) : 0;
            m_Type = type;
            if (type == null || supports == null || supports.Count < 2)
            {
                return;
            }

            var stations = new List<int>();
            for (int i = 0; i < supports.Count; i++)
            {
                if (supports[i].Station) stations.Add(i);
            }

            if (stations.Count < 2)
            {
                return;
            }

            var outward = new List<Polyline>();
            var back = new List<Polyline>();
            for (int k = 0; k + 1 < stations.Count; k++)
            {
                outward.Add(Offset(supports, stations[k], stations[k + 1]));
            }

            for (int k = stations.Count - 1; k > 0; k--)
            {
                back.Add(Offset(supports, stations[k], stations[k - 1]));
            }

            AddDirection(outward, back[0]);
            AddDirection(back, outward[0]);
            double total = 0;
            foreach (Piece p in m_Pieces) total += p.Seconds;
            CycleSeconds = total;
            Trains = Monorails.ClampTrains(type, total, trains);
        }

        // The beam a train runs on from one station to another, to the right of the centre line.
        Polyline Offset(IReadOnlyList<MonorailSupport> s, int from, int to)
        {
            var line = new Polyline();
            int step = to > from ? 1 : -1;
            float half = m_Type.BeamGaugeM * 0.5f;
            for (int i = from; ; i += step)
            {
                int a = i == from ? i : i - step, b = i == to ? i : i + step;
                float dx = s[b].X - s[a].X, dz = s[b].Z - s[a].Z;
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                float ux = len > 0f ? dx / len : 0f, uz = len > 0f ? dz / len : 1f;
                float x = s[i].X + uz * half, z = s[i].Z - ux * half;
                float sum = 0f;
                if (line.X.Count > 0)
                {
                    int last = line.X.Count - 1;
                    float ex = x - line.X[last], ey = s[i].Y - line.Y[last], ez = z - line.Z[last];
                    sum = line.S[last] + (float)Math.Sqrt(ex * ex + ey * ey + ez * ez);
                }

                line.X.Add(x);
                line.Y.Add(s[i].Y);
                line.Z.Add(z);
                line.S.Add(sum);
                if (i == to)
                {
                    break;
                }
            }

            return line;
        }

        static float YawAtEnd(Polyline p)
        {
            int n = p.X.Count;
            return n < 2 ? 0f : (float)Math.Atan2(p.X[n - 1] - p.X[n - 2], p.Z[n - 1] - p.Z[n - 2]);
        }

        // One way: each section, then a dwell at the station (or, at the far end, the turn back onto the other beam).
        void AddDirection(List<Polyline> sections, Polyline next)
        {
            for (int k = 0; k < sections.Count; k++)
            {
                Polyline p = sections[k];
                m_Paths.Add(p);
                m_Pieces.Add(new Piece { Path = m_Paths.Count - 1, Length = p.Length, Seconds = (float)Monorails.TripSeconds(m_Type, p.Length) });
                bool last = k == sections.Count - 1;
                Polyline then = last ? next : sections[k + 1];
                int end = p.X.Count - 1;
                m_Pieces.Add(new Piece
                {
                    Path = -1,
                    Seconds = last ? (float)(MonorailJunctions.TerminusSeconds(m_Type) + m_BranchSeconds) : m_Type.DwellSeconds,
                    FromX = p.X[end], FromY = p.Y[end], FromZ = p.Z[end],
                    ToX = then.X[0], ToY = then.Y[0], ToZ = then.Z[0],
                    Yaw = YawAtEnd(p),
                });
            }
        }

        /// <summary>
        /// Where train <paramref name="train"/> is after <paramref name="seconds"/>
        /// of running (its running surface), and which way it faces (radians
        /// about the vertical, 0 along +Z).
        /// </summary>
        public bool TrainAt(int train, double seconds, out float x, out float y, out float z, out float yaw)
        {
            x = y = z = yaw = 0f;
            if (Trains <= 0 || CycleSeconds <= 0 || m_Pieces.Count == 0 || train < 0 || train >= Trains)
            {
                return false;
            }

            double t = (seconds + train * (CycleSeconds / Trains)) % CycleSeconds;
            if (t < 0)
            {
                t += CycleSeconds;
            }

            for (int i = 0; i < m_Pieces.Count; i++)
            {
                Piece p = m_Pieces[i];
                if (t > p.Seconds && i < m_Pieces.Count - 1)
                {
                    t -= p.Seconds;
                    continue;
                }

                if (p.Path < 0)
                {
                    float f = p.Seconds > 0f ? (float)Math.Min(1.0, t / p.Seconds) : 1f;
                    x = p.FromX + (p.ToX - p.FromX) * f;
                    y = p.FromY + (p.ToY - p.FromY) * f;
                    z = p.FromZ + (p.ToZ - p.FromZ) * f;
                    yaw = p.Yaw;
                    return true;
                }

                Along(m_Paths[p.Path], (float)Monorails.DistanceAt(m_Type, p.Length, t), out x, out y, out z, out yaw);
                return true;
            }

            return false;
        }

        static void Along(Polyline p, float d, out float x, out float y, out float z, out float yaw)
        {
            int n = p.X.Count;
            for (int i = 1; i < n; i++)
            {
                if (p.S[i] >= d || i == n - 1)
                {
                    float span = p.S[i] - p.S[i - 1];
                    float f = span > 0f ? Math.Max(0f, Math.Min(1f, (d - p.S[i - 1]) / span)) : 1f;
                    x = p.X[i - 1] + (p.X[i] - p.X[i - 1]) * f;
                    y = p.Y[i - 1] + (p.Y[i] - p.Y[i - 1]) * f;
                    z = p.Z[i - 1] + (p.Z[i] - p.Z[i - 1]) * f;
                    yaw = (float)Math.Atan2(p.X[i] - p.X[i - 1], p.Z[i] - p.Z[i - 1]);
                    return;
                }
            }

            x = p.X[0];
            y = p.Y[0];
            z = p.Z[0];
            yaw = 0f;
        }
    }
}
