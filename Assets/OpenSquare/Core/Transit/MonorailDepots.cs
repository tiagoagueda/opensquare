using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>How a monorail depot's trains get from the access beam to their stabling beams (issue #1145).</summary>
    public enum MonorailDepotForm : byte
    {
        /// <summary>A transfer table carrying a train-long section of beam sideways to each stabling beam (straddle lines).</summary>
        Traverser,

        /// <summary>A fan of switches in the hanging rail, one stabling rail after another (suspended lines, as Wuppertal's Vohwinkel depot).</summary>
        Fan,
    }

    /// <summary>
    /// Where a monorail depot goes (issue #1145, <see cref="MonorailDepots.Plan"/>): the switch on the
    /// host line's beam, the access beam that leaves it and ramps down to the ground, and the yard with
    /// its stabling beams under a shed. Heights are the running surface's.
    /// </summary>
    public sealed class MonorailDepotLayout
    {
        /// <summary>Why it may not be built there (English, marked for translation), or null.</summary>
        public string Problem;

        public bool Ok => Problem == null;

        /// <summary>Whether it leaves at a switch on the beam; false where its beam carries straight on past the host's end station.</summary>
        public bool Switch;

        /// <summary>The switch's middle on the host's centre line (or the end of its platforms), and the way the access leaves along the host.</summary>
        public float SwitchX, SwitchY, SwitchZ, SwitchDirX, SwitchDirZ;

        /// <summary>+1 where the depot lies to the right of the switch's way, -1 to the left: the beam on that side takes the switch.</summary>
        public float Side;

        /// <summary>The access beam from the switch to the yard, in order (piers marked); running surface heights.</summary>
        public readonly List<MonorailSupport> Access = new List<MonorailSupport>();

        /// <summary>The yard's middle on the ground, the stabling beams' running surface, and the way along them (away from the access).</summary>
        public float YardX, YardZ, YardGround, YardY, YardDirX, YardDirZ;

        /// <summary>The yard's length (along the stabling beams) and width, metres.</summary>
        public float YardLength, YardWidth;

        /// <summary>The trains it holds.</summary>
        public int Bays;

        /// <summary>How long the ramp down from the beam is, metres (the drop over the type's steepest grade).</summary>
        public float RampMetres;

        /// <summary>Metres of access beam, its piers and their height together.</summary>
        public float AccessMetres, PierMetres;

        public int Piers;

        /// <summary>What it costs to build, cents: the switch, the access beam and its piers, and the depot itself.</summary>
        public long BuildCents(MonorailType type) => type == null ? 0 :
            (Switch ? type.SwitchCents : 0) + (long)Math.Round(AccessMetres) * type.BeamCentsPerMetre + Piers * type.PierCents
            + (long)Math.Round(PierMetres) * type.PierCentsPerMetre + type.DepotCents;

        /// <summary>What it costs to keep a year, cents.</summary>
        public long UpkeepYearCents(MonorailType type) => type == null ? 0 :
            (Switch ? type.SwitchUpkeepYearCents : 0) + (long)Math.Round(AccessMetres) * type.UpkeepPerMetreYearCents + type.DepotUpkeepYearCents;
    }

    /// <summary>
    /// Monorail depots (issue #1145), where a line's trains are kept and serviced. Real ones are
    /// reached through a switch on the line's beam, an access beam ramping down to a yard on the
    /// ground: Tokyo Monorail's at Shōwajima, Chongqing's, Las Vegas's maintenance facility,
    /// Wuppertal's at Vohwinkel. On a straddle line a traverser (a transfer table carrying a
    /// train-long section of beam sideways) feeds the stabling beams; on a suspended line a fan of
    /// switches in the hanging rail does. A line runs only the trains a depot on its beams, or on a
    /// line it shares beams with, has room for (<see cref="InService"/>); lines built before depots
    /// keep running as they did. Pure: the editor gives the ground and checks buildings and roads.
    /// </summary>
    public static class MonorailDepots
    {
        /// <summary>Room on each side of the yard's outer stabling beams, metres.</summary>
        public const float YardMargin = 4f;

        /// <summary>The shed's workshop beyond the stabling beams, metres.</summary>
        public const float ShedRoom = 8f;

        /// <summary>The most the ground may rise and fall over the yard, metres (it is levelled within that).</summary>
        public const float MaxYardRise = 2.5f;

        /// <summary>Metres between the access beam's points as laid out.</summary>
        public const float Step = 5f;

        /// <summary>Below this much room under the access beam it rests on a plinth instead of a pier, metres.</summary>
        public const float MinPierHeight = 2f;

        /// <summary>Metres between the middles of two stabling beams.</summary>
        public static float BayPitch(MonorailType type) => type == null ? 5f : Math.Max(4f, type.BeamGaugeM);

        /// <summary>
        /// How long the yard's approach is, before the stabling beams, metres: the traverser's pit, a train
        /// long and a little more, or the fan's switches, one after another across the stabling rails.
        /// </summary>
        public static float ApproachLength(MonorailType type) => type == null ? 0f :
            type.DepotFormOf == MonorailDepotForm.Fan ? type.SwitchLengthM + Math.Max(1, type.DepotBays) * 3f : type.TrainLengthM + 6f;

        /// <summary>How long a stabling beam is, metres: a train and room at its ends.</summary>
        public static float BayLength(MonorailType type) => type == null ? 0f : type.TrainLengthM + 6f;

        /// <summary>The yard's length along its stabling beams, metres.</summary>
        public static float YardLength(MonorailType type) => ApproachLength(type) + BayLength(type) + ShedRoom;

        /// <summary>The yard's width, metres.</summary>
        public static float YardWidth(MonorailType type) => type == null ? 0f : Math.Max(1, type.DepotBays) * BayPitch(type) + 2f * YardMargin;

        /// <summary>How long a ramp dropping <paramref name="drop"/> metres is at the type's steepest grade.</summary>
        public static float RampMetres(MonorailType type, float drop) => type == null || drop <= 0f || type.MaxGradient <= 0f ? 0f : drop / type.MaxGradient;

        /// <summary>
        /// A depot reached from <paramref name="host"/>'s beam: its switch where the player clicked
        /// (<paramref name="px"/>, <paramref name="pz"/>), checked as a branch's is (straight beam, clear of
        /// platforms and of the other <paramref name="switches"/>), or carrying straight on past an end
        /// station; the access beam bending off on the type's least radius toward (<paramref name="qx"/>,
        /// <paramref name="qz"/>), level round the bend, then ramping down at the type's steepest grade to a
        /// yard on the ground beyond, which must be within <see cref="MaxYardRise"/> of level. The point
        /// clicked for the yard must lie past the ramp's foot. <paramref name="ground"/> gives the ground
        /// (or water) height on the map.
        /// </summary>
        public static MonorailDepotLayout Plan(MonorailType type, IReadOnlyList<MonorailSupport> host, int hostShared, float px, float pz, float qx, float qz,
            IReadOnlyList<MonorailSwitchAt> switches, Func<float, float, float> ground)
        {
            var layout = new MonorailDepotLayout();
            if (type == null || host == null || host.Count < 2 || ground == null)
            {
                layout.Problem = Translations.Mark("Click on a monorail's beam to place the depot's switch.");
                return layout;
            }

            MonorailJoin join = MonorailJunctions.JoinAt(type, host, hostShared, px, pz, qx, qz, switches);
            if (!join.Ok)
            {
                layout.Problem = join.Problem;
                return layout;
            }

            if ((join.Flags & MonorailJunctions.JoinThreeWay) != 0)
            {
                layout.Problem = Translations.Mark("Another switch is too close.");
                return layout;
            }

            float dx = join.DirX, dz = join.DirZ;
            float rx = dz, rz = -dx;   // the right of (dx, dz)
            layout.Switch = join.Switch;
            layout.SwitchX = join.X;
            layout.SwitchY = join.Y;
            layout.SwitchZ = join.Z;
            layout.SwitchDirX = dx;
            layout.SwitchDirZ = dz;
            layout.Side = (qx - join.X) * rx + (qz - join.Z) * rz >= 0f ? 1f : -1f;
            layout.Bays = Math.Max(1, type.DepotBays);

            // The access beam begins at the switch's far end, on the beam of the depot's side.
            float half = type.BeamGaugeM * 0.5f;
            float run = join.Switch ? type.SwitchLengthM * 0.5f : 0f;
            float ax = join.X + dx * run + rx * layout.Side * half, az = join.Z + dz * run + rz * layout.Side * half;
            string why = MonorailJunctions.Departure(type, ax, az, dx, dz, qx, qz, out bool bend, out float bx, out float bz);
            if (why != null)
            {
                layout.Problem = why;
                return layout;
            }

            // The bend, level at the beam's height: from A to P1 straight, round to P2, then straight on toward the yard.
            var path = new List<(float X, float Z)> { (ax, az) };
            float ux = dx, uz = dz, p2x = ax, p2z = az;
            if (bend)
            {
                float ex = qx - bx, ez = qz - bz;
                float el = (float)Math.Sqrt(ex * ex + ez * ez);
                ux = ex / el;
                uz = ez / el;
                double phi = Math.Acos(Math.Max(-1.0, Math.Min(1.0, dx * ux + dz * uz)));
                float r = type.MinCurveRadiusM, t = (float)(r * Math.Tan(phi * 0.5));
                float p1x = bx - dx * t, p1z = bz - dz * t;
                p2x = bx + ux * t;
                p2z = bz + uz * t;
                float s = ux * rx + uz * rz >= 0f ? 1f : -1f;
                float nx = rx * s, nz = rz * s;
                float cx = p1x + nx * r, cz = p1z + nz * r;
                if ((p1x - ax) * dx + (p1z - az) * dz > 0.5f) path.Add((p1x, p1z));
                int steps = Math.Max(2, (int)Math.Ceiling(phi / (Math.PI / 36.0)));
                for (int k = 1; k <= steps; k++)
                {
                    double a = phi * k / steps;
                    path.Add(((float)(cx + r * (-nx * Math.Cos(a) + dx * Math.Sin(a))), (float)(cz + r * (-nz * Math.Cos(a) + dz * Math.Sin(a)))));
                }
            }

            // The ramp down, and the yard beyond its foot: the yard's level and the ramp's length depend on each other, so settle them in turn.
            float length = YardLength(type), width = YardWidth(type);
            float top = join.Y, ramp = 0f, yardGround = 0f, spread = 0f;
            for (int pass = 0; pass < 4; pass++)
            {
                float ex = p2x + ux * ramp, ez = p2z + uz * ramp;
                YardGround(ex, ez, ux, uz, length, width, ground, out yardGround, out spread);
                float drop = top - (yardGround + type.DepotRunningHeightM);
                if (drop <= 0f)
                {
                    layout.Problem = Translations.Mark("The ground is too high there: the depot's yard would stand above the beam.");
                    return layout;
                }

                ramp = RampMetres(type, drop);
            }

            if ((qx - p2x) * ux + (qz - p2z) * uz < ramp)
            {
                layout.Problem = Translations.Mark("The yard is too close to the switch: the ramp down from the beam needs more room.");
                return layout;
            }

            if (spread > MaxYardRise)
            {
                layout.Problem = Translations.Mark("The ground is too uneven for the depot's yard.");
                return layout;
            }

            float yardY = yardGround + type.DepotRunningHeightM;
            int bendEnd = path.Count - 1;
            int straight = Math.Max(1, (int)Math.Ceiling(ramp / Step));
            for (int k = 1; k <= straight; k++)
            {
                float d = ramp * k / straight;
                path.Add((p2x + ux * d, p2z + uz * d));
            }

            // Heights along it: level round the bend, then down the ramp; piers no further apart than a span, where there is room under the beam.
            float level = 0f;
            for (int i = 1; i <= bendEnd; i++)
            {
                float sx = path[i].X - path[i - 1].X, sz = path[i].Z - path[i - 1].Z;
                level += (float)Math.Sqrt(sx * sx + sz * sz);
            }

            float along = 0f, sincePier = 0f;
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0)
                {
                    float sx = path[i].X - path[i - 1].X, sz = path[i].Z - path[i - 1].Z;
                    float seg = (float)Math.Sqrt(sx * sx + sz * sz);
                    along += seg;
                    sincePier += seg;
                }

                float y = along <= level || ramp <= 0f ? top : top - (top - yardY) * Math.Min(1f, (along - level) / ramp);
                float g = ground(path[i].X, path[i].Z);
                float room = y - g;
                if (room < type.DepotRunningHeightM - 0.75f)
                {
                    layout.Problem = Translations.Mark("The ground rises in the way of the ramp down to the depot.");
                    return layout;
                }

                if (room > type.MaxPierHeightM)
                {
                    layout.Problem = Translations.Mark("A pier of the depot's ramp would be too tall.");
                    return layout;
                }

                bool pier = i > 0 && room >= MinPierHeight && (sincePier + Step > type.MaxSpanM || i == path.Count - 1);
                if (pier)
                {
                    sincePier = 0f;
                    layout.Piers++;
                    layout.PierMetres += room;
                }

                layout.Access.Add(new MonorailSupport(path[i].X, y, path[i].Z, false, pier));
            }

            layout.AccessMetres = along;
            layout.RampMetres = ramp;
            float footX = path[path.Count - 1].X, footZ = path[path.Count - 1].Z;
            layout.YardDirX = ux;
            layout.YardDirZ = uz;
            layout.YardX = footX + ux * length * 0.5f;
            layout.YardZ = footZ + uz * length * 0.5f;
            layout.YardGround = yardGround;
            layout.YardY = yardY;
            layout.YardLength = length;
            layout.YardWidth = width;
            return layout;
        }

        /// <summary>The ground over a yard whose access end's middle is at (<paramref name="ex"/>, <paramref name="ez"/>): its mean, and how far it rises and falls.</summary>
        static void YardGround(float ex, float ez, float ux, float uz, float length, float width, Func<float, float, float> ground, out float mean, out float spread)
        {
            float rx = uz, rz = -ux, lo = float.MaxValue, hi = float.MinValue, sum = 0f;
            int n = 0;
            for (int i = 0; i <= 2; i++)
            {
                for (int j = -1; j <= 1; j++)
                {
                    float x = ex + ux * length * (i * 0.5f) + rx * width * 0.5f * j, z = ez + uz * length * (i * 0.5f) + rz * width * 0.5f * j;
                    float g = ground(x, z);
                    lo = Math.Min(lo, g);
                    hi = Math.Max(hi, g);
                    sum += g;
                    n++;
                }
            }

            mean = sum / n;
            spread = hi - lo;
        }

        /// <summary>The yard's four corners on the map, (x, z) in order round it.</summary>
        public static (float X, float Z)[] YardCorners(MonorailDepotLayout d)
        {
            float rx = d.YardDirZ, rz = -d.YardDirX, hl = d.YardLength * 0.5f, hw = d.YardWidth * 0.5f;
            return new[]
            {
                (d.YardX - d.YardDirX * hl - rx * hw, d.YardZ - d.YardDirZ * hl - rz * hw),
                (d.YardX + d.YardDirX * hl - rx * hw, d.YardZ + d.YardDirZ * hl - rz * hw),
                (d.YardX + d.YardDirX * hl + rx * hw, d.YardZ + d.YardDirZ * hl + rz * hw),
                (d.YardX - d.YardDirX * hl + rx * hw, d.YardZ - d.YardDirZ * hl + rz * hw),
            };
        }

        /// <summary>
        /// Stabling beam <paramref name="bay"/>'s ends on the map (its middle line, from the approach to the shed),
        /// for a yard of <paramref name="bays"/> laid out as the type's are.
        /// </summary>
        public static void BayLine(MonorailType type, float yardX, float yardZ, float dirX, float dirZ, float length, int bays, int bay,
            out float x0, out float z0, out float x1, out float z1)
        {
            float rx = dirZ, rz = -dirX;
            float across = (bay - (bays - 1) * 0.5f) * BayPitch(type);
            float start = -length * 0.5f + ApproachLength(type), end = start + BayLength(type);
            x0 = yardX + dirX * start + rx * across;
            z0 = yardZ + dirZ * start + rz * across;
            x1 = yardX + dirX * end + rx * across;
            z1 = yardZ + dirZ * end + rz * across;
        }

        /// <summary>
        /// The trains each line of a family of lines sharing beams runs (issue #1145), in the order given
        /// (by line number): a line built before depots runs all its trains
        /// (<paramref name="keptAnywhere"/>); the others share the family's depots' <paramref name="bays"/>,
        /// first come first served, and run only the trains there is room for.
        /// </summary>
        public static int[] InService(IReadOnlyList<int> trains, IReadOnlyList<bool> keptAnywhere, int bays)
        {
            int n = trains == null ? 0 : trains.Count;
            var result = new int[n];
            int left = Math.Max(0, bays);
            for (int i = 0; i < n; i++)
            {
                int t = Math.Max(0, trains[i]);
                if (keptAnywhere != null && i < keptAnywhere.Count && keptAnywhere[i])
                {
                    result[i] = t;
                    continue;
                }

                result[i] = Math.Min(t, left);
                left -= result[i];
            }

            return result;
        }
    }
}
