using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>What a tunnel is widened for (#1679). Part of the save format: append only.</summary>
    public enum TunnelHallKind : byte
    {
        /// <summary>Platforms beside the road: buses and trams stop in their own lane.</summary>
        StopLanes,

        /// <summary>Platforms behind a bay each way: buses stand clear of the traffic.</summary>
        StopBays,

        /// <summary>Narrow platforms where a burning train stops and its people leave for the other bore or the service bore. Nobody uses them otherwise.</summary>
        Rescue,
    }

    /// <summary>The shape of a widened stretch of tunnel: all that has to be kept to draw it and to find it again. Metres.</summary>
    public struct TunnelHallShape
    {
        public TunnelHallKind Kind;

        /// <summary>A box dug from the surface; else a cavern in rock.</summary>
        public bool Box;

        public float Length;

        /// <summary>Half the width of the road or tracks, footways and all, and half the outside width of one bore.</summary>
        public float WayHalf, BoreHalf;

        /// <summary>Between the middles of twin bores; 0 for one bore.</summary>
        public float Spacing;

        /// <summary>The outside of the tunnel as it was: its lowest and highest point over the running surface.</summary>
        public float Bottom, Top;

        /// <summary>Where platforms stand: to the left and right of the way.</summary>
        public bool PlatformLeft, PlatformRight;
    }

    /// <summary>One cavern or box of a <see cref="TunnelHallShape"/>, metres to the right of the way (left negative), wall to wall inside.</summary>
    public readonly struct TunnelHallPart
    {
        public readonly float Left, Right;

        /// <summary>Platforms along its walls: how wide, 0 for none.</summary>
        public readonly float PlatformLeft, PlatformRight;

        public TunnelHallPart(float left, float right, float platformLeft, float platformRight)
        {
            Left = left;
            Right = right;
            PlatformLeft = platformLeft;
            PlatformRight = platformRight;
        }

        public float Width => Right - Left;
        public float Middle => (Left + Right) * 0.5f;
    }

    /// <summary>A widened stretch, planned: whether it can be dug here, and what it takes.</summary>
    public struct TunnelHallPlan
    {
        public TunnelHallShape Shape;

        /// <summary>Why it cannot be dug here, in English, marked for translation; null when it can.</summary>
        public string Problem;

        public DigClass Ground;

        /// <summary>Least ground over its roof, and its floor at its deepest, metres.</summary>
        public float Cover, Deepest;

        /// <summary>Digging, lining and platforms; then what wears out: lights, fans, lifts, doors. Cents.</summary>
        public long BuildCents, EquipmentCents;

        public int Days;
        public float LoadKw;
        public long UpkeepPerYearCents;

        public readonly long TotalCents => BuildCents + EquipmentCents;
    }

    /// <summary>
    /// Stretches of a finished tunnel widened for platforms (#1679): bus stations and tram stops on a road below ground, as in
    /// Seattle's bus tunnel (1990) or Boston's Silver Line, and rescue platforms in very long railway tunnels. In rock
    /// a cavern, in soil a box dug from the surface. Free of Unity, the same on every machine.
    /// </summary>
    public static class TunnelHalls
    {
        /// <summary>A stop's platform and a bay before it, metres across. Estimates: a street's lay-by is as wide.</summary>
        public const float PlatformWidth = 3.5f, BayWidth = 3.25f;

        /// <summary>A stop's platform over the road, metres: the kerb of a low-floor bus.</summary>
        public const float PlatformHeight = 0.2f;

        /// <summary>A rescue platform across, and over the rails; half the room a train takes. Metres, estimates.</summary>
        public const float RescueWidth = 2f, RescueHeight = 0.55f, TrainHalf = 1.8f;

        /// <summary>Metres of platform one bus or tram takes, with room to pull out, and the platforms' least and greatest length. Estimates.</summary>
        public const float BerthLength = 20f, LeastLength = 20f, MostLength = 100f;

        /// <summary>People in wheelchairs board on a slope of no more than 1 in 20: the usual limit for a level way without handrails.</summary>
        public const float MostSlope = 0.05f;

        /// <summary>The way may bend no further than this from a straight line along the platforms, metres (estimate).</summary>
        public const float MostBend = 0.5f;

        /// <summary>Stairs and lifts go down this far at most, metres: the deepest metro station, Arsenalna in Kyiv, lies 105 m down.</summary>
        public const float MostDepth = 105f;

        /// <summary>Metres between the ways out of a rescue platform: six on the Gotthard base tunnel's 450 m (AlpTransit).</summary>
        public const float RescueExitSpacing = 90f;

        /// <summary>Price of a metre of platform with its finishes, lights and signs, cents (estimate).</summary>
        public const long PlatformPerMetreCents = 1_500_000, RescuePlatformPerMetreCents = 300_000;

        /// <summary>The part of a stair head's price that is lifts, escalators and gates, which wear out, as a share (estimate).</summary>
        public const double MovingShare = 0.4;

        /// <summary><see cref="UndergroundOwner.Detail"/> of its volumes and of its ways out (kind <see cref="UndergroundKind.Station"/>).</summary>
        public const int Detail = 6, WayOutDetail = 7;

        public static bool IsStop(TunnelHallKind kind) => kind != TunnelHallKind.Rescue;

        /// <summary>Buses or trams that can stand at one of its platforms.</summary>
        public static int Berths(float length) => Math.Max(1, (int)Math.Floor(length / BerthLength + 1e-3f));

        public static float ClampLength(TunnelHallKind kind, float wanted, TunnelRules rules) =>
            kind == TunnelHallKind.Rescue ? rules.Running.RescuePlatformLength
            : !(wanted > 0f) ? 2f * BerthLength : Math.Min(MostLength, Math.Max(LeastLength, (float)Math.Round(wanted / BerthLength) * BerthLength));

        /// <summary>Its caverns or boxes: one round the whole way, or one round each of twin bores.</summary>
        public static List<TunnelHallPart> Parts(in TunnelHallShape s)
        {
            var parts = new List<TunnelHallPart>(2);
            bool twin = s.Spacing > 0.1f, rescue = s.Kind == TunnelHallKind.Rescue;
            float platform = rescue ? RescueWidth : PlatformWidth;
            if (rescue && twin)
            {
                // Between the bores, where the ways across are.
                float half = s.Spacing * 0.5f, inner = Math.Max(s.BoreHalf, TrainHalf + RescueWidth);
                parts.Add(new TunnelHallPart(-half - s.BoreHalf, -half + inner, 0f, platform));
                parts.Add(new TunnelHallPart(half - inner, half + s.BoreHalf, platform, 0f));
                return parts;
            }

            float edge = s.WayHalf + (s.Kind == TunnelHallKind.StopBays ? BayWidth : 0f) + platform, face = s.Spacing * 0.5f + s.BoreHalf;
            float left = s.PlatformLeft ? Math.Max(edge, face) : face, right = s.PlatformRight ? Math.Max(edge, face) : face;
            float onLeft = s.PlatformLeft ? platform : 0f, onRight = s.PlatformRight ? platform : 0f;
            // Twin bores keep the ground between them where there is some.
            float ground = s.Spacing - 2f * s.BoreHalf;
            if (twin && !s.Box && ground > 1f)
            {
                parts.Add(new TunnelHallPart(-left, -ground * 0.5f, onLeft, 0f));
                parts.Add(new TunnelHallPart(ground * 0.5f, right, 0f, onRight));
            }
            else
            {
                parts.Add(new TunnelHallPart(-left, right, onLeft, onRight));
            }

            return parts;
        }

        /// <summary>How far to the side of the way's middle a stop stands: at the front of its platform, <paramref name="setback"/> behind the kerb.</summary>
        public static float StopAcross(in TunnelHallShape s, float setback) => s.WayHalf + (s.Kind == TunnelHallKind.StopBays ? BayWidth : 0f) + setback;

        static float Wall(bool box) => box ? TunnelProfiles.BoxWall : RoundaboutCaverns.RockWall;

        /// <summary>A part's crown over the tunnel's own top: a cavern's arch.</summary>
        public static float Rise(in TunnelHallShape s, in TunnelHallPart p) => s.Box ? 0f : TunnelJunctions.CrownRise(p.Width + 2f * Wall(false));

        /// <summary>
        /// The structure of each part round the way <paramref name="path"/> (the running surface from end to end, world
        /// metres): a straight piece for each of the path's, part after part.
        /// </summary>
        public static List<JunctionChamber> Chambers(in TunnelHallShape s, IReadOnlyList<Vector3> path)
        {
            var chambers = new List<JunctionChamber>();
            float wall = Wall(s.Box);
            foreach (TunnelHallPart p in Parts(s))
            {
                for (int i = 1; i < path.Count; i++)
                {
                    Vector3 a = path[i - 1], b = path[i];
                    var along = new Vector2(b.X - a.X, b.Z - a.Z);
                    float length = along.Length();
                    if (length < 0.01f) continue;
                    along /= length;
                    Vector2 at = new Vector2(a.X + b.X, a.Z + b.Z) * 0.5f + new Vector2(along.Y, -along.X) * p.Middle;
                    chambers.Add(new JunctionChamber
                    {
                        Kind = s.Box ? ChamberKind.Box : ChamberKind.Cavern, Node = at, Centre = at, Forward = along, Length = length + 2f * wall, Width = p.Width + 2f * wall,
                        Floor = Math.Min(a.Y, b.Y) + s.Bottom, Roof = Math.Max(a.Y, b.Y) + s.Top + Rise(s, p), Reach = Array.Empty<float>(),
                    });
                }
            }

            return chambers;
        }

        /// <summary>Whether people can wait along the way <paramref name="path"/>: why not, in English, marked for translation, or null.</summary>
        public static string WayProblem(TunnelHallKind kind, IReadOnlyList<Vector3> path)
        {
            if (!IsStop(kind)) return null;
            Vector3 a = path[0], b = path[path.Count - 1];
            Vector2 chord = new Vector2(b.X - a.X, b.Z - a.Z), along = chord.LengthSquared() > 1e-6f ? Vector2.Normalize(chord) : Vector2.UnitY;
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 p = path[i], before = path[i - 1];
                float run = new Vector2(p.X - before.X, p.Z - before.Z).Length();
                if (run > 0.1f && Math.Abs(p.Y - before.Y) > run * MostSlope)
                {
                    // TRANSLATORS: why a bus or tram stop in a tunnel cannot be built here
                    return Translations.Mark("The tunnel is too steep here for a stop.");
                }

                if (Math.Abs(along.X * (p.Z - a.Z) - along.Y * (p.X - a.X)) > MostBend)
                {
                    // TRANSLATORS: why a bus or tram stop in a tunnel cannot be built here
                    return Translations.Mark("The tunnel bends too much here for a stop.");
                }
            }

            return null;
        }

        /// <summary>
        /// Plans it in the ground there. <paramref name="shape"/> says everything but whether it is a box: that follows
        /// from the ground, and from <paramref name="fromSurface"/>, whether the tunnel itself was dug from the surface.
        /// The stairs of a stop are priced by <see cref="AddWaysOut"/> once their places are known.
        /// </summary>
        public static TunnelHallPlan Plan(TunnelHallShape shape, IReadOnlyList<Vector3> path, bool fromSurface, float minCover,
            IGroundModel ground, Func<float, float, float> surface, Func<float, float, float> water, DigRates rates = null, TunnelRules rules = null)
        {
            rates ??= DigRates.Current;
            rules ??= TunnelRules.Current;
            ground ??= GroundModel.Current;
            TunnelHallShape asCavern = shape, asBox = shape;
            asCavern.Box = false;
            asBox.Box = true;
            List<JunctionChamber> caverns = Chambers(asCavern, path), boxes = Chambers(asBox, path);
            RoundaboutCaverns.CavernGround box = Look(boxes, boxes, ground, surface, water, rates, rules), rock = Look(caverns, caverns, ground, surface, water, rates, rules);
            bool digs = box.Opens && box.BoxCover >= minCover, inBox = digs && (fromSurface || !rock.Rock);
            RoundaboutCaverns.CavernGround g = inBox ? box : rock;
            var plan = new TunnelHallPlan
            {
                Shape = inBox ? asBox : asCavern, Ground = g.Weakest, Cover = inBox ? box.BoxCover : rock.Cover, Deepest = g.Deepest,
            };
            plan.Problem = WayProblem(shape.Kind, path) ??
                (!inBox && !rock.Rock ? Why(IsStop(shape.Kind), rock.Wet, rock.Solid, box.BoxCover, minCover) : IsStop(shape.Kind) && rock.Wet ? UnderWater() : null);
            Price(ref plan, rock.Wet, rates, rules);
            return plan;
        }

        static RoundaboutCaverns.CavernGround Look(List<JunctionChamber> caverns, List<JunctionChamber> boxes, IGroundModel ground,
            Func<float, float, float> surface, Func<float, float, float> water, DigRates rates, TunnelRules rules)
        {
            RoundaboutCaverns.CavernGround all = default;
            for (int i = 0; i < caverns.Count; i++)
            {
                RoundaboutCaverns.CavernGround g = RoundaboutCaverns.Look(Samples(caverns[i]), caverns[i], boxes[i], caverns[i].Width, ground, surface, water, rates, rules);
                if (i == 0)
                {
                    all = g;
                    continue;
                }

                all.Wet |= g.Wet;
                all.Solid &= g.Solid;
                all.Rock &= g.Rock;
                all.Opens &= g.Opens;
                all.Weakest = g.Weakest < all.Weakest ? g.Weakest : all.Weakest;
                all.Cover = Math.Min(all.Cover, g.Cover);
                all.BoxCover = Math.Min(all.BoxCover, g.BoxCover);
                all.RockCover = Math.Min(all.RockCover, g.RockCover);
                all.Deepest = Math.Max(all.Deepest, g.Deepest);
            }

            return all;
        }

        /// <summary>Along its middle and both walls, every ten metres or so.</summary>
        static IEnumerable<Vector2> Samples(JunctionChamber c)
        {
            var across = new Vector2(c.Forward.Y, -c.Forward.X);
            int steps = Math.Max(2, (int)Math.Ceiling(c.Length / 10f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 on = c.Centre + c.Forward * (c.Length * (i / (float)steps - 0.5f));
                for (int side = -1; side <= 1; side++) yield return on + across * (c.Width * 0.5f * side);
            }
        }

        static string UnderWater() =>
            // TRANSLATORS: why a bus or tram stop in a tunnel cannot be built here
            Translations.Mark("Under water a stop has no way up to a street. Build it under land.");

        static string Why(bool stop, bool wet, bool solid, float cover, float least)
        {
            if (wet && stop) return UnderWater();
            if (wet)
            {
                // TRANSLATORS: why platforms in a tunnel cannot be built here
                return Translations.Mark("Under water platforms need thick rock over them.");
            }

            if (cover < least)
            {
                // TRANSLATORS: why platforms in a tunnel cannot be built here
                return Translations.Mark("There is too little ground over the tunnel here for platforms.");
            }

            return solid
                // TRANSLATORS: why platforms in a tunnel cannot be built here
                ? Translations.Mark("There is too little rock over the tunnel here for platforms.")
                // TRANSLATORS: why platforms in a tunnel cannot be built here
                : Translations.Mark("The ground is too soft here for platforms this deep.");
        }

        static void Price(ref TunnelHallPlan plan, bool wet, DigRates rates, TunnelRules rules)
        {
            // Straightened out: a bend costs no more than its length.
            TunnelHallShape s = plan.Shape;
            float area = 0f;
            foreach (JunctionChamber c in Chambers(s, new[] { Vector3.Zero, new Vector3(0f, 0f, s.Length) }))
            {
                ChamberPrice price = TunnelJunctions.PriceOf(c, c.PlanArea, s.BoreHalf * 2f, plan.Ground, plan.Deepest, rates, rules);
                plan.BuildCents += price.CostCents;
                plan.EquipmentCents += price.EquipmentCents;
                plan.Days = Math.Max(plan.Days, price.Days);   // both bores at once
                area += c.PlanArea;
            }

            int platforms = s.Kind == TunnelHallKind.Rescue ? 2 : (s.PlatformLeft ? 1 : 0) + (s.PlatformRight ? 1 : 0);
            plan.BuildCents += (long)Math.Round(platforms * (double)s.Length * (IsStop(s.Kind) ? PlatformPerMetreCents : RescuePlatformPerMetreCents));
            // Lit as brightly as the road in front of it, for all its width.
            plan.LoadKw = area / Math.Max(4f, 2f * s.WayHalf) * rules.LightingKwPerMetre;
            if (s.Kind == TunnelHallKind.Rescue)
            {
                // Ways across to the other bore or the service bore, and fans that draw the smoke off at one shaft's worth.
                float across = s.Spacing > 0.1f ? Math.Max(5f, s.Spacing - 2f * s.BoreHalf) : 10f;
                plan.BuildCents += (long)Math.Round(Math.Ceiling(s.Length / RescueExitSpacing) * across * rules.CrossPassagePerMetreCents);
                plan.EquipmentCents += rules.ShaftHeadCents;
                plan.LoadKw += rules.ShaftFansKw * 0.01f;   // tested now and then
            }

            Keep(ref plan, area / Math.Max(4f, 2f * s.BoreHalf), wet, rules);
        }

        /// <summary>Its upkeep: as so many metres of road tunnel, and its equipment.</summary>
        static void Keep(ref TunnelHallPlan plan, float metres, bool wet, TunnelRules rules) =>
            plan.UpkeepPerYearCents = TunnelUpkeep.PerYearCents(new TunnelUpkeepBrief
            {
                Use = TunnelUse.Road, BoreLength = metres, UnderWaterShare = wet ? 1f : 0f, EquipmentCents = plan.EquipmentCents,
            }, rules.UpkeepPerMetreYearCents, rules.For(TunnelUse.Road).RenewalYears);

        /// <summary>Adds the stairs, escalators and lifts of <paramref name="count"/> ways out, each going <paramref name="depth"/> metres down, to a stop's price.</summary>
        public static void AddWaysOut(ref TunnelHallPlan plan, int count, float depth, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            double moving = UndergroundStations.EntranceCents * MovingShare;
            long equipment = (long)Math.Round(count * moving);
            plan.EquipmentCents += equipment;
            plan.BuildCents += (long)Math.Round(count * (UndergroundStations.EntranceCents - moving + Math.Max(0f, depth) * (double)rules.ExitShaftPerMetreDeepCents));
            plan.UpkeepPerYearCents += (long)Math.Round(equipment * TunnelUpkeep.EquipmentShare);
        }

        /// <summary>Seconds from a way out at the street to a platform: the walk along and over the road, and the climb.</summary>
        public static float InsideSeconds(float along, float across, float length, float depth)
        {
            float level = Math.Max(0f, Math.Abs(along) - length * 0.5f) + length * 0.25f + Math.Abs(across);
            return UndergroundStations.InsideSeconds(level, depth) - UndergroundStations.GateSeconds;   // tickets are bought on board or outside
        }
    }

    /// <summary>What rescue platforms do for a railway tunnel (#1679).</summary>
    public static class RescuePlatforms
    {
        /// <summary>
        /// The share of a tunnel from which a burning train still gets out of it or to a platform. Trains are built to run on for
        /// fifteen minutes at 80 km/h: 20 km (EU safety in railway tunnels, TSI SRT, category B), <paramref name="reach"/>.
        /// 0 without platforms: nothing changes for tunnels that have none.
        /// </summary>
        public static double Covered(double length, IEnumerable<double> platforms, double reach)
        {
            var stops = new List<double>();
            foreach (double at in platforms)
            {
                if (at > 0.0 && at < length) stops.Add(at);
            }

            if (stops.Count == 0 || !(length > 0.0)) return 0.0;
            stops.Add(0.0);
            stops.Add(length);
            stops.Sort();
            double covered = 0.0;
            for (int i = 1; i < stops.Count; i++) covered += Math.Min(stops[i] - stops[i - 1], Math.Max(0.0, reach));
            return covered / length;
        }

        /// <summary>Minutes until the last people are out of a burning train: at a platform they step off at once and walk to the nearest way across.</summary>
        public static double Minutes(TunnelRules rules, TunnelUse use, float length, double covered)
        {
            double plain = TunnelEvacuation.Minutes(rules.For(use), length);
            double platform = TunnelEvacuation.StartMinutes + TunnelHalls.RescueExitSpacing * 0.5 / TunnelEvacuation.WalkMetresPerSecond / 60.0;
            return plain + (Math.Min(plain, platform) - plain) * Math.Max(0.0, Math.Min(1.0, covered));
        }

        /// <summary>What is left of a fire's closure or damage: <paramref name="share"/> where a platform is in reach, for it is fought there at once and its smoke drawn off.</summary>
        public static double Lessened(double value, double share, double covered) => value * (1.0 - Math.Max(0.0, Math.Min(1.0, covered)) * (1.0 - Math.Min(1.0, share)));

        /// <summary>Whether a tunnel of a use and length may have them: main lines and high-speed lines past the rules' length.</summary>
        public static bool Offered(TunnelRules rules, TunnelUse use, float length) =>
            (use == TunnelUse.MainLine || use == TunnelUse.HighSpeed) && length >= rules.Running.RescuePlatformFrom;
    }
}
