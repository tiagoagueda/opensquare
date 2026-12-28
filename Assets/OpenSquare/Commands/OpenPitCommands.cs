using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Restores the worked-out open pit nearest a point, within a radius (issues
    /// #135 and #1811, <see cref="OpenPits.PlanRestoration"/>): backfills it to the original
    /// ground, landscapes its walls to a gentle hollow, or lets it flood to the
    /// water table as a lake (a play-time <see cref="WaterBodyKind.Basin"/>).
    /// The municipality pays the quote at once (budget line
    /// <c>construction:ground</c>; nothing in the scenario editor). Refused,
    /// with <see cref="Reason"/>, off the map, where no pit was dug, when roads or
    /// buildings stand on all of it, while a
    /// quarry or clay pit still works there, when a lake would not hold, or
    /// when the city cannot afford it. Needs <c>terrain.shape</c>.
    /// </summary>
    public sealed class RestorePitCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.Range("Radius", Radius, 0f, MaxRadius);

        /// <summary>The farthest from the point a pit is looked for, metres.</summary>
        public const float MaxRadius = 1_000f;

        public readonly PitRestoration Method;
        public readonly float2 Centre;
        public readonly float Radius;
        [Net.RulesOnly] public readonly bool Editor;

        public long CostCents { get; private set; }

        /// <summary>The plan carried out; null when refused before planning.</summary>
        public PitRestorationPlan Plan { get; private set; }

        /// <summary>The lake's play-time water body, or 0.</summary>
        public int LakeId { get; private set; }

        /// <summary>Why it was refused (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Reason { get; private set; }

        public RestorePitCommand(PitRestoration method, float2 centre, float radius)
            : this(method, centre, radius, GameSession.IsScenarioEditor)
        {
        }

        public RestorePitCommand(PitRestoration method, float2 centre, float radius, bool editor)
        {
            Method = method;
            Centre = math.round(centre * 100f) / 100f;
            Radius = math.clamp(radius, 0f, MaxRadius);
            Editor = editor;
        }

        /// <summary>The water table at a point of the open map, metres; NaN with no groundwater layer.</summary>
        public static float WaterTableAt(float2 at)
        {
            GroundwaterField field = GroundwaterSession.Field;
            return field == null ? float.NaN : field.TableMm(field.CellOf(at.x, at.y)) / 1000f;
        }

        /// <summary>What restoring the pit nearest a point of the open map would do and cost, leaving the ground under roads and buildings.</summary>
        public static PitRestorationPlan PlanFor(EntityManager entityManager, IPitGround ground, PitRestoration method, float2 at, float radius, bool free)
        {
            // The pit may reach past the search: what stands there is looked up over the pit itself.
            System.Func<int, int, float> ever = OpenPitSession.EverDug;
            float4 bounds = new float4(at, at);
            foreach ((int i, int j) in OpenPits.Outline(ground, ever, at.x, at.y, radius))
            {
                float2 p = new float2(ground.MinX + i * ground.CellSize, ground.MinZ + j * ground.CellSize);
                bounds = new float4(math.min(bounds.xy, p), math.max(bounds.zw, p));
            }

            float margin = 2f * ground.CellSize;
            GroundStanding standing = StandingOnGround.Near(entityManager, bounds + new float4(-margin, -margin, margin, margin));
            TerrainMap map = MapSession.Current;
            float table = method == PitRestoration.Lake ? WaterTableAt(at) : float.NaN;
            return OpenPits.PlanRestoration(ground, ever, at.x, at.y, radius, method, table, free,
                (x, z) => standing.WhyNotDig(x, z, 0f, map.HeightAt(new float2(x, z))) != null);
        }

        /// <summary>Whether a quarry or clay pit still works the pit of a plan.</summary>
        public static bool StillWorked(IPitGround ground, PitRestorationPlan plan) =>
            OpenPits.StillWorked(ground, plan.Outline, OpenPitSession.Current, EconomySession.Current?.Firms);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!MapSession.HasMap)
            {
                Reason = Translations.Mark("That is off the map.");
                return;
            }

            TerrainMap map = MapSession.Current;
            float2 min = map.Definition.Min, max = map.Definition.Max;
            if (Centre.x < min.x || Centre.y < min.y || Centre.x > max.x || Centre.y > max.y)
            {
                Reason = Translations.Mark("That is off the map.");
                return;
            }

            var ground = new TerrainPitGround(map);
            PitRestorationPlan plan = PlanFor(entityManager, ground, Method, Centre, Radius, Editor);
            if (StillWorked(ground, plan))
            {
                Reason = Translations.Mark("A quarry still works this pit: it can be restored once it closes.");
                return;
            }

            if (plan.Refusal != null)
            {
                Reason = plan.Refusal;
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget != null && plan.CostCents > 0 && !budget.CanAfford(plan.CostCents))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            Plan = plan;
            LakeId = OpenPits.ApplyRestoration(ground, plan);
            OpenPitSession.Current.Changed();
            if (budget != null && plan.CostCents > 0)
            {
                CostCents = plan.CostCents;
                budget.Pay("construction:ground", plan.CostCents);
            }
        }
    }
}
