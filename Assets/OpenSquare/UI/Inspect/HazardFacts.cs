using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// What the cards and the <c>freight zones</c> console command say of dangerous goods, racks and tanks (#1363): the UN
    /// classes, what a place takes and turns away, and why, and dangerous loads on the way. Unity-free so it can be tested. The
    /// texts are translated already.
    /// </summary>
    public static class HazardFacts
    {
        /// <summary>The classes of a set, in the table's order.</summary>
        public static List<UnClass> In(uint set)
        {
            var list = new List<UnClass>();
            for (UnClass c = UnClass.C11; c <= UnClass.C9; c++)
            {
                if (UnClassSet.Has(set, c)) list.Add(c);
            }

            return list;
        }

        /// <summary>What a class is; empty for none.</summary>
        public static string ClassName(UnClass c) => c switch
        {
            // TRANSLATORS: Class 1.1 of dangerous goods in the UN's list: explosives that can go off all together.
            UnClass.C11 => Translations.T("explosives that go off all at once"),
            // TRANSLATORS: Class 1.2 of dangerous goods in the UN's list: explosives that throw pieces around.
            UnClass.C12 => Translations.T("explosives that throw pieces far"),
            // TRANSLATORS: Class 1.3 of dangerous goods in the UN's list: explosives whose main danger is fire.
            UnClass.C13 => Translations.T("explosives that burn fiercely"),
            // TRANSLATORS: Class 1.4 of dangerous goods in the UN's list: explosives of little danger, such as small fireworks.
            UnClass.C14 => Translations.T("explosives of little danger"),
            // TRANSLATORS: Class 1.5 of dangerous goods in the UN's list: strong explosives that are hard to set off.
            UnClass.C15 => Translations.T("explosives that are hard to set off"),
            // TRANSLATORS: Class 1.6 of dangerous goods in the UN's list: explosives that are extremely hard to set off.
            UnClass.C16 => Translations.T("explosives that hardly ever go off by accident"),
            // TRANSLATORS: Class 2.1 of dangerous goods in the UN's list.
            UnClass.C21 => Translations.T("flammable gases"),
            // TRANSLATORS: Class 2.2 of dangerous goods in the UN's list: gases that are neither flammable nor toxic.
            UnClass.C22 => Translations.T("gases that neither burn nor poison"),
            // TRANSLATORS: Class 2.3 of dangerous goods in the UN's list.
            UnClass.C23 => Translations.T("toxic gases"),
            // TRANSLATORS: Class 3 of dangerous goods in the UN's list.
            UnClass.C3 => Translations.T("flammable liquids"),
            // TRANSLATORS: Class 4.1 of dangerous goods in the UN's list.
            UnClass.C41 => Translations.T("flammable solids"),
            // TRANSLATORS: Class 4.2 of dangerous goods in the UN's list: goods that can catch fire by themselves.
            UnClass.C42 => Translations.T("goods that can catch fire by themselves"),
            // TRANSLATORS: Class 4.3 of dangerous goods in the UN's list: goods that give off flammable gas when they get wet.
            UnClass.C43 => Translations.T("goods that give off flammable gas when wet"),
            // TRANSLATORS: Class 5.1 of dangerous goods in the UN's list: goods that make other things burn harder.
            UnClass.C51 => Translations.T("goods that feed a fire"),
            // TRANSLATORS: Class 5.2 of dangerous goods in the UN's list.
            UnClass.C52 => Translations.T("organic peroxides"),
            // TRANSLATORS: Class 6.1 of dangerous goods in the UN's list.
            UnClass.C61 => Translations.T("toxic goods"),
            // TRANSLATORS: Class 6.2 of dangerous goods in the UN's list.
            UnClass.C62 => Translations.T("infectious goods"),
            // TRANSLATORS: Class 7 of dangerous goods in the UN's list.
            UnClass.C7 => Translations.T("radioactive goods"),
            // TRANSLATORS: Class 8 of dangerous goods in the UN's list.
            UnClass.C8 => Translations.T("corrosive goods"),
            // TRANSLATORS: Class 9 of dangerous goods in the UN's list: what is dangerous in another way.
            UnClass.C9 => Translations.T("other dangerous goods"),
            _ => string.Empty,
        };

        // TRANSLATORS: A class of dangerous goods, as its sign on lorries and wagons has it. {0} is its number, such as 2.1; {1} what it is, such as "flammable gases".
        public static string Class(UnClass c) => Translations.T("Class {0}: {1}", Segregation.Text(c), ClassName(c));

        static string NameOf(GoodDef good) => Translations.T(good.Name ?? good.Id);

        static string Names(IEnumerable<GoodDef> goods) => string.Join(", ", goods.Select(NameOf));

        // With its number in the UN's list, where it has one.
        static string Numbered(GoodDef good) => good.UnNumber > 0
            // TRANSLATORS: Dangerous goods with their number in the UN's list. {0} is their name, such as "Fuel"; {1} the number, written with four digits after "UN" on lorries and wagons.
            ? Translations.T("{0} (UN {1})", NameOf(good), good.UnNumber.ToString("0000", Translations.Culture))
            : NameOf(good);

        /// <summary>The placard of one class a place takes: what it is, which goods that are, and how far it keeps from others.</summary>
        public static string Placard(UnClass c, IReadOnlyList<GoodDef> taken)
        {
            string text = Class(c);
            List<GoodDef> its = taken == null ? new List<GoodDef>() : taken.Where(g => UnClassSet.Has(g.UnClasses, c)).ToList();
            if (its.Count > 0) text += "\n" + string.Join(", ", its.Select(Numbered));
            string far = Farther(c);
            return far == null ? text : text + "\n" + far;
        }

        /// <summary>The distances every place and store of dangerous goods keeps.</summary>
        public static string Distances()
        {
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            // TRANSLATORS: On the card of a railway goods terminal, for a place with dangerous goods. {0} and {1} are lengths with their units: the room it should have around it, and the least it must have.
            return Translations.T("It should stand {0} from buildings, public roads and other goods, and never nearer than {1}", DisplayUnits.StripWidth(Math.Max(zone.Preferred, zone.Hard)), DisplayUnits.StripWidth(zone.Hard));
        }

        // The classes one keeps farther from than its zone; null for none.
        static string Farther(UnClass c)
        {
            float zone = Math.Max(FreightPlaceRules.Current.DangerousZone.Preferred, FreightPlaceRules.Current.DangerousZone.Hard), most = 0f;
            var others = new List<string>();
            for (UnClass o = UnClass.C11; o <= UnClass.C9; o++)
            {
                float metres = Segregation.Metres(c, o);
                if (metres <= zone) continue;
                most = Math.Max(most, metres);
                others.Add(Segregation.Text(o));
            }

            // TRANSLATORS: On the card of a railway goods terminal, for a class of dangerous goods. {0} is a length with its unit; {1} a list of classes in the UN's list, such as "1.1, 1.2, 1.5".
            return others.Count == 0 ? null : Translations.T("{0} from goods of class {1}", DisplayUnits.StripWidth(most), string.Join(", ", others));
        }

        // ---- what a part takes ------------------------------------------------------------------

        /// <summary>What a rack or a tank is built for; empty for other parts.</summary>
        public static string Product(TankProduct product) => product switch
        {
            // TRANSLATORS: What a tank, or a rack for tank wagons, is for: oil and fuel.
            TankProduct.Oil => Translations.T("For oil and fuel"),
            // TRANSLATORS: What a tank, or a rack for tank wagons, is for: chemicals.
            TankProduct.Chemicals => Translations.T("For chemicals"),
            // TRANSLATORS: What a tank, or a rack for tank wagons, is for: liquids that are food, such as milk.
            TankProduct.Food => Translations.T("For milk and other food"),
            // TRANSLATORS: What a tank, or a rack for tank wagons, is for: gas made liquid by cold or pressure.
            TankProduct.Gas => Translations.T("For liquefied gas"),
            _ => string.Empty,
        };

        /// <summary>The picture of a product, as the tools show it.</summary>
        public static string GlyphOf(TankProduct product) => product switch
        {
            TankProduct.Oil => "droplet",
            TankProduct.Chemicals => "flask-conical",
            TankProduct.Food => "milk",
            TankProduct.Gas => FreightGlyphs.Of(FreightStorageKind.GasTank),
            _ => string.Empty,
        };

        /// <summary>
        /// The goods a place takes, in the catalogue's order. Of its terminal, when given: at one for parcels what goes as
        /// parcels; at a lorry dock the loose goods the terminal takes, for the dock itself needs no mark; and nothing that
        /// every store there turns away (<see cref="NoStore"/>).
        /// </summary>
        public static List<GoodDef> TakenBy(in TerminalPlace place, IReadOnlyList<GoodDef> goods, TerminalModel terminal = null)
        {
            if (terminal != null && terminal.Parcels) return place.Kind is LoadingPlaceKind.ParcelPlatform or LoadingPlaceKind.GoodsDockRoad ? Of(goods, g => ParcelTraffic.ShareBp(g) > 0) : new List<GoodDef>();
            if (terminal != null && place.Kind == LoadingPlaceKind.GoodsDockRoad) return Of(goods, g => Loose(terminal, g));
            if (terminal != null)
            {
                TerminalPlace at = place;
                return TakenBy(place, goods).FindAll(g => !terminal.LacksStoreFor(at, g));
            }

            PlaceRule rule = FreightPlaceRules.Current.Of(place.Kind);
            PlaceFlags flags = place.Flags;
            TankProduct product = place.Product;
            return Of(goods, g => rule != null && rule.Takes(g, flags, product));
        }

        // Whether a terminal takes a good loose, as lorries are loaded with it at a dock.
        static bool Loose(TerminalModel terminal, GoodDef g) =>
            StockClasses.Of(g, false) is StockClass s && (s == StockClass.General || s == StockClass.Chilled) && (terminal.TakesAs(g, s, FreightDirection.Export) || terminal.TakesAs(g, s, FreightDirection.Import));

        /// <summary>The goods a store keeps, with its marks; at a parcel terminal (<paramref name="parcels"/>) the ones that go as parcels.</summary>
        public static List<GoodDef> TakenBy(in TerminalStore store, IReadOnlyList<GoodDef> goods, bool parcels = false)
        {
            if (parcels) return store.Kind == FreightStorageKind.Shed ? Of(goods, g => ParcelTraffic.ShareBp(g) > 0) : new List<GoodDef>();
            FreightStorageKind kind = store.Kind;
            PlaceFlags flags = store.Flags;
            TankProduct product = store.Product;
            return Of(goods, g => Keeps(kind, product, g) && Marked(kind, flags, g));
        }

        static List<GoodDef> Of(IReadOnlyList<GoodDef> goods, Func<GoodDef, bool> takes) =>
            goods == null ? new List<GoodDef>() : goods.Where(g => !g.IsService && takes(g)).ToList();

        static bool Keeps(FreightStorageKind kind, TankProduct product, GoodDef g) =>
            FreightStorageKinds.Keeps(kind, product, StockClasses.Of(g, false)) || (g.Containerised && (kind == FreightStorageKind.ContainerStack || kind == FreightStorageKind.TrailerPark));

        static bool Tank(FreightStorageKind kind) => kind == FreightStorageKind.Tank || kind == FreightStorageKind.GasTank;

        static bool Marked(FreightStorageKind kind, PlaceFlags flags, GoodDef g) =>
            (Tank(kind) || !g.IsDangerous || (flags & PlaceFlags.DangerousGoods) != 0) && (g.Cargo != CargoClass.Refrigerated || (flags & PlaceFlags.Reefer) != 0);

        /// <summary>What a picked place takes: for a rack its product, how much it works, and the goods.</summary>
        public static string Takes(in TerminalPlace place, IReadOnlyList<GoodDef> goods, TerminalModel terminal = null)
        {
            var lines = new List<string>();
            if (place.Product != TankProduct.None) lines.Add(Product(place.Product));
            if (place.Kind == LoadingPlaceKind.TankRack || place.Kind == LoadingPlaceKind.GasRack)
            {
                // TRANSLATORS: On the card of a railway goods terminal, for a rack with hoses. {0} is how many tank wagons it fills or empties at the same time.
                lines.Add(Translations.N(place.Positions, "{0} wagon at once", "{0} wagons at once"));
                PlaceRule rule = FreightPlaceRules.Current.Of(place.Kind);
                long kg = (long)(rule?.KgPerHour(true, place.Product) ?? 0) * Math.Max(0, place.Positions);
                // TRANSLATORS: On the card of a railway goods terminal, for a rack with hoses for tank wagons. {0} is a weight.
                if (kg > 0) lines.Add(Translations.T("Up to {0} an hour", DisplayUnits.Mass(kg / 1_000.0)));
            }

            AddTaken(lines, TakenBy(place, goods, terminal));
            return string.Join("\n", lines);
        }

        /// <summary>What a picked store keeps: how much, for a tank its product, the goods, and those of them at the terminal now.</summary>
        public static string Takes(in TerminalStore store, IReadOnlyList<GoodDef> goods, IReadOnlyList<(GoodDef good, long kg)> there, bool parcels = false)
        {
            var lines = new List<string>();
            if (store.Product != TankProduct.None) lines.Add(Product(store.Product));
            // TRANSLATORS: On the card of a railway goods terminal, for a tank or another store. {0} is the weight of goods it has room for.
            if (store.CapKg > 0) lines.Add(Translations.T("Room for {0}", DisplayUnits.Mass(store.CapKg / 1_000.0)));
            List<GoodDef> kept = TakenBy(store, goods, parcels);
            AddTaken(lines, kept);
            // All stores of a sort share what lies there, so this is the terminal's, not one tank's.
            List<string> now = there == null ? new List<string>() : there.Where(t => kept.Contains(t.good)).Select(t => Amount(t.good, t.kg)).ToList();
            // TRANSLATORS: On the card of a railway goods terminal, for a tank or another store. {0} is a list of goods with their weights, such as "Fuel: 240 t".
            if (now.Count > 0) lines.Add(Translations.T("At the terminal now: {0}", string.Join(", ", now)));
            return string.Join("\n", lines);
        }

        static void AddTaken(List<string> lines, List<GoodDef> taken)
        {
            // TRANSLATORS: On the card of a railway goods terminal, for one of its places or stores. {0} is a list of goods.
            if (taken.Count > 0) lines.Add(Translations.T("Takes: {0}", Names(taken)));
        }

        /// <summary>The goods a place would take but every store for them at its terminal turns away for want of a mark; null for none.</summary>
        public static string NoStore(in TerminalPlace place, IReadOnlyList<GoodDef> goods, TerminalModel terminal)
        {
            TerminalPlace at = place;
            List<GoodDef> lacking = terminal.Parcels ? new List<GoodDef>() : Of(goods, g => terminal.LacksStoreFor(at, g));
            // TRANSLATORS: On the card of a railway goods terminal, for a ramp where animals are loaded. {0} is a list of goods.
            if (place.Kind == LoadingPlaceKind.LivestockRamp && lacking.Count > 0) return Translations.T("Not taken: {0}. There are no pens here for them to wait in", Names(lacking));
            // TRANSLATORS: On the card of a railway goods terminal, for a place whose goods the terminal has nowhere to keep. {0} is a list of goods. The marks are the switches "Takes dangerous goods" and "Takes chilled goods".
            return lacking.Count == 0 ? null : Translations.T("Not taken: {0}. The stores for them here do not have the marks they need", Names(lacking));
        }

        /// <summary>
        /// What a place turns away that its machines could handle or that is of its sort, each with its reason and picture;
        /// nothing at a parcel terminal or a lorry dock, where marks change nothing.
        /// </summary>
        public static List<(string glyph, string text)> Refused(in TerminalPlace place, IReadOnlyList<GoodDef> goods, bool parcels = false)
        {
            var list = new List<(string, string)>();
            if (parcels || place.Kind == LoadingPlaceKind.GoodsDockRoad) return list;
            if (place.Kind == LoadingPlaceKind.TankRack || place.Kind == LoadingPlaceKind.GasRack)
            {
                OtherProducts(place.Product, goods, list);
                return list;
            }

            PlaceRule rule = FreightPlaceRules.Current.Of(place.Kind);
            if (rule == null) return list;
            PlaceFlags flags = place.Flags;
            TankProduct product = place.Product;
            // One mark at a time, so that dangerous goods that are chilled are said once for each they lack.
            Lacks(PlaceFlags.DangerousGoods, FreightPlaceRules.Current.FlagsOf(place.Kind), flags, Of(goods, g => g.IsDangerous && rule.Takes(g, flags | PlaceFlags.DangerousGoods | PlaceFlags.Reefer, product)), list);
            Lacks(PlaceFlags.Reefer, FreightPlaceRules.Current.FlagsOf(place.Kind), flags, Of(goods, g => g.Cargo == CargoClass.Refrigerated && rule.Takes(g, flags | PlaceFlags.DangerousGoods | PlaceFlags.Reefer, product)), list);
            if (place.Kind == LoadingPlaceKind.GoodsDockRail)
            {
                List<GoodDef> animals = Of(goods, g => g.Cargo == CargoClass.Livestock);
                // TRANSLATORS: On the card of a railway goods terminal, for a dock where goods on pallets are loaded. {0} is a list of goods that are live animals.
                if (animals.Count > 0) list.Add((FreightGlyphs.Of(FreightStorageKind.Pen), Translations.T("Not taken: {0}. Animals need a livestock ramp and pens", Names(animals))));
            }

            return list;
        }

        /// <summary>The same for a store; nothing at a parcel terminal, where marks change nothing.</summary>
        public static List<(string glyph, string text)> Refused(in TerminalStore store, IReadOnlyList<GoodDef> goods, bool parcels = false)
        {
            var list = new List<(string, string)>();
            if (parcels) return list;
            if (Tank(store.Kind))
            {
                OtherProducts(store.Product, goods, list);
                return list;
            }

            FreightStorageKind kind = store.Kind;
            TankProduct product = store.Product;
            Lacks(PlaceFlags.DangerousGoods, FreightPlaceRules.Current.FlagsOf(kind), store.Flags, Of(goods, g => g.IsDangerous && Keeps(kind, product, g)), list);
            Lacks(PlaceFlags.Reefer, FreightPlaceRules.Current.FlagsOf(kind), store.Flags, Of(goods, g => g.Cargo == CargoClass.Refrigerated && Keeps(kind, product, g)), list);
            return list;
        }

        // Other liquids and gases: a tank or a rack is for one sort.
        static void OtherProducts(TankProduct product, IReadOnlyList<GoodDef> goods, List<(string, string)> into)
        {
            List<GoodDef> others = Of(goods, g => StockClasses.ProductOf(StockClasses.Of(g, false)) is TankProduct p && p != TankProduct.None && p != product);
            if (others.Count == 0) return;
            // TRANSLATORS: On the card of a railway goods terminal, for a tank or a rack for tank wagons. {0} is a list of goods.
            into.Add((string.Empty, Translations.T("Not taken: {0}. It is built for one sort of goods, which never share pipes", Names(others))));
        }

        static void Lacks(PlaceFlags flag, PlaceFlags offered, PlaceFlags has, List<GoodDef> goods, List<(string, string)> into)
        {
            if ((has & flag) != 0) return;
            bool can = (offered & flag) != 0, dangerous = flag == PlaceFlags.DangerousGoods;
            if (!can && goods.Count == 0) return;
            string text = dangerous
                ? can
                    // TRANSLATORS: On the card of a railway goods terminal, for a place or store without the mark that the switch "Takes dangerous goods" gives it, as it was built or since.
                    ? Translations.T("No dangerous goods: it does not have the mark for them")
                    // TRANSLATORS: On the card of a railway goods terminal, for a kind of place or store that never takes dangerous goods.
                    : Translations.T("No dangerous goods: places like this never take them")
                : can
                    // TRANSLATORS: On the card of a railway goods terminal, for a place or store built without the switch "Takes chilled goods".
                    ? Translations.T("No chilled goods: it was built without sockets or cold rooms for them")
                    // TRANSLATORS: On the card of a railway goods terminal, for a kind of place or store that never takes chilled goods.
                    : Translations.T("No chilled goods: places like this never take them");
            into.Add((FreightGlyphs.Of(flag), goods.Count == 0 ? text : text + "\n" + Names(goods)));
        }

        // ---- the rolling road and firms' sidings ------------------------------------------------

        // Which of the marks they need are there, to say what is missing.
        static void RollingRoadMarks(TerminalModel terminal, out bool ramp, out bool park, out bool anyPark)
        {
            ramp = park = anyPark = false;
            foreach (TerminalPlace p in terminal.Places) ramp |= p.Kind == LoadingPlaceKind.RollingRoadRamp && (p.Flags & PlaceFlags.DangerousGoods) != 0;
            foreach (TerminalStore s in terminal.Stores)
            {
                if (s.Kind != FreightStorageKind.LorryPark || s.Bays <= 0) continue;
                anyPark = true;
                park |= (s.Flags & PlaceFlags.DangerousGoods) != 0;
            }
        }

        /// <summary>Whether lorries with dangerous goods ride a terminal's rolling road, and what is missing.</summary>
        public static string RollingRoad(TerminalModel terminal)
        {
            RollingRoadMarks(terminal, out bool ramp, out bool park, out bool anyPark);
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains.
            if (terminal.RollingRoadTakesDangerous) return Translations.T("Lorries with dangerous goods ride its trains too, but none with explosives");
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains.
            string text = Translations.T("Lorries with dangerous goods go by road");
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, under "Lorries with dangerous goods go by road": why. The mark is the switch "Takes dangerous goods".
            if (!ramp) text += "\n" + Translations.T("Its lorry ramp does not have the mark for dangerous goods");
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, under "Lorries with dangerous goods go by road": why.
            if (!anyPark) text += "\n" + Translations.T("It has no lorry waiting area with the mark for dangerous goods");
            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, under "Lorries with dangerous goods go by road": why. The mark is the switch "Takes dangerous goods".
            else if (!park) text += "\n" + Translations.T("Its lorry waiting area does not have the mark for dangerous goods");
            return text;
        }

        /// <summary>The dangerous goods a firm sends or receives, by whether its siding takes them and why not; null when it has none.</summary>
        /// <param name="all">Whether every one of them goes by train.</param>
        public static string Siding(TerminalModel siding, IndustryDef industry, IReadOnlyList<GoodDef> goods, out bool all)
        {
            all = true;
            if (siding == null || industry == null || goods == null) return null;
            var its = new SortedDictionary<int, GoodRefusal>();
            void Add(int good, FreightDirection direction)
            {
                if (good < 0 || good >= goods.Count || goods[good].IsService || !goods[good].IsDangerous) return;
                GoodRefusal why = siding.WhyNot(goods[good], direction);
                // One way by train is enough; else what comes nearest to it is said.
                if (its.TryGetValue(good, out GoodRefusal before) && (before == GoodRefusal.None || (why != GoodRefusal.None && why < before))) why = before;
                its[good] = why;
            }

            foreach (GoodRate r in industry.Inputs) Add(r.Good, FreightDirection.Import);
            foreach (int good in industry.Sells) Add(good, FreightDirection.Import);
            foreach (GoodRate r in industry.Outputs) Add(r.Good, FreightDirection.Export);
            if (its.Count == 0) return null;
            string List(GoodRefusal why) => string.Join(", ", its.Where(g => g.Value == why).Select(g => Numbered(goods[g.Key])));
            string on = List(GoodRefusal.None), noPlace = List(GoodRefusal.NoPlace), noWagon = List(GoodRefusal.NoWagon), tooLong = List(GoodRefusal.TooLong), noStore = List(GoodRefusal.NoStore);
            all = its.Values.All(why => why == GoodRefusal.None);
            var lines = new List<string>();
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is a list of dangerous goods, such as "Fuel (UN 1203)".
            if (on.Length > 0) lines.Add(Translations.T("Dangerous goods by train: {0}", on));
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is a list of dangerous goods that no place there takes.
            if (noPlace.Length > 0) lines.Add(Translations.T("Dangerous goods by lorry, for no place here takes them: {0}", noPlace));
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is a list of dangerous goods that a place there takes, but for which no wagon runs on this gauge of track.
            if (noWagon.Length > 0) lines.Add(Translations.T("Dangerous goods by lorry, for no wagon on this track carries them: {0}", noWagon));
            if (tooLong.Length > 0) lines.Add(FreightTerminalFacts.TooLong(tooLong));
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is a list of dangerous goods. The marks are the switches "Takes dangerous goods" and "Takes chilled goods".
            if (noStore.Length > 0) lines.Add(Translations.T("Dangerous goods by lorry, for the stores here do not have the marks they need: {0}", noStore));
            return string.Join("\n", lines);
        }

        // ---- dangerous loads --------------------------------------------------------------------

        static string Amount(GoodDef good, long kg) =>
            // TRANSLATORS: Goods and their weight, on a card. {0} is the goods, such as "Fuel"; {1} a weight.
            Translations.T("{0}: {1}", NameOf(good), DisplayUnits.Mass(kg / 1_000.0));

        /// <summary>A dangerous load: the goods, their weight, their number and classes.</summary>
        public static string Load(GoodDef good, long kg)
        {
            string text = Amount(good, kg);
            // TRANSLATORS: Under dangerous goods on a card: their number in the UN's list. {0} is the number.
            if (good.UnNumber > 0) text += "\n" + Translations.T("UN {0}", good.UnNumber.ToString("0000", Translations.Culture));
            foreach (UnClass c in In(good.UnClasses)) text += "\n" + Class(c);
            return text;
        }

        /// <summary>The dangerous goods of a load made of many parts, each once with its weight, in the catalogue's order.</summary>
        public static List<(GoodDef good, long kg)> Dangerous(IEnumerable<(string id, long kg)> load, IReadOnlyList<GoodDef> goods)
        {
            var sums = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach ((string id, long kg) in load)
            {
                if (string.IsNullOrEmpty(id)) continue;
                sums.TryGetValue(id, out long before);
                sums[id] = before + kg;
            }

            var list = new List<(GoodDef, long)>();
            if (goods == null || sums.Count == 0) return list;
            foreach (GoodDef g in goods)
            {
                if (g.IsDangerous && sums.TryGetValue(g.Id, out long kg) && kg > 0) list.Add((g, kg));
            }

            return list;
        }

        /// <summary>Every good that lies at a terminal, whatever it travels as, in the catalogue's order.</summary>
        public static List<(GoodDef good, long kg)> LyingAt(long terminal, TerminalStock stock, IReadOnlyList<GoodDef> goods)
        {
            var list = new List<(GoodDef, long)>();
            if (stock == null || goods == null) return list;
            foreach (GoodDef g in goods)
            {
                if (g.IsService) continue;
                long kg = 0;
                for (StockClass s = StockClass.Box; StockClasses.IsValid(s); s++) kg += stock.Kg(terminal, s, g.Id);
                if (kg > 0) list.Add((g, kg));
            }

            return list;
        }

        // ---- the console ------------------------------------------------------------------------

        /// <summary>A line for each site of dangerous goods: what it is, its classes, where, and the ground it keeps clear; without any, that.</summary>
        /// <param name="name">What a site is; null for one that no terminal has.</param>
        public static string Zones(IReadOnlyList<HazardSite> sites, Func<HazardSite, string> name)
        {
            var lines = new List<string>();
            var said = new HashSet<long>();
            foreach (HazardSite s in sites)
            {
                // A place beside a track that bends is several sites with one id.
                if (s.Classes == 0 || (s.Id != 0 && !said.Add(s.Id))) continue;
                float2 at = s.Footprint.Centre;
                // TRANSLATORS: Console output of freight zones, a line for each place with dangerous goods. {0} is what it is; {1} its classes in the UN's list, such as "2.1, 3"; {2} and {3} where it is on the map, in metres.
                lines.Add(Translations.T("{0} · class {1} · at {2}, {3}", name(s) ?? Elsewhere(s), string.Join(", ", In(s.Classes).Select(Segregation.Text)),
                    DisplayUnits.Number(at.x, "0"), DisplayUnits.Number(at.y, "0")));
            }

            // TRANSLATORS: console answer of the freight zones command when no place in the city has dangerous goods.
            if (lines.Count == 0) return Translations.T("There are no dangerous goods that anything must keep away from.");
            lines.Add(Distances());
            return string.Join("\n", lines);
        }

        static string Elsewhere(in HazardSite s) =>
            // TRANSLATORS: Console output of freight zones: a store of fuel or other dangerous goods that belongs to a port or an airport, not to a railway goods terminal.
            Translations.T("At a port or an airport");
    }
}
