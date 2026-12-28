using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>pit</c> console command (issue #135): what restoring the open
    /// pit around a point would cost each way, and restoring it
    /// (<see cref="RestorePitCommand"/>).
    /// </summary>
    public static class OpenPitConsole
    {
        const string Usage = "Usage: pit <x> <z> [radius] | restore <fill|landscape|lake> <x> <z> [radius]";
        const float DefaultRadius = 150f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "pit",
            Usage = "<x> <z> [radius] | restore <fill|landscape|lake> <x> <z> [radius]",
            Help = "Shows what restoring the worked-out quarry or clay pit nearest a map point (looked for within a radius in metres, 150 by default) would cost: backfilled, landscaped or flooded as a lake; or restores it.",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            if (!MapSession.HasMap) return Translations.T("No map is open.");
            if (args.Length >= 4 && args[0].ToLowerInvariant() == "restore")
            {
                if (!TryMethod(args[1], out PitRestoration method) || !TryPoint(args, 2, out float2 at)) return Usage;
                float radius = DefaultRadius;
                if (args.Length > 4 && !float.TryParse(args[4], NumberStyles.Float, Inv, out radius)) return Usage;
                CommandQueue.Enqueue(new RestorePitCommand(method, at, radius));
                // TRANSLATORS: Console output in the open pit console. {0} is a number
                return Translations.T("Restoring the pit within {0} m.", DisplayUnits.Number(radius, "0"));
            }

            if (args.Length >= 2 && TryPoint(args, 0, out float2 point))
            {
                float radius = DefaultRadius;
                if (args.Length > 2 && !float.TryParse(args[2], NumberStyles.Float, Inv, out radius)) return Usage;
                return Quote(point, radius);
            }

            return Usage;
        }

        static bool TryMethod(string text, out PitRestoration method)
        {
            switch (text.ToLowerInvariant())
            {
                case "fill": method = PitRestoration.Fill; return true;
                case "landscape": method = PitRestoration.Landscape; return true;
                case "lake": method = PitRestoration.Lake; return true;
                default: method = default; return false;
            }
        }

        static bool TryPoint(string[] args, int first, out float2 at)
        {
            at = default;
            if (!float.TryParse(args[first], NumberStyles.Float, Inv, out float x) || !float.TryParse(args[first + 1], NumberStyles.Float, Inv, out float z)) return false;
            at = new float2(x, z);
            return true;
        }

        static string Quote(float2 at, float radius)
        {
            var ground = new TerrainPitGround(MapSession.Current);
            Unity.Entities.EntityManager em = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            bool free = Core.GameSession.IsScenarioEditor;
            PitRestorationPlan fill = RestorePitCommand.PlanFor(em, ground, PitRestoration.Fill, at, radius, free);
            if (fill.Refusal != null) return Translations.T(fill.Refusal);
            PitRestorationPlan landscape = RestorePitCommand.PlanFor(em, ground, PitRestoration.Landscape, at, radius, free);
            PitRestorationPlan lake = RestorePitCommand.PlanFor(em, ground, PitRestoration.Lake, at, radius, free);
            // TRANSLATORS: Console output in the open pit console. {0} is a number; {1} is a number; {2} is an amount of money; {3} is a number; {4} is an amount of money
            string text = Translations.T("Pit floor at {0} m. Backfilling it ({1} m³) costs {2}; landscaping it ({3} m³) {4}.",
                DisplayUnits.Number(fill.FloorY, "0.0"), DisplayUnits.Number((float)fill.FillCubicMetres, "0"), DisplayUnits.Money(fill.CostCents / 100.0),
                DisplayUnits.Number((float)landscape.FillCubicMetres, "0"), DisplayUnits.Money(landscape.CostCents / 100.0));
            string lakeText = lake.Refusal != null
                ? Translations.T(lake.Refusal)
                // TRANSLATORS: Console output in the open pit console. {0} is a number; {1} is an amount of money
                : Translations.T("A lake at {0} m costs {1}.", DisplayUnits.Number(lake.LakeLevel, "0.0"), DisplayUnits.Money(lake.CostCents / 100.0));
            return text + " " + lakeText;
        }
    }
}
