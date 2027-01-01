using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// Which of the lorries and vans that fit a delivery it may be drawn as, by the <c>cargo_kind</c> of their models: a lorry
    /// built for one kind of goods (a tanker, a tipper, a cattle lorry, a car transporter) is drawn with those goods and no
    /// others, and everything else goes in one that shows nothing of its load.
    /// </summary>
    public static class LorryCargo
    {
        /// <summary>Whether a vehicle of this cargo kind may be drawn with any goods: a box, a curtain, a flat bed or a container, or one that names no kind.</summary>
        public static bool TakesAnyGoods(string cargoKind) =>
            string.IsNullOrEmpty(cargoKind) || cargoKind == "general" || cargoKind == "container" || cargoKind == "parcels" || cargoKind == "mail";

        /// <summary>
        /// What a load travels as: by its good where it is known (milk and fuel are both liquids), else by its cargo. A good that
        /// does not go as its own cargo (packed in drums for a plane, #1421) counts as the cargo it goes as.
        /// </summary>
        public static StockClass Of(GoodDef good, CargoClass cargo) =>
            good != null && good.Cargo == cargo ? StockClasses.Of(good, false) : StockClasses.Of(cargo);

        /// <summary>The part of the length on the road a specialised lorry must have to be chosen over a longer one: an articulated lorry's load is not drawn on a small rigid one if there is a better.</summary>
        const double LeastLength = 0.6;

        /// <summary>
        /// Leaves in <paramref name="models"/>, vehicles that fit the road space of a delivery <paramref name="lengthMetres"/> long,
        /// those it may be drawn as with <paramref name="load"/> aboard: the ones built for it where there are any
        /// (<see cref="StockClasses.Fits"/>: a food-grade tank for food liquids and for them alone), of about the right length
        /// where there are any; else those that take any goods; and all as they are when there is neither, for a lorry is drawn as
        /// some lorry. Keeps the order.
        /// </summary>
        public static void Keep<T>(List<T> models, Func<T, AssetDefinition> definitionOf, StockClass load, double lengthMetres)
        {
            if (!TakesAnyGoods(StockClasses.WagonKind(load)) && KeepOnly(models, m => StockClasses.Fits(load, definitionOf(m).Spec)))
            {
                KeepOnly(models, m => definitionOf(m).DepthMetres >= lengthMetres * LeastLength);
                return;
            }

            KeepOnly(models, m => TakesAnyGoods(definitionOf(m).Spec?.CargoKind));
        }

        /// <summary>Leaves those that <paramref name="fit"/>; when none does, all of them. Whether any did.</summary>
        static bool KeepOnly<T>(List<T> models, Predicate<T> fit)
        {
            if (!models.Exists(fit)) return false;
            models.RemoveAll(m => !fit(m));
            return true;
        }
    }
}
