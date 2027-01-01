using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a freight terminal's card (#1363, <see cref="FreightTerminalInspector"/>), an old yard's convert button and the
    /// <c>freight</c> console command say, Unity-free so it can be tested. The texts are translated already.
    /// </summary>
    public static class FreightTerminalFacts
    {
        /// <summary>A class of goods by the store or place that keeps it.</summary>
        public static string GlyphOf(StockClass stock) => stock switch
        {
            StockClass.Box => FreightGlyphs.Of(FreightStorageKind.ContainerStack),
            StockClass.General => FreightGlyphs.Of(FreightStorageKind.Shed),
            StockClass.Chilled => FreightGlyphs.Of(PlaceFlags.Reefer),
            StockClass.Bulk => FreightGlyphs.Of(FreightStorageKind.Stockpile),
            StockClass.Oil => FreightGlyphs.Of(FreightStorageKind.Tank),
            StockClass.Chemicals => FreightGlyphs.Of(LoadingPlaceKind.TankRack),
            StockClass.FoodLiquid => FreightGlyphs.Of(PlaceFlags.FoodGrade),
            StockClass.Gas => FreightGlyphs.Of(FreightStorageKind.GasTank),
            StockClass.Vehicles => FreightGlyphs.Of(FreightStorageKind.CarPark),
            StockClass.Timber => FreightGlyphs.Of(FreightStorageKind.LogDeck),
            StockClass.Livestock => FreightGlyphs.Of(FreightStorageKind.Pen),
            StockClass.Trailer => FreightGlyphs.Of(FreightStorageKind.TrailerPark),
            StockClass.Parcels => FreightGlyphs.Of(LoadingPlaceKind.ParcelPlatform),
            _ => string.Empty,
        };

        static string Tonnes(long kg) => DisplayUnits.Mass(kg / 1_000.0);

        /// <summary>How full a class's room is, 0 to 1; anything over a cap of nothing is full.</summary>
        public static float ShareOf(in TerminalUse use) => use.CapKg > 0 ? (float)Math.Min(1.0, use.Kg / (double)use.CapKg) : use.Kg > 0 || use.SharedCapKg > 0 ? 1f : 0f;

        /// <summary>Whether more lies there than it keeps: what an old yard had when it was converted, or a store pulled down.</summary>
        public static bool Over(in TerminalUse use) => use.Kg > use.CapKg;

        /// <summary>Whether the stores the class shares with another (general and chilled goods in one shed) are full, whichever fills them: it takes no more of either.</summary>
        public static bool FullShared(in TerminalUse use) => use.SharedCapKg > 0 && use.CapKg - use.Kg < TerminalRooms.LeastRoomKg;

        /// <summary>A class of goods at a terminal: what lies there, the most it keeps, and what is on its way.</summary>
        public static string Use(in TerminalUse use)
        {
            string name = Translations.T(StockClasses.Name(use.Stock));
            // TRANSLATORS: On a railway goods terminal's card. {0} is a kind of goods (Containers, Bulk goods...), {1} the weight that lies there and {2} the most there is room for.
            string text = Translations.T("{0}: {1} of {2}", name, Tonnes(use.Kg), Tonnes(use.CapKg));
            // TRANSLATORS: On a railway goods terminal's card, under "0 t of 36,720 t": why the room is larger than its stores. Time in the city runs much faster than the trains. {0} is how many times; {1} is a weight, what fits in the stores at once.
            if (use.Turns > 1 && use.CapKg > 0) text += "\n" + Translations.N(use.Turns, "Its stores keep {1} at once, filled up to {0} time while a train is on its way", "Its stores keep {1} at once, filled up to {0} times while a train is on its way", Tonnes(use.CapKg / use.Turns));
            // TRANSLATORS: On a railway goods terminal's card, after the weight that lies there. {0} is a weight of goods on lorries and trains to it.
            if (use.OnTheWayKg > 0) text += "\n" + Translations.T("{0} on the way", Tonnes(use.OnTheWayKg));
            // TRANSLATORS: On a railway goods terminal's card: more goods lie there than it has room for, so it takes no more until trains or lorries have fetched some.
            if (Over(use)) text += "\n" + Translations.T("More than there is room for: it takes no more until some has gone");
            // TRANSLATORS: On a railway goods terminal's card: its sheds, where general goods and chilled goods lie side by side, have no room left.
            else if (FullShared(use)) text += "\n" + Translations.T("Full: general and chilled goods share the sheds, and it takes no more until some has gone");
            return text;
        }

        /// <summary>How much of a platform a parcel place has.</summary>
        public static string Stretch(float metres) =>
            // TRANSLATORS: On the card of a railway terminal where parcels are loaded at a station platform. {0} is a length, such as "120 m".
            Translations.T("Parcels on {0} of the platform", DisplayUnits.Length(metres));

        /// <summary>The passenger lines that stop at the same platform, by number.</summary>
        public static string SharedTrack(IReadOnlyList<int> lines) =>
            // TRANSLATORS: On the card of a railway terminal where parcels are loaded at a station platform. {0} is the number of lines (not shown), {1} their numbers, such as "3 and 7"
            Translations.N(lines.Count, "Line {1} stops at the same platform: its trains wait while parcels are loaded", "Lines {1} stop at the same platform: their trains wait while parcels are loaded", LineCalls.NumberList(lines));

        /// <summary>Why a class its places work does not move: nothing hauls it.</summary>
        public static string NoWagon(StockClass stock) =>
            // TRANSLATORS: On a railway goods terminal's card. {0} is a kind of goods (Containers, Timber...): no wagon for them exists yet or runs on the terminal's track.
            Translations.T("{0}: no wagon for them on this track", Translations.T(StockClasses.Name(stock)));

        /// <summary>The same at a terminal: nothing hauls it, or its wagons are too long for the terminal's short track (#1364).</summary>
        public static string NoWagon(TerminalModel work, StockClass stock) => !work.IsTooLong(stock) ? NoWagon(stock) : TooLong(Translations.T(StockClasses.Name(stock)));

        /// <summary>Why goods, a class or a list of them, do not go by a terminal's trains: its track is too short for their wagons.</summary>
        public static string TooLong(string goods) =>
            // TRANSLATORS: On the card of a railway goods terminal or a firm's own siding. {0} is a kind of goods (Containers, Timber...) or a list of dangerous goods, such as "Fuel (UN 1203)": the track is so short that no train with a wagon for them fits, so they go by road.
            Translations.T("{0}: the track is too short for a train with their wagons", goods);

        /// <summary>The classes a terminal's places work but no wagon carries.</summary>
        public static List<StockClass> WithoutWagon(TerminalModel work)
        {
            var list = new List<StockClass>();
            for (StockClass s = StockClass.Box; StockClasses.IsValid(s); s++)
            {
                if (!work.HasWagon(s) && (work.KgPerHour(s, true, 0) > 0 || work.KgPerHour(s, false, 0) > 0)) list.Add(s);
            }

            return list;
        }

        /// <summary>
        /// Why live animals (#1365) do not go by train from a terminal where one might expect it, that has a goods dock, a
        /// livestock ramp or pens: what is missing there. Null where they do, where only a wagon is missing
        /// (<see cref="NoWagon"/>), and at any other terminal.
        /// </summary>
        public static string NoLivestock(TerminalModel work)
        {
            if (work == null || work.Parcels) return null;
            bool dock = false, ramp = false, pens = work.HasPens;
            foreach (TerminalPlace p in work.Places)
            {
                dock |= p.Kind == LoadingPlaceKind.GoodsDockRail && p.Positions > 0;
                ramp |= p.Kind == LoadingPlaceKind.LivestockRamp && p.Positions > 0;
            }

            if (ramp && pens) return null;
            // TRANSLATORS: On a railway goods terminal's card: why live animals do not go by train from there.
            if (ramp) return Translations.T("Live animals go by road: there are no pens here for them to wait in");
            // TRANSLATORS: On a railway goods terminal's card: why live animals do not go by train from there. The livestock ramp is a loading place beside the track.
            if (pens) return Translations.T("Live animals go by road: there is no livestock ramp here to load them");
            // TRANSLATORS: On a railway goods terminal's card: why live animals do not go by train from there. The livestock ramp is a loading place beside the track.
            return dock ? Translations.T("Live animals go by road: they need a livestock ramp and pens, not a goods dock") : null;
        }

        /// <summary>Whether a firm sends or receives live animals, so that <see cref="NoLivestock"/> matters at its siding.</summary>
        public static bool TradesLivestock(IndustryDef industry, IReadOnlyList<GoodDef> goods)
        {
            bool Animals(int good) => goods != null && good >= 0 && good < goods.Count && goods[good].Cargo == CargoClass.Livestock;
            return industry != null && (industry.Inputs.Any(r => Animals(r.Good)) || industry.Outputs.Any(r => Animals(r.Good)) || industry.Sells.Any(Animals));
        }

        /// <summary>The hours the card offers, each with its days: the usual ones, the same every day, and round the clock.</summary>
        public static readonly OpeningHours[] Hours =
        {
            TerminalBudget.DefaultHours, new OpeningHours(TerminalBudget.DefaultHours.OpenMinute, TerminalBudget.DefaultHours.CloseMinute, OpeningHours.EveryDay), OpeningHours.Always,
        };

        public static bool Same(in OpeningHours a, in OpeningHours b) => a.OpenMinute == b.OpenMinute && a.CloseMinute == b.CloseMinute && a.Days == b.Days;

        /// <summary>A connection by name, with what choosing it costs where that is not nothing.</summary>
        public static string Connection(YardConnection connection, long cents)
        {
            string name = connection == YardConnection.Signalled
                // TRANSLATORS: A choice on a railway goods terminal's card: the points where its track leaves the line are worked by the signaller, with signals, so trains leave the line quickly.
                ? Translations.T("Points and signals worked by the signaller")
                // TRANSLATORS: A choice on a railway goods terminal's card: the train's crew works the points where the terminal's track leaves the line by hand, from a "ground frame", and holds up the line meanwhile.
                : Translations.T("Points worked by hand: each train holds up the line while its crew does");
            return cents > 0 ? name + "\n" + MunicipalBudget.Money(cents) : name;
        }

        /// <summary>
        /// The old yard called by <paramref name="number"/> in the console, from 1, its place among all of them
        /// (<paramref name="yards"/>, in persistent-id order, the converted ones too, so that converting one changes no other's
        /// number). -1 for none.
        /// </summary>
        public static int YardAt(IReadOnlyList<bool> yards, int number) => number >= 1 && number <= yards.Count && yards[number - 1] ? number - 1 : -1;

        /// <summary>What a terminal holds, a line for each class, for the console.</summary>
        public static string StockLines(IReadOnlyList<TerminalUse> uses) =>
            uses.Count == 0
                // TRANSLATORS: console answer of the freight stock command for a goods terminal without any place or store yet.
                ? Translations.T("It keeps no goods.")
                : string.Join("\n", uses.Select(u => "  " + Use(u).Replace("\n", " · ")));

        /// <summary>The goods an old yard takes and the terminal would not, for its convert preview; null when it goes on with all of them.</summary>
        public static string Stops(IReadOnlyList<string> goodNames) =>
            goodNames.Count == 0 ? null
                // TRANSLATORS: On an old freight yard's card, before the player rebuilds it as a goods terminal. {0} is a list of goods it will no longer take.
                : Translations.T("No longer taken there: {0}", string.Join(", ", goodNames));

        /// <summary>The upkeep before and after, for the convert preview.</summary>
        public static string Bill(long beforeCents, long afterCents) =>
            // TRANSLATORS: On an old freight yard's card, before the player rebuilds it as a goods terminal: what it costs the city a year. {0} is the money now, {1} the money afterwards.
            Translations.T("Upkeep a year: {0} now, {1} after", MunicipalBudget.Money(beforeCents), MunicipalBudget.Money(afterCents));
    }
}
