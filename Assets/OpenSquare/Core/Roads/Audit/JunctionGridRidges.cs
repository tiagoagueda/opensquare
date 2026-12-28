using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>What goes through the ridge of a grid cell (#1763), and the command that lays it.</summary>
    public enum RidgeLine : byte
    {
        /// <summary>A road, a path or a railway of any kind: a preset of the network.</summary>
        Track,
        Monorail,
        Funicular,
        Canal,
    }

    /// <summary>
    /// A ridge cell's kind (#1763), read: <c>ridge:&lt;road or rail kind&gt;</c>, <c>ridge:monorail:&lt;type&gt;</c>,
    /// <c>ridge:funicular:&lt;type&gt;</c> or <c>ridge:canal:&lt;class&gt;</c>, then <c>/straight</c>, <c>/cutting</c> or
    /// <c>/auto</c> for how both entrances are made. Without one the first is straight and the second in a cutting, so
    /// that one cell shows both.
    /// </summary>
    public sealed class RidgeKind
    {
        public const string Mark = "ridge:";

        static readonly (string word, RidgeLine line)[] s_Lines =
        {
            ("monorail:", RidgeLine.Monorail), ("funicular:", RidgeLine.Funicular), ("canal:", RidgeLine.Canal),
        };

        static readonly (string word, MouthApproach approach)[] s_Ends =
        {
            ("/straight", MouthApproach.Straight), ("/cutting", MouthApproach.Cutting), ("/auto", MouthApproach.Auto),
        };

        public RidgeLine Line { get; private set; }

        /// <summary>The road or rail kind, the monorail's or funicular's type, or the canal's class.</summary>
        public string Inner { get; private set; }

        /// <summary>How the entrance at the line's start (towards -x) and the one at its end are asked for.</summary>
        public MouthApproach Start { get; private set; } = MouthApproach.Straight;
        public MouthApproach End { get; private set; } = MouthApproach.Cutting;

        string m_Ends = "";

        public static bool Is(string kind) => kind != null && kind.StartsWith(Mark, StringComparison.Ordinal);

        /// <summary>Reads a ridge cell's kind; null for any other. What is after the last slash and is none of the three words is left in <see cref="Inner"/>, which then names no kind.</summary>
        public static RidgeKind Parse(string kind)
        {
            if (!Is(kind)) return null;
            string rest = kind.Substring(Mark.Length).Trim();
            var ridge = new RidgeKind();
            foreach ((string word, MouthApproach approach) in s_Ends)
            {
                if (!rest.EndsWith(word, StringComparison.Ordinal)) continue;
                rest = rest.Substring(0, rest.Length - word.Length);
                ridge.Start = ridge.End = approach;
                ridge.m_Ends = word;
                break;
            }

            foreach ((string word, RidgeLine line) in s_Lines)
            {
                if (!rest.StartsWith(word, StringComparison.Ordinal)) continue;
                rest = rest.Substring(word.Length);
                ridge.Line = line;
                break;
            }

            ridge.Inner = rest.Trim();
            return ridge;
        }

        /// <summary>The kind with its short names written out: a road's or railway's by <paramref name="full"/>, and <c>monorail.</c> or <c>funicular.</c> before a type's.</summary>
        public static string Full(string kind, Func<string, string> full)
        {
            RidgeKind ridge = Parse(kind);
            if (ridge == null) return kind;
            string word = Word(ridge.Line), inner = ridge.Inner;
            if (ridge.Line == RidgeLine.Track) inner = full(inner);
            else if (ridge.Line != RidgeLine.Canal && !inner.Contains('.')) inner = word.TrimEnd(':') + "." + inner;
            return Mark + word + inner + ridge.m_Ends;
        }

        /// <summary>The kind as a cell's name has it: no colons, slashes or <c>core.</c></summary>
        public static string Short(string kind)
        {
            RidgeKind ridge = Parse(kind);
            if (ridge == null) return kind;
            string inner = ridge.Inner.StartsWith("core.", StringComparison.Ordinal) ? ridge.Inner.Substring(5) : ridge.Inner;
            return (Mark + Word(ridge.Line) + inner + ridge.m_Ends).Replace(':', '_').Replace('/', '_').Replace('+', '_').Replace('@', '_').Replace('*', '_');
        }

        /// <summary>What <c>ridges</c> stands for: one cell of each of these.</summary>
        public static List<string> All(IEnumerable<string> tracks, IEnumerable<string> monorails, IEnumerable<string> funiculars, IEnumerable<string> canals) =>
            tracks.Select(id => Mark + id)
                .Concat(monorails.Select(id => Mark + Word(RidgeLine.Monorail) + id))
                .Concat(funiculars.Select(id => Mark + Word(RidgeLine.Funicular) + id))
                .Concat(canals.Select(id => Mark + Word(RidgeLine.Canal) + id)).ToList();

        static string Word(RidgeLine line)
        {
            foreach ((string word, RidgeLine l) in s_Lines)
            {
                if (l == line) return word;
            }

            return "";
        }
    }

    /// <summary>What a ridge must be made for: the line through it, in metres.</summary>
    public struct RidgeNeeds
    {
        /// <summary>How deep the running surface lies where the bore has its cover (<see cref="TunnelDesigner.TunnelFrom"/>).</summary>
        public float From;

        /// <summary>How high the running surface is over the ground outside: a monorail's beam.</summary>
        public float Over;

        /// <summary>Half the width that is dug for the line.</summary>
        public float HalfWidth;

        /// <summary>Line in the open before the hill's foot at each end, at least; and how far apart the line's ends must be, at least.</summary>
        public float Open, Length;

        /// <summary>How far what stands at the line's ends reaches past them: a station, a turning loop.</summary>
        public float Past;

        /// <summary>The line climbs towards +x, rise over run; it then ends on a terrace this long.</summary>
        public float Grade, Terrace;

        /// <summary>The ridge's flat top is at least this long along the line; 0 for <see cref="RidgeShape.LeastCrest"/>.</summary>
        public float Crest;

        /// <summary>Line in the open before the hill's foot, metres: the camera stands there.</summary>
        public const float Before = 60f;

        /// <summary>A canal is dug to this far from the hill's foot, and its tunnel begins this far inside it, metres.</summary>
        public const float CanalGap = 8f, CanalIn = 12f;

        /// <summary>How steep a funicular climbs through its ridge, rise over run, where its type may.</summary>
        public const float FunicularGrade = 0.2f;

        /// <summary>A road, path or railway so wide, whose tunnel begins so deep.</summary>
        public static RidgeNeeds Track(float from, float width) => new RidgeNeeds { From = from, HalfWidth = width * 0.5f, Open = Before, Past = 10f };

        /// <summary>A monorail between two stations; a suspended one turns on a loop beyond them.</summary>
        public static RidgeNeeds Of(MonorailType type) => new RidgeNeeds
        {
            From = MonorailTunnels.TunnelFrom(type),
            Over = type.BeamHeightM,
            HalfWidth = type.BeamGaugeM + 2f,
            Open = Math.Max(Before, type.StationLength * 0.5f + MonorailTunnels.StationEnd + TunnelMouthPlacing.LeastGap + 20f),
            Length = type.MinStationSpacing + 4f,
            Past = type.StationLength * 0.5f + (type.Suspended ? 2f * type.LoopRadiusM : 0f) + 10f,
        };

        /// <summary>A funicular, its passing loop under the ridge's top.</summary>
        public static RidgeNeeds Of(FunicularType type) => new RidgeNeeds
        {
            From = FunicularTunnels.TunnelFrom(type),
            HalfWidth = Funiculars.CarWidth(type) + 2f,
            Open = type.CarLengthM * 1.4f + TunnelMouthPlacing.LeastGap + 20f,
            Length = type.MinLengthM,
            Past = 10f,
            Grade = Math.Max(type.MinGradientPct * 0.011f, Math.Min(type.MaxGradientPct * 0.009f, FunicularGrade)),
            Terrace = 20f,
            Crest = Funiculars.LoopLength(type) + 20f,
        };

        /// <summary>A canal tunnel for boats of a class (an index into <see cref="TunnelLineProfiles.CanalBoats"/>), one way and without a towpath.</summary>
        public static RidgeNeeds OfCanal(int boat) => Track(CanalTunnels.TunnelFrom(boat, false, false), CanalWidth(boat) + 4f);

        /// <summary>The open canal before a tunnel, wider than the water in it.</summary>
        public static float CanalWidth(int boat) => Math.Max(12f, TunnelLineProfiles.CanalWaterWidth(TunnelLineProfiles.CanalBoats[boat], false) + 4f);
    }

    /// <summary>
    /// The ridge of a grid cell (#1763): across the line, which runs along x through the cell's centre, with a flat top and
    /// even faces, steep enough by <see cref="TunnelMouthRules"/> for an entrance without a cutting. Heights are over the
    /// cell's level ground. For a funicular the ground climbs with the line under the ridge, so that both faces are as
    /// steep, and the line ends on a terrace. Unity-free; tested against the rule itself (<c>JunctionGridRidgesTests</c>).
    /// </summary>
    public sealed class RidgeShape
    {
        /// <summary>
        /// The top is at least this far over where a bore has its least cover, metres (an estimate): too deep to be dug from
        /// the surface, so a tunnel as through a real hill is made.
        /// </summary>
        public const float LeastAbove = 30f;

        /// <summary>And this many times half the width of the line: a boring machine needs its own diameter of ground over it, also where one bore takes all lanes of a wide road.</summary>
        const float AboveHalfWidth = 3f;

        /// <summary>The least length of the flat top, metres.</summary>
        public const float LeastCrest = 60f;

        /// <summary>Between what two cells next to each other have built or raised, metres.</summary>
        public const float Between = 40f;

        /// <summary>Of the longest a box may stand out of the hillside, how much a straight entrance has at most.</summary>
        const float OfBuiltOut = 0.6f;

        /// <summary>The ridge is level across the line this far past the banks of the deepest cutting, metres.</summary>
        const float Beside = 15f;

        /// <summary>Rise over run of its faces, and how high its top is over the running surface's ground.</summary>
        public float Slope { get; private set; }
        public float Height { get; private set; }

        /// <summary>The line's ends, the feet of the ridge and the ends of its flat top, metres along x from the centre.</summary>
        public float Start { get; private set; }
        public float End { get; private set; }
        public float StartFoot { get; private set; }
        public float EndFoot { get; private set; }
        public float Crest { get; private set; }

        /// <summary>How far to each side of the line it is as high as over the line.</summary>
        public float HalfWidth { get; private set; }
        public float Grade { get; private set; }

        /// <summary>How far from the centre anything of the cell reaches, along the line and across it.</summary>
        public float Along { get; private set; }
        public float Across { get; private set; }

        /// <summary>How far apart the centres of two such cells must be, along the line and across it.</summary>
        public float AlongSpacing => 2f * Along + Between;
        public float AcrossSpacing => 2f * Across + Between;

        float m_Terrace;

        /// <summary>
        /// The slope of the faces: twice what the game asks to go straight in of itself, and steeper where the bore is so
        /// deep that the box before it would come near the longest it may be.
        /// </summary>
        public static float SlopeFor(TunnelMouthRules rules, float from) =>
            Math.Max(2f * rules.StraightFrom, Math.Max(0f, from - rules.StraightDepth) / (OfBuiltOut * Math.Max(1f, rules.BuiltOut(null))));

        /// <param name="bank">Run over rise of a cutting's banks.</param>
        public static RidgeShape Of(TunnelMouthRules rules, in RidgeNeeds needs, float bank)
        {
            var ridge = new RidgeShape
            {
                Slope = Math.Max(SlopeFor(rules, needs.From), 2f * needs.Grade),
                Height = needs.Over + needs.From + Math.Max(LeastAbove, AboveHalfWidth * needs.HalfWidth),
                Crest = Math.Max(LeastCrest, needs.Crest),
                Grade = needs.Grade,
                HalfWidth = needs.HalfWidth + bank * needs.From + Beside,
                m_Terrace = needs.Terrace,
            };

            // Over a climbing line the lower face falls away from it slower than from level ground, the upper face faster.
            ridge.StartFoot = -ridge.Crest * 0.5f - ridge.Height / (ridge.Slope - ridge.Grade);
            ridge.EndFoot = ridge.Crest * 0.5f + ridge.Height / (ridge.Slope + ridge.Grade);
            float more = Math.Max(0f, needs.Length - (ridge.EndFoot - ridge.StartFoot + 2f * needs.Open)) * 0.5f;
            ridge.Start = ridge.StartFoot - needs.Open - more;
            ridge.End = ridge.EndFoot + needs.Open + more;
            float rise = ridge.Grade * (ridge.End - ridge.Start);
            ridge.Along = Math.Max(needs.Past - ridge.Start, ridge.End + Math.Max(needs.Past, ridge.m_Terrace + rise / ridge.Slope));
            float highest = Math.Max(rise, Math.Max(ridge.GroundAt(-ridge.Crest * 0.5f, 0f), ridge.GroundAt(ridge.Crest * 0.5f, 0f)));
            ridge.Across = ridge.HalfWidth + highest / ridge.Slope;
            return ridge;
        }

        /// <summary>The ground under the line as it would be without the ridge.</summary>
        public float LineAt(float x)
        {
            float line = Grade * (Math.Max(Start, Math.Min(End, x)) - Start);
            return x > End + m_Terrace ? line - Slope * (x - End - m_Terrace) : line;
        }

        /// <summary>The ground at a place, <paramref name="z"/> metres beside the line.</summary>
        public float GroundAt(float x, float z)
        {
            float top = Crest * 0.5f;
            float ridge = x < -top ? Height - (Slope - Grade) * (-top - x) : x > top ? Height - (Slope + Grade) * (x - top) : Height;
            return Math.Max(0f, LineAt(x) + Math.Max(0f, ridge) - Slope * Math.Max(0f, Math.Abs(z) - HalfWidth));
        }
    }
}
