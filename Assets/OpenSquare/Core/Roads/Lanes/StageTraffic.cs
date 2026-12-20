using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Whose movement a player's signal stage lets go (#1296): where tram track runs beside car lanes the
    /// cars' movement from one road to another and the trams' are two. Append only: saved games and
    /// commands hold the numbers.
    /// </summary>
    public enum StageTraffic : byte
    {
        /// <summary>Both at once: plans made before trams were apart (#1296), and wherever only one of them goes that way.</summary>
        All,

        /// <summary>Everyone's but the trams'.</summary>
        Others,

        /// <summary>The trams' only.</summary>
        Trams,
    }

    /// <summary>How a stage's movements are named and shown one by one, cars' and trams' apart (#1296).</summary>
    public static class StageTraffics
    {
        /// <summary>A saved or sent number as a known value (<see cref="StageTraffic.All"/> for any other).</summary>
        public static StageTraffic Known(byte value) => value <= (byte)StageTraffic.Trams ? (StageTraffic)value : StageTraffic.All;

        /// <summary>
        /// How a plan names a movement: the trams' by itself, the cars' apart from it where trams go the same
        /// way too (<paramref name="hasTwin"/>), else whoever goes that way.
        /// </summary>
        public static StageTraffic NameOf(bool tram, bool hasTwin) =>
            tram ? StageTraffic.Trams : hasTwin ? StageTraffic.Others : StageTraffic.All;

        /// <summary>
        /// A stored movement as the junction now shows it, by whether cars (<paramref name="cars"/>) and trams
        /// (<paramref name="trams"/>) go that way: a plan from before #1296 that lets both go becomes one of
        /// each, which the player can then set apart.
        /// </summary>
        public static IEnumerable<StageTraffic> Shown(StageTraffic stored, bool cars, bool trams)
        {
            switch (stored)
            {
                case StageTraffic.Trams:
                    yield return StageTraffic.Trams;
                    break;
                case StageTraffic.Others:
                    yield return cars ? NameOf(false, trams) : StageTraffic.Others;
                    break;
                default:
                    if (cars || !trams) yield return NameOf(false, cars && trams);
                    if (trams) yield return StageTraffic.Trams;
                    break;
            }
        }

        /// <summary>The movement of the other kind with the same arms and turn as movement <paramref name="m"/>: a car's for a tram's, a tram's for a car's; -1 for none, and for crossings.</summary>
        public static int TwinOf(IReadOnlyList<NetMovement> movements, int start, int count, int m)
        {
            NetMovement of = movements[start + m];
            if (of.Type.IsCrossing()) return -1;
            for (int k = 0; k < count; k++)
            {
                NetMovement other = movements[start + k];
                if (other.Tram != of.Tram && other.FromArm == of.FromArm && other.ToArm == of.ToArm && other.Type == of.Type) return k;
            }

            return -1;
        }
    }
}
