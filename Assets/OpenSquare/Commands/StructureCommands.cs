using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Adds a deck to the bridge or tunnel of the segment nearest a point
    /// (issue #34): a railway beside a road on one wider deck or in a second
    /// cell of its tunnel, or a second level under or over it (a double-deck
    /// bridge). The deck is a road or railway of its own, with its own ends;
    /// <see cref="RoadNetworkEditor.AddToStructure"/> checks and prices it,
    /// and the deck's owner pays. Addressed by position so replays do not
    /// depend on entity ids.
    /// </summary>
    public sealed class AddStructureDeckCommand : ISimCommand, IWorldGovernedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly CrossSection Section;
        public readonly StructureLevel Level;

        /// <summary>Beside: on the left of the structure's own deck (looking along it), rather than the right.</summary>
        public readonly bool Left;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>What was built, or why not.</summary>
        public RoadNetworkEditor.ShareOutcome Outcome { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What it cost its owner, cents (#1765).</summary>
        public long CostCents { get; private set; }

        /// <summary>Where the deck lies, for its undo (#1765).</summary>
        [Net.NotSent] public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public string PermissionIn(EntityManager em) =>
            RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsBuild, Section);

        public AddStructureDeckCommand(float3 point, CrossSection section, StructureLevel level, bool left = false)
            : this(point, section, level, left, GameSession.TerraformContext)
        {
        }

        public AddStructureDeckCommand(float3 point, CrossSection section, StructureLevel level, bool left, TerraformContext context)
        {
            Point = point;
            Section = section?.Clone();
            Level = level;
            Left = left;
            Context = context;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity host = RoadNetworkEditor.FindSegment(entityManager, Point, RoadSpec.SnapRadius, out _);
            if (host == Entity.Null || Section == null)
            {
                Outcome = new RoadNetworkEditor.ShareOutcome { Problem = ShareProblem.NotAStructure };
                Reason = RoadCharges.Refuse(entityManager, Issuer, Why(ShareProblem.NotAStructure));
                return;
            }

            TransportOwner owner = RoadCosts.OwnerOf(Section);
            bool free = Context == TerraformContext.ScenarioEditor;
            if (BuildRoadCommand.MotorwayRefusal(entityManager, Section, free) is string motorway) // #654
            {
                Outcome = new RoadNetworkEditor.ShareOutcome { Problem = ShareProblem.BadSection };
                Reason = RoadCharges.Refuse(entityManager, Issuer, motorway);
                return;
            }

            // Planned first, for the whole price: its paving, track and fittings, and its share of the structure (#1765).
            RoadNetworkEditor.ShareOutcome plan = RoadNetworkEditor.PlanDeck(entityManager, host, Section, Level, Left);
            if (plan.Problem != ShareProblem.None)
            {
                Outcome = plan;
                Reason = Why(plan.Problem) is string cannot ? RoadCharges.Refuse(entityManager, Issuer, cannot) : null;
                return;
            }

            if (!free && !RoadCharges.CanAfford(owner, PriceCents(Section, plan)))
            {
                Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this deck."));
                return;
            }

            Outcome = RoadNetworkEditor.AddToStructure(entityManager, host, Section, Level, Left, Context);
            if (!Outcome.Built)
            {
                Reason = Why(Outcome.Problem) is string why ? RoadCharges.Refuse(entityManager, Issuer, why) : null;
                return;
            }

            if (!free)
            {
                long paving = RoadCosts.Build(Section, Outcome.Length).Total;
                CostCents = PriceCents(Section, Outcome);
                RoadCharges.RecordPaid(entityManager, Outcome.Deck, CostCents);
                RoadCharges.Pay(owner, paving, Section, RoadCharges.SiteAt(Point));
                RoadCharges.PayStructures(owner, Outcome.Cost, Section, RoadCharges.SiteAt(Point));
            }

            UndoPoints = UndoCapture.LinesOn(entityManager, new List<Entity> { Outcome.Deck });
        }

        /// <summary>What a planned deck costs in all, cents: its paving and its share of the structure.</summary>
        public static long PriceCents(CrossSection section, in RoadNetworkEditor.ShareOutcome plan) =>
            RoadCosts.Build(section, plan.Length).Total + (long)math.round(plan.Cost * 100.0);

        /// <summary>Why a deck could not be added, in English (translated when shown).</summary>
        public static string Why(ShareProblem problem) => problem switch
        {
            ShareProblem.NotAStructure => Translations.Mark("There is no bridge or tunnel there to carry it."),
            ShareProblem.TooSteep => Translations.Mark("The structure is too steep for what it would carry."),
            ShareProblem.TooTight => Translations.Mark("The structure curves too tightly for what it would carry."),
            ShareProblem.CannotCarryDeck => Translations.Mark("This structure cannot carry a deck there."),
            ShareProblem.NoRoomBelow => Translations.Mark("There is no room for a deck under this bridge."),
            ShareProblem.TooLow => Translations.Mark("The deck would pass too low over what is under it."),
            ShareProblem.Taken => Translations.Mark("The structure already carries a deck there."),
            ShareProblem.BadSection => Translations.Mark("That cross-section cannot be built."),
            ShareProblem.UnderWorks => Translations.Mark("The bridge is being taken down or replaced."),
            // TRANSLATORS: why a second deck cannot be built beside a bridge
            ShareProblem.EdgeTaken => Translations.Mark("The bridge's arches or trusses stand at its edge: no deck can be built onto it there."),
            // TRANSLATORS: why the lower road of a double-deck bridge cannot be built: it would run into a pier of the bridge that goes on from there; a portal pier has a leg on each side of the road
            ShareProblem.PierBeyond => Translations.Mark("The next pier beyond this bridge stands in the lower road's way. Give the bridge there portal piers wide enough for it."),
            ShareProblem.NearDanger => Core.Freight.FreightPlaceRules.TooNearDanger,
            _ => null,
        };
    }
}
