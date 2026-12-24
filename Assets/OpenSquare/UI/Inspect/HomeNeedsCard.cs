using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a building's homes need to improve (issue #660), on its card: a
    /// house for each level of <see cref="HomeStandards"/>, those reached lit
    /// (its name and needs on mouse-over), then a row for each need still
    /// missing, with the tool that brings it. Only reads the city.
    /// </summary>
    public static class HomeNeedsCard
    {
        /// <summary>Real seconds the surroundings are used before they are looked at again (the card redraws more often).</summary>
        const float RefreshSeconds = 2f;

        static HomeSurroundings s_Around;
        static World s_For;
        static float s_BuiltAt = float.MinValue;

        /// <summary>The surroundings of the city's homes; null while the services or the utilities have not run yet (the interface makes no entities).</summary>
        static HomeSurroundings Around(EntityManager em)
        {
            if (UtilityStatus.SolvedAtMs == 0) return null;
            if (s_Around != null && s_For == em.World && Time.realtimeSinceStartup - s_BuiltAt < RefreshSeconds) return s_Around;
            using EntityQuery state = em.CreateEntityQuery(typeof(ServiceCoverageState));
            if (state.IsEmpty) return null;
            s_Around = new HomeSurroundings(em);
            s_For = em.World;
            s_BuiltAt = Time.realtimeSinceStartup;
            return s_Around;
        }

        /// <summary>The section, for a finished building with homes that has been looked at.</summary>
        public static void Add(EntityManager em, Entity e, in Building b, InspectView view)
        {
            if (b.Homes <= 0 || !em.HasComponent<HomeStandard>(e)) return;
            HomeStandardState state = em.GetComponentData<HomeStandard>(e).State;
            view.Section(IconKind.Home, Translations.T(HomeStandards.NameOf(state.Level)));
            view.Add(Levels(state.Level));

            HomeSurroundings around = Around(em);
            if (around == null) return;
            HomeNeeds met = around.MetBy(e, b);
            HomeNeeds missing = HomeStandards.Missing(state.Level, met);
            if (missing == HomeNeeds.None)
            {
                if ((int)state.Level >= HomeStandards.Top) return;
                view.Note(HomeSurroundings.Neglected(em, e)
                    ? Translations.T("The building is too run down for its homes to be improved.")
                    : Translations.T("All they need for the next step is here: the owner improves them within some months."));
                return;
            }

            bool losing = HomeStandards.Earned(met) < state.Level;
            view.Section(IconKind.Check, losing ? Translations.T("To stay as they are, these homes need") : Translations.T("To improve, these homes need"));
            foreach (HomeNeeds need in HomeStandards.Each(missing))
            {
                NeedsChecklist.Item(view, Translations.T(HomeStandards.NameOf(need)), false, Tool(need), Why(need));
            }
        }

        /// <summary>A house for each level, lit up to the one the homes are on.</summary>
        static VisualElement Levels(HomeLevel level)
        {
            var row = Ui.Box("os-row");
            for (int l = 1; l <= HomeStandards.Top; l++)
            {
                var step = Ui.Box("os-stat");
                step.Add(new Icon(IconKind.Home));
                step.style.opacity = l <= (int)level ? 1f : 0.25f;
                string needs = string.Join(" · ", HomeStandards.Each(HomeStandards.NeedsOf((HomeLevel)l)).Select(n => Translations.T(HomeStandards.NameOf(n))));
                step.tooltip = Translations.T(HomeStandards.NameOf((HomeLevel)l)) + "\n" + needs;
                row.Add(step);
            }

            return row;
        }

        /// <summary>What to do about a need no single tool brings: the line its map mode ends with (<see cref="LensHelp"/>).</summary>
        static string Why(HomeNeeds need)
        {
            string lens = need == HomeNeeds.Quiet ? "noise" : need == HomeNeeds.CleanAir ? "pollution" : need == HomeNeeds.Safety ? "crime" : null;
            string help = lens == null ? null : LensHelp.For(lens);
            return help == null ? null : Translations.T(help);
        }

        /// <summary>Takes in hand the tool that brings a need, or null when there is no one tool for it.</summary>
        static Action Tool(HomeNeeds need)
        {
            switch (need)
            {
                case HomeNeeds.Power: return Line(UtilityKind.Power);
                case HomeNeeds.Water: return Line(UtilityKind.Water);
                case HomeNeeds.Sewage: return Line(UtilityKind.Sewage);
                case HomeNeeds.Transit: return () => NeedsChecklist.Pick("transport.bus.line");
                case HomeNeeds.Shops:
                    ZoneRules shops = ZoneCatalog.Zones.FirstOrDefault(z => z.AllowsBuildings && z.MainUse == BuildingUse.Shops);
                    return shops == null ? (Action)null : () => NeedsChecklist.Pick("zoning.zone." + shops.Id);
                case HomeNeeds.Safety: return Service(t => t.Has(Crime.SafetyEffect));
                case HomeNeeds.Quiet:
                case HomeNeeds.CleanAir: return null;
                default: return Service(t => HomeServices.Meets(t, need));
            }
        }

        /// <summary>The smallest line of a network that runs along a street of homes: the lowest voltage, else the first offered.</summary>
        static Action Line(UtilityKind kind)
        {
            LineType line = UtilityCatalog.Lines.Where(l => l.Kind == kind && l.Family != UtilityFamilies.Retired && !l.RisingMain)
                .OrderBy(l => kind == UtilityKind.Power ? l.Rating : 0).FirstOrDefault();
            return line == null ? (Action)null : () => NeedsChecklist.Pick(line.Id);
        }

        /// <summary>The cheapest service building on offer that does it.</summary>
        static Action Service(Func<ServiceType, bool> does)
        {
            ServiceType best = null;
            foreach ((ServiceCategory _, List<ServiceType> types) in ServicePlacement.Menu(ServiceRegistry.Current))
            {
                foreach (ServiceType t in types)
                {
                    if (does(t) && (best == null || t.BuildCostCents < best.BuildCostCents)) best = t;
                }
            }

            if (best == null) return null;
            string id = best.Id;
            return () => UnityEngine.Object.FindAnyObjectByType<ServiceTool>()?.Pick(id);
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Around = null;
            s_For = null;
            s_BuiltAt = float.MinValue;
        }
    }
}
