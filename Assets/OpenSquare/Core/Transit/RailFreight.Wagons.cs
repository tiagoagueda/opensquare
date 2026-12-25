using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Transit
{
    public sealed partial class RailFreightBook
    {
        /// <summary>
        /// Loads an old yard's train with goods of one cargo (<paramref name="only"/>; null: any), by its real wagons: they say how
        /// far explosives can be kept from what burns (<see cref="TrainFormation"/>). Without explosives it is filled by weight.
        /// </summary>
        public long Load(int line, int run, long stopKey, ulong now, long capacityKg, CargoClass? only, int wagons, long wagonKg, int wagonAxles, float wagonMetres) =>
            Load(line, run, stopKey, now, capacityKg, only, StockClass.None, wagons, wagonKg, wagonAxles, wagonMetres);
    }
}
