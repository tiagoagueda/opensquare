using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>How a road or track comes to a tunnel's mouth (#1763). Part of the save format: append only.</summary>
    public enum MouthApproach : byte
    {
        /// <summary>The game picks by the ground (<see cref="TunnelMouthPlacing"/>). On a built mouth: as it was built, in a cutting.</summary>
        Auto,

        /// <summary>A cutting goes down to a mouth where the whole bore has its ground over it.</summary>
        Cutting,

        /// <summary>
        /// Straight into the hillside: the mouth stands at the hill's foot and nothing is cut before it. The first metres of the
        /// tunnel are a box standing out of the slope, with earth laid over it.
        /// </summary>
        Straight,
    }

    /// <summary>
    /// The numbers of a tunnel's mouths (#1763), each by its key in the ruleset's <c>tunnels.mouths</c>: from which slope
    /// a mouth goes straight into the hillside, how far it may stand out of it, and what changing a built one costs.
    /// Estimates of the game's own, set by what road and railway portals are usually built in.
    /// </summary>
    public sealed class TunnelMouthRules
    {
        /// <summary>The keys of the table, in the order of the values.</summary>
        public static readonly string[] Keys =
        {
            "straight_from", "straight_least", "skew", "skew_most", "straight_depth", "built_out", "built_out_box", "cover",
            "alter_share", "removal_share", "alter_days", "alter_days_per_metre",
        };

        readonly double[] m_Values =
        {
            0.5,    // the game goes straight in from this slope of the hillside, rise over run (1:2, about 27 degrees)
            0.25,   // and the player may from this one (1:4)
            1.0,    // the hillside may slope across the line as steeply as along it (the line meets it at 45 degrees) when the game picks
            2.0,    // and twice as steeply when the player does
            1.0,    // the road or rails are this deep under the ground at a straight mouth, metres
            40.0,   // the box may stand out of the hillside this far before a bored or blasted tunnel, metres
            60.0,   // and this far before one that is a box all the way
            1.0,    // earth laid over that box, metres
            0.25,   // changing a built mouth costs this share more than building it, for working beside the traffic
            0.3,    // taking the box down costs this share of building it
            60.0,   // days a change takes at realistic construction speed, whatever its size
            2.0,    // and days for each metre of box built or taken down
        };

        public static int IndexOf(string key) => Array.IndexOf(Keys, key);

        /// <summary>Sets a number by its ruleset key; false when there is no such key, or the number is not one it can be.</summary>
        public bool Set(string key, double value)
        {
            int i = IndexOf(key);
            if (i < 0 || double.IsNaN(value) || double.IsInfinity(value) || value < 0.0) return false;
            m_Values[i] = value;
            return true;
        }

        public double Get(string key) => m_Values[IndexOf(key)];

        public float StraightFrom => (float)m_Values[0];
        public float StraightLeast => (float)Math.Min(m_Values[1], m_Values[0]);
        public float Skew => (float)m_Values[2];
        public float SkewMost => (float)Math.Max(m_Values[3], m_Values[2]);
        public float StraightDepth => (float)m_Values[4];
        public float Cover => (float)m_Values[7];
        public double AlterShare => m_Values[8];
        public double RemovalShare => m_Values[9];
        public double AlterDays => m_Values[10];
        public double AlterDaysPerMetre => m_Values[11];

        /// <summary>How far the box may stand out of the hillside before a tunnel dug this way (null: not known yet), metres.</summary>
        public float BuiltOut(DigMethod? method) => (float)Math.Min(TunnelMouthPlacing.Farthest, method == DigMethod.CutAndCover ? Math.Max(m_Values[5], m_Values[6]) : m_Values[5]);

        public TunnelMouthRules Clone()
        {
            var copy = new TunnelMouthRules();
            Array.Copy(m_Values, copy.m_Values, m_Values.Length);
            return copy;
        }
    }

    /// <summary>The line and the ground a mouth is placed in.</summary>
    public struct MouthSite
    {
        /// <summary>The running surface, point by point, and the metres along it to each point (<see cref="LineTunnelPlanner.Along"/>).</summary>
        public IReadOnlyList<Vector3> Route;
        public float[] Along;

        /// <summary>Where the tunnel begins with a cutting before it: the running surface is <see cref="From"/> under the ground. Metres along.</summary>
        public float Mouth;

        /// <summary>Which way is out of the tunnel: 1 towards the route's end, -1 towards its start.</summary>
        public int Outwards;

        /// <summary>The mouth stays on this side of here, metres along: the route's end, a junction or another tunnel's mouth.</summary>
        public float Limit;

        /// <summary>The limit is an end of the line where it may go into the ground at once: nothing else meets it there.</summary>
        public bool OpenLimit;

        /// <summary>How deep the running surface is where the whole bore has its cover (<see cref="TunnelDesigner.TunnelFrom"/>): the bore's size.</summary>
        public float From;

        /// <summary>How the tunnel is dug; null when that is not known yet.</summary>
        public DigMethod? Method;

        /// <summary>The ground's height, and the open water's (NaN where dry); null for no water.</summary>
        public Func<float, float, float> Surface, Water;
    }

    /// <summary>Where a mouth stands and how the line comes to it.</summary>
    public struct MouthPlace
    {
        /// <summary><see cref="MouthApproach.Cutting"/> or <see cref="MouthApproach.Straight"/>; Auto where the tunnel does not open.</summary>
        public MouthApproach Approach;

        /// <summary>Metres along the route, and how deep the running surface is there.</summary>
        public float Along, Depth;

        /// <summary>Metres of tunnel standing out of the hillside behind a straight mouth, up to where the bore has its full cover; 0 for a cutting.</summary>
        public float BuiltOut;

        /// <summary>The slope of the hillside's face along the line and across it, rise over run: of the face itself, not of the ground beyond it.</summary>
        public float FaceSlope, AcrossSlope;

        /// <summary>Why the mouth cannot be straight here, in English (translated when shown); null when it can.</summary>
        public string Refusal;

        /// <summary>Why it is not as the player asked; null when it is.</summary>
        public string Problem;
    }

    /// <summary>A tunnel along a route, from mouth to mouth.</summary>
    public struct MouthedRun
    {
        public float From, To;

        /// <summary>Its mouths; <see cref="MouthApproach.Auto"/> at an end of the route, where nothing opens.</summary>
        public MouthPlace Start, End;
    }

    /// <summary>
    /// Where a tunnel's mouths stand and how its line comes to them (#1763), by the ground's slope along and across the
    /// line, the way it is dug and the size of its bore. Into a steep hillside the line goes straight, with nothing cut before
    /// it; in open ground a cutting leads down to where the bore has its cover. Shared by every line with tunnels. Unity-free:
    /// <see cref="PlaceAll"/> is the way in, or <see cref="Place"/> for one mouth.
    /// </summary>
    public static class TunnelMouthPlacing
    {
        /// <summary>The furthest a box may stand out of a hillside whatever the rules say, metres: the ground is cut open for it no further.</summary>
        public const float Farthest = 76f;

        /// <summary>Two mouths, or a mouth and a junction, are at least this far apart, metres: a piece of road between them must be possible.</summary>
        public const float LeastGap = 9f;

        /// <summary>From this depth a line's end is a dead end below ground, not a mouth, metres.</summary>
        public const float EndDepth = 2f;

        const float Step = 1f;

        /// <summary>How far to each side the ground's slope across the line is read, metres.</summary>
        const float Side = 10f;

        // TRANSLATORS: Why a tunnel's entrance cannot go straight into the hillside: the ground hardly rises there
        public static readonly string TooFlat = Translations.Mark("The ground is too flat there for an entrance without a cutting.");
        // TRANSLATORS: Why a tunnel's entrance cannot go straight into the hillside: the road or track runs along the hill instead of into it
        public static readonly string TooSkew = Translations.Mark("The line runs along the hillside there, not into it: the entrance needs a cutting.");
        // TRANSLATORS: Why a tunnel's entrance cannot go straight into the hillside: too much of the tunnel would stand outside the hill
        public static readonly string TooLong = Translations.Mark("Too much of the tunnel would stand out of the hillside there: the entrance needs a cutting.");
        // TRANSLATORS: Why a tunnel's entrance cannot go straight into the hillside: a crossing, another tunnel or the end of the road is in the way
        public static readonly string NoRoom = Translations.Mark("A junction, another tunnel or the line's end is too near for an entrance without a cutting.");
        // TRANSLATORS: Why a tunnel's entrance cannot go straight into the hillside
        public static readonly string InWater = Translations.Mark("There is water before the hillside: the entrance needs a cutting.");

        /// <summary>The short name of a way to a mouth, in English (translated when shown).</summary>
        public static string Name(MouthApproach approach) => approach switch
        {
            // TRANSLATORS: How a road or railway comes to a tunnel's entrance: a cutting dug into the ground leads down to it. Short text: keep the translation short too
            MouthApproach.Cutting => Translations.Mark("Cutting before the entrance"),
            // TRANSLATORS: How a road or railway comes to a tunnel's entrance: level, straight into the slope of a hill, without digging before it. Short text: keep the translation short too
            MouthApproach.Straight => Translations.Mark("Straight into the hillside"),
            // TRANSLATORS: How a road or railway comes to a tunnel's entrance is left to the game. Short text: keep the translation short too
            _ => Translations.Mark("As the ground suggests"),
        };

        /// <summary>
        /// Places both mouths of each tunnel of a route, given where the line is deep enough for one (<see cref="LineTunnelPlanner.Runs"/>).
        /// The wishes for the route's start and end hold for its first and last mouth; the game picks the others.
        /// <paramref name="openStart"/> and <paramref name="openEnd"/>: nothing else meets the line at that end.
        /// <paramref name="stays"/>: stretches of the route that stay in the open, such as a station's, metres along; no mouth goes into them.
        /// </summary>
        public static List<MouthedRun> PlaceAll(IReadOnlyList<Vector3> route, float[] along, IReadOnlyList<(float from, float to)> runs, float from,
            MouthApproach askedStart, MouthApproach askedEnd, DigMethod? method, Func<float, float, float> surface, Func<float, float, float> water,
            TunnelMouthRules rules = null, bool openStart = true, bool openEnd = true, IReadOnlyList<(float from, float to)> stays = null)
        {
            var placed = new List<MouthedRun>(runs.Count);
            float length = along[along.Length - 1];
            for (int i = 0; i < runs.Count; i++)
            {
                (float a, float b) = runs[i];
                var run = new MouthedRun { From = a, To = b };
                var site = new MouthSite { Route = route, Along = along, From = from, Method = method, Surface = surface, Water = water };
                if (a > 0.01f)
                {
                    site.Mouth = a;
                    site.Outwards = -1;
                    site.Limit = i == 0 ? 0f : Math.Min(a, placed[i - 1].To + LeastGap);
                    site.OpenLimit = i == 0 && openStart;
                    Keep(ref site, stays);
                    run.Start = Place(site, i == 0 ? askedStart : MouthApproach.Auto, rules);
                    run.From = run.Start.Along;
                }

                if (b < length - 0.01f)
                {
                    bool last = i == runs.Count - 1;
                    site.Mouth = b;
                    site.Outwards = 1;
                    site.Limit = last ? length : Math.Max(b, runs[i + 1].from - LeastGap);
                    site.OpenLimit = last && openEnd;
                    Keep(ref site, stays);
                    run.End = Place(site, last ? askedEnd : MouthApproach.Auto, rules);
                    run.To = run.End.Along;
                }

                placed.Add(run);
            }

            return placed;
        }

        /// <summary>Brings a mouth's limit in to the nearest stretch before it that <paramref name="stays"/> in the open.</summary>
        public static void Keep(ref MouthSite site, IReadOnlyList<(float from, float to)> stays)
        {
            if (stays == null) return;
            foreach ((float from, float to) in stays)
            {
                if (site.Outwards > 0 ? to <= site.Mouth || from >= site.Limit : from >= site.Mouth || to <= site.Limit) continue;
                site.Limit = site.Outwards > 0 ? Math.Max(site.Mouth, from) : Math.Min(site.Mouth, to);
                site.OpenLimit = false;
            }
        }

        /// <summary>Places one mouth: as <paramref name="asked"/> where the ground allows it, else in a cutting, saying why.</summary>
        public static MouthPlace Place(in MouthSite site, MouthApproach asked, TunnelMouthRules rules = null)
        {
            rules ??= TunnelRules.Current.Mouths;
            var cutting = new MouthPlace { Approach = MouthApproach.Cutting, Along = site.Mouth, Depth = Depth(site, site.Mouth) };
            MouthPlace straight = Straight(site, rules);
            cutting.FaceSlope = straight.FaceSlope;
            cutting.AcrossSlope = straight.AcrossSlope;
            cutting.Refusal = straight.Refusal;
            if (asked == MouthApproach.Cutting) return cutting;
            if (straight.Refusal != null)
            {
                if (asked == MouthApproach.Straight) cutting.Problem = straight.Refusal;
                return cutting;
            }

            if (asked == MouthApproach.Straight) return straight;
            bool steep = straight.FaceSlope >= rules.StraightFrom - 1e-3f && straight.AcrossSlope <= straight.FaceSlope * rules.Skew + 1e-3f;
            return steep ? straight : cutting;
        }

        /// <summary>The mouth at the hill's foot, or why there cannot be one (<see cref="MouthPlace.Refusal"/>).</summary>
        static MouthPlace Straight(in MouthSite site, TunnelMouthRules rules)
        {
            int outwards = site.Outwards < 0 ? -1 : 1;
            float least = rules.StraightDepth, longest = rules.BuiltOut(site.Method);
            var place = new MouthPlace { Approach = MouthApproach.Straight, Along = site.Mouth };
            float room = (site.Limit - site.Mouth) * outwards;

            // Where the bore has its cover on the ground as it is: the mouth given lies between two points of the line, and a cliff's edge anywhere between them.
            float full = site.Mouth;
            for (int i = 0; i < 16 && Depth(site, full) < site.From - 0.01f; i++) full -= outwards * Step * 0.5f;
            if (Depth(site, full) < site.From - 0.5f) full = site.Mouth;

            // Outwards from there to the hill's foot, by the ground at every metre: the face itself, however low the cliff is and whatever lies beyond it.
            float begin = full, foot = float.NaN, at = full;
            string stop = TooFlat;
            if (Depth(site, full) <= least) foot = full;
            for (float gone = Step; float.IsNaN(foot); gone += Step)
            {
                at = begin + outwards * gone;
                if ((site.Limit - at) * outwards < 0f)
                {
                    // The line's end lies in the hill's foot: the mouth is there, when it is not too deep for one.
                    float end = Depth(site, site.Limit);
                    if (site.OpenLimit && end < EndDepth) foot = site.Limit;
                    else stop = NoRoom;
                    at = site.Limit;
                    break;
                }

                if (gone > Farthest + Step) break;
                if (Wet(site, at))
                {
                    stop = InWater;
                    break;
                }

                float depth = Depth(site, at);
                if (depth >= site.From) full = at;   // still under all its cover: the face is further out
                if (depth < least)
                {
                    // Halved down to the point itself, on its outer side: a vertical face lies between two metres, not on a slope between them.
                    float inner = at - outwards * Step;
                    foot = at;
                    for (int i = 0; i < 10; i++)
                    {
                        float middle = (inner + foot) * 0.5f;
                        if (Depth(site, middle) < least) foot = middle;
                        else inner = middle;
                    }
                }
            }

            float last = float.IsNaN(foot) ? at : foot;
            float run = Math.Max(0.5f, Math.Abs(last - full));
            place.FaceSlope = (Ground(site, full) - Ground(site, last)) / run;
            place.AcrossSlope = Math.Abs(Across(site, full) + Across(site, (full + last) * 0.5f) + Across(site, last)) / 3f;
            if (float.IsNaN(foot))
            {
                place.Refusal = stop == TooFlat && place.FaceSlope >= rules.StraightLeast ? TooLong : stop;
                return place;
            }

            // Not so near the line's end or a junction that no road fits between: at the end itself, or a little into the hill.
            if ((site.Limit - foot) * outwards < LeastGap)
            {
                if (site.OpenLimit && Math.Abs(Depth(site, site.Limit)) < EndDepth) foot = site.Limit;
                else foot = site.Limit - outwards * LeastGap;
                if ((foot - full) * outwards < 0f || (!site.OpenLimit && room < 0f))
                {
                    place.Refusal = NoRoom;
                    return place;
                }
            }

            place.Along = foot;
            place.Depth = Depth(site, foot);
            place.BuiltOut = Math.Max(0f, (foot - full) * outwards);
            if (place.FaceSlope < rules.StraightLeast - 1e-3f) place.Refusal = TooFlat;
            else if (place.AcrossSlope > place.FaceSlope * rules.SkewMost + 1e-3f) place.Refusal = TooSkew;
            else if (place.BuiltOut > longest + 0.5f) place.Refusal = TooLong;
            return place;
        }

        /// <summary>
        /// The slope of the ground's face at a mouth nothing more is known of than the tunnel's route, whose end it is: the line is
        /// taken to go on straight before it for 30 m. <paramref name="from"/>: how deep it is where the bore has its cover.
        /// </summary>
        public static float FaceSlope(IReadOnlyList<Vector3> route, bool atEnd, float from, Func<float, float, float> surface)
        {
            const float Before = 30f;
            if (route == null || route.Count < 2 || surface == null) return 0f;
            Vector3 mouth = route[atEnd ? route.Count - 1 : 0], way = mouth - route[atEnd ? route.Count - 2 : 1];
            float level = (float)Math.Sqrt(way.X * way.X + way.Z * way.Z);
            if (level < 1e-3f) return 0f;
            var line = new List<Vector3> { mouth - way / level * 20f, mouth, mouth + way / level * Before };
            var site = new MouthSite
            {
                Route = line, Along = LineTunnelPlanner.Along(line), Mouth = 20f, Outwards = 1, Limit = 20f + Before, OpenLimit = true,
                From = Math.Min(from, surface(mouth.X, mouth.Z) - mouth.Y), Surface = surface,
            };
            return Straight(site, TunnelRules.Current.Mouths).FaceSlope;
        }

        static float Ground(in MouthSite site, float s)
        {
            Vector3 p = LineTunnelPlanner.At(site.Route, site.Along, s);
            return site.Surface(p.X, p.Z);
        }

        static float Depth(in MouthSite site, float s)
        {
            Vector3 p = LineTunnelPlanner.At(site.Route, site.Along, s);
            return site.Surface(p.X, p.Z) - p.Y;
        }

        static bool Wet(in MouthSite site, float s)
        {
            if (site.Water == null) return false;
            Vector3 p = LineTunnelPlanner.At(site.Route, site.Along, s);
            float water = site.Water(p.X, p.Z);
            return !float.IsNaN(water) && water > site.Surface(p.X, p.Z);
        }

        /// <summary>The ground's slope across the line, up to its right.</summary>
        static float Across(in MouthSite site, float s)
        {
            float length = site.Along[site.Along.Length - 1];
            Vector3 p = LineTunnelPlanner.At(site.Route, site.Along, s);
            Vector3 a = LineTunnelPlanner.At(site.Route, site.Along, Math.Max(0f, s - 2f)), b = LineTunnelPlanner.At(site.Route, site.Along, Math.Min(length, s + 2f));
            float dx = b.X - a.X, dz = b.Z - a.Z, l = (float)Math.Sqrt(dx * dx + dz * dz);
            if (l < 1e-3f) return 0f;
            float rx = dz / l * Side, rz = -dx / l * Side;
            return (site.Surface(p.X + rx, p.Z + rz) - site.Surface(p.X - rx, p.Z - rz)) / (2f * Side);
        }
    }

    /// <summary>What changing how a line comes to a built mouth costs, and how long it takes (#1763).</summary>
    public static class TunnelMouthWorks
    {
        /// <summary>
        /// Its price, cents: the box built (or taken down) for <paramref name="metres"/>, <paramref name="width"/> and
        /// <paramref name="height"/> outside, its fit-out, the earth moved, and the new entrance; and a share of that for working beside the traffic.
        /// </summary>
        public static long CostCents(TunnelRules rules, DigRates rates, TunnelUse use, bool straight, float metres, float width, float height, long earthCents, long entranceCents)
        {
            double box = metres * (width * (double)rates.CutAndCoverSlabPerSquareMetreCents + 2.0 * height * rates.CutAndCoverWallPerSquareMetreCents);
            double works = straight ? box + metres * FitOut(rules, use) : box * rules.Mouths.RemovalShare;
            return (long)Math.Round((works + Math.Max(0L, earthCents) + Math.Max(0L, entranceCents)) * (1.0 + rules.Mouths.AlterShare));
        }

        /// <summary>The equipment of a metre of tunnel, cents: a road's by the rules, the others' scaled with it as when it is built.</summary>
        static double FitOut(TunnelRules rules, TunnelUse use)
        {
            if (use == TunnelUse.Road) return rules.FitOutPerMetreCents;
            return rules.For(use).FitOutPerMetreCents * ((double)rules.FitOutPerMetreCents / TunnelUses.Defaults()[(int)TunnelUse.Road].FitOutPerMetreCents);
        }

        /// <summary>Days of works at realistic construction speed.</summary>
        public static int Days(TunnelRules rules, float metres) => (int)Math.Ceiling(rules.Mouths.AlterDays + rules.Mouths.AlterDaysPerMetre * Math.Max(0f, metres));
    }
}
