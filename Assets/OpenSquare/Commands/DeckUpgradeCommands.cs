using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Changes what one deck of a placed asset carries (#823), from its card:
    /// another road preset, or its railway's tracks, gauge (dual gauge
    /// included), electrification or power system, among those its asset.toml
    /// offers. A priced upgrade, rebuilt in place under roadworks. Refused,
    /// with the reason, when the asset does not offer it, the structure is too
    /// narrow for it, a train on the deck could not run on the new track, the
    /// track joined to its ends would no longer meet it, or the owner cannot
    /// pay. The choice is the placed asset's: saved with it, kept on a move.
    /// </summary>
    public sealed class UpgradeAssetDeckCommand : ISimCommand, IPlacedCommand, IValidatedCommand, IWorldGovernedCommand, IIssuedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Id", Id, 1, int.MaxValue),
            CommandLimits.Range("Deck", Deck, 0, StructureDeck.MaxDecks - 1),
            DeckChoices.Validate("Choice", new[] { Choice ?? string.Empty }));

        /// <summary>The placed asset's id (<c>PlacedAsset.Id</c>).</summary>
        public readonly int Id;

        /// <summary>The deck's index in its asset's decks.</summary>
        public readonly int Deck;

        /// <summary>The deck's new choice (<see cref="DeckChoice.Format"/>); "" puts back the asset's own.</summary>
        public readonly string Choice;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public bool Applied { get; private set; }

        /// <summary>What the upgrade cost its owner, in cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public UpgradeAssetDeckCommand(int id, int deck, DeckChoice choice) : this(id, deck, choice.Format(), GameSession.TerraformContext)
        {
        }

        public UpgradeAssetDeckCommand(int id, int deck, string choice, TerraformContext context)
        {
            Id = id;
            Deck = deck;
            Choice = choice ?? string.Empty;
            Context = context;
        }

        /// <summary>Where the asset stands: a district's office may change only its own district's.</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (a.Id == Id) yield return a.Position;
            }
        }

        /// <summary>The state's permission for the state's road or railway (state.roads, state.rail), else roads.build.</summary>
        public string PermissionIn(EntityManager em)
        {
            List<Entity> segments = RoadNetworkEditor.LandmarkDeckSegments(em, Id, Deck);
            CrossSection now = segments.Count > 0 ? SegmentCrossSection.Read(em, segments[0]) : null;
            if (now != null && RoadCosts.IsState(now)) return RoadCosts.StatePermission(now);
            CrossSection becomes = Plan(em, out _, out _, out _);
            return becomes != null && RoadCosts.IsState(becomes) ? RoadCosts.StatePermission(becomes) : Permissions.RoadsBuild;
        }

        /// <summary>
        /// The deck's new cross-section as the choice makes it, with the asset
        /// and its own deck; null with <paramref name="reason"/> when it cannot be made.
        /// </summary>
        CrossSection Plan(EntityManager em, out AssetDefinition asset, out DeckChoice choice, out string reason)
        {
            asset = null;
            choice = default;
            reason = null;
            Entity placed = PlacedDeckChoices.EntityOf(em, Id);
            if (placed == Entity.Null)
            {
                reason = Translations.Mark("There is nothing placed with that number.");
                return null;
            }

            asset = AssetCatalog.Current?.Find(em.GetComponentData<PlacedAsset>(placed).AssetKey)?.Definition;
            if (asset == null || Deck < 0 || Deck >= asset.Decks.Count)
            {
                reason = Translations.Mark("The asset has no such deck.");
                return null;
            }

            StructureDeck own = asset.Decks[Deck];
            if (!DeckChoice.TryParse(Choice, out choice) || (reason = DeckChoices.Refusal(own, choice)) != null)
            {
                reason ??= Translations.Mark("The asset does not offer that on this deck.");
                return null;
            }

            List<Entity> built = RoadNetworkEditor.LandmarkDeckSegments(em, Id, Deck);
            TrafficSides sides = built.Count > 0 ? SegmentSides.Of(em, built[0]) : SegmentSides.OfMap;   // #1729: the deck keeps its sides
            CrossSection becomes = RoadNetworkEditor.LandmarkDeckSection(asset, own.With(choice), sides);
            if (becomes == null)
            {
                reason = Translations.Mark("This deck cannot carry that.");
                return null;
            }

            // Within what the structure can carry: no wider than the asset (or than its own deck, where that is wider).
            CrossSection asWritten = RoadNetworkEditor.LandmarkDeckSection(asset, own, sides);
            float room = math.max((float)asset.WidthMetres, asWritten != null ? asWritten.HalfWidth * 2f : 0f);
            if (room > 0f && becomes.HalfWidth * 2f > room + 0.01f)
            {
                reason = Translations.Mark("That is wider than the structure can carry.");
                return null;
            }

            return becomes;
        }

        /// <summary>
        /// What the upgrade would cost (cents) and why it would be refused, or
        /// null when it would be done, changing nothing (the card's price and
        /// reason by the cursor, before the click, #632). Affordability is not
        /// checked here.
        /// </summary>
        public static string Preview(EntityManager em, int id, int deck, DeckChoice choice, out long cents) =>
            new UpgradeAssetDeckCommand(id, deck, choice.Format(), GameSession.TerraformContext).Check(em, out cents, out _, out _, out _);

        string Check(EntityManager em, out long cents, out CrossSection becomes, out List<Entity> segments, out DeckChoice choice)
        {
            cents = 0;
            segments = null;
            becomes = Plan(em, out _, out choice, out string reason);
            if (becomes == null) return reason;
            segments = RoadNetworkEditor.LandmarkDeckSegments(em, Id, Deck);
            if (segments.Count == 0) return Translations.Mark("This deck is not built.");
            if ((Simulation.Stations.PlatformGuard.SectionRefusal(em, segments, becomes) ?? Simulation.Freight.FreightGuard.SectionRefusal(em, segments, becomes)) is string platform) return platform;   // #1388, #1363
            if (Simulation.Transport.TransportEditor.StopSectionRefusal(em, segments, becomes) is string stop) return stop;   // #1401
            if (RoadNetworkEditor.BridgeSectionRefusal(em, segments, becomes) is string bridge) return bridge;   // #1765

            CrossSection old = SegmentCrossSection.Read(em, segments[0]);
            RailCrossSection oldRail = RailSections.RailOf(old), newRail = RailSections.RailOf(becomes);
            float metres = RoadNetworkEditor.LandmarkDeckLength(em, segments);
            if (newRail != null)
            {
                // Trains on it, lines routed over it, and the track at its ends (by gauge and power) must still meet it.
                List<TransitVehicleType> trains = RoadNetworkEditor.TrainsOnLandmarkDeck(em, segments);
                List<TransitVehicleType> lines = RoadNetworkEditor.LinesOverLandmarkDeck(em, segments);
                var inUse = new List<TransitVehicleType>(trains);
                inUse.AddRange(lines);
                reason = DeckChoices.TrainRefusal(trains, newRail, RailRules.Current)
                         ?? DeckChoices.LineRefusal(lines, newRail, RailRules.Current)
                         ?? DeckChoices.JoinRefusal(RoadNetworkEditor.TrackJoinedToDeck(em, segments), newRail, inUse);
                if (reason != null) return reason;
                cents = DeckChoices.RailPriceCents(oldRail, newRail, metres, RailRules.Current);
            }
            else
            {
                cents = RoadCosts.Upgrade(old, becomes, metres).Total;
            }

            if (Context == TerraformContext.ScenarioEditor) cents = 0;
            return null;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = Check(entityManager, out long cents, out CrossSection becomes, out List<Entity> segments, out DeckChoice choice);
            if (Reason != null) return;

            TransportOwner owner = RoadCosts.OwnerOf(becomes);
            if (!RoadCharges.CanAfford(owner, cents))
            {
                Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this upgrade."));
                return;
            }

            if (!RoadNetworkEditor.SetLandmarkDeckSection(entityManager, segments, becomes, Context))
            {
                Reason = Translations.Mark("This cross-section is not valid.");
                return;
            }

            PlacedDeckChoices.SetDeck(entityManager, Id, Deck, choice);
            Applied = true;
            CostCents = cents;
            float3 site = entityManager.GetComponentData<RoadSegment>(segments[0]).Curve.Position(0.5f);
            RoadCharges.Pay(owner, cents, becomes, RoadCharges.SiteAt(site));
        }
    }
}
