using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// What it costs to relay the roads, tracks and power poles that go along
    /// when the ground under them is moved on purpose (issue #1808, decided 28
    /// Dec 2026: the player pays). Shares of what the game asks to build them, so
    /// they follow a ruleset's prices:
    /// <list type="bullet">
    /// <item>A road, street or path: <see cref="RoadShare"/> of building it. World Bank road works
    /// (ROCKS) in Collier, Kirchberger and Söderbom, "The Cost of Road Infrastructure in Low and Middle
    /// Income Countries", Policy Research Working Paper 7408 (2015), table S.2: reconstruction US$220,287 a
    /// kilometre on average (745 works), a new two-lane highway US$750,396 (68 works): 29 %.</item>
    /// <item>A railway: <see cref="TrackShare"/> of building it. European Commission, "Assessment of unit
    /// costs (standard prices) of rail projects" (2018), figure 35: conventional lines €3.1 million a
    /// kilometre to rehabilitate, €7.2 million new: 43 %.</item>
    /// <item>A pole or pylon: one span of its line at the line's price, all of it, for the new one is put
    /// up before the old one goes. About €1,000 at low voltage and €3,600 at medium; for comparison US
    /// Department of Energy, "Utility Pole Maintenance and Upgrades" (Nov 2024), table 2: $10,800 a
    /// distribution pole and $26,000 to $27,000 a transmission structure on average.</item>
    /// </list>
    /// Pipes and cables in the ground, and those under a road, go along for nothing. Pure.
    /// </summary>
    public static class GroundRelay
    {
        /// <summary>
        /// Moved this far, metres, a road or pole is relaid entirely; less costs its share (a road raised a few
        /// centimetres is resurfaced). About the thickness of a road's own structure, 40 to 65 cm (RStO 12, table 6, the frost-safe structure).
        /// </summary>
        public const float FullM = 0.5f;

        public const double RoadShare = 0.30, TrackShare = 0.43;

        /// <summary>Metres of road counted together.</summary>
        public const float PartM = 4f;

        /// <summary>What relaying a metre of a road or track costs, cents.</summary>
        public static double CentsPerMetre(CrossSection section)
        {
            if (section == null) return 0.0;
            const double metres = 1000.0;
            long pipes = RoadCosts.Build(new CrossSection().WithModulesOf(section), metres).Total;
            long all = RoadCosts.Build(section, metres).Total;
            return Math.Max(0L, all - pipes) / metres * (RailSections.RailOf(section) != null ? TrackShare : RoadShare);
        }

        /// <summary>What putting up one support of an overhead line again costs, cents; 0 for a line in the ground.</summary>
        public static double SupportCents(LineType line) =>
            line == null || !line.Overhead ? 0.0 : line.CostCentsPerKm * (double)OverheadSpans.SupportSpacing(line.Rating) / 1000.0;

        /// <summary>The supports of an overhead line between its two ends.</summary>
        public static int SupportsBetween(LineType line, float lengthM) =>
            line == null || !line.Overhead ? 0 : Math.Max(0, (int)Math.Round(lengthM / OverheadSpans.SupportSpacing(line.Rating)) - 1);

        /// <summary>The part of a whole relaying that moving something further costs.</summary>
        /// <param name="before">How far the same works have moved it already, up and down together.</param>
        public static double Part(float before, float metres) => Math.Min(1.0, (before + metres) / FullM) - Math.Min(1.0, before / FullM);
    }

    /// <summary>
    /// Which steps of a player's terraform brush make one stroke (issue #1808): those with one number, which the tool
    /// raises as the button goes down. So a stroke is the same at any speed of the game and any frame rate, and while a
    /// shared game is paused. None lasts for ever: after <see cref="MostSteps"/> or <see cref="LongestTicks"/> the next
    /// step begins a new one, so a changed client that never raises its number pays as one who holds the button. Pure.
    /// </summary>
    public struct StrokeCount
    {
        /// <summary>Most steps of one stroke: five minutes of the button held, at the tool's ten a second.</summary>
        public const int MostSteps = 3000;

        /// <summary>The game's fastest speed (<c>GameSpeed.Fastest</c>).</summary>
        public const int FastestSpeed = 16;

        /// <summary>A stroke is over and forgotten this long after it began: the same five minutes with the game at its fastest.</summary>
        public const ulong LongestTicks = 5 * 60 * SimConstants.TicksPerSecond * FastestSpeed;

        /// <summary>The player's number for it, from 1; 0 for none.</summary>
        public int Number;

        /// <summary>The tick of its first step.</summary>
        public ulong Began;

        /// <summary>Its steps so far.</summary>
        public int Steps;

        /// <summary>Whether a step at a tick may still belong to it.</summary>
        public bool Lasts(ulong tick) => Number > 0 && Steps < MostSteps && (tick < Began || tick - Began <= LongestTicks);

        /// <summary>Whether a step with this number, at this tick, goes on with it.</summary>
        public bool GoesOn(int number, ulong tick) => number == Number && Lasts(tick);

        /// <summary>The stroke with one step more: this one, or a new one.</summary>
        public StrokeCount With(int number, ulong tick) => new StrokeCount { Number = number, Began = GoesOn(number, tick) ? Began : tick, Steps = GoesOn(number, tick) ? Steps + 1 : 1 };

        /// <summary>The number after a player's last.</summary>
        public static int After(int last) => last < 1 || last == int.MaxValue ? 1 : last + 1;
    }

    /// <summary>
    /// How far one piece of work has moved each stretch of road and each pole
    /// so far: a wall is one, and so is a stroke of the terraform brush from the
    /// button going down to its going up. So each is relaid, and paid, once at
    /// most in it, however many steps it takes. Pure.
    /// </summary>
    public sealed class RelayWork
    {
        readonly SortedDictionary<(ulong thing, int part), float> m_Moved = new SortedDictionary<(ulong, int), float>();
        readonly Dictionary<ulong, int> m_Parts = new Dictionary<ulong, int>();

        /// <summary>In how many parts something is counted: as when it was first counted, else <paramref name="now"/>.</summary>
        public int PartsOf(ulong thing, int now) => m_Parts.TryGetValue(thing, out int parts) ? Math.Max(1, parts) : Math.Max(1, now);

        /// <summary>Moves a part of something, and gives what that costs of <paramref name="fullCents"/>, the price of relaying the part.</summary>
        public double Move(ulong thing, int part, int parts, float metres, double fullCents)
        {
            metres = Math.Abs(metres);
            if (!(metres > GroundStanding.MovesM)) return 0.0;
            m_Moved.TryGetValue((thing, part), out float before);
            m_Moved[(thing, part)] = Math.Min(GroundRelay.FullM, before + metres);
            m_Parts[thing] = parts;
            return GroundRelay.Part(before, metres) * fullCents;
        }

        /// <summary>What was moved so far, in a fixed order: for the save.</summary>
        public IEnumerable<(ulong thing, int part, int parts, float moved)> All()
        {
            foreach (KeyValuePair<(ulong thing, int part), float> m in m_Moved) yield return (m.Key.thing, m.Key.part, m_Parts[m.Key.thing], m.Value);
        }

        /// <summary>Puts back what <see cref="All"/> gave.</summary>
        public void Set(ulong thing, int part, int parts, float moved)
        {
            m_Moved[(thing, part)] = moved;
            m_Parts[thing] = parts;
        }
    }
}
