using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The console's <c>bus wizard</c> (issue #715) and <c>bus suggest</c> (issue #716): a line planned from its two ends, and the lines suggested.</summary>
    static class LineWizardConsole
    {
        /// <param name="args">As typed after <c>bus</c>: <c>wizard</c> first.</param>
        internal static string Wizard(World world, string[] args)
        {
            string usage = Translations.T("Use: bus wizard <depot #>|nearest <x> <z> <x> <z> [kind <kind>], the number from bus list, in metres on the map.");
            if (world == null || !world.IsCreated || !MapSession.HasMap) return Translations.T("No city is running.");
            if (args.Length != 6 && (args.Length != 8 || args[6].ToLowerInvariant() != "kind")) return usage;
            var request = new WizardRequest { Editor = GameSession.IsScenarioEditor };
            if (args[1].ToLowerInvariant() != "nearest")
            {
                List<(Entity e, TransportFacility f)> all = TransportEditor.Facilities(world.EntityManager);
                if (!int.TryParse(args[1].TrimStart('#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || n < 1 || n > all.Count) return usage;
                request.Depot = all[n - 1].e;
            }

            var at = new float[4];
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(args[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out at[i]) || float.IsNaN(at[i]) || float.IsInfinity(at[i])) return usage;
            }

            if (args.Length == 8)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is the args
                if (!LineKinds.TryParse(args[7], out TransitMode kind)) return Translations.T("'{0}' is not a kind of line: bus, trolleybus, coach, tram, metro, commuter, intercity or high_speed.", args[7]);
                request.Kind = kind;
            }

            request.Start = Ground(at[0], at[1]);
            request.End = Ground(at[2], at[3]);
            WizardPlan plan = TransportEditor.PlanLine(world.EntityManager, request);
            if (!plan.Ready) return Translations.T(plan.Reason);
            CommandQueue.Enqueue(AddBusLineCommand.FromPlan(plan, request.Editor));
            return Describe(plan);
        }

        /// <param name="args">As typed after <c>bus</c>: <c>suggest</c> first.</param>
        internal static string Suggest(World world, string[] args)
        {
            TransportTool tool = UnityEngine.Object.FindAnyObjectByType<TransportTool>();
            if (world == null || !world.IsCreated || !MapSession.HasMap || tool == null) return Translations.T("No city is running.");
            tool.FindSuggestionsNow(world);
            if (args.Length == 1)
            {
                if (tool.Suggestions.Count == 0) return Translations.T("No line to suggest: too few people commute where no line takes them, or no bus depot with room can be reached from there.");
                var sb = new StringBuilder();
                for (int i = 0; i < tool.Suggestions.Count; i++)
                {
                    if (i > 0) sb.Append('\n');
                    SuggestedLine s = tool.Suggestions[i];
                    sb.Append(i + 1).Append(". ").Append(TransportTool.Words(s)).Append(' ').Append(Describe(s.Plan));
                }

                return sb.ToString();
            }

            if (args.Length != 3 || args[1].ToLowerInvariant() != "open" || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ||
                n < 1 || n > tool.Suggestions.Count)
            {
                return Translations.T("Use: bus suggest [open <n>], the number from bus suggest.");
            }

            WizardPlan plan = tool.Suggestions[n - 1].Plan;
            CommandQueue.Enqueue(AddBusLineCommand.FromPlan(plan, GameSession.IsScenarioEditor));
            return Describe(plan);
        }

        static string Describe(WizardPlan plan) =>
            // TRANSLATORS: Console output, a line about to be opened. {0} is the number of its stops both ways, {1} its length there and back, {2} its vehicles, {3} its price
            Translations.T("Stops: {0}, there and back: {1}, vehicles: {2}, price: {3}.", DisplayUnits.Count(plan.Stops.Out.Count + plan.Stops.Back.Count),
                DisplayUnits.Kilometres(plan.Figures.RoundKm * 1000.0), DisplayUnits.Count(plan.Figures.Vehicles), MunicipalBudget.Money(plan.Figures.TotalCents));

        static float3 Ground(float x, float z) => new float3(x, MapSession.GroundHeight(x, z), z);
    }
}
