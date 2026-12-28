using System.Text;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// The words and pictograms of an airport's cargo (issue #1421; docs/AVIATION.md
    /// "Air cargo"), shared by its tools, the airport's card and the console: the rooms,
    /// the kinds of goods, a shed's grades, what holds the cargo back, what a building
    /// lacks, and what the first shed and the first freighter stand change for good.
    /// </summary>
    static class AirCargoText
    {
        /// <summary>A day's mass from whole kilograms.</summary>
        public static string Mass(long kg) => DisplayUnits.Mass(kg / 1_000.0, kg < 10_000 ? "#,0.0" : "#,0");

        /// <summary>A cargo part's name, or a freighter stand's.</summary>
        public static string Part(AirportPart p) => AirportCargo.IsRoom(p.Kind) ? Room(p.Kind) : p.Kind switch
        {
            // TRANSLATORS: A part of an airport: the building where its freight is sorted and kept. Short text: keep the translation short too
            AirportPartKind.CargoShed => Translations.T("cargo shed"),
            // TRANSLATORS: A part of an airport: the hall where a parcel company sorts parcels at night. Short text: keep the translation short too
            AirportPartKind.SortHub => Translations.T("sort hub"),
            // TRANSLATORS: A part of an airport: the building where air mail is sorted. Short text: keep the translation short too
            AirportPartKind.MailCentre => Translations.T("mail centre"),
            // TRANSLATORS: A part of an airport: the doors at the back of a cargo shed where lorries load. Short text: keep the translation short too
            AirportPartKind.TruckDocks => Translations.T("truck docks"),
            // TRANSLATORS: A part of an airport: where lorries wait for a door at the cargo sheds. Short text: keep the translation short too
            AirportPartKind.LorryYard => Translations.T("lorry yard"),
            // TRANSLATORS: A part of an airport: tall racks for freight containers inside a cargo shed. Short text: keep the translation short too
            AirportPartKind.HighBay => Translations.T("high-bay store"),
            // TRANSLATORS: A part of an airport: a parking place for cargo planes only. Short text: keep the translation short too
            _ => Translations.T("freighter stand"),
        };

        public static string Room(AirportPartKind kind) => kind switch
        {
            // TRANSLATORS: A room in an airport's cargo shed, for fresh goods and medicines. Short text: keep the translation short too
            AirportPartKind.ColdRoom => Translations.T("cold room"),
            // TRANSLATORS: A room in an airport's cargo shed, for goods that burn, corrode or poison. Short text: keep the translation short too
            AirportPartKind.DangerousGoodsRoom => Translations.T("dangerous goods room"),
            // TRANSLATORS: A room in an airport's cargo shed, for live animals. Short text: keep the translation short too
            AirportPartKind.AnimalCentre => Translations.T("animal centre"),
            // TRANSLATORS: A room in an airport's cargo shed, for valuables. Short text: keep the translation short too
            AirportPartKind.Vault => Translations.T("vault"),
            // TRANSLATORS: A room in an airport's cargo shed, where goods wait for customs. Short text: keep the translation short too
            _ => Translations.T("bonded zone"),
        };

        /// <summary>A name at the start of a line.</summary>
        public static string Capital(string name) => string.IsNullOrEmpty(name) ? name : char.ToUpper(name[0], Translations.Culture) + name.Substring(1);

        /// <summary>A cargo building's name, floor and doors, and what it lacks; a sort hub's with what keeps a parcel company out.</summary>
        public static string Building(Airport airport, in CargoBuildingState state)
        {
            AirportPlan plan = airport.Plan;
            AirportPart b = state.Building;
            // TRANSLATORS: Under an airport's cargo building, on mouse-over: how many doors for lorries stand at its back. {0} is a number
            string text = Capital(Part(b)) + "\n" + DisplayUnits.Area(AirportCargo.AreaM2(b)) + "\n" + Translations.N(AirportCargo.DocksAt(plan, b), "{0} truck dock", "{0} truck docks");
            // TRANSLATORS: Why an airport's cargo building does not work yet. {0} is a list (as "no open truck docks")
            if (state.Lacks != CargoLack.None) text += "\n" + Translations.T("It does not work: {0}.", Lacks(state.Lacks));
            string missing = (state.Lacks & CargoLack.Integrator) != 0 ? CompanyNeeds(airport) : string.Empty;
            return missing.Length > 0 ? text + "\n" + missing : text;
        }

        /// <summary>What a parcel company still misses at an airport, or nothing.</summary>
        public static string CompanyNeeds(Airport airport)
        {
            IntegratorNeed need = AirportIntegrator.MissingFor(airport, AirportIntegrator.NightAllowed(AirportNoiseSession.Curfew));
            var text = new StringBuilder();
            void Add(IntegratorNeed one, string words)
            {
                if ((need & one) != 0) text.Append(text.Length > 0 ? ", " : string.Empty).Append(words);
            }

            // TRANSLATORS: What a parcel company needs at an airport, one of a list: the hall where it sorts must be finished. Short text: keep the translation short too
            Add(IntegratorNeed.Hub, Translations.T("a finished sort hub with truck docks and an apron"));
            // TRANSLATORS: What a parcel company needs at an airport, one of a list. Short text: keep the translation short too
            Add(IntegratorNeed.FreighterStand, Translations.T("an open freighter stand"));
            // TRANSLATORS: What a parcel company needs at an airport, one of a list: what lets planes land in the dark. AFIS is a flight information unit. Short text: keep the translation short too
            Add(IntegratorNeed.NightControl, Translations.T("a lit windsock and a tower or AFIS for the night"));
            // TRANSLATORS: What a parcel company needs at an airport, one of a list: the city's policy forbids its night flights. Short text: keep the translation short too
            Add(IntegratorNeed.NightFlights, Translations.T("no curfew on its night flights"));
            // TRANSLATORS: What a parcel company needs at an airport, one of a list. Short text: keep the translation short too
            Add(IntegratorNeed.Airport, Translations.T("an open airport"));
            // TRANSLATORS: Under an airport's sort hub, on mouse-over. {0} is a list (as "an open freighter stand")
            return text.Length == 0 ? string.Empty : Translations.T("A parcel company needs: {0}.", text.ToString());
        }

        /// <summary>A kind of goods and whether the airport takes it: the most in a day, or what its refusal is for.</summary>
        public static string Goods(in CargoGoods g)
        {
            string text = Capital(Treatment(g.Treatment));
            // TRANSLATORS: Under a kind of goods an airport takes. {0} is a mass
            if (g.Taken) return text + "\n" + Translations.T("Up to {0} a day", Mass(g.MostKg));
            // TRANSLATORS: Under a kind of goods an airport does not take: only cargo planes carry it, and none can stand there.
            if (g.NeedsFreighter) return text + "\n" + Translations.T("Refused: only cargo planes carry it, and it needs a freighter stand.");
            if (g.Ordered && g.Needs is AirportPartKind there)
            {
                // TRANSLATORS: Under a kind of goods an airport does not take yet. {0} is a room in its cargo sheds (as "cold room")
                return text + "\n" + Translations.T("Refused until this works: {0}", Room(there));
            }

            return text + "\n" + (g.Needs is AirportPartKind room
                // TRANSLATORS: Under a kind of goods an airport does not take. {0} is a room in its cargo sheds (as "cold room")
                ? Translations.T("Refused. It needs: {0}", Room(room))
                // TRANSLATORS: Under a kind of goods an airport does not take: none of its cargo buildings works, or no flight carries it.
                : Translations.T("Refused: no cargo gets through here now."));
        }

        /// <summary>Whether goods may cross the border, or why they are refused.</summary>
        public static string Border(AirportCargoPanel p) => !p.BondedRefuses
            // TRANSLATORS: In an airport's card, on mouse-over: its cargo sheds have a customs room, or none is needed.
            ? Translations.T("Goods may go over the border.")
            : p.BondedOrdered
                // TRANSLATORS: A warning in an airport's card. A bonded zone is a room where goods wait for customs; it is there but not open yet.
                ? Translations.T("No goods go over the border until the bonded zone works.")
                // TRANSLATORS: A warning in an airport's card. A bonded zone is a room in a cargo shed where goods wait for customs.
                : Translations.T("No goods go over the border: a cargo shed needs a bonded zone.");

        /// <summary>The warning from 90 percent of the capacity and from the full.</summary>
        public static string Warning(AirportCargoStatus s) => s.Band == AirCargoBand.Full
            // TRANSLATORS: A warning in an airport's card. {0} is what limits its cargo (as "the truck docks")
            ? Translations.T("The cargo is full: goods wait or go elsewhere. What holds it back: {0}.", Limit(s.Capacity.Limit))
            // TRANSLATORS: A warning in an airport's card. {0} is what limits its cargo (as "the truck docks")
            : Translations.T("The cargo is nearly full. What will hold it back: {0}.", Limit(s.Capacity.Limit));

        /// <summary>What went by lorry in the end though it was booked to fly; empty for nothing.</summary>
        public static string ByRoad(AirCargoUse use) => use.ByRoadKg <= 0 ? string.Empty
            // TRANSLATORS: Under an airport's cargo in a day: part of it waited too long for a plane and left by lorry. {0} is a mass
            : Translations.T("{0} of it went by road: no plane had room in time.", Mass(use.ByRoadKg));

        // TRANSLATORS: In an airport's card and the console: a sort hub or mail centre is open, but the airport has had no cargo shed yet.
        public static string WaitsForShed() => Translations.T("The city's goods come through these buildings only once a cargo shed has opened here.");

        // TRANSLATORS: Beside "0 freighter stands" in an airport's card.
        public static string NoFreighterStand() => Translations.T("None is open: no cargo plane comes.");

        public static string Treatment(AirTreatment t) => t switch
        {
            // TRANSLATORS: A kind of air cargo: parcels sent by express. Short text: keep the translation short too
            AirTreatment.Express => Translations.T("express parcels"),
            // TRANSLATORS: A kind of air cargo: letters and postal parcels. Short text: keep the translation short too
            AirTreatment.Mail => Translations.T("mail"),
            // TRANSLATORS: A kind of air cargo: fresh food and flowers. Short text: keep the translation short too
            AirTreatment.Perishables => Translations.T("fresh goods"),
            // TRANSLATORS: A kind of air cargo: medicines kept cool. Short text: keep the translation short too
            AirTreatment.Pharma => Translations.T("medicines"),
            // TRANSLATORS: A kind of air cargo. Short text: keep the translation short too
            AirTreatment.LiveAnimals => Translations.T("live animals"),
            // TRANSLATORS: A kind of air cargo: gold, art, banknotes. Short text: keep the translation short too
            AirTreatment.Valuables => Translations.T("valuables"),
            // TRANSLATORS: A kind of air cargo: goods that burn, corrode or poison. Short text: keep the translation short too
            AirTreatment.Dangerous => Translations.T("dangerous goods"),
            // TRANSLATORS: A kind of air cargo: pieces too large for a passenger plane. Short text: keep the translation short too
            AirTreatment.Outsize => Translations.T("outsize pieces"),
            // TRANSLATORS: A kind of air cargo: all that needs no special room. Short text: keep the translation short too
            _ => Translations.T("general cargo"),
        };

        public static string TreatmentGlyph(AirTreatment t) => t switch
        {
            AirTreatment.Express => "package-plus",
            AirTreatment.Mail => "mail",
            AirTreatment.Perishables => "fish",
            AirTreatment.Pharma => "pill",
            AirTreatment.LiveAnimals => "rabbit",
            AirTreatment.Valuables => "gem",
            AirTreatment.Dangerous => "os-freight-dangerous",
            AirTreatment.Outsize => "unfold-horizontal",
            _ => "package",
        };

        public static string Grade(CargoGrade grade) => grade switch
        {
            // TRANSLATORS: How an airport's cargo shed is worked: with forklifts and floor space. Short text: keep the translation short too
            CargoGrade.Manual => Translations.T("manual"),
            // TRANSLATORS: How an airport's cargo shed is worked: with racks and roller beds. Short text: keep the translation short too
            CargoGrade.Standard => Translations.T("standard"),
            // TRANSLATORS: How an airport's cargo shed is worked: by machines, with automatic stores. Short text: keep the translation short too
            _ => Translations.T("automated"),
        };

        /// <summary>What holds the cargo back.</summary>
        public static string Limit(AirCargoLimit limit) => limit switch
        {
            // TRANSLATORS: What limits an airport's cargo: the size of its sheds. Short text: keep the translation short too
            AirCargoLimit.Floor => Translations.T("the sheds' floor"),
            // TRANSLATORS: What limits an airport's cargo: too few doors for lorries. Short text: keep the translation short too
            AirCargoLimit.TruckDocks => Translations.T("the truck docks"),
            // TRANSLATORS: What limits an airport's cargo: the length of the sheds' front on the apron, where planes' containers go in and out. Short text: keep the translation short too
            AirCargoLimit.AirsideFace => Translations.T("the sheds' front on the apron"),
            // TRANSLATORS: What limits an airport's cargo: how much its flights can carry. Short text: keep the translation short too
            AirCargoLimit.Lift => Translations.T("the flights"),
            // TRANSLATORS: What limits an airport's cargo: none of its cargo buildings is open. Short text: keep the translation short too
            _ => Translations.T("no cargo building works"),
        };

        /// <summary>What a cargo building lacks to work, comma separated; empty for nothing.</summary>
        public static string Lacks(CargoLack lacks)
        {
            var text = new StringBuilder();
            void Add(CargoLack one, string words)
            {
                if ((lacks & one) != 0) text.Append(text.Length > 0 ? ", " : string.Empty).Append(words);
            }

            // TRANSLATORS: Why an airport's cargo building does not work yet, one of a list. Short text: keep the translation short too
            Add(CargoLack.NotBuilt, Translations.T("it is being built"));
            // TRANSLATORS: Why an airport's cargo building does not work yet, one of a list: it needs doors for lorries. Short text: keep the translation short too
            Add(CargoLack.TruckDocks, Translations.T("no open truck docks"));
            // TRANSLATORS: Why an airport's cargo building does not work yet, one of a list: its front must be on an apron. Short text: keep the translation short too
            Add(CargoLack.Apron, Translations.T("no open apron at its front"));
            // TRANSLATORS: Why an airport's sort hub does not work yet, one of a list: no parcel company has moved in. Short text: keep the translation short too
            Add(CargoLack.Integrator, Translations.T("no parcel company has moved in"));
            return text.ToString();
        }

        // ---------------------------------------------------------------- from then on (decisions T11, T13)

        /// <summary>What an airport carries until its first shed works, and what changes for good from then on (decision T11).</summary>
        public static string FirstShed() =>
            // TRANSLATORS: A note of the airport tool and an airport's card, before its first cargo shed: what holds until it opens.
            Translations.T("Until its first cargo shed opens, this airport carries cargo as it does today, medicines too.") + "\n" +
            // TRANSLATORS: A note of the airport tool and an airport's card, before its first cargo shed: what changes when it opens, and stays so.
            Translations.T("From then on, for good, only its sheds and their rooms decide what it carries: without a cold room no fresh goods or medicines, without sheds nothing.") +
            (AerodromeRules.Current.Cargo.NeedsBonded
                // TRANSLATORS: A note of the airport tool and an airport's card, before its first cargo shed. A bonded zone is a room where goods wait for customs.
                ? "\n" + Translations.T("Without a bonded zone nothing goes over the border.")
                : string.Empty);

        /// <summary>Where freighters stand until the first freighter stand opens, and from then on (decision T13).</summary>
        public static string FirstFreighterStand() =>
            // TRANSLATORS: A note of the airport tool and an airport's card, before its first stand for cargo planes: what holds until it opens.
            Translations.T("Until its first freighter stand opens, cargo planes may use this airport's passenger stands.") + "\n" +
            // TRANSLATORS: A note of the airport tool and an airport's card, before its first stand for cargo planes: what changes when it opens, and stays so.
            Translations.T("From then on, for good, they use freighter stands only: without one no cargo plane comes.");

        /// <summary>What ordering a part leads to for good, on lines of their own; empty for any other part.</summary>
        public static string FromThenOn(AirportPlan plan, AirportPart part) =>
            AirportCargoPlacing.FirstShed(plan, part) ? "\n" + FirstShed() : AirportCargoPlacing.FirstFreighterStand(plan, part) ? "\n" + FirstFreighterStand() : string.Empty;
    }
}
