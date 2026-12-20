using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.People;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The population info panel, opened from the residents count on the top
    /// bar (or H), in the manage slot's shared frame (issue #456). Pictograms
    /// with numbers; every name is a tooltip. Shows
    /// what people do, births, deaths and migration this month, education and
    /// skills, health, religion, income, the age pyramid and the last two years.
    /// </summary>
    public sealed class PeoplePanel
    {
        /// <summary>The frame's id in the manage slot.</summary>
        public const string PanelId = "people";

        const int HistoryMonths = 24;

        readonly PanelFrame m_Frame;
        readonly Label m_Residents;
        readonly Label m_Households;
        readonly VisualElement m_Tiles;
        readonly VisualElement m_Education;
        readonly VisualElement m_Skills;
        readonly VisualElement m_Pyramid;
        readonly VisualElement m_History;
        readonly Label m_Empty;

        EntityQuery m_Query;
        World m_QueryWorld;
        float m_NextRefresh;

        // Today's numbers, counted for this panel without writing anything (#1016).
        readonly PopulationView m_View = new PopulationView();

        // The next tile Update fills: tiles are made once and their texts updated in place (issue #559).
        int m_Tile;

        public VisualElement Root => m_Frame.Root;

        /// <summary>Open in its slot; false once closed by its button, Esc or another manager taking the slot.</summary>
        public bool IsOpen => m_Frame.IsOpen;

        public PeoplePanel()
        {
            // TRANSLATORS: A text in the people panel, beside the residents icon. Short text: keep the translation short too
            m_Frame = new PanelFrame(PanelId, HudSlot.Manage, IconKind.Residents, "Residents");
            m_Frame.SetHelp();
            m_Frame.Root.AddToClassList("os-people");
            m_Frame.Tools.Add(Ui.IconButton(IconKind.Eye, "Look inside a household (again for the next one)", () => HouseholdInspector.OpenNext(), "os-frame-button"));
            VisualElement body = m_Frame.Body;

            var header = Ui.Box("os-row", "os-people-header");
            var residents = Ui.Box("os-row");
            m_Residents = Ui.Raw("0", "os-people-big");
            residents.Add(m_Residents);
            // TRANSLATORS: A tooltip in the people panel. Short text: keep the translation short too
            Ui.LocaliseTooltip(residents, "Residents");
            header.Add(residents);
            var households = Ui.Box("os-row", "os-people-households");
            households.Add(new Icon(IconKind.Home).Classes("os-lead-sm"));
            m_Households = Ui.Raw("0", "os-stat-value");
            households.Add(m_Households);
            // TRANSLATORS: A tooltip in the people panel. Short text: keep the translation short too
            Ui.LocaliseTooltip(households, "Households");
            header.Add(households);
            body.Add(header);

            m_Empty = Ui.Text("Nobody lives here yet. Households move in when there are homes and jobs.", "os-note");
            body.Add(m_Empty);

            m_Tiles = Ui.Box("os-people-grid");
            body.Add(m_Tiles);

            m_Education = Ui.Box("os-people-bar");
            body.Add(Labelled(IconKind.Graduate, "Education of adults: none, basic, secondary, university", m_Education));
            m_Skills = Ui.Box("os-people-bar");
            body.Add(Labelled(IconKind.Work, "Skills of workers and job seekers: basic, skilled, professional, expert", m_Skills));

            m_Pyramid = Ui.Box("os-pyramid");
            Ui.LocaliseTooltip(m_Pyramid, "Age pyramid: men left, women right, five years a row");
            body.Add(m_Pyramid);

            m_History = Ui.Box("os-spark");
            Ui.LocaliseTooltip(m_History, "Residents, last two years");
            body.Add(m_History);
        }

        static VisualElement Labelled(IconKind icon, [Localised] string tooltip, VisualElement bar)
        {
            var row = Ui.Box("os-row", "os-people-row");
            row.Add(new Icon(icon).Classes("os-lead"));
            bar.AddToClassList("os-grow");
            row.Add(bar);
            Ui.LocaliseTooltip(row, tooltip);
            return row;
        }

        public void Toggle() => SetOpen(!IsOpen);

        /// <summary>The language changed (#817): the figures' words are written again at the next frame.</summary>
        public void Retranslate() => m_NextRefresh = 0f;

        public void SetOpen(bool open)
        {
            if (!open)
            {
                m_Frame.Close();
                return;
            }

            m_Frame.Open();
            m_View.Recount();
            m_NextRefresh = 0f;
        }

        /// <summary>Called every frame by the HUD; refreshes twice a second while open.</summary>
        public void Update()
        {
            if (!IsOpen || Time.unscaledTime < m_NextRefresh)
            {
                return;
            }

            m_NextRefresh = Time.unscaledTime + 0.5f;
            if (!m_View.TryRead(out PopulationStats stats, out AgePyramidBand[] pyramid, out DynamicBuffer<PopulationMonth> history))
            {
                return;
            }

            m_Residents.text = DisplayUnits.Count(stats.Residents);
            m_Households.text = DisplayUnits.Count(stats.Households);
            m_Empty.SetShown(stats.Residents == 0);

            m_Tile = 0;
            Tile(IconKind.Infant, stats.Infants, "Under school age");
            // TRANSLATORS: A text in the people panel, beside the pupil icon. Short text: keep the translation short too
            Tile(IconKind.Pupil, stats.Pupils, "Pupils");
            // TRANSLATORS: A text in the people panel, beside the graduate icon. Short text: keep the translation short too
            Tile(IconKind.Graduate, stats.Students, "University students");
            // TRANSLATORS: A text in the people panel, beside the work icon. Short text: keep the translation short too
            Tile(IconKind.Work, stats.Workers, "Workers");
            // TRANSLATORS: A text in the people panel, beside the job seeking icon. Short text: keep the translation short too
            Tile(IconKind.JobSeeking, stats.JobSeekers, "Job seekers", DisplayUnits.Permille(stats.UnemploymentPermille));
            // TRANSLATORS: A text in the people panel, beside the retired icon. Short text: keep the translation short too
            Tile(IconKind.Retired, stats.Retired, "Retired");
            // TRANSLATORS: A text in the people panel, beside the baby icon. {0} is a value
            Tile(IconKind.Baby, stats.BirthsThisMonth, "Births this month", null, stats.BirthsThisYear, "This year: {0}");
            // TRANSLATORS: A text in the people panel, beside the died icon. {0} is a value
            Tile(IconKind.Died, stats.DeathsThisMonth, "Deaths this month", null, stats.DeathsThisYear, "This year: {0}");
            // TRANSLATORS: A text in the people panel, beside the arrivals icon. {0} is a value
            Tile(IconKind.Arrivals, stats.ArrivalsThisMonth, "Moved in this month", null, stats.ArrivalsThisYear, "This year: {0}");
            // TRANSLATORS: A text in the people panel, beside the departures icon. {0} is a value
            Tile(IconKind.Departures, stats.DeparturesThisMonth, "Moved away this month", null, stats.DeparturesThisYear, "This year: {0}");
            TileText(IconKind.Health, stats.AverageHealth.ToString(), "Average health (0 to 100)");
            // TRANSLATORS: A text in the people panel, beside the religious icon. Short text: keep the translation short too
            TileText(IconKind.Religious, Percent(stats.Religious, stats.Residents), "Religious residents");
            TileText(IconKind.Money, DisplayUnits.Money(stats.MedianHouseholdIncomeCents / 100.0), "Median household income per month");
            TileText(IconKind.Opinion, stats.AverageSatisfaction.ToString(), "How happy households are here (0 to 100)");
            // TRANSLATORS: "Average commute": A text in the people panel, beside the traffic icon. Short text: keep the translation short too | "{0} min": A text in the people panel, beside the traffic icon. {0} is the average commute minutes
            TileText(IconKind.Traffic, stats.AverageCommuteMinutes > 0 ? Translations.T("{0} min", stats.AverageCommuteMinutes) : "-", "Average commute");
            // TRANSLATORS: "Households without a car: {0}": A text in the people panel, beside the traffic icon. {0} is a value | "{0} electric": A text in the people panel, beside the traffic icon. {0} is a percentage
            Tile(IconKind.Traffic, stats.Cars, "Cars households own", stats.Cars > 0 ? Translations.T("{0} electric", Percent(stats.ElectricCars, stats.Cars)) : null, stats.CarFreeHouseholds, "Households without a car: {0}");
            // TRANSLATORS: A text in the people panel, beside the calendar icon. Short text: keep the translation short too
            TileText(IconKind.Calendar, DisplayUnits.Number(stats.AverageAgeTenths / 10.0, "0.0"), "Average age");

            Bar(m_Education, new[] { stats.EducationNone, stats.EducationBasic, stats.EducationSecondary, stats.EducationTertiary },
                // TRANSLATORS: "No schooling": A name or label in the people panel. Short text: keep the translation short too | "Basic school": A name or label in the people panel. Short text: keep the translation short too | "University": A name or label in the people panel. Short text: keep the translation short too
                new[] { Translations.Mark("No schooling"), Translations.Mark("Basic school"), Translations.Mark("Secondary school"), Translations.Mark("University") });
            Bar(m_Skills, new[] { stats.SkillBasic, stats.SkillSkilled, stats.SkillProfessional, stats.SkillExpert },
                new[] { Translations.Mark("skill", "Basic"), Translations.Mark("skill", "Skilled"), Translations.Mark("skill", "Professional"), Translations.Mark("skill", "Expert") }, "skill");
            DrawPyramid(pyramid);
            DrawHistory(history, stats.Residents);
            Trim(m_Tiles, m_Tile);
        }

        /// <summary>The child of <paramref name="parent"/> at <paramref name="index"/>, made by <paramref name="make"/> the first time.</summary>
        static VisualElement Reuse(VisualElement parent, int index, Func<VisualElement> make)
        {
            if (index < parent.childCount)
            {
                return parent[index];
            }

            VisualElement made = make();
            parent.Add(made);
            return made;
        }

        /// <summary>Removes the children of <paramref name="parent"/> from <paramref name="count"/> on.</summary>
        static void Trim(VisualElement parent, int count)
        {
            while (parent.childCount > count)
            {
                parent.RemoveAt(parent.childCount - 1);
            }
        }

        static void SetText(Label label, string text)
        {
            if (label.text != text) label.text = text;
        }

        static void SetTooltip(VisualElement element, string tooltip)
        {
            if (element.tooltip != tooltip) element.tooltip = tooltip;
        }

        void Tile(IconKind icon, int value, [Localised] string tooltip, string extra = null, int year = -1, [Localised] string yearFormat = null)
        {
            // TRANSLATORS: A text in the people panel. {0} is a number; {1} is the extra
            string text = extra == null ? DisplayUnits.Count(value) : Translations.T("{0} · {1}", DisplayUnits.Count(value), extra);
            string tip = Translations.T(tooltip);
            if (year >= 0)
            {
                tip += "\n" + Translations.T(yearFormat, DisplayUnits.Count(year));
            }

            Place(icon, text, tip);
        }

        void TileText(IconKind icon, string text, [Localised] string tooltip) => Place(icon, text, Translations.T(tooltip));

        /// <summary>Fills the next tile, made the first time and updated in place after.</summary>
        void Place(IconKind icon, string text, string tooltip)
        {
            VisualElement tile = Reuse(m_Tiles, m_Tile++, () =>
            {
                var made = Ui.Box("os-row", "os-people-tile");
                made.Add(new Icon(icon).Classes("os-lead-sm"));
                made.Add(Ui.Raw(string.Empty, "os-stat-value"));
                return made;
            });
            if (tile[0] is Icon i && i.Kind != icon) i.Kind = icon;
            SetText((Label)tile[1], text);
            SetTooltip(tile, tooltip);
        }

        static string Percent(int part, int whole) => whole == 0 ? "-" : DisplayUnits.Permille((int)(part * 1000L / whole));

        static void Bar(VisualElement bar, int[] values, string[] names, string context = null)
        {
            int total = 0;
            foreach (int v in values) total += v;
            for (int i = 0; i < values.Length; i++)
            {
                // One segment per value, kept and updated in place; an empty one is hidden.
                int index = i;
                VisualElement segment = Reuse(bar, i, () => Ui.Box("os-people-segment", "os-seg-" + index));
                segment.SetShown(values[i] != 0);
                if (values[i] == 0) continue;
                if (segment.style.flexGrow.value != values[i]) segment.style.flexGrow = values[i];
                string name = context == null ? Translations.T(names[i]) : Translations.TC(context, names[i]);
                // TRANSLATORS: A tooltip in the people panel. {0} is a name; {1} is a number; {2} is a percentage
                SetTooltip(segment, Translations.T("{0}: {1} ({2})", name, DisplayUnits.Count(values[i]), Percent(values[i], total)));
            }

            Trim(bar, values.Length);
        }

        void DrawPyramid(AgePyramidBand[] bands)
        {
            int max = 1;
            for (int i = 0; i < bands.Length; i++)
            {
                max = Math.Max(max, Math.Max(bands[i].Male, bands[i].Female));
            }

            // Oldest at the top; the rows are made once and resized in place.
            for (int i = bands.Length - 1; i >= 0; i--)
            {
                AgePyramidBand b = bands[i];
                VisualElement row = Reuse(m_Pyramid, bands.Length - 1 - i, () =>
                {
                    var made = Ui.Box("os-pyramid-row");
                    var left = Ui.Box("os-pyramid-half", "os-pyramid-left");
                    left.Add(Ui.Box("os-pyramid-male"));
                    var right = Ui.Box("os-pyramid-half");
                    right.Add(Ui.Box("os-pyramid-female"));
                    made.Add(left);
                    made.Add(right);
                    return made;
                });
                SetWidth(row[0][0], 100f * b.Male / max);
                SetWidth(row[1][0], 100f * b.Female / max);
                int from = i * AgePyramidBand.Years;
                SetTooltip(row, i == bands.Length - 1
                    // TRANSLATORS: A tooltip in the people panel. {0} is the from; {1} is a number; {2} is a number
                    ? Translations.T("Aged {0} and over: men {1}, women {2}", from, DisplayUnits.Count(b.Male), DisplayUnits.Count(b.Female))
                    // TRANSLATORS: A tooltip in the people panel. {0} is the from; {1} is the years; {2} is a number; {3} is a number
                    : Translations.T("Aged {0} to {1}: men {2}, women {3}", from, from + AgePyramidBand.Years - 1, DisplayUnits.Count(b.Male), DisplayUnits.Count(b.Female)));
            }

            Trim(m_Pyramid, bands.Length);
        }

        static void SetWidth(VisualElement element, float percent)
        {
            Length width = Length.Percent(percent);
            if (element.style.width.value != width) element.style.width = width;
        }

        void DrawHistory(DynamicBuffer<PopulationMonth> history, int now)
        {
            m_Spark = 0;
            int start = Math.Max(0, history.Length - (HistoryMonths - 1));
            int max = Math.Max(1, now);
            for (int i = start; i < history.Length; i++)
            {
                max = Math.Max(max, history[i].Residents);
            }

            for (int i = start; i < history.Length; i++)
            {
                PopulationMonth m = history[i];
                // TRANSLATORS: A text in the people panel. {0} is the month name; {1} is the month; {2} is a number; {3} is the births; {4} is the deaths; {5} is the arrivals; {6} is the departures
                Spark(m.Residents, max, Translations.T("{0} {1}: residents {2}, births {3}, deaths {4}, moved in {5}, moved away {6}",
                    GameDates.MonthName(m.Month % 12 + 1), 1970 + m.Month / 12, DisplayUnits.Count(m.Residents), m.Births, m.Deaths, m.Arrivals, m.Departures));
            }

            // TRANSLATORS: A text in the people panel. {0} is a number
            Spark(now, max, Translations.T("Now: residents {0}", DisplayUnits.Count(now)));
            Trim(m_History, m_Spark);
        }

        int m_Spark;

        void Spark(int value, int max, string tooltip)
        {
            VisualElement bar = Reuse(m_History, m_Spark++, () => Ui.Box("os-spark-bar"));
            Length height = Length.Percent(Math.Max(2f, 100f * value / max));
            if (bar.style.height.value != height) bar.style.height = height;
            SetTooltip(bar, tooltip);
        }

        /// <summary>Residents for the top bar, or -1 when there is no city.</summary>
        public int ResidentsNow()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return -1;
            }

            if (m_QueryWorld != world)
            {
                m_Query = world.EntityManager.CreateEntityQuery(typeof(PeopleSingleton));
                m_QueryWorld = world;
            }

            return m_Query.TryGetSingletonEntity<PeopleSingleton>(out Entity e)
                ? world.EntityManager.GetComponentData<PopulationStats>(e).Residents
                : -1;
        }
    }
}
