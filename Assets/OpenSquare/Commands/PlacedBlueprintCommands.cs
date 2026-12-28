using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a blueprint of a package as one (#1587, #1623; docs/design/BLUEPRINTS.md sections 3, 7.1 and 8): a real
    /// landmark whose pieces are units, each an asset of its own. A landmark is never put down by hand: it stands only
    /// at its real place, on a map made from it. The command names the blueprint; every machine reads the same file of
    /// the same package and works out the same places (section 13). Each unit goes through the map's projection as a
    /// located asset placed by itself does (<see cref="PlaceAssetsCommand.EnqueueRealWorld"/>), so its decks join its
    /// neighbours'. All or nothing: when one unit cannot stand, none is placed and <see cref="Reason"/> says why. What
    /// stands is remembered as one placed blueprint (<see cref="PlacedBlueprints"/>), which nobody moves or removes
    /// in parts.
    /// <para>Its ground comes first (#1656, section 7.2): each patch is levelled or shaped before a unit stands, so the
    /// units and their decks take their height from the ground as it will be. The ground is priced as terraforming, and
    /// free when a new game on a real map places it (<see cref="Context"/>) or when the landmark is proposed, whose
    /// build price covers it.</para>
    /// <para>A new game on a real map places the landmarks that stand at its date, free
    /// (<see cref="EnqueueRealWorld"/>). Later one is <see cref="Proposed"/> by the player, from the props dock's one
    /// entry for it (#1665): when its year has come, or after it was removed. Proposed, the city pays the build
    /// price its file holds (<see cref="LandmarkInfo.BuildPriceEur"/>, on the budget line <see cref="BuildLine"/>);
    /// short of it, the refusal is the one the game's ways out answer (a loan, #882). Free in the scenario editor.
    /// A landmark that carries the state's roads or railways is the state's to build and to pay (<see cref="OwnerOf"/>):
    /// proposing it needs the state's permission, and a mayor asks the state for it (<see cref="LobbyForLandmarkCommand"/>).
    /// By hand a real landmark goes only in the scenario editor and in god mode (<see cref="ByHandAllowed"/>);
    /// anywhere else the command itself refuses it (<see cref="NotByHand"/>).</para>
    /// <para>What its units keep below ground may not cut into a tunnel, a station, a car park or a gallery that is there
    /// (#1688), in a game, in god mode, in the scenario editor and in a new game alike; pipes and cables in the way are
    /// moved at a price, on top of its build price (<see cref="LineCents"/>). A new game leaves such a landmark out and
    /// says so (<see cref="AsBuilt"/>).</para>
    /// <para>A landmark that stands in for another (#1677: a package's own bridge with a railway, which names the
    /// shipped one under <c>stands_in_for</c>) takes its place from its own date. Where the other already stands, it
    /// is built over it as an upgrade (<see cref="Upgraded"/>): the standing one's units go and its own stand, in one
    /// step, for its upgrade price (<see cref="LandmarkInfo.UpgradePriceEur"/>; its build price when the file gives
    /// none). What was built up to the old decks' ends stays and joins the new ones.</para>
    /// </summary>
    public sealed class PlaceBlueprintCommand : ISimCommand, IPlacedCommand, IValidatedCommand, IWorldGovernedCommand
    {
        /// <summary>The blueprint's key in the catalogue: its package and file (<c>core.landmarks-portugal/blueprints/ponte-vasco-da-gama</c>).</summary>
        public readonly string Key;

        /// <summary>Proposed by the player in play, and paid for (#1665); not so when a new game on a real map places it, free.</summary>
        public readonly bool Proposed;

        /// <summary>
        /// Whether its ground is priced (a game) or free (the scenario editor, and a new game placing what stands in
        /// reality). The rules' only (issue #499): a peer's copy is <see cref="TerraformContext.Game"/>.
        /// </summary>
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>The earth its ground moved and what that cost; nothing when it has none or it lay so already.</summary>
        public TerraformResult Earth { get; private set; }

        /// <summary>Units placed; 0 when the whole was refused (<see cref="Reason"/>).</summary>
        public int Placed { get; private set; }

        /// <summary>The number of the placed blueprint; 0 when refused.</summary>
        public int BlueprintId { get; private set; }

        /// <summary>The id of the first unit placed; 0 when none.</summary>
        public int FirstId { get; private set; }

        /// <summary>The budget line a proposed landmark is paid on.</summary>
        public const string BuildLine = "construction:landmarks";

        /// <summary>What was paid for it, cents, by the city or by the state (<see cref="Payer"/>); 0 when free or refused.</summary>
        public long CostCents { get; private set; }

        /// <summary>Who pays a proposed landmark: the owner of what it carries (<see cref="OwnerOf"/>), or the state when it builds one it granted.</summary>
        public Core.Transport.TransportOwner Payer { get; private set; }

        /// <summary>Built by the state for a request it granted (<see cref="StateLandmarkCommand"/>): the state pays, whoever its owner. Never sent.</summary>
        [Net.NotSent] public bool StatePays { get; set; }

        /// <summary>
        /// Reached through one of its pieces (<see cref="PlaceAssetsCommand"/>), whose permission is the city's: a
        /// landmark of the state's is then refused, since that way would skip the state's permission. Never sent.
        /// </summary>
        [Net.NotSent] public bool ThroughAPiece { get; set; }

        /// <summary>Why nothing was placed (English marked for translation, or translated), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>
        /// Placed by a new game where it stands in reality (<see cref="EnqueueRealWorld"/>): when something below ground
        /// is in its way the player is told that it was left out, and why (#1688). The rules' only.
        /// </summary>
        [Net.RulesOnly] public bool AsBuilt { get; set; }

        /// <summary>What is below ground where its units would stand (#1688), as <see cref="Check"/> found it; null when it got no further or takes no room there.</summary>
        SitingVerdict m_Below;

        /// <summary>What of <see cref="CostCents"/> is for moving the pipes and cables in its way, cents.</summary>
        public long LineCents { get; private set; }

        /// <summary>Units of the landmark it stood in for that went as it was built over it, an upgrade (#1677); 0 when it was built new.</summary>
        public int Upgraded { get; private set; }

        /// <summary>The placed landmarks it is built over, as <see cref="Check"/> found them, or would be built over when it is refused (#1702).</summary>
        List<PlacedBlueprints.Record> m_Over;

        public PlaceBlueprintCommand(string key)
            : this(key, Core.GameSession.TerraformContext)
        {
        }

        public PlaceBlueprintCommand(string key, TerraformContext context)
        {
            Key = key;
            Context = context;
        }

        /// <summary>The landmark proposed by the player (<paramref name="proposed"/>), or put down as <see cref="PlaceBlueprintCommand(string)"/> does.</summary>
        public PlaceBlueprintCommand(string key, bool proposed)
            : this(key, Core.GameSession.TerraformContext)
        {
            Proposed = proposed;
        }

        /// <summary>
        /// Whether a real landmark may be put down and moved by hand here: only in the scenario editor and in god mode
        /// (#1665, section 4.1). In a game it stands at its real place alone.
        /// </summary>
        public static bool ByHandAllowed =>
            Core.GameSession.IsScenarioEditor || Core.Setup.GameSetup.Current?.Has(Core.Setup.Cheats.GodModeGovernment) == true;

        /// <summary>
        /// What an ordinary game answers to a landmark put down by hand (English, marked for translation): that is free, so it
        /// would be a landmark for nothing (#1688). <see cref="Check"/> asks on every machine as the command applies, so neither
        /// a changed client nor the console gets past it. What the game itself places carries the scenario editor's
        /// <see cref="Context"/>, which a peer's copy never has, and a proposal is paid for.
        /// </summary>
        // TRANSLATORS: Why a real landmark (a famous bridge, tower or church) was not placed for free in a normal game (#1688); "propose" is what the player does from the menu of landmarks, and the city then pays for it
        public static readonly string NotByHand = Translations.Mark("A landmark can only be put down by hand in the scenario editor or in god mode. Propose it from the props menu.");

        /// <summary>
        /// Who owns what a landmark carries (decided 25 Dec 2026, #1665), and so who builds and pays it: the owner of
        /// the greatest length of its units' decks, by the rules of roads and railways
        /// (<see cref="Core.Roads.RoadCosts.OwnerOf"/>). A bridge on a state motorway is the state's; a landmark that
        /// carries nothing (a tower, a palace) or the city's streets is the city's. <paramref name="rail"/> when that
        /// length is railway, whose minister then answers for it.
        /// </summary>
        public static Core.Transport.TransportOwner OwnerOf(BlueprintEntry entry, out bool rail)
        {
            rail = false;
            AssetCatalog assets = AssetCatalog.Current;
            if (entry?.Blueprint == null || assets == null) return Core.Transport.TransportOwner.Municipal;
            Core.Setup.TrafficSides sides = Core.Setup.GameSetup.Current?.TrafficSides ?? Core.Setup.TrafficSides.Default;
            // By owner, road then railway: the metres of deck that are theirs.
            var metres = new double[8];
            foreach (Blueprint.Unit u in entry.Blueprint.Units)
            {
                CatalogAsset asset = assets.Find(u.Asset);
                if (asset == null) continue;
                foreach (StructureDeck deck in asset.Definition.Decks)
                {
                    Core.Roads.Lanes.CrossSection section = Simulation.Roads.RoadNetworkEditor.LandmarkDeckSection(asset.Definition, deck, sides);
                    if (section == null) continue;
                    double length = 0;
                    for (int i = 1; i < deck.Line.Count; i++)
                    {
                        (double x, double y, double z) a = deck.Line[i - 1], b = deck.Line[i];
                        length += System.Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y) + (b.z - a.z) * (b.z - a.z));
                    }

                    int owner = (int)Core.Roads.RoadCosts.OwnerOf(section);
                    if (owner < 0 || owner > 3) continue;
                    metres[owner * 2 + (Core.Roads.RoadCosts.IsRail(section) ? 1 : 0)] += length;
                }
            }

            int best = 0;
            double most = 0;
            for (int owner = 0; owner < 4; owner++)
            {
                double theirs = metres[owner * 2] + metres[owner * 2 + 1];
                if (theirs <= most) continue; // a tie stays with the first: the city before the state
                most = theirs;
                best = owner;
            }

            rail = metres[best * 2 + 1] > metres[best * 2];
            return (Core.Transport.TransportOwner)best;
        }

        /// <summary>The state's permission a landmark of the state's needs (its roads' or its railways'); null for the city's own.</summary>
        public static string StatePermission(BlueprintEntry entry) =>
            OwnerOf(entry, out bool rail) == Core.Transport.TransportOwner.Municipal ? null
            : rail ? Core.Politics.Permissions.StateRail : Core.Politics.Permissions.StateRoads;

        /// <summary>Proposed in a game, a landmark of the state's needs the state's permission; anything else the permission to place props.</summary>
        public string PermissionIn(EntityManager em) =>
            Proposed && Context == TerraformContext.Game && !StatePays && StatePermission(BlueprintCatalog.Current?.Find(Key)) is string states
                ? states : Core.Politics.Permissions.PropsPlace;

        /// <summary>The context its ground is moved in: free for a proposal, whose build price covers the ground.</summary>
        TerraformContext EarthContext => Proposed ? TerraformContext.ScenarioEditor : Context;

        /// <summary>
        /// The limits a key keeps to, checked for a peer's copy too (issue #500). Of the command's own fields only: whether
        /// it may be put down by hand depends on the game, which <see cref="Check"/> asks.
        /// </summary>
        public string Validate() => CommandLimits.First(CommandLimits.Given("Key", Key), Key != null && !PlacedBlueprints.KeyFits(Key) ? "Key is empty or too long" : null);

        /// <summary>Where its units would stand: a territorial office places them only inside its district (issue #327).</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new List<float2>();
            List<UnitPlace> units = Units(Key, out _, out _, out _);
            if (units == null) return places;
            foreach (UnitPlace u in units) places.Add(PlacedAssets.Snap(new float2((float)u.X, (float)u.Z)));
            return places;
        }

        /// <summary>The blueprint and where its units stand on the open map; null with the reason when it does not stand there.</summary>
        static List<UnitPlace> Units(string key, out BlueprintEntry entry, out BlueprintRefusal refusal, out string about)
        {
            about = string.Empty;
            refusal = BlueprintRefusal.NotGeographic;
            entry = key == null ? null : BlueprintCatalog.Current?.Find(key);
            if (entry?.Blueprint == null || AssetCatalog.Current == null || !MapSession.HasMap) return null;
            MapDefinition d = MapSession.Current.Definition;
            return entry.Blueprint.UnitsOnMap(AssetCatalog.Current, d.CentreLatitude, d.CentreLongitude, d.Width, d.Length, out refusal, out about);
        }

        /// <summary>
        /// Where the units of a blueprint stand on the open map, at its real place; null when it does not stand on this
        /// map. For the tool that shows the landmark before it is proposed (#1665).
        /// </summary>
        public static List<UnitPlace> PlacesOnMap(string key) => Units(key, out _, out _, out _);

        /// <summary>Whether a landmark's real place is on the open map, so it can stand here at all.</summary>
        public static bool IsOnThisMap(string key) => Units(key, out _, out _, out _) != null;

        /// <summary>
        /// Queues every located blueprint of the loaded packages that stands on the map <paramref name="d"/>
        /// (<see cref="LocatedBlueprints.On"/>), for a new game on a real map; the located assets they stand in for go
        /// into <paramref name="stoodIn"/>, for the caller to leave out. Returns how many were queued.
        /// </summary>
        public static int EnqueueRealWorld(MapDefinition d, HashSet<uint> stoodIn)
        {
            if (!d.IsGeographic || AssetCatalog.Current == null) return 0;
            var said = new List<string>();
            int count = 0;
            // On the day the game starts (#1677): a landmark takes another's place only once it stands itself.
            long? start = AssetCalendar.Now() ?? Core.Setup.GameSetup.Current?.StartCalendarMs;
            AssetDate? day = start.HasValue ? AssetCalendar.DayOf(start.Value) : (AssetDate?)null;
            foreach (LocatedBlueprints.Standing s in LocatedBlueprints.On(BlueprintCatalog.Current, AssetCatalog.Current, d.CentreLatitude, d.CentreLongitude, d.Width, d.Length, stoodIn, said, day))
            {
                if (!PlacedBlueprints.KeyFits(s.Entry.Key))
                {
                    said.Add($"{s.Entry.Key}: not placed: its key is too long to remember");
                    continue;
                }

                // Its ground is free: it lies so in reality. The game's own doing, not the player's: nobody undoes it (#1661).
                CommandQueue.EnqueueFromRules(new PlaceBlueprintCommand(s.Entry.Key, TerraformContext.ScenarioEditor) { AsBuilt = true });
                count++;
            }

            foreach (string line in said) UnityEngine.Debug.LogWarning("OpenSquare: blueprint " + line);
            return count;
        }

        /// <summary>
        /// Why a landmark proposed now would not be built, as the player reads it, or null when it would (#1665): what
        /// <see cref="Apply"/> checks, for the tool to say before the click. <paramref name="cents"/> is what the city
        /// would pay, 0 when it is free or its file gives no price.
        /// </summary>
        public static string WhyNotProposed(EntityManager entityManager, string key, out long cents) =>
            WhyNotProposed(entityManager, key, out cents, out _);

        /// <summary>As <see cref="WhyNotProposed(EntityManager, string, out long)"/>; <paramref name="upgrade"/> when it would be built over the landmark it stands in for (#1677).</summary>
        public static string WhyNotProposed(EntityManager entityManager, string key, out long cents, out bool upgrade) =>
            WhyNotProposed(entityManager, key, out cents, out upgrade, out _);

        /// <summary>
        /// The same with what is below ground where it would stand (#1688): the things in its way and the price of moving
        /// the lines, which is part of <paramref name="cents"/>. Null when it takes no room there or was refused before.
        /// </summary>
        public static string WhyNotProposed(EntityManager entityManager, string key, out long cents, out bool upgrade, out SitingVerdict below)
        {
            var proposal = new PlaceBlueprintCommand(key, true);
            string why = proposal.Check(entityManager, true, out _, out _, out cents, out _);
            upgrade = proposal.m_Over != null && proposal.m_Over.Count > 0;
            below = proposal.m_Below;
            return why == null ? null : Translations.T(why);
        }

        /// <summary>
        /// Why the state would not build a landmark now for a request it granted, or null when it would, with what it
        /// would pay: the checks of <see cref="StateLandmarkCommand"/>, for the request to say so before it is made.
        /// </summary>
        public static string WhyNotBuiltByTheState(EntityManager entityManager, string key, out long cents)
        {
            var works = new PlaceBlueprintCommand(key, true) { StatePays = true };
            return works.Check(entityManager, true, out _, out _, out cents, out _);
        }

        /// <summary>What a proposed landmark costs the city, cents, from its file's build price; 0 for none.</summary>
        public static long PriceCents(LandmarkInfo landmark) =>
            landmark?.BuildPriceEur is double eur && eur > 0 ? (long)System.Math.Round(eur * 100.0) : 0;

        /// <summary>
        /// What a proposed landmark costs, cents: built over the landmark it stands in for (<paramref name="upgrade"/>,
        /// #1677), its file's upgrade price, which may be nothing; without one, and built new, its build price.
        /// </summary>
        public static long PriceCents(LandmarkInfo landmark, bool upgrade) =>
            upgrade && landmark?.UpgradePriceEur is double eur ? (long)System.Math.Round(eur * 100.0) : PriceCents(landmark);

        /// <summary>
        /// The placed landmarks a landmark would be built over (#1677): those it stands in for on this world's day
        /// (<see cref="LandmarkBlueprints.GaveWayTo"/>) that stand in the city. Empty for one built new.
        /// </summary>
        public static List<PlacedBlueprints.Record> Replaces(EntityManager entityManager, BlueprintEntry entry)
        {
            var over = new List<PlacedBlueprints.Record>();
            if (entry == null) return over;
            var gone = new HashSet<string>(AssetCalendar.Landmarks(entityManager).GaveWayTo(entry), System.StringComparer.Ordinal);
            if (gone.Count == 0) return over;
            foreach (PlacedBlueprints.Record r in PlacedBlueprints.All(entityManager))
            {
                if (gone.Contains(r.Key)) over.Add(r);
            }

            return over;
        }

        /// <summary>The placed assets that are units of these placed landmarks.</summary>
        static HashSet<int> UnitsOf(List<PlacedBlueprints.Record> records)
        {
            var ids = new HashSet<int>();
            foreach (PlacedBlueprints.Record r in records)
            {
                foreach ((string _, int id) in r.Units) ids.Add(id);
            }

            return ids;
        }

        /// <summary>
        /// Why nothing of it can be placed, or null with the blueprint, where its units stand, its ground to move (null
        /// for none) and, proposed, what the city pays. <paramref name="quiet"/> for a tool's look before the click.
        /// </summary>
        string Check(EntityManager entityManager, bool quiet, out BlueprintEntry entry, out List<UnitPlace> units, out long cents, out BlueprintEarth ground)
        {
            cents = 0;
            ground = null;
            m_Over = null;
            m_Below = null;
            units = Units(Key, out entry, out BlueprintRefusal refusal, out string about);
            if (entry?.Blueprint == null) return Translations.T("That blueprint is not in the loaded packages.");
            Blueprint blueprint = entry.Blueprint;
            if (units == null) return Refused(refusal, about);
            if (!Proposed && Context == TerraformContext.Game && !ByHandAllowed) return NotByHand;
            bool paid = Proposed && Context == TerraformContext.Game;
            Payer = StatePays ? Core.Transport.TransportOwner.State : OwnerOf(entry, out _);
            if (paid && ThroughAPiece && Payer != Core.Transport.TransportOwner.Municipal)
            {
                // TRANSLATORS: Why a piece of a landmark was not placed (#1665): the landmark is the state's. {0} is the landmark's name
                return Translations.T("{0} is the state's to build: ask the state for it.", Translations.T(blueprint.Name));
            }

            if (paid && blueprint.Landmark?.Loss == true)
            {
                // TRANSLATORS: Why a landmark was not built (#1667): this is the state a fire or a war left it in, which nobody builds. {0} is its name
                return Translations.T("{0} is what a loss left standing: nobody builds it.", Translations.T(blueprint.Name));
            }

            // A landmark another stands in for is not built (#1665): a package's own version takes the shipped one's place.
            LandmarkBlueprints wholes = AssetCalendar.Landmarks(entityManager);
            if (wholes.GivesWay(Key, out BlueprintEntry instead))
            {
                return instead?.Blueprint == null
                    // TRANSLATORS: Why a landmark was not built (#1665): another package's landmark or asset takes its place. {0} is the landmark's name
                    ? Translations.T("{0} is not built: another package stands in for it.", Translations.T(blueprint.Name))
                    // TRANSLATORS: Why a landmark was not built (#1665): another landmark takes its place. {0} is the landmark's name; {1} is the name of the one in its place
                    : Translations.T("{0} is not built: {1} stands in for it.", Translations.T(blueprint.Name), Translations.T(instead.Blueprint.Name));
            }

            // Where what it stands in for already stands, it is built over it: an upgrade, for its upgrade price (#1677).
            List<PlacedBlueprints.Record> over = Replaces(entityManager, entry);
            HashSet<int> going = UnitsOf(over);
            // Known before anything below refuses (#1702): short of money too, the player reads that it is an upgrade.
            m_Over = over;
            if (paid) cents = PriceCents(blueprint.Landmark, over.Count > 0);

            // At its real place it stands once, whether or not its landmark is unique.
            if (PlacedBlueprints.IsOnMap(entityManager, Key))
            {
                // TRANSLATORS: Why a landmark blueprint was not put down (#1623). {0} is its name
                return Translations.T("{0} already stands in this city.", Translations.T(blueprint.Name));
            }

            // The landmark's own years win over its units' (section 4.1): before its year it is absent.
            if (AssetCalendar.TryNow(entityManager, out long now) && !StandsIn(blueprint.Landmark, now))
            {
                // TRANSLATORS: Why a landmark blueprint was not put down (#1623). {0} is its name
                return Translations.T("{0} does not stand in this year.", Translations.T(blueprint.Name));
            }

            // All or nothing: a unit that stands once in a city must not stand already, but as a piece of what it is built over.
            foreach (UnitPlace u in units)
            {
                if (!u.Asset.Definition.Unique || !StandsBeside(entityManager, u.Asset.Key, going)) continue;
                // TRANSLATORS: Why a landmark blueprint was not put down (#1623). {0} is the landmark's name; {1} is the piece that already stands
                return Translations.T("{0} is not put down: its piece {1} already stands in this city.", Translations.T(blueprint.Name), Translations.T(u.Asset.Definition.Name));
            }

            // What it is built over must be free to go, as a landmark removed is (RemoveBlueprintCommand): no line of the
            // state's buried under its decks unless the state builds, no platform and no loading place beside its track.
            if (going.Count > 0)
            {
                bool asState = Context != TerraformContext.Game || Payer != Core.Transport.TransportOwner.Municipal;
                string held = (asState ? null : Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(entityManager, going))
                    ?? Simulation.Stations.PlatformGuard.DeckRemovalRefusal(entityManager, going)
                    ?? Simulation.Freight.FreightGuard.DeckRemovalRefusal(entityManager, going);
                if (held != null) return held;
            }

            // Proposed, it keeps off goods terminals and their dangerous goods as any building does (#1363).
            if (paid)
            {
                foreach (UnitPlace u in units)
                {
                    if (PlaceAssetsCommand.LandmarkRefusal(entityManager, u.Asset.Definition, new float2((float)u.X, (float)u.Z), (float)u.Heading) is string goods) return goods;
                }
            }

            // Its ground (#1656). In a game what it cannot have refuses the whole. A new game's own landmark is never
            // missing because of its ground: it then stands on the ground as it lies.
            MapDefinition d = MapSession.Current.Definition;
            var earth = new BlueprintEarth(entityManager, blueprint, patch => blueprint.FrameOnMap(patch, d.CentreLatitude, d.CentreLongitude), quiet: quiet);
            string refused = earth.Refusal(EarthContext);
            if (refused != null && Context == TerraformContext.Game) return refused;
            if (refused != null && !quiet) UnityEngine.Debug.LogWarning($"OpenSquare: {blueprint.Name}: its ground is left as it is: {refused}");
            if (refused == null) ground = earth;

            // What its units keep below ground meets nothing that cannot be moved (#1688), whoever places it. The lines in
            // the way are moved at a price in a game. Built over another, only the rooms that one does not have count.
            var rooms = new List<UndergroundVolume>();
            System.Func<double, double, double> surface = ground != null ? ground.HeightAfter : PlacingUnderground.Ground;
            foreach (UnitPlace u in units)
            {
                (float2 p, float yaw, PlacementFrame frame) = PlaceOf(u);
                PlacingUnderground.AddRooms(u.Asset.Definition, p, yaw, frame, 1f, surface, rooms);
            }

            m_Below = new PlacingUnderground(entityManager, going, upgrade: true).Check(rooms);
            if (PlacingUnderground.Reason(entityManager, m_Below) is string below) return below;
            if (Context == TerraformContext.Game && m_Below != null) cents += m_Below.RelocateCents;

            // Proposed, it is built for the price its file holds (#1665): a landmark without one cannot be proposed.
            if (paid && blueprint.Landmark?.BuildPriceEur == null && !(over.Count > 0 && blueprint.Landmark?.UpgradePriceEur != null))
            {
                // TRANSLATORS: Why a landmark was not built when the player proposed it (#1665). {0} is its name
                return Translations.T("{0} cannot be proposed: its file gives no build price.", Translations.T(blueprint.Name));
            }

            // Short of money the city is refused with the sentence the ways out know (a loan: WaysOut, #882). The state pays its own.
            Core.Economy.MunicipalBudget budget = Core.Economy.EconomySession.Current?.Budget;
            if (Context == TerraformContext.Game && Payer == Core.Transport.TransportOwner.Municipal && cents > 0 && budget != null && !budget.CanAfford(cents))
            {
                return Translations.Mark("The city cannot afford it.");
            }

            return null;
        }

        /// <summary>Whether an asset stands in the city other than as one of the placed assets <paramref name="going"/>.</summary>
        static bool StandsBeside(EntityManager entityManager, uint assetKey, HashSet<int> going)
        {
            foreach (PlacedAsset placed in PlacedAssets.All(entityManager))
            {
                if (placed.AssetKey == assetKey && !going.Contains(placed.Id)) return true;
            }

            return false;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = Check(entityManager, false, out BlueprintEntry entry, out List<UnitPlace> units, out long cents, out BlueprintEarth ground);
            if (Reason != null)
            {
                if (AsBuilt && m_Below?.Blocked == true) LandmarksLeftOut.Post(entityManager, entry.Blueprint.Name, Reason, m_Below.Blocking[0].At);
                return;
            }

            // Built over what it stands in for (#1677): that one's units go first, with their decks. What was built up
            // to the decks' ends stays, and the new decks join it.
            if (m_Over != null && m_Over.Count > 0) Upgraded = PlacedAssets.Remove(entityManager, UnitsOf(m_Over));
            if (ground != null) Earth = ground.Move(EarthContext);

            var record = new List<(string, int)>(units.Count);
            foreach (UnitPlace u in units)
            {
                // Kept as a located asset placed by itself is: the centimetre, the hundredth of a degree, the map's frame there (#951).
                (float2 p, float yaw, PlacementFrame frame) = PlaceOf(u);
                int id = PlaceAssetsCommand.Stand(entityManager, u.Asset, p, yaw, frame, 1f, null);
                record.Add((u.Id, id));
                if (Placed == 0) FirstId = id;
                Placed++;
            }

            BlueprintId = PlacedBlueprints.Add(entityManager, Key, entry.PackageVersion, record);
            if (cents <= 0) return;
            LineCents = m_Below?.RelocateCents ?? 0;
            if (Payer != Core.Transport.TransportOwner.Municipal)
            {
                // The state's own (#1665): to its total, as its roads are (RoadBudget.Pay).
                Core.GameSession.StateRoadSpent += cents / 100.0;
                CostCents = cents;
                return;
            }

            Core.Economy.MunicipalBudget budget = Core.Economy.EconomySession.Current?.Budget;
            if (budget != null)
            {
                budget.Pay(BuildLine, cents);
                CostCents = cents;
            }
        }

        /// <summary>Where a unit is kept: to the centimetre and the hundredth of a degree, through the map's frame there.</summary>
        static (float2 At, float Yaw, PlacementFrame Frame) PlaceOf(UnitPlace u)
        {
            float yaw = PlacedAssets.SnapYaw((float)u.Heading);
            PlacementFrame frame = RealFrame(u, yaw);
            if (frame.IsIdentity || !frame.IsPlausible) frame = PlacementFrame.Identity;
            return (PlacedAssets.Snap(new float2((float)u.X, (float)u.Z)), yaw, frame);
        }

        /// <summary>The frame of the open map at a unit's real place.</summary>
        static PlacementFrame RealFrame(UnitPlace u, float yaw)
        {
            MapDefinition d = MapSession.Current.Definition;
            return u.Location.MapFrame(d.CentreLatitude, d.CentreLongitude, yaw);
        }

        /// <summary>Whether a landmark stands on a calendar day by its own <c>since</c> and <c>until</c>.</summary>
        public static bool StandsIn(LandmarkInfo landmark, long calendarMs) =>
            landmark == null || landmark.StandsOn(AssetCalendar.DayOf(calendarMs));

        /// <summary>A refusal as the player reads it.</summary>
        static string Refused(BlueprintRefusal refusal, string about)
        {
            switch (refusal)
            {
                case BlueprintRefusal.NotGeographic:
                    return Translations.T("It stands only at its real place, on a map made from it.");
                case BlueprintRefusal.NotOnThisMap:
                    return Translations.T("Its real place is not on this map.");
                case BlueprintRefusal.PartOffMap:
                    return Translations.T("Part of it would be off the map.");
                case BlueprintRefusal.MissingAsset:
                    // TRANSLATORS: Why a landmark blueprint was not put down (#1623). {0} is the id of a missing asset
                    return Translations.T("A piece of it is not in the loaded packages: {0}", about);
                case BlueprintRefusal.NotLocated:
                    return Translations.T("That blueprint has no real place to stand at.");
                default:
                    // TRANSLATORS: Why a landmark blueprint was not put down (#1623). {0} is the reason, in English, from the file check
                    return Translations.T("It cannot be put down: {0}", LocatedBlueprints.Text(refusal, about));
            }
        }
    }

    /// <summary>
    /// Removes a placed blueprint as a whole, by its number (#1623; docs/design/BLUEPRINTS.md section 8.1, "one
    /// removal"): every unit goes, with its decks, and the record with them. Refused as a single asset's removal is:
    /// when a line of the state's is buried under a deck (#818), or a platform (#1388) or a loading place (#1363)
    /// is drawn beside a deck's track.
    /// </summary>
    public sealed class RemoveBlueprintCommand : ISimCommand, IPlacedCommand, IValidatedCommand, IMultiGovernedCommand
    {
        [Net.RulesOnly] public readonly bool Editor = Core.GameSession.IsScenarioEditor;

        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's would go with a deck.</summary>
        public bool AsState { get; set; }

        /// <summary>The placed blueprint's number (<see cref="PlacedBlueprint.Id"/>).</summary>
        public readonly int Id;

        /// <summary>Units removed; 0 when refused.</summary>
        public int Removed { get; private set; }

        /// <summary>Why nothing was removed (translated), or null.</summary>
        public string Reason { get; private set; }

        public RemoveBlueprintCommand(int id)
        {
            Id = id;
        }

        public string Validate() => CommandLimits.Range("Id", Id, 1, int.MaxValue);

        static HashSet<int> UnitsOf(EntityManager em, int id)
        {
            var ids = new HashSet<int>();
            PlacedBlueprints.Record record = PlacedBlueprints.Find(em, id);
            if (record == null) return ids;
            foreach ((string _, int assetId) in record.Units) ids.Add(assetId);
            return ids;
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Core.Politics.Permissions.PropsPlace;
            if (AsState && !Editor && Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(em, UnitsOf(em, Id)) != null)
            {
                yield return Core.Politics.Permissions.StateGrid;
            }
        }

        /// <summary>Where its units stand: an office may remove it only when all of it is in its district.</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new List<float2>();
            HashSet<int> ids = UnitsOf(em, Id);
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (ids.Contains(a.Id)) places.Add(a.Position);
            }

            return places;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            HashSet<int> ids = UnitsOf(entityManager, Id);
            if (ids.Count == 0)
            {
                Reason = Translations.T("There is no landmark with that number.");
                return;
            }

            if (!Editor && !AsState && (Reason = Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(entityManager, ids)) != null) return;
            if ((Reason = Simulation.Stations.PlatformGuard.DeckRemovalRefusal(entityManager, ids)
                ?? Simulation.Freight.FreightGuard.DeckRemovalRefusal(entityManager, ids)) != null) return;

            // The record goes with its last unit (PlacedBlueprints.Forget).
            Removed = PlacedAssets.Remove(entityManager, ids);
        }
    }
}
