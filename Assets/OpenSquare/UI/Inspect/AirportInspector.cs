using System;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// An airport's card (issues #1441, #1447): a click on its ground, with
    /// nothing in hand, shows its fuel as pictures — the tanks as full as they
    /// are, the days of cover lit out of those wanted, the day's demand beside what
    /// the pipelines and the road tankers bring (<see cref="AirportFuelPanel"/>) —
    /// its cargo (<see cref="AirportCargoPanel"/>, issue #1421), and its runways with
    /// how each pair works together. Its truck docks and lorry yards, outside its
    /// ground, open the same card. Numbers are on
    /// mouse-over. <see cref="InspectTarget.Id"/> is the airport's number. Read only
    /// but for the cargo sheds' grades.
    /// </summary>
    public sealed partial class AirportInspector : IInspector
    {
        public static readonly AirportInspector Instance = new AirportInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>A tank picture's width and height, a day's side, a bar's height, pixels of the reference panel.</summary>
        const float TankWidth = 16f, TankHeight = 36f, DaySide = 14f, BarHeight = 10f;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!MapSession.HasMap || float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 hit = ray.GetPoint(groundDistance);
            AirportBook book = AirportEditor.Book(em);
            if ((book.FindAt(hit.x, hit.z) ?? AirportCargoPlacing.LandsideAt(book, hit.x, hit.z)) is not Airport a) return false;
            target = new InspectTarget(Entity.Null, a.Number);
            // The ground itself: a plane, a vehicle or a station on it wins.
            distance = groundDistance + 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => AirportEditor.Book(em).Find((int)target.Id) != null;

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Airport a = AirportEditor.Book(em).Find((int)target.Id);
            AirportLayout layout = a?.Layout;
            if (layout == null) return;
            // TRANSLATORS: The title of an airport's card. {0} is the airport's number
            view.Title(IconKind.Departures, Translations.T("Airport {0}", a.Number), a.Type != null ? Translations.T(a.Type.Name) : null);
            view.GoTo(new float3(a.Runway.CentreX, a.Runway.Elevation, a.Runway.CentreZ));
            view.Lens(AirspaceOverlay.Id);
            if (a.Plan != null) Fuel(a, view);
            if (a.Plan != null) Cargo(a, view);
            Runways(a, view);
        }

        // ---------------------------------------------------------------- the fuel (#1441)

        static void Fuel(Airport a, InspectView view)
        {
            AirportFuelPanel p = AirportFuelPanel.Of(a.Plan, a.Today);
            // TRANSLATORS: The heading of the fuel part of an airport's card. Short text: keep the translation short too
            view.Section(IconKind.Tank, Translations.T("Fuel"));
            view.Edit("transport.airport.fuelfarm");
            if (!p.HasFarm)
            {
                // TRANSLATORS: A note in an airport's card.
                view.Note(Translations.T("No fuel farm yet: planes bring the fuel for their way back."));
                return;
            }

            FuelStatus s = p.Status;
            UiTone tone = s.Level switch
            {
                FuelLevel.Plenty => UiTone.Good,
                FuelLevel.Low => UiTone.Warn,
                _ => UiTone.Bad,
            };

            // The tanks, as full as they are.
            // TRANSLATORS: How many tanks an airport's fuel farms have. {0} is the count
            string count = Translations.N(s.Tanks, "{0} tank", "{0} tanks");
            // TRANSLATORS: How much fuel an airport holds, on mouse-over. {0} is the stock and {1} the most it holds (volumes); {2} is "9 tanks"
            VisualElement tanks = Row(IconKind.Tank, Translations.T("{0} of {1} in {2}", Litres(s.StockL), Litres(s.CapacityL), count));
            foreach (int filled in p.Tanks) tanks.Add(Cell(TankWidth, TankHeight, filled, tone, true));
            view.Add(tanks);

            // The days of cover, lit out of those wanted.
            string days = double.IsPositiveInfinity(s.CoverDays)
                // TRANSLATORS: The mouse-over of an airport's days of fuel cover before any plane has fuelled.
                ? Translations.T("No plane has fuelled here yet, so the days it would last are not known.")
                // TRANSLATORS: How long an airport's fuel lasts, on mouse-over. {0} is a number of days with a decimal; {1} is the number of days wanted
                : Translations.T("The fuel lasts {0} days; {1} are wanted.", DisplayUnits.Number(s.CoverDays, "0.0"), DisplayUnits.Number(AerodromeRules.Current.FuelDaysPreferred, "0.#"));
            VisualElement cover = Row(IconKind.Calendar, days + "\n" + LevelText(s));
            foreach (int filled in p.Days) cover.Add(Cell(DaySide, DaySide, filled, tone, false));
            view.Add(cover);

            // The day's demand beside what comes in, on one scale.
            // TRANSLATORS: What an airport's planes take in a day, on mouse-over. {0} is a volume of fuel
            view.Add(BarRow(IconKind.Departures, Translations.T("Planes take {0} a day.", Litres(s.DemandPerDayL)), p.DemandPermille, UiTone.Info));
            view.Add(BarRow(IconKind.Gas, p.PipelineDown
                    // TRANSLATORS: The mouse-over of an airport's fuel supply by pipeline.
                    ? Translations.T("The fuel pipeline is cut off today.")
                    // TRANSLATORS: What an airport's fuel pipelines can bring in a day, on mouse-over. {0} is a volume of fuel
                    : Translations.T("By pipeline: up to {0} a day.", Litres(s.PipelineL)), p.PipelinePermille, p.PipelineDown ? UiTone.Bad : UiTone.Good, p.PipelineDown));
            view.Add(BarRow(IconKind.Freight, p.RoadDown
                    // TRANSLATORS: The mouse-over of an airport's fuel supply by road.
                    ? Translations.T("The road tankers cannot come today.")
                    // TRANSLATORS: What road tankers can bring to an airport's fuel farm in a day, on mouse-over. {0} is a volume of fuel
                    : Translations.T("By road tanker: up to {0} a day.", Litres(s.RoadL)), p.RoadPermille, p.RoadDown ? UiTone.Bad : UiTone.Good, p.RoadDown));
            // TRANSLATORS: What tank trains can bring to an airport's fuel farm in a day, on mouse-over. {0} is a volume of fuel
            if (s.RailL > 0) view.Add(BarRow(IconKind.Train, Translations.T("By rail: up to {0} a day.", Litres(s.RailL)), p.RailPermille, UiTone.Good));
            // TRANSLATORS: A note in an airport's card. A tanker rack is where road tankers unload; a rack for tank wagons is a part of a railway goods terminal.
            if (!p.KeepsUp) view.Note(Translations.T("Less fuel can come than the planes take: add a pipeline, a tanker rack, or a rack for oil tank wagons near the tanks."));
        }

        static string LevelText(in FuelStatus s) => s.Level switch
        {
            // TRANSLATORS: The state of an airport's fuel stock.
            FuelLevel.Plenty => Translations.T("There is enough."),
            // TRANSLATORS: The state of an airport's fuel stock.
            FuelLevel.Low => Translations.T("It runs low."),
            // TRANSLATORS: The state of an airport's fuel stock.
            FuelLevel.OwnFuel => Translations.T("So little is left that planes bring their own fuel for the way back."),
            _ => s.DryDays > 0
                // TRANSLATORS: An airport's tanks are empty, on mouse-over. {0} is for how many days
                ? Translations.N(s.DryDays, "The tanks have been empty for {0} day: long flights are cancelled.", "The tanks have been empty for {0} days: long flights are cancelled.")
                // TRANSLATORS: The state of an airport's fuel stock.
                : Translations.T("The tanks are empty: long flights are cancelled."),
        };

        static string Litres(long litres) => DisplayUnits.Volume(litres / (double)AirportFuel.LitresPerM3);

        // ---------------------------------------------------------------- the runways (#1447)

        static void Runways(Airport a, InspectView view)
        {
            AirportLayout layout = a.WholeLayout;
            // TRANSLATORS: The heading of the runways part of an airport's card. Short text: keep the translation short too
            view.Section(IconKind.Road, Translations.T("Runways"));
            foreach (LaidRunway r in layout.Runways)
            {
                view.Row(r.Use == RunwayUse.Arrivals ? IconKind.Arrivals : r.Use == RunwayUse.Departures ? IconKind.Departures : IconKind.Road,
                    RunwayMarks.NameOf(layout, r.PartId),
                    // TRANSLATORS: A runway in an airport's card, on mouse-over. {0} is its length; {1} its width
                    Translations.T("{0} long, {1} wide", DisplayUnits.Length(r.Geometry.LengthM), DisplayUnits.Length(r.Geometry.WidthM)) +
                    // TRANSLATORS: Under a runway's size in an airport's card, on mouse-over: the runway is not open yet.
                    (a.Plan == null || r.Part == null || r.Part.IsOpenOn(a.Today) ? string.Empty : "\n" + Translations.T("It is being built.")));
            }

            foreach (RunwayPairMark p in RunwayMarks.Pairs(layout))
            {
                VisualElement row = Row(IconKind.Parallel, AirspaceText.Pair(p));
                UiTone tone = p.Standing == PairStanding.Free ? UiTone.Good : p.Standing == PairStanding.Held ? UiTone.Warn : UiTone.Bad;
                row.Add(Ui.Raw(p.A, "os-note"));
                VisualElement link = Cell(28f, 6f, 1000, tone, false);
                link.style.alignSelf = Align.Center;
                row.Add(link);
                row.Add(Ui.Raw(p.B, "os-note"));
                view.Add(row);
            }
        }

        // ---------------------------------------------------------------- the pictures

        /// <summary>A pictogram and what follows it on one line, its numbers on mouse-over.</summary>
        static VisualElement Row(IconKind icon, string tooltip)
        {
            var row = Ui.Box("os-row");
            row.tooltip = tooltip;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.Add(new Icon(icon));
            return row;
        }

        /// <summary>A small frame filled so far (permille): from the bottom up, or from the left.</summary>
        static VisualElement Cell(float width, float height, int filled, UiTone tone, bool upwards)
        {
            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.style.width = width;
            frame.style.height = height;
            frame.style.marginLeft = 3f;
            frame.style.justifyContent = Justify.FlexEnd;
            Color edge = UiColours.Tone(UiTone.Dim);
            frame.style.borderLeftWidth = frame.style.borderRightWidth = frame.style.borderTopWidth = frame.style.borderBottomWidth = 1f;
            frame.style.borderLeftColor = frame.style.borderRightColor = frame.style.borderTopColor = frame.style.borderBottomColor = edge;
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.style.backgroundColor = UiColours.Tone(tone);
            float share = Mathf.Clamp(filled / 10f, 0f, 100f);
            fill.style.width = upwards ? Length.Percent(100f) : Length.Percent(share);
            fill.style.height = upwards ? Length.Percent(share) : Length.Percent(100f);
            frame.Add(fill);
            return frame;
        }

        /// <summary>A pictogram and a bar on the scale the day's demand and supply share; a cross when it is cut off.</summary>
        static VisualElement BarRow(IconKind icon, string tooltip, int permille, UiTone tone, bool cut = false)
        {
            VisualElement row = Row(icon, tooltip);
            row.style.flexWrap = Wrap.NoWrap;
            VisualElement bar = Cell(0f, BarHeight, permille, tone, false);
            bar.style.width = StyleKeyword.Auto;
            bar.style.flexGrow = 1f;
            row.Add(bar);
            if (cut) row.Add(new Icon(IconKind.Close));
            return row;
        }
    }
}
