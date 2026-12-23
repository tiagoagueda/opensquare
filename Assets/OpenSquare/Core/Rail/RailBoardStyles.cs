// Lineside speed boards for railway track (#1002). OpenSquare's own (MIT). Free of Unity.

using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// One look of rail speed boards (#1002): the units its figures are in, the models of its boards and the
    /// speeds there is a board for. The game has a plain board in km/h and one in mph
    /// (<see cref="RailBoardStyles"/>); a region kit may add its own (<c>[rail_boards]</c>). Pure.
    /// </summary>
    public sealed class RailBoardStyle
    {
        /// <summary>The style's id, such as "plain-kmh".</summary>
        public string Id { get; }

        /// <summary>The units the figures on the boards are in.</summary>
        public UnitSystem Units { get; }

        /// <summary>The full model id of a board, before the speed: "core.europe-signs/rail-speed-".</summary>
        public string ModelPrefix { get; }

        /// <summary>The speeds there is a board for, in the style's units, lowest first.</summary>
        public IReadOnlyList<int> Limits => m_Limits;

        readonly List<int> m_Limits;

        public RailBoardStyle(string id, UnitSystem units, string modelPrefix, IEnumerable<int> limits)
        {
            Id = id;
            Units = units;
            ModelPrefix = modelPrefix;
            m_Limits = new List<int>();
            foreach (int limit in limits ?? Array.Empty<int>())
            {
                if (limit > 0 && !m_Limits.Contains(limit)) m_Limits.Add(limit);
            }

            m_Limits.Sort();
        }

        /// <summary>
        /// The figure of the board for a speed of <paramref name="kmh"/>, in the style's units: that speed where it
        /// has a board (within a third of a unit, as a speed set in the other units comes out), else the highest board
        /// below it, so a board never shows more than the track allows; 0 where there is none that low or no speed.
        /// </summary>
        public int Figure(float kmh)
        {
            if (!(kmh > 0f) || m_Limits.Count == 0) return 0;
            double shown = RailSpeedLimits.Shown(kmh, Units);
            int best = 0;
            foreach (int limit in m_Limits)
            {
                if (limit <= shown + 0.35) best = limit;
                else break;
            }

            return best;
        }

        /// <summary>The model of the board for <paramref name="kmh"/>, or null where the style has none (<see cref="Figure"/>).</summary>
        public string ModelFor(float kmh)
        {
            int figure = Figure(kmh);
            return figure == 0 ? null : ModelPrefix + figure;
        }
    }

    /// <summary>
    /// The rail speed board styles there are, and which one a game uses (#1002): the region kit in force's
    /// (<see cref="InForce"/>, #962), else the one in the units the place signs in, the player's on an invented map. Built in: a plain white board with black figures,
    /// in km/h from 10 to 200 and in mph from 5 to 125 (Tools/assets/europe_signs.py).
    /// </summary>
    public static class RailBoardStyles
    {
        static IEnumerable<int> Steps(int step, int most)
        {
            for (int v = step; v <= most; v += step) yield return v;
        }

        public static readonly RailBoardStyle Metric = new RailBoardStyle("plain-kmh", UnitSystem.Metric, "core.europe-signs/rail-speed-", Steps(10, 200));

        public static readonly RailBoardStyle Imperial = new RailBoardStyle("plain-mph", UnitSystem.Imperial, "core.europe-signs/rail-speed-mph-", Steps(5, 125));

        static readonly List<RailBoardStyle> s_Styles = new List<RailBoardStyle> { Metric, Imperial };

        public static IReadOnlyList<RailBoardStyle> All => s_Styles;

        /// <summary>Adds a style, ahead of the built-in ones for its units.</summary>
        public static void Register(RailBoardStyle style)
        {
            if (style != null) s_Styles.Insert(0, style);
        }

        /// <summary>Takes a style added with <see cref="Register"/> away again.</summary>
        public static void Unregister(RailBoardStyle style) => s_Styles.Remove(style);

        /// <summary>
        /// The boards of the running game (#962): the ones of the region kit in force, whatever the
        /// player's units; else the game's own in the units the place signs in
        /// (<see cref="Regions.RegionKitCatalog.SignUnits"/>), <paramref name="units"/> on an invented map without a kit.
        /// </summary>
        public static RailBoardStyle InForce(UnitSystem units) =>
            Regions.RegionKitCatalog.InForce?.RailBoards ?? For(Regions.RegionKitCatalog.SignUnits(units));

        /// <summary>The style for the units the player reads speeds in, no region kit asked.</summary>
        public static RailBoardStyle For(UnitSystem units)
        {
            foreach (RailBoardStyle style in s_Styles)
            {
                if (style.Units == units) return style;
            }

            return Metric;
        }
    }
}
