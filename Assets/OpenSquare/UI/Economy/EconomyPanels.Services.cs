using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The Finances manager's Services tab (issue #684, docs/design/SERVICES.md
    /// "Service levels"): one row for each public service the town has, with
    /// its level (− and +, a tenth at a time, <see cref="SetServiceLevelCommand"/>),
    /// the staff at work against the posts, the posts open, the month's cost
    /// at this level, the share of households served and the mean emergency
    /// response time. The level is for the whole town; the district chips at
    /// the top change which part of the town the figures are for
    /// (<see cref="ServiceLevelReport"/>). Pictures first: names and
    /// explanations show on mouse-over.
    /// </summary>
    public sealed partial class EconomyPanels
    {
        /// <summary>The district the figures are for: a district number, or <see cref="ServiceLevelReport.Town"/>.</summary>
        static int s_ServiceDistrict = ServiceLevelReport.Town;

        // The share of households served is worked out from every home: not more often than this, while the tab is open.
        const float CoverageSeconds = 15f;
        static DistrictComparison s_Coverage;
        static float s_CoverageAt = float.NegativeInfinity;
        static string s_CoverageStamp;

        void BuildServices(EconomyWorld world)
        {
            World game = World.DefaultGameObjectInjectionWorld;
            if (game == null || !game.IsCreated || !MapSession.HasMap)
            {
                m_Body.Add(Ui.Text("No game is running.", "os-dim"));
                return;
            }

            EntityManager em = game.EntityManager;
            TerrainMap map = MapSession.Current;
            if (s_ServiceDistrict != ServiceLevelReport.Town && !map.Districts.Contains((byte)s_ServiceDistrict)) s_ServiceDistrict = ServiceLevelReport.Town;

            List<ServiceBuilding> buildings = ServiceBuildings.All(em);
            if (buildings.Count == 0)
            {
                m_Body.Add(Ui.Text("No public service buildings yet. Place them from the Public services menu.", "os-dim", "os-wrap"));
                return;
            }

            var samples = new List<ServiceBuildingSample>(buildings.Count);
            foreach (ServiceBuilding b in buildings)
            {
                samples.Add(new ServiceBuildingSample
                {
                    Id = b.Id, TypeKey = b.TypeKey, Open = b.Open, Staffed = b.Staffed, Wings = b.Wings,
                    District = (byte)ResponseTimeOverlay.DistrictAt(map, b.Position.x, b.Position.y),
                });
            }

            DistrictComparison coverage = CoverageOf(em, map);
            ServiceRegistry registry = ServiceRegistry.Current;
            ServiceDispatcher dispatcher = ServiceDispatchSystem.Of(game);
            ResponseReport responses = ResponseReport.Of(dispatcher?.Responses.Samples, (x, z) => ResponseTimeOverlay.DistrictAt(map, x, z));
            int departmentBp = world.Budget.ServiceLevelBp(Departments.Services);
            ServiceLevels levels = ServiceLevelStore.Of(em);

            List<ServiceLevelRow> rows = ServiceLevelReport.Build(registry, samples, levels, departmentBp, s_ServiceDistrict,
                world.PublicStaff.MonthlyWagesCents,
                (category, district) => ServedShare(coverage, registry, category, district),
                (category, district) => responses.Of(district, category));

            DistrictChips(map);
            m_Body.Add(Ui.Text("The level is for the whole town. The figures below are for the part of the town picked above.", "os-note", "os-wrap"));
            foreach (ServiceLevelRow row in rows) m_Body.Add(ServiceRow(row));
        }

        /// <summary>The whole town and each district, as buttons that pick whose figures show.</summary>
        void DistrictChips(TerrainMap map)
        {
            var chips = Ui.Box("os-row", "os-wrap");
            Button town = Ui.IconButton(IconKind.Home, "The whole town", () =>
            {
                s_ServiceDistrict = ServiceLevelReport.Town;
                Build(force: true);
            }, "os-econ-small");
            town.SetSelected(s_ServiceDistrict == ServiceLevelReport.Town);
            chips.Add(town);
            foreach (District d in map.Districts.All)
            {
                byte id = d.Id;
                var chip = Ui.Plain(new Button(() =>
                {
                    s_ServiceDistrict = id;
                    Build(force: true);
                }) { text = d.Name }); // a name a player chose (#1051)
                chip.AddToClassList("os-quiet");
                chip.SetSelected(s_ServiceDistrict == id);
                chips.Add(chip);
            }

            m_Body.Add(chips);
        }

        VisualElement ServiceRow(ServiceLevelRow row)
        {
            ServiceCategory category = row.Category;
            string id = category.Id;
            string name = Translations.T(category.Name);

            // Who may set the level: the state's own services and an office without the right are not the player's to change.
            string refusal = null;
            if (!ServiceOwnership.PlayerRuns(id)) refusal = Translations.T("The state runs this service.");
            else if (!GovernanceSession.LocalMay(ServiceOwnership.LevelPermission(id))) refusal = GovernanceText.Missing(ServiceOwnership.LevelPermission(id));
            else if (PoliticalGate.ServiceLevelPending(id)) refusal = Translations.T("The council is already deciding this service's level.");

            Button less = Small(IconKind.Minus, "Lower the service level", () => SetServiceLevel(id, ServiceLevelReport.Stepped(row.LevelBp, -1)));
            Button more = Small(IconKind.Plus, "Raise the service level", () => SetServiceLevel(id, ServiceLevelReport.Stepped(row.LevelBp, 1)));
            less.SetEnabled(refusal == null && row.LevelBp > 0);
            more.SetEnabled(refusal == null && row.LevelBp < ServiceLevels.FullBp);
            if (refusal != null)
            {
                less.tooltip = refusal;
                more.tooltip = refusal;
            }

            // TRANSLATORS: A text in the economy panels. {0} is a percentage
            string tip = name + "\n" + Translations.T("Its level pays for {0} of the staff its buildings need.", Percent(row.LevelBp));
            // TRANSLATORS: A text in the economy panels. {0} is the count
            if (row.Closed > 0) tip += "\n" + Translations.N(row.Closed, "{0} building is closed", "{0} buildings are closed");
            if (refusal != null) tip += "\n" + refusal;

            var line = Line(new Icon(CategoryGlyph(category)), tip,
                less, Cell(Percent(row.LevelBp), "os-econ-strong"), more,
                Fig(IconKind.Team, StaffText(row), StaffTip(row), row.WorkersShort ? "os-econ-bad" : null));
            line.Add(StaffBar(row));
            // TRANSLATORS: A text in the economy panels, beside the jobs icon. {0} is the count
            line.Add(Fig(IconKind.Jobs, DisplayUnits.Count(row.OpenPosts), Translations.N(row.OpenPosts, "{0} post open", "{0} posts open"), row.OpenPosts > 0 ? "os-econ-bad" : "os-dim"));
            line.Add(Fig(IconKind.Expense, Money(row.CostCents), Translations.T("What the city pays a month for it at this level, wages included"), null));
            line.Add(Fig(IconKind.Home, double.IsNaN(row.Served) ? "–" : DisplayUnits.Permille((int)System.Math.Round(row.Served * 1000.0)),
                double.IsNaN(row.Served)
                    ? Translations.T("Served: it is for the whole town, or nobody here needs it")
                    : Translations.T("Of those it is for (pupils, residents...), the share with a place"), null));
            // TRANSLATORS: A text in the economy panels, beside the clock icon. {0} is a number
            line.Add(Fig(IconKind.Clock, double.IsNaN(row.ResponseMinutes) ? "–" : Translations.T("{0} min", DisplayUnits.Number(row.ResponseMinutes, "0.#")),
                double.IsNaN(row.ResponseMinutes)
                    ? Translations.T("No emergency calls answered here lately")
                    // TRANSLATORS: A text in the economy panels, beside the clock icon. {0} is a number; {1} is a number
                    : Translations.T("Mean time from the call to the first vehicle there, over {0} calls ({1} unanswered)", DisplayUnits.Count(row.Calls), DisplayUnits.Count(row.Unanswered)),
                row.Unanswered > 0 ? "os-econ-bad" : null));
            return line;
        }

        static void SetServiceLevel(string category, int levelBp) => CommandQueue.Enqueue(new SetServiceLevelCommand(category, levelBp));

        static string StaffText(ServiceLevelRow row) => row.Posts <= 0 ? "–" : DisplayUnits.Count(row.Staffed) + " / " + DisplayUnits.Count(row.Posts);

        /// <summary>Why the staff are as many as they are: the level's cut, and posts no one has taken.</summary>
        static string StaffTip(ServiceLevelRow row)
        {
            string tip = Translations.T("Staff at work against the posts its buildings have open");
            // TRANSLATORS: A text in the economy panels. {0} is a number; {1} is a number
            if (row.LevelCutsStaff) tip += "\n" + Translations.T("The level cut its posts from {0} to {1}.", DisplayUnits.Count(row.FullPosts), DisplayUnits.Count(row.Posts));
            // TRANSLATORS: A text in the economy panels. {0} is the count
            if (row.WorkersShort) tip += "\n" + Translations.N(row.OpenPosts, "{0} post stands empty: nobody with the right skills lives within commuting reach, or the pay is too low.",
                "{0} posts stand empty: nobody with the right skills lives within commuting reach, or the pay is too low.");
            return tip;
        }

        static VisualElement StaffBar(ServiceLevelRow row)
        {
            int permille = row.StaffedBp / 10;
            var track = Ui.Box("os-politics-bar");
            track.style.minWidth = 48;
            var fill = Ui.Box("os-politics-bar-fill", permille >= 90 ? "os-politics-good" : permille >= 60 ? "os-politics-mid" : "os-politics-bad");
            fill.style.width = Length.Percent(Mathf.Clamp(permille / 10f, 0f, 100f));
            track.Add(fill);
            // TRANSLATORS: A tooltip in the economy panels. {0} is a percentage
            track.tooltip = Translations.T("Staff at work: {0} of the posts", Percent(row.StaffedBp));
            return track;
        }

        /// <summary>A figure with its picture; the explanation is on mouse-over (already translated).</summary>
        static VisualElement Fig(IconKind icon, string value, string tooltip, string valueClass)
        {
            var stat = Ui.Box("os-stat", "os-econ-stat");
            stat.Add(new Icon(icon));
            Label label = Ui.Raw(value, "os-stat-value");
            if (valueClass != null) label.AddToClassList(valueClass);
            stat.Add(label);
            stat.tooltip = tooltip;
            return stat;
        }

        /// <summary>The category's pictogram, by its glyph name; a public building when it has none.</summary>
        static string CategoryGlyph(ServiceCategory category) =>
            !string.IsNullOrEmpty(category.Icon) && GlyphPictures.Has(category.Icon) ? category.Icon : "building-2";

        static double ServedShare(DistrictComparison coverage, ServiceRegistry registry, string category, int district)
        {
            int index = registry.CategoryIndex(category);
            if (coverage == null || index < 0) return double.NaN;
            DistrictRow row = district == ServiceLevelReport.Town ? coverage.Total(string.Empty) : coverage.Row((byte)district, string.Empty);
            return index < row.ByService.Length ? row.ByService[index] : double.NaN;
        }

        /// <summary>Who is served by what, by district: one pass over every home, kept for a while (the tab opens it, then it refreshes every second).</summary>
        static DistrictComparison CoverageOf(EntityManager em, TerrainMap map)
        {
            string stamp = ServiceBuildings.Version(em) + "/" + map.Districts.Revision + "." + map.DistrictCells.Revision;
            if (s_Coverage != null && stamp == s_CoverageStamp && Time.realtimeSinceStartup - s_CoverageAt < CoverageSeconds) return s_Coverage;
            s_CoverageStamp = stamp;
            s_CoverageAt = Time.realtimeSinceStartup;
            s_Coverage = null;

            // Only read: before the services have run there is no coverage, and the panel makes no entities.
            using EntityQuery state = em.CreateEntityQuery(typeof(ServiceCoverageState));
            if (state.IsEmpty) return null;
            ServiceCoverageMap coverage = ServiceBuildings.Coverage(em);
            if (coverage == null) return null;
            IReadOnlyList<ServiceCategory> services = ServiceRegistry.Current.Categories;
            var comparison = new DistrictComparison(services.Count);
            System.Func<ServiceSite, int>[] clients = Core.Goals.ServedShares.ClientsByCategory(ServiceRegistry.Current);
            foreach (ServiceSite site in ServiceMonthSystem.Sites(em))
            {
                byte district = DistrictLayer.At(map, new float2(site.X, site.Z));
                if (!map.Districts.Contains(district)) district = DistrictSet.None;
                for (int i = 0; i < services.Count; i++)
                {
                    comparison.AddService(district, i, clients[i](site), coverage.ServedBy(site.X, site.Z, services[i].Id) != 0);
                }
            }

            return s_Coverage = comparison;
        }
    }
}
