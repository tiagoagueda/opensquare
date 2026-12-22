using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a monorail's switch is (issue #1145).</summary>
    public enum MonorailSwitchKind : byte
    {
        /// <summary>Where a branch leaves a line: a switch on each beam.</summary>
        Branch = 1,

        /// <summary>Beside a terminus: the beam section that carries a train from one beam to the other (two switches).</summary>
        Crossover = 2,

        /// <summary>Beyond a suspended line's terminus: a loop the trains run round onto the other beam, with no switch (as Wuppertal).</summary>
        Loop = 3,

        /// <summary>A second branch leaving at the same switch as another, to the other side: the beam section swings three ways.</summary>
        ThreeWay = 4,
    }

    /// <summary>
    /// A branch's switch already on a line's beam, for <see cref="MonorailJunctions.JoinAt"/>:
    /// its middle, the way its branch heads along the beam there and the side
    /// it leaves to (unit vectors on the map; zero when not known), and
    /// whether it is a three-way switch already.
    /// </summary>
    public struct MonorailSwitchAt
    {
        public float X, Z;
        public float DirX, DirZ;
        public float SideX, SideZ;
        public bool ThreeWay;

        public MonorailSwitchAt(float x, float z)
        {
            X = x;
            Z = z;
            DirX = DirZ = SideX = SideZ = 0f;
            ThreeWay = false;
        }

        /// <summary>From a branch's switch as drawn (<see cref="MonorailJunctions.Switches"/>).</summary>
        public static MonorailSwitchAt Of(in MonorailSwitch w)
        {
            float dx = (float)Math.Sin(w.Yaw), dz = (float)Math.Cos(w.Yaw);
            // The right of (dx, dz) is (dz, -dx).
            return new MonorailSwitchAt
            {
                X = w.X, Z = w.Z, DirX = dx, DirZ = dz, SideX = w.Side * dz, SideZ = -w.Side * dx, ThreeWay = w.Kind == MonorailSwitchKind.ThreeWay,
            };
        }
    }

    /// <summary>A switch, crossover or loop of a monorail line, where it is drawn.</summary>
    public struct MonorailSwitch
    {
        public MonorailSwitchKind Kind;

        /// <summary>Its middle, on the line's centre between the beams; y the running surface.</summary>
        public float X, Y, Z;

        /// <summary>
        /// Which way the beam runs there, radians about the vertical (0 along
        /// +Z): away from the station for a crossover or loop, the way the
        /// branch goes for a branch.
        /// </summary>
        public float Yaw;

        /// <summary>A branch: +1 when it leaves to the right of <see cref="Yaw"/>, -1 to the left.</summary>
        public float Side;

        /// <summary>A branch: where the line ends on another (issue #1145), not where it starts.</summary>
        public bool AtEnd;
    }

    /// <summary>
    /// Where a new monorail line leaves an existing one (issue #1145): the
    /// existing line's supports it shares, from the station its trains start
    /// at to the switch, and where its own beam begins.
    /// </summary>
    public sealed class MonorailJoin
    {
        /// <summary>Why the line may not leave there (English, marked for translation), or null.</summary>
        public string Problem;

        public bool Ok => Problem == null;

        /// <summary>The other line's supports the new line runs on, in its order: the station first.</summary>
        public readonly List<MonorailSupport> Shared = new List<MonorailSupport>();

        /// <summary>Where its own beam begins (the switch's middle, or past the end of the other line), running surface.</summary>
        public float X, Y, Z;

        /// <summary>Which way the beam runs there, the way the new line goes (a unit vector on the map).</summary>
        public float DirX, DirZ;

        /// <summary><see cref="MonorailJunctions.JoinSwitch"/> and <see cref="MonorailJunctions.SharesCrossover"/>.</summary>
        public byte Flags;

        public bool Switch => (Flags & MonorailJunctions.JoinSwitch) != 0;
    }

    /// <summary>
    /// Monorail switches and junctions (issue #1145). Real lines have them,
    /// at a price: a straddle beam switches by sliding or flexing a whole
    /// section of beam sideways, slowly (10 to 30 s) and dearly; a suspended
    /// line switches inside its hanging rail, or turns its trains round a
    /// loop at the ends. Here every line has a crossover beside each terminus
    /// (a loop beyond it on a suspended line), and a line may start on
    /// another of its kind: at one of its stations, sharing the platforms, or
    /// at a switch on its beam, sharing the beam back to the station behind.
    /// Throwing a switch takes time, so it limits how close trains may run.
    /// </summary>
    public static class MonorailJunctions
    {
        /// <summary>A line's first point this close to another line's centre line starts it on that line, metres.</summary>
        public const float SnapMetres = 12f;

        /// <summary>The line leaves at a switch (two, one on each beam); without it, it carries on past the other's end station.</summary>
        public const byte JoinSwitch = 1;

        /// <summary>The station it starts at is the other line's terminus: its trains turn back on that line's crossover.</summary>
        public const byte SharesCrossover = 2;

        /// <summary>It leaves at a switch another branch already leaves at, to the other side: together a three-way switch.</summary>
        public const byte JoinThreeWay = 4;

        /// <summary>The most a switch's beam may turn along its length, radians (one degree): a switch stands on straight beam.</summary>
        public const float MaxSwitchTurn = (float)(Math.PI / 180.0);

        /// <summary>Metres of beam round a suspended line's turning loop.</summary>
        public static float LoopMetres(MonorailType type) => type == null ? 0f : (float)(2.0 * Math.PI * type.LoopRadiusM);

        /// <summary>
        /// Seconds a train takes at a terminus before it sets off back: the
        /// type's turn back, then the crossover thrown and taken slowly, or
        /// the loop run round slowly on a suspended line.
        /// </summary>
        public static double TerminusSeconds(MonorailType type)
        {
            if (type == null)
            {
                return 0;
            }

            double move = type.Suspended ? LoopMetres(type) / type.SwitchSpeedMs : type.SwitchThrowSeconds + type.SwitchLengthM / type.SwitchSpeedMs;
            return type.TurnbackSeconds + move;
        }

        /// <summary>Seconds a switch is taken up by one train: thrown, then the whole train through it slowly.</summary>
        public static double ThroughSwitchSeconds(MonorailType type) =>
            type == null ? 0 : type.SwitchThrowSeconds + (type.SwitchLengthM + type.TrainLengthM) / type.SwitchSpeedMs;

        /// <summary>
        /// Seconds a train loses each time it takes a branch's switch onto
        /// the branch (issue #1145): slowing from its top speed to the
        /// switch's and back up, (v - u)² / (a v), and the whole train through
        /// the switch at the switch's speed instead of its top speed. Trains
        /// running straight on along the other line do not slow.
        /// </summary>
        public static double BranchSlowSeconds(MonorailType type)
        {
            if (type == null || type.TopSpeedMs <= 0f || type.AccelerationMs2 <= 0f || type.SwitchSpeedMs <= 0f || type.SwitchSpeedMs >= type.TopSpeedMs)
            {
                return 0;
            }

            double v = type.TopSpeedMs, u = type.SwitchSpeedMs;
            double through = type.SwitchLengthM + type.TrainLengthM;
            return (v - u) * (v - u) / (type.AccelerationMs2 * v) + through * (1.0 / u - 1.0 / v);
        }

        /// <summary>
        /// The closest trains may follow each other: the signalling's least
        /// headway, and on a straddle line no closer than the crossover at
        /// each end allows (thrown for each train coming in and back for the
        /// one going out).
        /// </summary>
        public static double MinHeadwaySeconds(MonorailType type)
        {
            if (type == null)
            {
                return 0;
            }

            double crossover = type.Suspended ? 0 : 2 * ThroughSwitchSeconds(type);
            return Math.Max(type.MinHeadwaySeconds, Math.Max(crossover, ThroughSwitchSeconds(type)));
        }

        /// <summary>Trains an hour that may pass through a junction: one each <see cref="MinHeadwaySeconds"/>, whichever line they serve.</summary>
        public static double JunctionTrainsPerHour(MonorailType type)
        {
            double h = MinHeadwaySeconds(type);
            return h > 0 ? 3600.0 / h : 0;
        }

        /// <summary>A terminus's crossover (two switches) or, on a suspended line, its loop (one beam round it), cents.</summary>
        public static long TerminusCents(MonorailType type) =>
            type == null ? 0 : type.Suspended ? (long)Math.Round(LoopMetres(type) * type.BeamCentsPerMetre / 2.0) : 2 * type.SwitchCents;

        /// <summary>A year's upkeep of a terminus's crossover or loop, cents.</summary>
        public static long TerminusUpkeepYearCents(MonorailType type) =>
            type == null ? 0 : type.Suspended ? (long)Math.Round(LoopMetres(type) * type.UpkeepPerMetreYearCents / 2.0) : 2 * type.SwitchUpkeepYearCents;

        // Metres along a line's centre on the map, at each support.
        static float[] Along(IReadOnlyList<MonorailSupport> s)
        {
            var a = new float[s.Count];
            for (int i = 1; i < s.Count; i++)
            {
                float dx = s[i].X - s[i - 1].X, dz = s[i].Z - s[i - 1].Z;
                a[i] = a[i - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
            }

            return a;
        }

        // The point at metres along, and the beam's heading there (a unit vector).
        static void PointAt(IReadOnlyList<MonorailSupport> s, float[] along, float at, out float x, out float y, out float z, out float dx, out float dz)
        {
            int n = s.Count;
            int i = 1;
            while (i < n - 1 && along[i] < at) i++;
            float span = along[i] - along[i - 1];
            float f = span > 0f ? Math.Max(0f, Math.Min(1f, (at - along[i - 1]) / span)) : 0f;
            x = s[i - 1].X + (s[i].X - s[i - 1].X) * f;
            y = s[i - 1].Y + (s[i].Y - s[i - 1].Y) * f;
            z = s[i - 1].Z + (s[i].Z - s[i - 1].Z) * f;
            dx = s[i].X - s[i - 1].X;
            dz = s[i].Z - s[i - 1].Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            dx = len > 0f ? dx / len : 0f;
            dz = len > 0f ? dz / len : 1f;
        }

        /// <summary>
        /// The point of a line's own beam (not what it shares with another:
        /// its first <paramref name="shared"/> supports and the span after
        /// them) nearest a point on the map: metres along its centre, and how
        /// far off. False when it has no beam of its own.
        /// </summary>
        public static bool Nearest(IReadOnlyList<MonorailSupport> line, int shared, float px, float pz, out float along, out float distance)
        {
            along = 0f;
            distance = float.MaxValue;
            if (line == null || line.Count < 2)
            {
                return false;
            }

            float[] a = Along(line);
            for (int i = shared > 0 ? shared + 1 : 1; i < line.Count; i++)
            {
                float ax = line[i - 1].X, az = line[i - 1].Z, dx = line[i].X - ax, dz = line[i].Z - az;
                float len2 = dx * dx + dz * dz;
                float t = len2 > 0f ? Math.Max(0f, Math.Min(1f, ((px - ax) * dx + (pz - az) * dz) / len2)) : 0f;
                float cx = ax + dx * t - px, cz = az + dz * t - pz;
                float d = (float)Math.Sqrt(cx * cx + cz * cz);
                if (d < distance)
                {
                    distance = d;
                    along = a[i - 1] + (a[i] - a[i - 1]) * t;
                }
            }

            return distance < float.MaxValue;
        }

        /// <summary>
        /// Where a new line of the same type, starting at (<paramref name="px"/>,
        /// <paramref name="pz"/>) on <paramref name="host"/> and heading for its
        /// next point (<paramref name="nx"/>, <paramref name="nz"/>), leaves it.
        /// On one of the host's stations, it shares the station: a switch on
        /// each beam stands past the platform on the side it heads to, with
        /// room for a crossover between; past the host's end station it simply
        /// carries on (no switch; not on a suspended line, whose loop is
        /// there). On the beam, the switches stand where it was clicked, and
        /// the new line shares the beam back to the host's station behind.
        /// Refused where the beam curves, at a platform, too near another
        /// switch (<paramref name="switches"/>: the middles of those already
        /// on the host), or with no room on the beam.
        /// </summary>
        public static MonorailJoin Join(MonorailType type, IReadOnlyList<MonorailSupport> host, int hostShared, float px, float pz, float nx, float nz,
            IReadOnlyList<(float X, float Z)> switches)
        {
            List<MonorailSwitchAt> at = null;
            if (switches != null)
            {
                at = new List<MonorailSwitchAt>(switches.Count);
                foreach ((float X, float Z) o in switches) at.Add(new MonorailSwitchAt(o.X, o.Z));
            }

            return JoinAt(type, host, hostShared, px, pz, nx, nz, at);
        }

        /// <summary>
        /// As the <c>Join</c> above,
        /// knowing which way the branches already on the host leave: a new
        /// line started within a switch's length of one, heading the same way
        /// along the beam and leaving to the other side, leaves at that switch,
        /// which becomes a three-way switch (<see cref="JoinThreeWay"/>).
        /// </summary>
        public static MonorailJoin JoinAt(MonorailType type, IReadOnlyList<MonorailSupport> host, int hostShared, float px, float pz, float nx, float nz,
            IReadOnlyList<MonorailSwitchAt> switches)
        {
            var join = new MonorailJoin();
            if (type == null || host == null || host.Count < 2 || !Nearest(host, hostShared, px, pz, out float at, out float _))
            {
                join.Problem = Translations.Mark("There is no room for a switch here.");
                return join;
            }

            float[] a = Along(host);
            float total = a[a.Length - 1];
            float half = type.StationLength * 0.5f, sw = type.SwitchLengthM;

            // A station keeps a switch's length clear past each platform end, for its crossover.
            float clear = half + sw + sw * 0.5f;
            int station = -1;
            for (int i = hostShared > 0 ? 1 : 0; i < host.Count; i++)
            {
                if (host[i].Station && Math.Abs(a[i] - at) <= half)
                {
                    station = i;
                    break;
                }
            }

            float sign = 1f;
            int behind = -1;
            bool AtPlatform(float q, int except)
            {
                for (int i = 0; i < host.Count; i++)
                {
                    if (i != except && host[i].Station && Math.Abs(a[i] - q) < clear) return true;
                }

                return false;
            }

            if (station >= 0)
            {
                PointAt(host, a, a[station], out float _, out float _, out float _, out float tx, out float tz);
                sign = (nx - host[station].X) * tx + (nz - host[station].Z) * tz >= 0f ? 1f : -1f;
                float q = a[station] + sign * clear;
                if (q < 0f || q > total)
                {
                    bool end = (station == host.Count - 1 && sign > 0f) || (station == 0 && sign < 0f);
                    if (!end)
                    {
                        join.Problem = Translations.Mark("There is no room for a switch here.");
                        return join;
                    }

                    if (type.Suspended)
                    {
                        join.Problem = Translations.Mark("A suspended line turns its trains round a loop past its last station: start the new line on its beam instead.");
                        return join;
                    }

                    // Carries straight on past the host's end station, sharing its platforms.
                    MonorailSupport s = host[station];
                    join.Shared.Add(s);
                    join.DirX = tx * sign;
                    join.DirZ = tz * sign;
                    join.X = s.X + join.DirX * half;
                    join.Y = s.Y;
                    join.Z = s.Z + join.DirZ * half;
                    return join;
                }

                at = q;
                behind = station;
            }

            if (AtPlatform(at, station))
            {
                join.Problem = Translations.Mark("A switch cannot stand at a station's platform.");
                return join;
            }

            if (station < 0)
            {
                PointAt(host, a, at, out float qx, out float _, out float qz, out float tx, out float tz);
                sign = (nx - qx) * tx + (nz - qz) * tz >= 0f ? 1f : -1f;
                for (int i = 0; i < host.Count; i++)
                {
                    if (!host[i].Station) continue;
                    if (sign > 0f ? a[i] < at && (behind < 0 || a[i] > a[behind]) : a[i] > at && (behind < 0 || a[i] < a[behind])) behind = i;
                }
            }

            // Beside a branch's switch, heading the same way and leaving to the other side: the same switch, swinging three ways.
            int partner = -1;
            if (switches != null)
            {
                PointAt(host, a, at, out float sx, out float _, out float sz, out float shx, out float shz);
                float jx = shx * sign, jz = shz * sign;
                float right = (nx - sx) * jz - (nz - sz) * jx;
                for (int k = 0; k < switches.Count && partner < 0; k++)
                {
                    MonorailSwitchAt o = switches[k];
                    float dx = o.X - sx, dz = o.Z - sz;
                    if (dx * dx + dz * dz >= sw * sw) continue;
                    if (o.DirX * jx + o.DirZ * jz < 0.99f || right * (o.SideX * jz - o.SideZ * jx) >= 0f) continue;
                    if (o.ThreeWay)
                    {
                        // TRANSLATORS: refusal in the monorail tool, where a new line would start at a switch that already has a branch on each side.
                        join.Problem = Translations.Mark("This switch already has a branch to each side.");
                        return join;
                    }

                    if (Nearest(host, hostShared, o.X, o.Z, out float oa, out float _))
                    {
                        at = oa;
                        partner = k;
                    }
                }
            }

            if (behind < 0 || at - sw * 0.5f < 0f || at + sw * 0.5f > total)
            {
                join.Problem = Translations.Mark("There is no room for a switch here.");
                return join;
            }

            // A switch stands on straight beam: every span under it runs as the beam does at its middle.
            PointAt(host, a, at, out float x, out float y, out float z, out float hx, out float hz);
            for (int i = 1; i < host.Count; i++)
            {
                if (a[i] <= at - sw * 0.5f || a[i - 1] >= at + sw * 0.5f) continue;
                float dx = host[i].X - host[i - 1].X, dz = host[i].Z - host[i - 1].Z;
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len > 1e-3f && (dx * hx + dz * hz) / len < Math.Cos(MaxSwitchTurn))
                {
                    join.Problem = Translations.Mark("The beam curves too tightly here for a switch.");
                    return join;
                }
            }

            if (switches != null)
            {
                for (int k = 0; k < switches.Count; k++)
                {
                    if (k == partner) continue;
                    MonorailSwitchAt o = switches[k];
                    float dx = o.X - x, dz = o.Z - z;
                    if (dx * dx + dz * dz < sw * sw)
                    {
                        join.Problem = Translations.Mark("Another switch is too close.");
                        return join;
                    }
                }
            }

            for (int i = behind; i >= 0 && i < host.Count && (sign > 0f ? a[i] < at - 0.01f : a[i] > at + 0.01f); i += sign > 0f ? 1 : -1)
            {
                join.Shared.Add(host[i]);
            }

            join.X = x;
            join.Y = y;
            join.Z = z;
            join.DirX = hx * sign;
            join.DirZ = hz * sign;
            join.Flags = JoinSwitch;
            if (partner >= 0) join.Flags |= JoinThreeWay;
            bool hostEnd = behind == host.Count - 1 || (behind == 0 && hostShared == 0);
            if (hostEnd && !type.Suspended)
            {
                join.Flags |= SharesCrossover;
            }

            return join;
        }

        /// <summary>
        /// The bend a branch takes off the host's beam: from where it leaves
        /// (<paramref name="qx"/>, <paramref name="qz"/>, heading
        /// <paramref name="dx"/>, <paramref name="dz"/>) round the type's least
        /// radius until it heads straight for its next point. The point of the
        /// bend (where the two straight legs would meet) is
        /// (<paramref name="bx"/>, <paramref name="bz"/>) when
        /// <paramref name="bend"/>; none when the next point is straight ahead.
        /// Null, or why not.
        /// </summary>
        public static string Departure(MonorailType type, float qx, float qz, float dx, float dz, float nx, float nz, out bool bend, out float bx, out float bz)
        {
            bend = false;
            bx = qx;
            bz = qz;
            float ex = nx - qx, ez = nz - qz;
            float ahead = ex * dx + ez * dz;

            // How far across the heading, to either side: the bend is the same, mirrored.
            float b = Math.Abs(dx * ez - dz * ex);
            if (b < 0.05f && ahead > 0f)
            {
                return null;
            }

            double r = type.MinCurveRadiusM;
            double dist = Math.Sqrt(ahead * (double)ahead + (b - r) * (b - r));
            if (dist < r + 0.5)
            {
                return Translations.Mark("A bend is too tight for the monorail: move the points further apart.");
            }

            // The turn phi at which the straight from the arc's end runs through the point: ahead sin phi + (r - b) cos phi = r.
            double psi = Math.Atan2(r - b, ahead);
            double s = Math.Asin(r / dist);
            double best = double.MaxValue;
            foreach (double candidate in new[] { s - psi, Math.PI - s - psi })
            {
                double phi = candidate % (2 * Math.PI);
                if (phi < 0) phi += 2 * Math.PI;
                double cx = r * Math.Sin(phi), cz = r * (1 - Math.Cos(phi));
                double run = (ahead - cx) * Math.Cos(phi) + (b - cz) * Math.Sin(phi);
                if (run >= -1e-3 && phi < best) best = phi;
            }

            if (best > MonorailLayout.MaxBendTurn + 1e-4)
            {
                return Translations.Mark("The line turns back on itself.");
            }

            float t = (float)(r * Math.Tan(best * 0.5));
            bend = true;
            bx = qx + dx * t;
            bz = qz + dz * t;
            return null;
        }

        /// <summary>
        /// A line's crossovers, loops and switches, where they are drawn:
        /// beside each terminus a crossover past the platforms toward the
        /// line (a loop beyond the station on a suspended line), save at a
        /// station shared with another line, where the crossover stands on
        /// the side the line leaves (none when it is the other line's
        /// terminus, whose crossover it uses); and the branch's switches
        /// where it leaves the other line.
        /// </summary>
        public static List<MonorailSwitch> Switches(MonorailType type, IReadOnlyList<MonorailSupport> s, int shared, byte flags) =>
            Switches(type, s, shared, flags, 0, 0);

        /// <summary>
        /// As <see cref="Switches(MonorailType, IReadOnlyList{MonorailSupport}, int, byte)"/>,
        /// for a line that may also end on another (its last <paramref name="endShared"/>
        /// supports that line's, joined as <paramref name="endFlags"/> says):
        /// its end is then as a start on another line is, seen from the other end.
        /// </summary>
        public static List<MonorailSwitch> Switches(MonorailType type, IReadOnlyList<MonorailSupport> s, int shared, byte flags, int endShared, byte endFlags)
        {
            var list = new List<MonorailSwitch>();
            if (type == null || s == null || s.Count < 2)
            {
                return list;
            }

            int n = s.Count;
            if (shared == 0)
            {
                list.Add(Terminus(type, s[0], s[1]));
            }
            else if ((flags & SharesCrossover) == 0)
            {
                list.Add(Crossover(type, s[0], s[1]));
            }

            if (shared > 0 && shared < n && (flags & JoinSwitch) != 0)
            {
                list.Add(BranchAt(s, shared, 1, flags, atEnd: false));
            }

            int last = n - 1 - endShared;
            if (endShared > 0 && last > 0 && (endFlags & JoinSwitch) != 0)
            {
                list.Add(BranchAt(s, last, -1, endFlags, atEnd: true));
            }

            if (endShared == 0)
            {
                list.Add(Terminus(type, s[n - 1], s[n - 2]));
            }
            else if ((endFlags & SharesCrossover) == 0)
            {
                list.Add(Crossover(type, s[n - 1], s[n - 2]));
            }

            return list;
        }

        // The branch's switch at support q of the line, its own beam going on the way step says (+1: up the supports, -1: down).
        static MonorailSwitch BranchAt(IReadOnlyList<MonorailSupport> s, int at, int step, byte flags, bool atEnd)
        {
            MonorailSupport q = s[at], before = s[at - step];
            float dx = q.X - before.X, dz = q.Z - before.Z;
            float side = 1f;
            for (int i = at + step; i >= 0 && i < s.Count; i += step)
            {
                float ex = s[i].X - q.X, ez = s[i].Z - q.Z;
                float across = dx * ez - dz * ex;
                if (Math.Abs(across) > 1e-3f)
                {
                    side = across > 0f ? -1f : 1f;
                    break;
                }
            }

            MonorailSwitchKind kind = (flags & JoinThreeWay) != 0 ? MonorailSwitchKind.ThreeWay : MonorailSwitchKind.Branch;
            return new MonorailSwitch { Kind = kind, X = q.X, Y = q.Y, Z = q.Z, Yaw = (float)Math.Atan2(dx, dz), Side = side, AtEnd = atEnd };
        }

        // The crossover past a terminus's platforms toward the line, or the loop beyond it.
        static MonorailSwitch Terminus(MonorailType type, MonorailSupport station, MonorailSupport toward) =>
            type.Suspended ? Loop(type, station, toward) : Crossover(type, station, toward);

        static MonorailSwitch Crossover(MonorailType type, MonorailSupport station, MonorailSupport toward)
        {
            Unit(station, toward, out float ux, out float uz);
            float d = type.StationLength * 0.5f + type.SwitchLengthM * 0.5f;
            return new MonorailSwitch
            {
                Kind = MonorailSwitchKind.Crossover, X = station.X + ux * d, Y = station.Y, Z = station.Z + uz * d, Yaw = (float)Math.Atan2(ux, uz),
            };
        }

        static MonorailSwitch Loop(MonorailType type, MonorailSupport station, MonorailSupport toward)
        {
            Unit(station, toward, out float ux, out float uz);
            float d = type.StationLength * 0.5f + type.LoopRadiusM;
            return new MonorailSwitch
            {
                Kind = MonorailSwitchKind.Loop, X = station.X - ux * d, Y = station.Y, Z = station.Z - uz * d, Yaw = (float)Math.Atan2(-ux, -uz),
            };
        }

        static void Unit(MonorailSupport from, MonorailSupport to, out float ux, out float uz)
        {
            float dx = to.X - from.X, dz = to.Z - from.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            ux = len > 0f ? dx / len : 0f;
            uz = len > 0f ? dz / len : 1f;
        }

        /// <summary>
        /// The most trains a line may run when the lines it shares beams with
        /// already put <paramref name="otherTrainsPerHour"/> through the
        /// junctions: what is left of <see cref="JunctionTrainsPerHour"/>
        /// round its cycle, at least one.
        /// </summary>
        public static int MaxTrains(MonorailType type, double cycleSeconds, double otherTrainsPerHour)
        {
            int alone = Monorails.MaxTrains(type, cycleSeconds);
            if (otherTrainsPerHour <= 0 || cycleSeconds <= 0)
            {
                return alone;
            }

            double room = JunctionTrainsPerHour(type) - otherTrainsPerHour;
            int shared = (int)Math.Floor(room * cycleSeconds / 3600.0 + 1e-9);
            return Math.Max(1, Math.Min(alone, shared));
        }

        /// <summary>Trains an hour a line puts through each point of it.</summary>
        public static double TrainsPerHour(double cycleSeconds, int trains) => cycleSeconds > 0 && trains > 0 ? trains * 3600.0 / cycleSeconds : 0;
    }
}
