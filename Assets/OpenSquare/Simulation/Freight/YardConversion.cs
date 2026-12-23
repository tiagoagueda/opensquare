using System.Collections.Generic;
using OpenSquare.Core.Freight;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Turns an old freight yard into a terminal of parts (#1363), in its place and with its name, train and goods. Not built yet: no yard can be converted.</summary>
    public static class YardConversion
    {
        public static bool CanConvert(EntityManager em, Entity facility) => false;

        /// <summary>The new terminal; <see cref="Entity.Null"/> with the reason when it cannot be converted.</summary>
        public static Entity Convert(EntityManager em, Entity facility, out string reason)
        {
            reason = FreightEditor.NotBuilt;
            return Entity.Null;
        }

        /// <summary>What <see cref="Convert"/> would do; null when it would not.</summary>
        public static ConversionPreview Preview(EntityManager em, Entity facility) => null;
    }

    /// <summary>What a yard's card says before it is converted; <see cref="YardConversion.Convert"/> does exactly this.</summary>
    public sealed class ConversionPreview
    {
        /// <summary>The goods the old yard took and the terminal would not, by id.</summary>
        public readonly List<string> GoodsThatStop = new List<string>();
        public readonly List<(StockClass stock, long capKg)> Caps = new List<(StockClass, long)>();
        public int Trains, Wagons;
        public float Posts;
        public long YearlyBillBefore, YearlyBillAfter;
    }
}
