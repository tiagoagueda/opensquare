using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;

namespace OpenSquare.Simulation.Underground
{
    // The contact wire of a built railway tunnel against the trains its line is for (#1757): how high it hangs, and
    // whether the bore, which a tunnel keeps as it was dug, has the room for that.
    public static partial class UndergroundTunnels
    {
        /// <summary>
        /// Whether a built tunnel's bores were dug for the tallest train of their line
        /// (<see cref="TunnelOverheads.TallestTrain(CrossSection, float, Core.Rail.RailRules)"/>): every one dug for a design of
        /// its overhead line since bores are sized by the loading gauge (#1763). One that stays as it was dug by the rule of
        /// before (<see cref="TunnelDugBore.Pinned"/>) is not, nor one dug without such a design: its line had no wires then.
        /// </summary>
        static bool DugForTallest(in RoadTunnel how) => !how.Dug.Pinned && how.OverheadBore != TunnelOverhead.Unchosen;

        /// <summary>
        /// The height of the car shuttles a built tunnel's bores are for, metres; 0 where they are for a loading
        /// gauge's trains alone (<see cref="TunnelFittings.WideShuttles"/>).
        /// </summary>
        static float ShuttleHeight(CrossSection section, in RoadTunnel how) => WideOf(section, how.Fittings) ? TunnelRules.Current.WideShuttleHeight : 0f;

        /// <summary>The tallest train a built tunnel's line is for now, metres above the rails; 0 where none counts (a tram's line, a metro's, a street).</summary>
        public static float TallestTrain(CrossSection section, in RoadTunnel how) => TunnelOverheads.TallestTrain(section, ShuttleHeight(section, how));

        /// <summary>
        /// A built tunnel segment's line as its bores were dug for it: its wires, voltage and speed, and the tallest
        /// train the bores were dug for (<see cref="OverheadLine.Tallest"/>, 0 where they were dug before that counted).
        /// What a design needs and what the bore has are judged by it (<see cref="TunnelOverheads.Fits"/>).
        /// </summary>
        public static OverheadLine DugLine(CrossSection section, in RoadTunnel how)
        {
            OverheadLine line = TunnelOverheads.Line(section);
            if (line.Wired && !line.Street && DugForTallest(how)) line.Tallest = TallestTrain(section, how);
            return line;
        }

        /// <summary>
        /// How high the contact wire of a built railway tunnel hangs, metres above the rails
        /// (<see cref="TunnelOverheads.Hung"/>): clear of the tallest train of its line where the bore has the room for
        /// that under the design fitted, else where it hung when the tunnel was dug, as in every tunnel from an older
        /// save (<see cref="TunnelDugBore.Pinned"/>), and <paramref name="tooLow"/> says so. <paramref name="tallest"/> is that train's height, 0 where none counts.
        /// </summary>
        public static float WireHeight(CrossSection section, in RoadTunnel how, out float tallest, out bool tooLow)
        {
            tallest = TallestTrain(section, how);
            return TunnelOverheads.Hung(how.Overhead, how.OverheadBore, DugLine(section, how), tallest, out tooLow, stays: how.Dug.Pinned);
        }
    }
}
