using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// A place where trains can change from one track of a tunnel to the other (#1679), seen from the
    /// tunnel's first end: a crossover between the tracks, or a short tunnel joining two bores.
    /// </summary>
    public struct TunnelCrossover
    {
        /// <summary>Metres along the line from the tunnel's first end; negative before it, more than the tunnel's length beyond its far end.</summary>
        public float At;

        /// <summary>
        /// The diagonals laid, by the side they step to going away from the first end: from the left track to the
        /// right one, and from the right to the left. Both: a scissors crossover, or two one after the other.
        /// </summary>
        public bool ToRight, ToLeft;

        public readonly bool Both => ToRight && ToLeft;
    }

    /// <summary>
    /// The crossovers of a railway tunnel with a track each way, and what they mean when one bore is closed (#1679):
    /// trains run both ways on the other bore, only between a crossover on each side of the closed place, as in the
    /// Channel Tunnel, whose two crossover caverns cut each 50 km bore into three parts. Free of Unity.
    /// </summary>
    public static class TunnelCrossovers
    {
        /// <summary>How far outside its entrances a crossover still serves a tunnel, metres (estimate: a train does not run further on the wrong line).</summary>
        public const float OutsideReach = 5000f;

        /// <summary>Two crossovers closer than this work as one, metres (two single diagonals laid one after the other).</summary>
        public const float SamePlace = 400f;

        /// <summary>Room at each end of a crossover's switches inside its cavern, metres (estimate).</summary>
        public const float CavernEnd = 10f;

        /// <summary>
        /// The part of the line that has to run on one track while the track at <paramref name="at"/> is closed: from
        /// the nearest place before it where trains can leave the closed track to the nearest one beyond it where they
        /// can come back. <paramref name="leftClosed"/>: the closed track is the left one, seen from the first end.
        /// False when there is no such place on either side: then a closure stops both tracks.
        /// </summary>
        public static bool Section(IReadOnlyList<TunnelCrossover> crossovers, float at, bool leftClosed, out float from, out float to)
        {
            from = float.NegativeInfinity;
            to = float.PositiveInfinity;
            if (crossovers == null)
            {
                return false;
            }

            foreach (TunnelCrossover c in crossovers)
            {
                // Before the closed place trains leave the closed track; beyond it they come back.
                if (c.At <= at && (leftClosed ? c.ToRight : c.ToLeft)) from = Math.Max(from, c.At);
                if (c.At >= at && (leftClosed ? c.ToLeft : c.ToRight)) to = Math.Min(to, c.At);
            }

            return !float.IsInfinity(from) && !float.IsInfinity(to) && to > from;
        }

        /// <summary>
        /// The part that has to run on one track whichever of the two is closed at <paramref name="at"/>; false
        /// when closing either would stop both.
        /// </summary>
        public static bool Section(IReadOnlyList<TunnelCrossover> crossovers, float at, out float from, out float to)
        {
            bool left = Section(crossovers, at, true, out float leftFrom, out float leftTo);
            bool right = Section(crossovers, at, false, out float rightFrom, out float rightTo);
            from = Math.Min(leftFrom, rightFrom);
            to = Math.Max(leftTo, rightTo);
            return left && right;
        }

        /// <summary>Puts crossovers in order along the line and joins those within <see cref="SamePlace"/> of each other that step to different sides.</summary>
        public static void Order(List<TunnelCrossover> crossovers)
        {
            crossovers.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.ToRight.CompareTo(b.ToRight));
            for (int i = 0; i + 1 < crossovers.Count; i++)
            {
                TunnelCrossover a = crossovers[i], b = crossovers[i + 1];
                bool same = a.ToRight == b.ToRight && a.ToLeft == b.ToLeft;
                if (b.At - a.At > (same ? 1f : SamePlace) || a.Both || b.Both && !same) continue;
                crossovers[i] = new TunnelCrossover { At = (a.At + b.At) * 0.5f, ToRight = a.ToRight || b.ToRight, ToLeft = a.ToLeft || b.ToLeft };
                crossovers.RemoveAt(i + 1);
                i--;
            }
        }

        /// <summary>
        /// The chamber round a crossover between the bores of one tunnel at <paramref name="node"/>: as wide as both
        /// bores and the ground between them, and as long as the crossover (<paramref name="crossover"/> metres,
        /// <see cref="Rail.RailSwitches.CrossoverLength"/>) with <see cref="CavernEnd"/> at each end, but no longer than
        /// <paramref name="room"/> each way. A cavern, or a wider box when the tunnel was dug from the surface.
        /// None for one bore, whose tracks run side by side already. The tubes stop at its ends:
        /// <see cref="JunctionChamber.Reach"/> has the one that goes along <paramref name="forward"/> first.
        /// </summary>
        public static JunctionChamber Chamber(Vector3 node, Vector2 forward, float crossover, in TunnelSection bores, bool fromSurface, float room)
        {
            if (bores.Bores < 2 || crossover <= 0f)
            {
                return new JunctionChamber { Reach = new float[2] };
            }

            float half = Math.Max(1f, Math.Min(crossover * 0.5f + CavernEnd, room));
            float width = bores.TotalWidth, centre = node.Y + bores.CentreAbove;
            var chamber = new JunctionChamber
            {
                Kind = fromSurface ? ChamberKind.Box : ChamberKind.Cavern,
                Node = new Vector2(node.X, node.Z),
                Centre = new Vector2(node.X, node.Z),
                Forward = forward,
                Length = half * 2f,
                Width = width,
                Floor = centre - bores.OuterHeight * 0.5f,
                Roof = centre + bores.OuterHeight * 0.5f,
                Reach = new[] { half, half },
            };
            if (!fromSurface) chamber.Roof += TunnelJunctions.CrownRise(width);
            return chamber;
        }

        /// <summary>
        /// Why the ground does not hold the chamber of <see cref="Chamber"/>, in English, marked for translation; null when
        /// it does. A cavern needs rock over about half its span, more under water; a box is dug as its tunnel was.
        /// </summary>
        public static string Refusal(in JunctionChamber chamber, IGroundModel ground, Func<float, float, float> surface, Func<float, float, float> water,
            out DigClass weakest, DigRates rates = null, TunnelRules rules = null)
        {
            weakest = DigClass.Soil;
            if (!chamber.Exists)
            {
                return null;
            }

            var points = new List<Vector2>();
            var across = new Vector2(chamber.Forward.Y, -chamber.Forward.X);
            for (int i = -2; i <= 2; i++)
            {
                for (int k = -1; k <= 1; k++) points.Add(chamber.Centre + chamber.Forward * (chamber.Length * 0.25f * i) + across * (chamber.Width * 0.5f * k));
            }

            RoundaboutCaverns.CavernGround g = RoundaboutCaverns.Look(points, chamber, chamber, chamber.Width, ground ?? GroundModel.Current, surface, water, rates, rules);
            weakest = g.Weakest;
            return chamber.Kind == ChamberKind.Box || g.Rock
                ? null
                // TRANSLATORS: why a railway crossover cavern between two tunnel bores cannot be built here
                : Translations.Mark("The ground here does not hold a cavern this wide. Try where there is more rock over the tunnel.");
        }

        /// <summary>What the chamber of <see cref="Chamber"/> adds to its tunnel: the ground between and round the bores it takes the place of, and its fit-out.</summary>
        public static ChamberPrice Price(in JunctionChamber chamber, in TunnelSection bores, DigClass ground, float floorDepth, DigRates rates = null, TunnelRules rules = null) =>
            chamber.Exists
                ? TunnelJunctions.PriceOf(chamber, chamber.Length * Math.Max(0f, chamber.Width - bores.OuterWidth * bores.Bores), bores.OuterWidth, ground, floorDepth, rates, rules)
                : default;
    }
}
