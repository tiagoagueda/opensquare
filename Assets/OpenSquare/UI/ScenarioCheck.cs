using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Plays a shipped scenario by itself from its first day to its end or
    /// its last deadline (#1793, docs/RULESETS.md "The shipped scenarios'
    /// towns"), to see whether its goals can be met from its town in its time.
    /// Run by hand, never in CI, with or without graphics:
    /// <c>-osscenariocheck &lt;id&gt; -osscenariocheckout &lt;folder&gt;</c>.
    /// Once a month <see cref="ScenarioGrowth"/> decides, and the decisions
    /// go through the commands an ordinary player gives, paid and voted on:
    /// nothing is free or unlocked. Writes <c>&lt;id&gt;.csv</c> (a row a
    /// month) and <c>&lt;id&gt;.txt</c> (the goals, met or not, and when).
    /// <c>-osscenariocheckquit</c> quits when done: exit code 0 when the
    /// scenario was won, 3 when it was not, 2 when the check itself failed.
    /// It only grows the town: it draws no bus or rail lines, asks the state
    /// for nothing and repairs nothing, so a goal about those says "not met"
    /// without that meaning it cannot be.
    /// </summary>
    public sealed class ScenarioCheck : MonoBehaviour
    {
        public const string Flag = "-osscenariocheck", OutFlag = "-osscenariocheckout", QuitFlag = "-osscenariocheckquit", MinutesFlag = "-osscenariocheckminutes";
        const string LogPrefix = "OpenSquare: scenario check: ";

        /// <summary>Real minutes a check may take unless the switch gives more: ten years run in a few hours.</summary>
        const double DefaultMinutes = 360;

        /// <summary>A zone waits this many months for the land-use plan's vote before the block is given up.</summary>
        const int ZoneMonths = 12;

        /// <summary>The loan taken when the reserve is short, in the game's currency, and its years: one a year at most, and none on top of another.</summary>
        const long Loan = 1_000_000;
        const int LoanYears = 10;

        static readonly string[] s_Stats =
        {
            "population", "households", "homes", "jobs", "unemployment_rate", "approval", "player_is_mayor", "money", "debt", "monthly_income", "monthly_spending",
            "commute_minutes", "bus_lines", "rail_lines", "abandoned_buildings", "damaged_buildings", "water_supplied",
        };

        ScenarioTownPlan m_Plan;
        string m_Out;
        int m_ExitCode = 2;
        ScenarioTownWatch m_Watch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string id = DevCommandLine.Value(Flag);
            if (id == null || FindAnyObjectByType<ScenarioCheck>() != null) return;
            ScenarioTownPlan plan = ScenarioTowns.Find(id);
            if (plan == null)
            {
                Debug.LogError(LogPrefix + $"no scenario '{id}'; there are {string.Join(", ", ScenarioTowns.All.Select(p => p.Id))}");
                if (DevCommandLine.Has(QuitFlag)) GameFlow.Quit(2);
                return;
            }

            var go = new GameObject("ScenarioCheck");
            DontDestroyOnLoad(go);
            ScenarioCheck check = go.AddComponent<ScenarioCheck>();
            check.m_Plan = plan;
            check.m_Out = Path.GetFullPath(DevCommandLine.Value(OutFlag) ?? Path.Combine(Application.persistentDataPath, "ScenarioChecks"));
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            string minutes = DevCommandLine.Value(MinutesFlag);
            m_Watch = new ScenarioTownWatch(Time.realtimeSinceStartupAsDouble, minutes == null ? DefaultMinutes : ScenarioTownWatch.LimitMinutes(minutes));
            IEnumerator play = Play();
            while (true)
            {
                bool more;
                try
                {
                    more = play.MoveNext();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    Debug.LogError(LogPrefix + "stopped: " + e.Message);
                    break;
                }

                if (!more) break;
                if (m_Watch.OverTime(Time.realtimeSinceStartupAsDouble))
                {
                    Debug.LogError(LogPrefix + $"gave up after {m_Watch.Minutes(Time.realtimeSinceStartupAsDouble):0} minutes ({MinutesFlag} gives more)");
                    break;
                }

                yield return play.Current;
            }

            FrameTickBudget.FlatOutSeconds = 0;
            GameSpeed.Set(true, 1);
            Debug.Log(LogPrefix + $"{m_Plan.Id}: exit code {m_ExitCode} after {m_Watch.Minutes(Time.realtimeSinceStartupAsDouble):0.0} minutes");
            if (DevCommandLine.Has(QuitFlag)) GameFlow.Quit(m_ExitCode);
        }

        IEnumerator Play()
        {
            while (!GameFlow.InMenu) yield return null;
            for (int f = 0; f < 10; f++) yield return null;

            GameSetup setup = GameSetup.ForNewGame();
            setup.Mode = GameMode.Scenario;
            setup.ScenarioId = ScenarioTowns.PackageId + "/" + m_Plan.Id;
            setup.Seed = m_Plan.Seed;
            var errors = new List<string>();
            if (!GameFlow.StartGame(setup, null, null, errors))
            {
                Debug.LogError(LogPrefix + "the game did not start: " + string.Join(" ", errors));
                yield break;
            }

            while (GameFlow.InMenu || !MapSession.HasMap || World.DefaultGameObjectInjectionWorld == null) yield return null;
            for (int f = 0; f < 30; f++) yield return null;
            Scenario scenario = Scenarios.Current;
            if (scenario == null)
            {
                Debug.LogError(LogPrefix + "the scenario is not running");
                yield break;
            }

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            ScenarioTownBuilder.TownLayout layout = ScenarioTownBuilder.TownLayout.OfPlan(m_Plan, MapSession.Current);
            if (layout == null)
            {
                Debug.LogError(LogPrefix + "the scenario does not run on its town's generated map");
                yield break;
            }

            AutoPause.Choices = null;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            FrameTickBudget.FlatOutSeconds = 0.5;
            GameSpeed.Set(false, GameSpeed.Fastest);

            Directory.CreateDirectory(m_Out);
            using var csv = new StreamWriter(Path.Combine(m_Out, m_Plan.Id + ".csv"), false, new UTF8Encoding(false));
            csv.WriteLine("date,blocks,refused," + string.Join(",", s_Stats));
            var growth = new ScenarioGrowth(m_Plan);
            var zones = new List<(float2 at, string zone, int since)>();
            long last = scenario.LatestDeadlineMs ?? Now(em) + 10L * 366 * GameCalendar.MsPerDay;
            int refused = 0, month = 0, lastLoan = -12, calendarMonth = -1;
            while (RulesStateAccess.State(em).Outcome == ScenarioOutcome.Running && Now(em) <= last)
            {
                if (GameSpeed.Paused) GameSpeed.Set(false, GameSpeed.Fastest);
                if (m_Watch.Stalled(Time.realtimeSinceStartupAsDouble, Now(em), GameSpeed.Paused))
                {
                    Debug.LogError(LogPrefix + $"the calendar has not moved from {GameCalendar.ToDate(Now(em))} for {m_Watch.StallSeconds:0} s");
                    yield break;
                }

                if (GameCalendar.ToDate(Now(em)).Month == calendarMonth)
                {
                    yield return null;
                    continue;
                }

                calendarMonth = GameCalendar.ToDate(Now(em)).Month;
                month++;
                TownMonth town = Read();
                csv.WriteLine(string.Join(",", new[] { GameCalendar.ToDate(Now(em)).ToString(), growth.Blocks.ToString(CultureInfo.InvariantCulture), refused.ToString(CultureInfo.InvariantCulture) }
                    .Concat(s_Stats.Select(s => RuleStats.Has(s) ? RuleStats.ReadForScript(s).ToString("0.####", CultureInfo.InvariantCulture) : string.Empty))));
                csv.Flush();
                if (month % 12 == 1) Debug.Log(LogPrefix + $"{GameCalendar.ToDate(Now(em))}: {town.Population:0} residents, {town.Money:0} in the bank, {growth.Blocks} blocks added");

                // ---- Zones still waiting for the plan's vote ----
                foreach ((float2 at, string zone, int since) waiting in zones.ToList())
                {
                    var zone = new ZoneAreaCommand(ZoneShape.Fill, waiting.at, waiting.at, ZoneSelection.MinDepth, waiting.zone, false);
                    CommandQueue.Enqueue(zone);
                    while (CommandQueue.PendingCount > 0) yield return null;
                    if (zone.CellsChanged > 0) zones.Remove(waiting);
                    else if (month - waiting.since >= ZoneMonths)
                    {
                        Debug.LogWarning(LogPrefix + $"a block was never zoned {waiting.zone}: {zone.Reason}");
                        zones.Remove(waiting);
                    }
                }

                // ---- Money ----
                double free = ScenarioGrowth.Free(town);
                if (free <= 0)
                {
                    if (town.Debt <= 0 && month - lastLoan >= 12)
                    {
                        lastLoan = month;
                        CommandQueue.Enqueue(new TakeLoanCommand(Loan * 100, LoanYears, false));
                    }

                    continue;
                }

                // ---- New blocks: a service that is due first, then what the town needs ----
                List<int> due = growth.ServicesDue(town.Population);
                int wanted = Math.Max(growth.BlocksWanted(town, month), due.Count > 0 ? 1 : 0);
                for (int tries = 0; wanted > 0 && free > 0 && tries < 40; tries++)
                {
                    (int c, int r)? next = growth.Next();
                    if (next == null) break;
                    (int c, int r) = next.Value;
                    StreetGrid main = layout.Main;
                    float2 centre = ScenarioTownBuilder.TownLayout.BlockCentre(main, c, r);
                    double cost = RoadBills.GridCents(em, new StreetGrid(centre.x, centre.y, main.Angle, 1, 1, main.BlockSize), null, null, TerraformContext.Game) / 100.0;
                    if (cost > free) break;
                    bool whole = true;
                    foreach (ScenarioGrowth.Edge side in growth.Missing(c, r))
                    {
                        (int ec, int er) = side.End;
                        float2 from = Node(main, side.C, side.R), to = Node(main, ec, er);
                        var street = new BuildRoadCommand(Bezier3.Line(new float3(from.x, 0f, from.y), new float3(to.x, 0f, to.y)), TerraformContext.Game);
                        CommandQueue.Enqueue(street);
                        while (CommandQueue.PendingCount > 0) yield return null;
                        if (street.SegmentsCreated > 0) growth.BuiltSide(side);
                        else whole = false;
                    }

                    free -= cost;
                    if (!whole)
                    {
                        refused++;
                        growth.Refuse(c, r);
                        continue;
                    }

                    if (due.Count > 0)
                    {
                        // The block is the service's, kept free of zones; a refusal (locked still, no money) is asked again next month.
                        ServiceType type = TypeOf(ScenarioGrowth.Services[due[0]].service);
                        PlaceServiceBuildingCommand service = type == null ? null : new PlaceServiceBuildingCommand(type.Id, centre, math.degrees(main.Angle), false);
                        if (service != null)
                        {
                            CommandQueue.Enqueue(service);
                            while (CommandQueue.PendingCount > 0) yield return null;
                        }

                        if (service == null || service.Placed > 0 || service.Proposed)
                        {
                            free -= (service?.CostCents ?? 0) / 100.0;
                            growth.ServiceBuilt(due[0]);
                            due.RemoveAt(0);
                            if (service != null)
                            {
                                growth.Built(c, r, month);
                                wanted--;
                                continue;
                            }
                        }
                        else due.Clear(); // the block goes to homes instead
                    }

                    TownBlock kind = growth.NextKind(town);
                    string zoneId = ScenarioTownBuilder.TownLayout.ZoneFor(Rules.Current, kind);
                    growth.Built(c, r, month);
                    wanted--;
                    if (zoneId == null) continue;
                    CommandQueue.Enqueue(new ChangeLandUsePlanCommand(centre, main.BlockSize * 0.5f, ScenarioTownBuilder.TownLayout.UseOf(Rules.Current, zoneId), PlanAuthority.Player, false));
                    while (CommandQueue.PendingCount > 0) yield return null;
                    var fill = new ZoneAreaCommand(ZoneShape.Fill, centre, centre, ZoneSelection.MinDepth, zoneId, false);
                    CommandQueue.Enqueue(fill);
                    while (CommandQueue.PendingCount > 0) yield return null;
                    if (fill.CellsChanged == 0) zones.Add((centre, zoneId, month));
                }
            }

            WriteSummary(em, scenario);
        }

        void WriteSummary(EntityManager em, Scenario scenario)
        {
            ScenarioOutcome outcome = RulesStateAccess.State(em).Outcome;
            var text = new StringBuilder();
            text.AppendLine($"{m_Plan.Id}: {outcome} on {GameCalendar.ToDate(Now(em))}, {RuleStats.ReadForScript("population"):0} residents");
            foreach (Objective goal in scenario.Objectives)
            {
                bool settled = RulesStateAccess.HasObjective(em, goal.Id, out bool failed);
                text.AppendLine($"{(settled && !failed ? "met    " : "not met")} {goal.Id}{(goal.Optional ? " (optional)" : string.Empty)}: {goal.Text}");
            }

            string path = Path.Combine(m_Out, m_Plan.Id + ".txt");
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            Debug.Log(LogPrefix + text);
            m_ExitCode = outcome == ScenarioOutcome.Won ? 0 : 3;
        }

        static TownMonth Read() => new TownMonth
        {
            Population = RuleStats.ReadForScript("population"), Homes = RuleStats.ReadForScript("homes"), Households = RuleStats.ReadForScript("households"),
            Jobs = RuleStats.ReadForScript("jobs"), Unemployment = RuleStats.ReadForScript("unemployment_rate"), Money = RuleStats.ReadForScript("money"),
            MonthlySpending = RuleStats.ReadForScript("monthly_spending"), Debt = RuleStats.ReadForScript("debt"),
        };

        /// <summary>The service of this id, else the first of its category (<c>police.station</c>: <c>police</c>), or null.</summary>
        static ServiceType TypeOf(string id) =>
            ServiceRegistry.Current.Types.FirstOrDefault(t => t.Id == id)
            ?? ServiceRegistry.Current.Types.FirstOrDefault(t => t.CategoryId == id || id.StartsWith(t.CategoryId + ".", StringComparison.Ordinal));

        /// <summary>A crossing of the first grid's streets, carried on outside it.</summary>
        static float2 Node(in StreetGrid grid, int c, int r)
        {
            float u = (c - grid.Columns * 0.5f) * grid.BlockSize, v = (r - grid.Rows * 0.5f) * grid.BlockDepth;
            float cos = math.cos(grid.Angle), sin = math.sin(grid.Angle);
            return new float2(grid.CentreX + u * cos - v * sin, grid.CentreZ + u * sin + v * cos);
        }

        static long Now(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return query.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0L;
        }
    }
}
