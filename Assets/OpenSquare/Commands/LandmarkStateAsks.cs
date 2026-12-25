using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Assets;
using Unity.Entities;

namespace OpenSquare.Commands
{
    // Asking the state for a real landmark of its own (#1665, decided 25 Dec 2026). The owner of what a landmark
    // carries builds it and pays it (PlaceBlueprintCommand.OwnerOf): a bridge on a state motorway is the state's, so
    // a mayor does not propose it but asks the state, offering a share of its build price as for the state's road
    // works (RoadStateAsks). It is a national project (PoliticsWorld.IsNationalProject): the state weighs it by its
    // politics, and its share is not taken from the town's yearly money, so the size of a great bridge never keeps
    // it from being granted. Granted, the state builds the whole at its real place and the city pays its share.
    // A landmark that takes the place of one that stands (#1677: a package's own bridge with a railway, from its
    // date) is asked for the same way, for its upgrade price, and the state builds it over the standing one.

    /// <summary>The mayor asks the state to build a real landmark of the state's at its real place, offering a share of its build price.</summary>
    public sealed class LobbyForLandmarkCommand : PoliticsCommand, IValidatedCommand
    {
        /// <summary>The landmark's blueprint: its key in the catalogue (<see cref="PlaceBlueprintCommand.Key"/>).</summary>
        public readonly string Key;

        /// <summary>The share of the build price the city offers to pay, in basis points.</summary>
        public readonly int CityShareBp;

        public LobbyForLandmarkCommand(string key, int cityShareBp = 0)
        {
            Key = key;
            CityShareBp = cityShareBp;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Given("Key", Key),
            Key != null && !PlacedBlueprints.KeyFits(Key) ? "Key is empty or too long" : null,
            RoadStateAsks.Share(CityShareBp));

        /// <summary>What a request for this landmark is for: the state's roads' minister answers it, or its railways' when it carries those.</summary>
        public static string TargetOf(BlueprintEntry entry)
        {
            PlaceBlueprintCommand.OwnerOf(entry, out bool rail);
            return rail ? PoliticsWorld.LandmarkRailTarget : PoliticsWorld.LandmarkTarget;
        }

        /// <summary>Where a request for it says it is: the middle of its units on the open map; false when it does not stand here.</summary>
        public static bool PlaceOf(string key, out MapPoint at)
        {
            at = default;
            List<UnitPlace> units = PlaceBlueprintCommand.PlacesOnMap(key);
            if (units == null || units.Count == 0) return false;
            double x = 0, z = 0;
            foreach (UnitPlace u in units)
            {
                x += u.X;
                z += u.Z;
            }

            at = new MapPoint((int)Math.Round(x / units.Count), (int)Math.Round(z / units.Count));
            return true;
        }

        protected override string Act(PoliticsWorld w)
        {
            BlueprintEntry entry = BlueprintCatalog.Current?.Find(Key);
            if (entry?.Blueprint == null)
            {
                return Translations.Mark("That blueprint is not in the loaded packages.");
            }

            if (PlaceBlueprintCommand.OwnerOf(entry, out _) == TransportOwner.Municipal)
            {
                // TRANSLATORS: Why a request to the state for a landmark was not made (#1665): the landmark is the city's own to build
                return Translations.Mark("Only the state's landmarks are asked of the state.");
            }

            // What the state could not build is not asked of it (#1677): one another stands in for, one that stands
            // already or does not stand in this year. Built over the landmark it stands in for, the request is for
            // its upgrade price.
            string why = PlaceBlueprintCommand.WhyNotBuiltByTheState(Entities, Key, out long cents);
            if (why != null) return why;
            if (cents <= 0)
            {
                // TRANSLATORS: Why a request to the state for a landmark was not made (#1665): its file has no build price
                return Translations.Mark("Its file gives no build price.");
            }

            if (!PlaceOf(Key, out MapPoint at))
            {
                return Translations.Mark("It stands only at its real place, on a map made from it.");
            }

            string target = TargetOf(entry);
            LobbyRequest same = w.CityRequestAt(LobbyKind.Works, target, at, 1);
            if (same != null && (same.Stage == LobbyStage.Waiting || (same.Stage == LobbyStage.Granted && same.SpentCents == 0)))
            {
                return Translations.Mark("The state already has a request for this.");
            }

            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                Title = new LocalText(entry.Blueprint.Name), // i18n-ignore: the landmark's own name, translated with its package
                Target = target,
                CostCents = cents,
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = at,
                Payload = new StateLandmarkCommand(Key),
            };
            return w.RequestFromState(spec, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>The state builds a real landmark it granted the city's request for (#1665), at its real place, paying its build price. Payload <c>state.landmark</c>.</summary>
    public sealed class StateLandmarkCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly string Key;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        /// <summary>Units placed; 0 when it could not be built (<see cref="Reason"/>).</summary>
        public int Placed { get; private set; }

        public StateLandmarkCommand(string key) => Key = key;

        public string Validate() => CommandLimits.First(CommandLimits.Given("Key", Key), Key != null && !PlacedBlueprints.KeyFits(Key) ? "Key is empty or too long" : null);

        /// <summary>The state's own: only the rules (a granted request) or the state's office issue it.</summary>
        public string Permission => PlaceBlueprintCommand.StatePermission(BlueprintCatalog.Current?.Find(Key)) ?? Permissions.StateRoads;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var build = new PlaceBlueprintCommand(Key, true) { StatePays = true };
            build.Apply(entityManager, tick);
            Placed = build.Placed;
            Reason = build.Placed > 0 ? null : build.Reason ?? Translations.Mark("The works could not be built there.");
            // TRANSLATORS: What the state could not build, in "The state could not build {0}" (#1665): a real landmark. Short text: keep the translation short too
            RoadStateAsks.Finish(entityManager, RequestId, Reason, build.CostCents, -1, BlueprintCatalog.Current?.Find(Key)?.Blueprint?.Name ?? Translations.Mark("a landmark"));
        }

        public string PayloadId => "state.landmark";

        public void WritePayload(BinaryWriter o) => o.Write(Key ?? string.Empty);

        [ProposalPayloadReader("state.landmark")]
        static StateLandmarkCommand ReadPayload(BinaryReader i) => new StateLandmarkCommand(i.ReadString());
    }
}
