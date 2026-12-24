using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Suggested bus lines (issue #716): with the line tool open and no line begun, broad dashed corridors where many
    /// people commute and no line serves both ends (<see cref="LineSuggestions"/>). Under the pointer one says what it
    /// would do; clicked, it goes into the wizard with the nearest connected depot, and Enter builds it. The city is
    /// read over several frames when the tool opens, and again on another day; when lines or stops change, only the
    /// corridors are looked for again. Nothing is saved.
    /// </summary>
    public sealed partial class TransportTool
    {
        const int HouseholdsPerFrame = 3000;

        /// <summary>Seconds of work on the corridors a frame may take, and the dashes' length and gap, metres.</summary>
        const float CorridorSeconds = 0.004f, Dash = 34f, Gap = 22f;
        const float SuggestionGrab = 22f;

        enum Looking
        {
            Idle,
            Reading,
            Growing,
            Done,
        }

        /// <summary>Whether suggestions show while no line is begun (the lightbulb).</summary>
        public bool ShowSuggestions { get; set; } = true;

        readonly List<SuggestedLine> m_Suggestions = new List<SuggestedLine>();
        readonly List<WayMeasure> m_SuggestedWays = new List<WayMeasure>();
        readonly StopCatchment m_SuggestedCatchment = new StopCatchment();
        readonly WizardCache m_SuggestCache = new WizardCache();
        LineSuggestions m_Commuters;
        Entity[] m_Households;
        int m_NextHousehold;
        Looking m_Looking;
        long m_LookedDay = long.MinValue;
        uint m_LookedVersion;
        World m_LookedWorld;

        /// <summary>The suggested lines, the largest corridor first.</summary>
        public IReadOnlyList<SuggestedLine> Suggestions => m_Suggestions;

        /// <summary>Goes up whenever <see cref="Suggestions"/> changes, for the numbers on the map.</summary>
        public int SuggestionChanges { get; private set; }

        /// <summary>The suggestion under the pointer, or -1.</summary>
        public int HoveredSuggestion { get; private set; } = -1;

        int m_PointedSuggestion = -1;

        /// <summary>The pointer is over a suggestion's number, or -1: over none.</summary>
        public void PointSuggestion(int index) => m_PointedSuggestion = index;

        /// <summary>Whether suggestions are on the map now: the line tool is open, for buses or any kind, and no line is begun.</summary>
        public bool SuggestionsShown => ShowSuggestions && WizardOn && !m_Depot.HasValue && !m_From.HasValue && !m_To.HasValue &&
            (!LineKind.HasValue || LineKind.Value == TransitMode.Bus);

        /// <summary>Shows or hides the suggestions; showing them opens the line tool with the wizard.</summary>
        public void ToggleSuggestions()
        {
            if (WizardOn)
            {
                ShowSuggestions = !ShowSuggestions;
                return;
            }

            ShowSuggestions = true;
            SelectDrawing(LineDrawing.Wizard);
        }

        /// <summary>Puts a suggestion into the wizard; false when there is no such one.</summary>
        public bool LoadSuggestion(int index)
        {
            if (index < 0 || index >= m_Suggestions.Count) return false;
            SuggestedLine s = m_Suggestions[index];
            LoadWizard(s.Start, s.End, System.Array.Empty<float3>(), s.Plan.Mode);
            return true;
        }

        /// <summary>Looks for the suggestions to the end now, for the console and scripts.</summary>
        public void FindSuggestionsNow(World world)
        {
            StartLooking(world, false);
            while (m_Looking != Looking.Done) Look(world, true);
        }

        /// <summary>One frame's part of looking for lines to suggest.</summary>
        void FollowSuggestions(World world)
        {
            HoveredSuggestion = SuggestionsShown && m_PointedSuggestion < m_Suggestions.Count ? m_PointedSuggestion : -1;
            if (!SuggestionsShown) return;
            StartLooking(world, true);
            if (m_Looking != Looking.Done) Look(world, false);
        }

        /// <summary>Begins again where the day is another one, and from the corridors where lines or stops are.</summary>
        void StartLooking(World world, bool finishFirst)
        {
            EntityManager em = world.EntityManager;
            using EntityQuery clock = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            long day = clock.CalculateEntityCount() == 1 ? Core.Calendar.GameCalendar.DayNumber(clock.GetSingleton<SimClock>().CalendarMs) : 0;
            uint version = TransportEditor.Version(em);
            bool running = m_Looking == Looking.Reading || m_Looking == Looking.Growing;
            if (m_LookedWorld != world || (day != m_LookedDay && !(running && finishFirst)))
            {
                m_LookedWorld = world;
                m_LookedDay = day;
                m_Commuters = new LineSuggestions();
                using EntityQuery people = em.CreateEntityQuery(ComponentType.ReadOnly<Household>(), ComponentType.ReadOnly<Person>());
                using NativeArray<Entity> households = people.ToEntityArray(Allocator.Temp);
                m_Households = households.ToArray();
                m_NextHousehold = 0;
                m_Looking = Looking.Reading;
                m_LookedVersion = version;
            }
            else if (m_Looking != Looking.Reading && version != m_LookedVersion)
            {
                m_LookedVersion = version;
                BeginCorridors(em);
            }
        }

        void Look(World world, bool all)
        {
            EntityManager em = world.EntityManager;
            if (m_Looking == Looking.Reading)
            {
                int end = all ? m_Households.Length : math.min(m_Households.Length, m_NextHousehold + HouseholdsPerFrame);
                for (; m_NextHousehold < end; m_NextHousehold++)
                {
                    Entity e = m_Households[m_NextHousehold];
                    if (!em.Exists(e) || !em.HasComponent<Household>(e) || !em.HasBuffer<Person>(e)) continue;
                    Household home = em.GetComponentData<Household>(e);
                    if (home.IsHomeless) continue;
                    foreach (Person p in em.GetBuffer<Person>(e, true))
                    {
                        // Those who work beyond the map edge leave it by the lines that do (coaches, trains).
                        if (p.Work.Kind == PlaceKind.Work) m_Commuters.Add(home.HomePosition.xz, p.Work.Position.xz, home.HasCar);
                    }
                }

                if (m_NextHousehold < m_Households.Length) return;
                m_Households = null;
                BeginCorridors(em);
                return;
            }

            float until = Time.realtimeSinceStartup + CorridorSeconds;
            while (!m_Commuters.Done && (all || Time.realtimeSinceStartup < until))
            {
                SuggestedCorridor corridor = m_Commuters.Next();
                if (corridor == null) continue;
                SuggestedLine line = TransportEditor.Suggest(em, corridor, GameSession.IsScenarioEditor, m_SuggestCache);
                if (line == null) m_Commuters.Refuse();
                else
                {
                    line.NewHouseholds = NewlyServed(world, em, line);
                    m_Suggestions.Add(line);
                    m_SuggestedWays.Add(new WayMeasure(line.Plan.Out));
                    SuggestionChanges++;
                }

                if (!all) return; // one route a frame
            }

            if (m_Commuters.Done) m_Looking = Looking.Done;
        }

        void BeginCorridors(EntityManager em)
        {
            m_Commuters.Leave(TransportEditor.ServedStops(em));
            m_Suggestions.Clear();
            m_SuggestedWays.Clear();
            SuggestionChanges++;
            m_Looking = Looking.Growing;
        }

        int NewlyServed(World world, EntityManager em, SuggestedLine line)
        {
            FollowStreets(world);
            if (m_Sites == null || m_SitesWorld != world || Time.unscaledTime >= m_SitesTime + CatchmentSeconds) ReadServed(world, em);
            var stops = new List<(float x, float z)>();
            var heights = new List<float>();
            foreach (List<WizardStop> way in new[] { line.Plan.Stops.Out, line.Plan.Stops.Back })
            {
                foreach (WizardStop s in way)
                {
                    stops.Add((s.At.x, s.At.z));
                    heights.Add(StopHeight(s.At));
                }
            }

            m_SuggestedCatchment.Count(stops, heights, TransitModes.WalkReachMetres(line.Plan.Mode), m_Served, m_Sites, m_Walks);
            return m_SuggestedCatchment.NewHouseholds;
        }

        /// <summary>The pointer over a suggestion: what it would do by the cursor, and a click takes it. False when it is over none.</summary>
        bool SuggestionPointer(EntityManager em, float3 ground, bool click)
        {
            if (!SuggestionsShown || TransportEditor.FindFacility(em, ground, 15f, t => t.IsDepot) != Entity.Null) return false;
            float best = SuggestionGrab;
            HoveredSuggestion = -1;
            for (int i = 0; i < m_SuggestedWays.Count; i++)
            {
                m_SuggestedWays[i].Project(ground.xz, out float away, out _);
                if (away >= best) continue;
                best = away;
                HoveredSuggestion = i;
            }

            if (HoveredSuggestion < 0) return false;
            m_Valid = true;
            m_Reason = null;
            SuggestedLine s = m_Suggestions[HoveredSuggestion];
            CostPreview.Show(new CostQuote { CostCents = GameSession.IsScenarioEditor ? 0 : s.Plan.Figures.TotalCents, Note = Words(s) }, Time.frameCount);
            if (click) LoadSuggestion(HoveredSuggestion);
            return true;
        }

        /// <summary>What a suggested line would do, translated, for mouse-over text.</summary>
        public static string Words(SuggestedLine s) =>
            // TRANSLATORS: Mouse-over text of a suggested bus line. {0} is riders a weekday, {1} households that get a stop near them for the first time, {2} the share of the line's costs its fares cover ("45%")
            Translations.T("Riders a weekday: {0}. Homes newly near a line: {1}. Fares cover {2} of its costs.", DisplayUnits.Count(s.Riders), DisplayUnits.Count(s.NewHouseholds),
                DisplayUnits.Permille(math.min(s.CoverPermille, 9990)));

        /// <summary>The suggestions as broad dashes along the way, the one under the pointer brighter.</summary>
        void SuggestionPreview()
        {
            if (!SuggestionsShown) return;
            for (int i = 0; i < m_SuggestedWays.Count; i++)
            {
                WayMeasure way = m_SuggestedWays[i];
                int bucket = i == HoveredSuggestion ? 2 : 3;
                for (float at = 0f; at < way.Length; at += Dash + Gap)
                {
                    // Two pieces a dash, so it bends with the street.
                    float end = math.min(way.Length, at + Dash), middle = (at + end) * 0.5f;
                    m_Builder.AddRibbon(bucket, way.At(at), way.At(middle), 5f, 1f);
                    m_Builder.AddRibbon(bucket, way.At(middle), way.At(end), 5f, 1f);
                }
            }
        }
    }
}
