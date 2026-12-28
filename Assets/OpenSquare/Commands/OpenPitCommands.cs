using System.Collections.Generic;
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

        /// <summary>The samples of the pit nearest a point of the open map; empty when there is none.</summary>
        public static List<(int i, int j)> OutlineAt(IPitGround ground, float2 at, float radius) => OpenPits.Outline(ground, OpenPitSession.EverDug, at.x, at.y, radius);

        /// <summary>What restoring the pit nearest a point of the open map would do and cost, leaving the ground under roads, lines and buildings.</summary>
        public static PitRestorationPlan PlanFor(EntityManager entityManager, IPitGround ground, PitRestoration method, float2 at, float radius, bool free) =>
            PlansFor(entityManager, ground, OutlineAt(ground, at, radius), at, radius, free, method)[0];

        /// <summary>The same for several ways of restoring one pit, looking only once at what stands there.</summary>
        public static PitRestorationPlan[] PlansFor(EntityManager entityManager, IPitGround ground, List<(int i, int j)> outline, float2 at, float radius, bool free,
            params PitRestoration[] methods)
        {
            // The pit may reach past the search: what stands there is looked up over the pit itself.
            float4 bounds = new float4(at, at);
            foreach ((int i, int j) in outline)
            {
                float2 p = new float2(ground.MinX + i * ground.CellSize, ground.MinZ + j * ground.CellSize);
                bounds = new float4(math.min(bounds.xy, p), math.max(bounds.zw, p));
            }

            float margin = 2f * ground.CellSize;
            GroundStanding standing = outline.Count == 0 ? new GroundStanding()
                : StandingOnGround.NearWithLines(entityManager, bounds + new float4(-margin, -margin, margin, margin));
            TerrainMap map = MapSession.Current;
            var known = new Dictionary<(float, float), bool>();   // samples beside each other ask about the same points
            bool Stands(float x, float z)
            {
                if (!known.TryGetValue((x, z), out bool there)) known[(x, z)] = there = standing.WhyNotDig(x, z, 0f, map.HeightAt(new float2(x, z))) != null;
                return there;
            }

            var plans = new PitRestorationPlan[methods.Length];
            for (int n = 0; n < plans.Length; n++)
            {
                float table = methods[n] == PitRestoration.Lake ? WaterTableAt(at) : float.NaN;
                plans[n] = OpenPits.PlanRestoration(ground, OpenPitSession.EverDug, at.x, at.y, radius, methods[n], table, free, Stands, outline);
            }

            return plans;
        }

        /// <summary>Whether a quarry or clay pit still works a pit.</summary>
        public static bool StillWorked(IPitGround ground, IReadOnlyList<(int i, int j)> outline) =>
            OpenPits.StillWorked(ground, outline, OpenPitSession.Current, EconomySession.Current?.Firms);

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
            List<(int i, int j)> outline = OutlineAt(ground, Centre, Radius);
            if (StillWorked(ground, outline))
            {
                Reason = Translations.Mark("A quarry still works this pit: it can be restored once it closes.");
                return;
            }

            PitRestorationPlan plan = PlansFor(entityManager, ground, outline, Centre, Radius, Editor, Method)[0];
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
