using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Economy;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>survey</c> console command (issue #133): the resource surveys
    /// under way; what a survey would cost and take; commissioning one; and
    /// what surveys know of each resource at a point.
    /// </summary>
    public static class ResourceSurveyConsole
    {
        const string Usage = "Usage: survey | survey quote <geophysics|boreholes> <x> <z> [radius] | survey <geophysics|boreholes> <x> <z> [radius] | survey at <x> <z>";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "survey",
            Usage = "[[quote] <geophysics|boreholes> <x> <z> [radius] | at <x> <z>]",
            Help = "Lists the resource surveys under way; quotes or commissions a survey of a disc of ground (geophysics: cheap and rough, up to 2 km; boreholes: dear and close, up to 500 m); or shows what surveys know of each resource at a point.",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            if (!MapSession.HasMap) return Translations.T("No map is open.");
            ResourceDeposits deposits = ResourceSurveySession.Deposits;
            if (deposits == null) return Translations.T("This map has no geology.");
            if (args.Length == 0) return UnderWay();

            string verb = args[0].ToLowerInvariant();
            if (verb == "at")
            {
                return args.Length >= 3 && TryPoint(args, 1, out float2 at) ? Known(deposits, at) : Usage;
            }

            bool quote = verb == "quote";
            int first = quote ? 1 : 0;
            if (args.Length < first + 3 || !ResourceSurveys.TryParse(args[first], out SurveyMethod method) || !TryPoint(args, first + 1, out float2 centre)) return Usage;
            float radius = ResourceSurveys.DefaultRadius(method);
            if (args.Length > first + 3 && !float.TryParse(args[first + 3], NumberStyles.Float, Inv, out radius)) return Usage;
            radius = ResourceSurveys.ClampRadius(method, radius);
            int cells = ResourceSurveys.Quote(deposits, method, centre.x, centre.y, radius, out long cents, out int days);
            if (quote)
            {
                // TRANSLATORS: Console output in the resource survey console. {0} is a number; {1} is the method name; {2} is the cells; {3} is an amount of money; {4} is the days; {5} is the uncertainty permille
                return Translations.T("Surveying {0} m around by {1}: {2} cells, {3}, {4} days, ± {5} %.", DisplayUnits.Number(radius, "0"), MethodName(method),
                    cells, DisplayUnits.Money(cents / 100.0), days, ResourceSurveys.UncertaintyPermille(method) / 10);
            }

            CommandQueue.Enqueue(new CommissionSurveyCommand(method, centre, radius));
            // TRANSLATORS: Console output in the resource survey console. {0} is the method name; {1} is a number; {2} is an amount of money; {3} is the days
            return Translations.T("Commissioning a survey by {0} of {1} m around: {2}, {3} days.", MethodName(method), DisplayUnits.Number(radius, "0"),
                DisplayUnits.Money(cents / 100.0), days);
        }

        public static string MethodName(SurveyMethod method) =>
            // TRANSLATORS: "boreholes": Console output in the resource survey console. Short text: keep the translation short too | "geophysics": Console output in the resource survey console. Short text: keep the translation short too
            method == SurveyMethod.Boreholes ? Translations.T("boreholes") : Translations.T("geophysics");

        static bool TryPoint(string[] args, int first, out float2 at)
        {
            at = default;
            if (!float.TryParse(args[first], NumberStyles.Float, Inv, out float x) || !float.TryParse(args[first + 1], NumberStyles.Float, Inv, out float z)) return false;
            at = new float2(x, z);
            return true;
        }

        static string UnderWay()
        {
            ResourceSurveys surveys = ResourceSurveySession.Current;
            // TRANSLATORS: Console output in the resource survey console. {0} is the finished
            if (surveys.Jobs.Count == 0) return Translations.T("No surveys under way ({0} finished).", surveys.Finished);
            // TRANSLATORS: Console output in the resource survey console. {0} is the count; {1} is the finished
            var sb = new StringBuilder(Translations.T("Surveys under way: {0} ({1} finished).", surveys.Jobs.Count, surveys.Finished));
            foreach (SurveyJob job in surveys.Jobs)
            {
                // TRANSLATORS: Console output in the resource survey console. {0} is the job; {1} is the method name; {2} is a number; {3} is a number; {4} is a number; {5} is the cells done; {6} is the cells; {7} is the end day
                sb.Append('\n').Append(Translations.T("#{0} {1}, {2} m around ({3}, {4}): {5} of {6} cells, done on day {7}.", job.Id, MethodName(job.Method),
                    DisplayUnits.Number(job.Radius, "0"), DisplayUnits.Number(job.X, "0"), DisplayUnits.Number(job.Z, "0"), job.CellsDone, job.Cells, job.EndDay));
            }

            return sb.ToString();
        }

        static string Known(ResourceDeposits deposits, float2 at)
        {
            deposits.CellOf(at.x, at.y, out int i, out int j);
            // TRANSLATORS: Console output in the resource survey console. {0} is a number; {1} is a number
            var sb = new StringBuilder(Translations.T("What surveys know at ({0}, {1}):", DisplayUnits.Number(at.x, "0"), DisplayUnits.Number(at.y, "0")));
            foreach (ResourceKind kind in ResourceDeposits.Kinds)
            {
                string name = Translations.T(GeologyUnits.Label(kind));
                if (!deposits.IsSurveyed(kind, i, j))
                {
                    // TRANSLATORS: Console output in the resource survey console. {0} is a name
                    sb.Append('\n').Append(Translations.T("{0}: not surveyed.", name));
                    continue;
                }

                float left = deposits.KnownRemaining(kind, i, j);
                string amount = ResourceDeposits.UnitOf(kind) == ResourceUnit.MegawattHours
                    // TRANSLATORS: Console output in the resource survey console. {0} is a number
                    ? Translations.T("{0} MWh", DisplayUnits.Number(left, "#,0"))
                    // TRANSLATORS: Console output in the resource survey console. {0} is a number
                    : Translations.T("{0} t", DisplayUnits.Number(left, "#,0"));
                // TRANSLATORS: Console output in the resource survey console. {0} is a name; {1} is the amount; {2} is the uncertainty at
                sb.Append('\n').Append(Translations.T("{0}: about {1} left (± {2} %).", name, amount, deposits.UncertaintyAt(kind, i, j) / 10));
            }

            return sb.ToString();
        }
    }
}
