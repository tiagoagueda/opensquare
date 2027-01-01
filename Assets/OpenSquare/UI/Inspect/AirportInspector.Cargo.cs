using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The cargo part of an airport's card (issue #1421; docs/AVIATION.md "Air
    /// cargo"), as pictures (<see cref="AirportCargoPanel"/>): what its floor, docks,
    /// front and flights can handle as bars, the one that holds the rest back
    /// marked; how full it is, with a warning from 90 percent and from the full; each
    /// kind of goods lit, or dim when it is refused for lack of its room; and each cargo
    /// building with its rooms, whose grade is changed with a click. Before the first shed
    /// and the first freighter stand it says what they change for good (decisions T11,
    /// T13). Numbers and names are on mouse-over.
    /// </summary>
    public sealed partial class AirportInspector
    {
        const float DimOpacity = 0.3f;

        // Kept across the card's refreshes and made again only when what they show changes, so a click is never lost.
        readonly VisualElement m_Sheds = new VisualElement();
        string m_ShedsShape;

        void Cargo(Airport a, InspectView view)
        {
            AirportCargoPanel p = AirportCargoPanel.Of(a);
            if (p == null) return;
            AirportCargoStatus s = p.Status;
            // TRANSLATORS: The heading of the cargo part of an airport's card. Short text: keep the translation short too
            view.Section(IconKind.Package, Translations.T("Cargo"));
            // Until the first of each: a short line, what it changes for good on mouse-over (and in full by the cursor before it is ordered).
            // TRANSLATORS: A row of an airport's card: no cargo shed has opened there yet. Short text: keep the translation short too
            if (!s.ShedOpened) view.Row(IconKind.Info, Translations.T("No cargo shed open yet"), AirCargoText.FirstShed());
            // TRANSLATORS: A row of an airport's card: no stand for cargo planes only has opened there yet. Short text: keep the translation short too
            if (!s.FreighterStandsOnly) view.Row(IconKind.Info, Translations.T("No freighter stand open yet"), AirCargoText.FirstFreighterStand());
            if (p.HasParts)
            {
                Capacity(p, view);
                SetSheds(a, s);
                view.Add(m_Sheds);
            }

            Use(a, p, view);
            if (s.ShedOpened) Goods(p, view);
        }

        /// <summary>What each part of the chain handles in a day, on one scale; the least one is marked.</summary>
        static void Capacity(AirportCargoPanel p, InspectView view)
        {
            if (p.WaitsForShed)
            {
                view.Note(AirCargoText.WaitsForShed());
                return;
            }

            if (p.Bars.Count == 0)
            {
                // TRANSLATORS: A note in an airport's card: none of its cargo buildings can work yet; the pictures under it say why on mouse-over.
                view.Note(Translations.T("No cargo building works yet."));
                return;
            }

            foreach (CargoBar b in p.Bars)
            {
                // TRANSLATORS: One of the things that limit an airport's cargo, on mouse-over. {0} is its name (as "the truck docks"), {1} a mass
                string text = Translations.T("{0}: up to {1} a day", AirCargoText.Capital(AirCargoText.Limit(b.Limit)), AirCargoText.Mass(b.KgPerDay)) + "\n" + Detail(b.Limit, p.Status);
                // TRANSLATORS: Under one of the things that limit an airport's cargo, on mouse-over: it is the smallest of them.
                if (b.Holds) text += "\n" + Translations.T("This holds the airport's cargo back.");
                VisualElement row = BarRow(IconOf(b.Limit), text, b.Permille, b.Holds ? UiTone.Warn : UiTone.Good);
                if (b.Holds) row.Add(new Icon(IconKind.Warning));
                view.Add(row);
            }
        }

        static IconKind IconOf(AirCargoLimit limit) => limit switch
        {
            AirCargoLimit.Floor => IconKind.Building,
            AirCargoLimit.TruckDocks => IconKind.Freight,
            AirCargoLimit.AirsideFace => IconKind.Package,
            _ => IconKind.Departures,
        };

        static string Detail(AirCargoLimit limit, AirportCargoStatus s)
        {
            AirCargoCapacity c = s.Capacity;
            switch (limit)
            {
                case AirCargoLimit.Floor:
                    // TRANSLATORS: Under the floor of an airport's cargo sheds, on mouse-over. {0} is how many cargo buildings work
                    return Translations.N(c.Buildings, "{0} cargo building works", "{0} cargo buildings work");
                case AirCargoLimit.TruckDocks:
                    // TRANSLATORS: Under an airport's truck docks, on mouse-over: how many doors for lorries there are. {0} is a number
                    string doors = Translations.N(c.TruckDocks, "{0} truck dock", "{0} truck docks");
                    // TRANSLATORS: Under an airport's truck docks, on mouse-over: parking places where lorries wait. {0} is a number
                    return doors + "\n" + Translations.N(c.LorryBays, "{0} lorry bay in the yard", "{0} lorry bays in the yard");
                case AirCargoLimit.AirsideFace:
                    // TRANSLATORS: Under the front of an airport's cargo sheds, on mouse-over. {0} is a length
                    return Translations.T("{0} of front on an open apron", DisplayUnits.Length(c.AirsideM));
                default:
                    // TRANSLATORS: Under what an airport's flights can carry, on mouse-over. {0} and {1} are masses; the hold is the space for goods under a passenger plane's cabin
                    return Translations.T("{0} in passenger planes' holds, {1} in cargo planes", AirCargoText.Mass(s.Lift.BellyKgPerDay), AirCargoText.Mass(s.Lift.FreighterKgPerDay));
            }
        }

        /// <summary>A day's cargo against the capacity, what waits, the freighter stands and the parcel company.</summary>
        static void Use(Airport a, AirportCargoPanel p, InspectView view)
        {
            AirportCargoStatus s = p.Status;
            AirCargoUse u = s.Use;
            // TRANSLATORS: An airport's cargo in a day, over the last days, on mouse-over. {0} and {1} are masses
            string day = Translations.T("In a day {0} came in and {1} went out.", AirCargoText.Mass(u.In.TotalKg), AirCargoText.Mass(u.Out.TotalKg));
            if (u.ByRoadKg > 0) day += "\n" + AirCargoText.ByRoad(u);
            if (!s.ShedOpened)
            {
                // No shed decides yet: the goods go as before, and none of these numbers is about them.
            }
            else if (s.Capacity.Buildings > 0)
            {
                UiTone tone = s.Band == AirCargoBand.Full ? UiTone.Bad : s.Band == AirCargoBand.Busy ? UiTone.Warn : UiTone.Good;
                // TRANSLATORS: How full an airport's cargo is, on mouse-over. {0} is a number of percent, {1} a mass
                string share = Translations.T("{0} % of the {1} it can handle in a day", DisplayUnits.Number(s.Share * 100, "0"), AirCargoText.Mass(s.Capacity.KgPerDay));
                view.Add(BarRow(IconKind.Clock, day + "\n" + share, p.UsePermille, tone));
                if (s.Band != AirCargoBand.Free) view.Note(AirCargoText.Warning(s));
            }
            else
            {
                view.Row(IconKind.Clock, AirCargoText.Mass(u.KgPerDay), day);
            }

            if (!u.Waiting.IsEmpty)
            {
                var text = new StringBuilder();
                // TRANSLATORS: Beside a mass in an airport's card, on mouse-over; the kinds of goods follow on the next lines.
                text.Append(Translations.T("Waiting for a flight:"));
                for (int i = 0; i < AirTreatments.Count; i++)
                {
                    var t = (AirTreatment)i;
                    // TRANSLATORS: A kind of air cargo and how much of it, on mouse-over. {0} is its name (as "mail"), {1} a mass
                    if (u.Waiting[t] > 0) text.Append('\n').Append(Translations.T("{0}: {1}", AirCargoText.Treatment(t), AirCargoText.Mass(u.Waiting[t])));
                }

                // TRANSLATORS: Under the cargo that waits at an airport, on mouse-over. {0} is a mass
                if (u.WaitingForFreighterKg > 0) text.Append('\n').Append(Translations.T("{0} of it only a cargo plane can take.", AirCargoText.Mass(u.WaitingForFreighterKg)));
                view.Row(IconKind.Package, AirCargoText.Mass(u.Waiting.TotalKg), text.ToString());
            }

            if (s.FreighterStandsOnly)
            {
                bool none = s.FreighterStands == 0;
                // TRANSLATORS: A row of an airport's card: how many open stands only cargo planes use. {0} is a number
                string stands = Translations.N(s.FreighterStands, "{0} freighter stand", "{0} freighter stands");
                view.Row(IconKind.Departures, stands, none ? AirCargoText.NoFreighterStand() : null, none ? FactTone.Warning : FactTone.Normal);
            }

            if (!s.Integrator.IsIn) return;
            bool leaves = s.Integrator.LacksSinceDay != long.MinValue;
            // TRANSLATORS: A row of an airport's card: an express parcel company works in its sort hub.
            view.Row(IconKind.Moon, Translations.T("A parcel company is here"), leaves
                // TRANSLATORS: Beside "A parcel company is here" in an airport's card, on mouse-over.
                ? Translations.T("It will leave.") + "\n" + AirCargoText.CompanyNeeds(a)
                // TRANSLATORS: Beside "A parcel company is here" in an airport's card, on mouse-over.
                : Translations.T("It sorts parcels at night in the sort hub."), leaves ? FactTone.Warning : FactTone.Normal);
        }

        /// <summary>Each kind of goods: lit when the airport takes it, dim when it is refused.</summary>
        static void Goods(AirportCargoPanel p, InspectView view)
        {
            VisualElement row = Ui.Box("os-row");
            row.style.flexWrap = Wrap.Wrap;
            foreach (CargoGoods g in p.Goods)
            {
                var icon = new Icon(AirCargoText.TreatmentGlyph(g.Treatment)) { pickingMode = PickingMode.Position };
                icon.style.marginRight = 4f;
                if (!g.Taken) icon.style.opacity = DimOpacity;
                icon.tooltip = AirCargoText.Goods(g) + Moved(g.Treatment, p.Status.Use);
                row.Add(icon);
            }

            var border = new Icon(AirCargoGlyphs.Of(AirportPartKind.BondedZone)) { pickingMode = PickingMode.Position };
            if (p.BondedRefuses) border.style.opacity = DimOpacity;
            border.tooltip = AirCargoText.Border(p);
            row.Add(border);
            view.Add(row);
            if (p.BondedRefuses) view.Note(AirCargoText.Border(p));
        }

        static string Moved(AirTreatment t, AirCargoUse u) => u.In[t] + u.Out[t] <= 0 ? string.Empty
            // TRANSLATORS: Under a kind of goods in an airport's card, on mouse-over: how much of it a day, over the last days. {0} and {1} are masses
            : "\n" + Translations.T("{0} in and {1} out in a day", AirCargoText.Mass(u.In[t]), AirCargoText.Mass(u.Out[t]));

        // ---------------------------------------------------------------- the buildings

        void SetSheds(Airport a, AirportCargoStatus s)
        {
            var sb = new StringBuilder();
            sb.Append(a.Number).Append('|').Append(Translations.Culture.Name).Append('|')
                .Append((int)AirportIntegrator.MissingFor(a, AirportIntegrator.NightAllowed(OpenSquare.Simulation.Transport.AirportNoiseSession.Curfew)));
            foreach (CargoBuildingState b in s.Buildings)
            {
                sb.Append('|').Append(b.Building.Id).Append(':').Append((int)b.Lacks).Append(':').Append(b.Building.Value);
                foreach (AirportPart h in AirportCargoPlacing.HangingOn(a.Plan, b.Building)) sb.Append(',').Append(h.Id).Append('=').Append(h.Count).Append(h.IsOpenOn(a.Today) ? '+' : '-');
            }

            // A grade the city cannot pay for is greyed, so the tiles are made again when that changes.
            foreach (CargoBuildingState b in s.Buildings)
            {
                for (int g = 0; g <= (int)CargoGrade.Automated; g++) sb.Append(Affords(AirportCargoPlacing.GradeCents(a.Plan, b.Building, (CargoGrade)g)) ? '+' : '-');
            }

            string shape = sb.ToString();
            if (shape == m_ShedsShape) return;
            m_ShedsShape = shape;
            m_Sheds.Clear();
            foreach (CargoBuildingState b in s.Buildings) m_Sheds.Add(BuildingRow(a, b));
        }

        /// <summary>A cargo building: its picture, a warning sign while it misses something; a shed's three grades, its own lit; its rooms and racks.</summary>
        static VisualElement BuildingRow(Airport a, CargoBuildingState state)
        {
            AirportPart b = state.Building;
            VisualElement row = Ui.Box("os-dock-option-row");
            row.style.alignItems = Align.Center;
            Icon icon = state.Lacks != CargoLack.None ? new Icon(IconKind.Warning) : new Icon(AirCargoGlyphs.Of(b.Kind));
            icon.pickingMode = PickingMode.Position;
            icon.tooltip = AirCargoText.Building(a, state);
            row.Add(icon);
            if (b.Kind != AirportPartKind.CargoShed) return row;
            foreach (CargoGrade grade in new[] { CargoGrade.Manual, CargoGrade.Standard, CargoGrade.Automated }) row.Add(GradeTile(a, b, grade));
            foreach (AirportPart p in AirportCargoPlacing.HangingOn(a.Plan, b))
            {
                if (p.Kind == AirportPartKind.TruckDocks) continue;
                var room = new Icon(AirCargoGlyphs.Of(p.Kind)) { pickingMode = PickingMode.Position };
                bool open = p.IsOpenOn(a.Today);
                if (!open) room.style.opacity = DimOpacity;
                room.tooltip = AirCargoText.Capital(AirCargoText.Part(p)) + "\n" + DisplayUnits.Area(AirportCargo.AreaM2(p)) +
                               // TRANSLATORS: Under the name of a room in an airport's cargo shed, on mouse-over.
                               (open ? string.Empty : "\n" + Translations.T("It is being built."));
                row.Add(room);
            }

            return row;
        }

        static bool Affords(long cents) =>
            cents <= 0 || Core.GameSession.IsScenarioEditor || !(EconomySession.Current?.Budget is MunicipalBudget budget) || budget.CanAfford(cents);

        static Button GradeTile(Airport a, AirportPart shed, CargoGrade grade)
        {
            int airport = a.Number, id = shed.Id;
            bool on = AirportCargo.GradeOf(shed) == grade;
            var tile = new Button(() => CommandQueue.Enqueue(new SetAirportCargoCommand(airport, id, grade)));
            tile.AddToClassList("os-tool");
            tile.AddToClassList("os-option");
            tile.EnableInClassList("os-on", on);
            tile.Add(new Icon(AirCargoGlyphs.Of(grade)));
            long cents = AirportCargoPlacing.GradeCents(a.Plan, shed, grade);
            string text = AirCargoText.Capital(AirCargoText.Grade(grade));
            // TRANSLATORS: On a button in an airport's card that changes how a cargo shed is worked, on mouse-over: nothing is paid back for a cheaper way.
            if (!on) text += "\n" + (cents > 0 ? MunicipalBudget.Money(cents) : Translations.T("Nothing is paid back."));
            if (!on && !Affords(cents))
            {
                // TRANSLATORS: On a greyed button in a card, on mouse-over: the city has not enough money for what it does.
                text += "\n" + Translations.T("The city cannot afford it.");
                tile.SetEnabled(false);
            }

            tile.tooltip = text;
            return tile;
        }
    }
}
