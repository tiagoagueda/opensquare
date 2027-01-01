using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// One application of a terraforming brush to layer 1. Carries its context
    /// (scenario editor or game) so a replay prices it the same way. In a game
    /// the city must afford it like any other build (issue #547): the stroke's
    /// price, on top of earthworks done this tick and not charged yet, within
    /// what <see cref="MunicipalBudget.CanAfford"/> allows, or nothing moves.
    /// The price has the relaying of roads, tracks and poles in it (<see cref="GroundRelay"/>).
    /// It acts where the brush is (<see cref="IPlacedCommand"/>), so a
    /// territorial office may terraform only inside its district.
    /// </summary>
    public sealed class TerraformCommand : ISimCommand, IPlacedCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>The largest brush, metres: the terraform tool's (issue #1050).</summary>
        public const float MaxRadius = 400f;

        /// <summary>Most a brush raises or lowers the ground in one application, metres (a fraction for the other operations).</summary>
        public const float MaxStrength = 10f;

        /// <summary>Furthest the brush's centre may be from the map's centre, metres.</summary>
        public const float MaxCoordinate = 1_000_000f;

        /// <summary>Highest and lowest height a brush levels to, metres.</summary>
        public const float MaxHeight = 10_000f;

        /// <summary>
        /// The brush the tool can make (issue #1050): a peer's copy is made
        /// without the tool, and a brush as wide as the map would make every
        /// machine walk and store every sample of it. Reads the brush only, so
        /// every machine refuses alike.
        /// </summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Centre X", Brush.Centre.x, -MaxCoordinate, MaxCoordinate),
            CommandLimits.Range("Centre Z", Brush.Centre.y, -MaxCoordinate, MaxCoordinate),
            CommandLimits.Range("Radius", Brush.Radius, 0f, MaxRadius),
            CommandLimits.Range("Strength", Brush.Strength, 0f, MaxStrength),
            CommandLimits.Range("TargetHeight", Brush.TargetHeight, -MaxHeight, MaxHeight),
            KnownOperation(Brush.Operation) ? null : $"Operation {(int)Brush.Operation} is not a terraform operation",
            Brush.DetailSpacing == 0 || (TerrainDetail.IsSpacing(Brush.DetailSpacing) && Brush.DetailSpacing >= TerrainDetail.OneMetre)
                ? null : $"DetailSpacing {Brush.DetailSpacing} is not 0, 2, 4 or 8 half-metres",
            Stroke >= 0 ? null : $"Stroke {Stroke} is below 0");

        /// <summary>Whether <paramref name="operation"/> is one the game names.</summary>
        public static bool KnownOperation(TerraformOperation operation) =>
            operation == TerraformOperation.Raise || operation == TerraformOperation.Lower || operation == TerraformOperation.Flatten ||
            operation == TerraformOperation.Smooth || operation == TerraformOperation.Restore;

        public readonly TerraformBrush Brush;
        /// <summary>
        /// Scenario editor or game, from the sender's <see cref="GameSession.TerraformContext"/>.
        /// The rules' only (issue #499): a peer's copy is <see cref="TerraformContext.Game"/>,
        /// so nobody terraforms for free by claiming the editor.
        /// </summary>
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>Most the player will pay for this application, in currency units; unlimited by default (the city budget still has to afford it). Infinity travels (issue #500).</summary>
        [Net.AllowNonFinite] public readonly double Budget;

        /// <summary>
        /// Which of its player's strokes this is a step of, raised as the button goes down
        /// (<see cref="RelayStrokes.Next"/>): what goes along is relaid, and paid, once in a stroke. 0 for a step on its own.
        /// </summary>
        public readonly int Stroke;

        /// <summary>Whose stroke it is.</summary>
        [Net.NotSent] public int Issuer { get; set; } = Core.Politics.GovernanceActors.LocalPlayer;

        public TerraformResult Result { get; private set; }

        /// <summary>Why nothing moved, in English, or null.</summary>
        public string Reason { get; private set; }

        public TerraformCommand(TerraformBrush brush, TerraformContext context, double budget = double.PositiveInfinity, int stroke = 0)
        {
            Stroke = stroke;
            Brush = brush;
            Context = context;
            Budget = budget;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em) => CommandPermissions.Circle(Brush.Centre, Brush.Radius);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!MapSession.HasMap)
            {
                return;
            }

            // Around the plots of what stands there, never into what lies below; the same for the editor and god mode (issue #1808).
            StandingOnGround.Asked ground = StandingOnGround.Brush(entityManager, MapSession.Current, Brush);
            if ((Reason = ground.Verdict.Reason) != null) return;

            RelayWork stroke = RelayStrokes.Of(entityManager, Issuer, Stroke, tick);
            long relay = Context == TerraformContext.Game ? ground.RelayCents(entityManager, stroke) : 0;
            MunicipalBudget budget = Context == TerraformContext.Game ? EconomySession.Current?.Budget : null;
            if (budget != null)
            {
                TerraformResult quote = Terraformer.Estimate(MapSession.Current, Brush, Context, ground.Spared).WithRelay(relay);
                long cents = (long)math.round(quote.Cost * 100.0);
                long pending = entityManager.World?.GetExistingSystemManaged<OpenSquare.Simulation.Economy.EconomySystem>()?.UnchargedConstructionCents ?? 0;
                if (cents > 0 && !budget.CanAfford(cents + pending))
                {
                    Result = quote;
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Result = Terraformer.Apply(MapSession.Current, Brush, Context, Budget - relay / 100.0, ground.Spared).WithRelay(relay);
            if (Result.Applied)
            {
                GameSession.TerraformSpent += Result.Cost;
                if (Context == TerraformContext.Game) RelayStrokes.Keep(entityManager, Issuer, Stroke, tick, stroke);
                ground.Follow(entityManager);
            }
        }
    }
}
