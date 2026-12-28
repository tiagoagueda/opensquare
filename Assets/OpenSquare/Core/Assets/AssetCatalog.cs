using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>One asset of a loaded package: its definition and where its files are.</summary>
    public sealed class CatalogAsset
    {
        /// <summary>Stable number of the full id (<see cref="AssetCatalog.KeyOf"/>): what buildings, props and saves store.</summary>
        public uint Key { get; internal set; }

        /// <summary>&lt;package id&gt;/&lt;asset id&gt;.</summary>
        public string FullId { get; internal set; }

        public ModPackage Package { get; internal set; }
        public AssetDefinition Definition { get; internal set; }

        /// <summary>Path of the model inside the package.</summary>
        public string ModelPath => $"{AssetDefinition.Folder}/{Definition.Id}/{Definition.Model}";

        /// <summary>Metres per model unit.</summary>
        public double Scale => AssetDefinition.UnitsToMetres(Definition.Units);

        public override string ToString() => FullId;
    }

    /// <summary>
    /// Every asset of the packages a game loaded, in load order: what zoning
    /// may grow, the props and trees the player may place, and the vehicles
    /// traffic draws. Built once when a game starts (<c>GameContent</c>), from
    /// the same <see cref="AssetDefinition.ReadAll"/> the asset editor uses.
    /// The order only depends on the package set, never on the file system,
    /// so every machine with the same packages picks the same assets.
    /// </summary>
    public sealed class AssetCatalog
    {
        readonly List<CatalogAsset> m_All = new List<CatalogAsset>();
        readonly Dictionary<uint, CatalogAsset> m_ByKey = new Dictionary<uint, CatalogAsset>();
        readonly Dictionary<string, CatalogAsset> m_ById = new Dictionary<string, CatalogAsset>(StringComparer.Ordinal);

        // Old full ids that name a loaded asset under another id (#921): by key and by full id.
        readonly Dictionary<uint, CatalogAsset> m_AliasByKey = new Dictionary<uint, CatalogAsset>();
        readonly SortedDictionary<string, CatalogAsset> m_AliasById = new SortedDictionary<string, CatalogAsset>(StringComparer.Ordinal);

        /// <summary>The catalog of the running game (empty until a game starts).</summary>
        public static AssetCatalog Current { get; set; } = new AssetCatalog();

        /// <summary>Changes whenever <see cref="Current"/> is replaced, so views know to reload.</summary>
        public static int Generation { get; private set; }

        public IReadOnlyList<CatalogAsset> All => m_All;

        /// <summary>Buildings that grow on zoned land, in load order.</summary>
        public IReadOnlyList<CatalogAsset> Growables { get; private set; } = Array.Empty<CatalogAsset>();

        /// <summary>Street furniture, trees and port facilities (any asset with a [port] table, #436) the player can place.</summary>
        public IReadOnlyList<CatalogAsset> Props { get; private set; } = Array.Empty<CatalogAsset>();

        public IReadOnlyList<CatalogAsset> Vehicles { get; private set; } = Array.Empty<CatalogAsset>();

        /// <summary>Landmarks the player can place by hand (at most once each when unique).</summary>
        public IReadOnlyList<CatalogAsset> Landmarks { get; private set; } = Array.Empty<CatalogAsset>();

        /// <summary>Assets with a real-world [location], for real maps to place by themselves.</summary>
        public IReadOnlyList<CatalogAsset> Located { get; private set; } = Array.Empty<CatalogAsset>();

        // Located assets a real map does not place (#977): those another stands in for, and stand-ins that lost to an earlier one.
        readonly HashSet<uint> m_NotPlaced = new HashSet<uint>();

        /// <summary>
        /// Whether a real map leaves a located asset out (issue #977): another
        /// located asset of the packages on stands in for it
        /// (<see cref="AssetLocation.StandsInFor"/>), or it names one an
        /// earlier asset in load order already stands in for.
        /// </summary>
        public bool StoodIn(CatalogAsset asset) => asset != null && m_NotPlaced.Contains(asset.Key);

        /// <summary>Seasonal looks: which model each asset with seasonal variants shows in each season (<see cref="SeasonalVariants"/>).</summary>
        public SeasonalVariants Seasons { get; private set; } = SeasonalVariants.Empty;

        /// <summary>The region looks of its assets (#962): which are drawn is <see cref="RegionLooks"/>'.</summary>
        public RegionLookTable Looks { get; private set; } = RegionLookTable.Empty;

        /// <summary>The asset with this key, or the one an old key now names (<see cref="Canonical"/>); null when none.</summary>
        public CatalogAsset Find(uint key) =>
            key == 0 ? null : m_ByKey.TryGetValue(key, out CatalogAsset a) ? a : m_AliasByKey.TryGetValue(key, out a) ? a : null;

        /// <summary>The asset with this full id, or the one an old full id now names; null when none.</summary>
        public CatalogAsset Find(string fullId) =>
            fullId == null ? null : m_ById.TryGetValue(fullId, out CatalogAsset a) ? a : m_AliasById.TryGetValue(fullId, out a) ? a : null;

        /// <summary>
        /// The key a save's asset key stands for in this catalog: the key of
        /// the asset an old key now names (<see cref="Aliases"/>), else the
        /// key itself. Save sections call it as they read keys, so the city
        /// keeps the new key from then on. The same on every machine with the
        /// same packages, so multiplayer stays in step.
        /// </summary>
        public uint Canonical(uint key) => key != 0 && !m_ByKey.ContainsKey(key) && m_AliasByKey.TryGetValue(key, out CatalogAsset a) ? a.Key : key;

        /// <summary>Old full ids and the asset each now names, sorted by old id.</summary>
        public IReadOnlyDictionary<string, CatalogAsset> Aliases => m_AliasById;

        /// <summary>
        /// Lets <paramref name="oldFullId"/> name <paramref name="asset"/>. Only
        /// while the old id names nothing loaded: a loaded asset of that id or
        /// key, or an earlier alias, wins, so the first in load order decides.
        /// <see cref="Build"/> adds each asset's own <c>aliases</c> (#962) before
        /// the ones of its package's <c>replaces</c>, being more precise.
        /// False when the old id was taken.
        /// </summary>
        public bool AddAlias(string oldFullId, CatalogAsset asset)
        {
            if (string.IsNullOrEmpty(oldFullId) || asset == null) return false;
            uint key = KeyOf(oldFullId);
            if (m_ById.ContainsKey(oldFullId) || m_ByKey.ContainsKey(key) || m_AliasById.ContainsKey(oldFullId) || m_AliasByKey.ContainsKey(key)) return false;
            m_AliasById[oldFullId] = asset;
            m_AliasByKey[key] = asset;
            return true;
        }

        /// <summary>
        /// An asset by full id, or by its own id alone when only one package has
        /// it (<c>tree-plane</c> for <c>core.europe-starter/tree-plane</c>).
        /// </summary>
        public CatalogAsset FindLoose(string id)
        {
            CatalogAsset exact = Find(id);
            if (exact != null || string.IsNullOrEmpty(id) || id.Contains('/')) return exact;
            List<CatalogAsset> matches = m_All.Where(a => a.Definition.Id == id).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        /// <summary>Whether an asset suits a road traffic side: made for both, or for that one (<see cref="AssetDefinition.TrafficSide"/>).</summary>
        public static bool FitsSide(CatalogAsset asset, Setup.TrafficSide side) =>
            asset.Definition.TrafficSide.Length == 0 || asset.Definition.TrafficSide == (side == Setup.TrafficSide.Left ? "left" : "right");

        /// <summary>
        /// The version of an asset for a road traffic side: itself when it suits
        /// it, else its counterpart, the same id with "-lh" added (left-hand
        /// traffic) or taken off (right-hand), when there is one that suits.
        /// </summary>
        public CatalogAsset ForSide(CatalogAsset asset, Setup.TrafficSide side)
        {
            if (asset == null || FitsSide(asset, side)) return asset;
            const string Lh = "-lh";
            string other = side == Setup.TrafficSide.Left ? asset.FullId + Lh
                : asset.FullId.EndsWith(Lh, StringComparison.Ordinal) ? asset.FullId.Substring(0, asset.FullId.Length - Lh.Length) : null;
            CatalogAsset counterpart = Find(other);
            return counterpart != null && FitsSide(counterpart, side) ? counterpart : asset;
        }

        /// <summary>Road vehicles for a role ("car", "bus"...), in load order.</summary>
        public List<CatalogAsset> VehiclesFor(string role, VehicleMode mode = VehicleMode.Road) =>
            Vehicles.Where(v => v.Definition.Mode == mode && RoleOf(v.Definition) == role).ToList();

        /// <summary>A vehicle's role: the one its file names, or a guess.</summary>
        public static string RoleOf(AssetDefinition vehicle) =>
            string.IsNullOrEmpty(vehicle.Role) ? AssetDefinition.GuessRole(vehicle) : vehicle.Role;

        /// <summary>
        /// The number saves and the simulation keep for an asset: FNV-1a of its
        /// full id, never 0 (0 means "no asset"). The same on every machine.
        /// </summary>
        public static uint KeyOf(string fullId)
        {
            uint h = 2166136261u;
            foreach (char c in fullId)
            {
                h ^= c;
                h *= 16777619u;
            }

            return h == 0 ? 1u : h;
        }

        /// <summary>
        /// Reads the assets of <paramref name="loadOrder"/>. Unreadable assets and
        /// assets whose key clashes with an earlier one are left out and reported
        /// in <paramref name="errors"/>; a model missing from its package too.
        /// </summary>
        public static AssetCatalog Build(IEnumerable<ModPackage> loadOrder, List<string> errors = null)
        {
            var catalog = new AssetCatalog();
            foreach (ModPackage package in loadOrder)
            {
                foreach (AssetDefinition definition in AssetDefinition.ReadAll(package, errors))
                {
                    string fullId = AssetDefinition.FullId(package.Id, definition.Id);
                    var asset = new CatalogAsset { Key = KeyOf(fullId), FullId = fullId, Package = package, Definition = definition };
                    if (!package.Exists(asset.ModelPath))
                    {
                        errors?.Add($"{fullId}: model '{definition.Model}' is not in the package");
                        continue;
                    }

                    if (catalog.m_ByKey.TryGetValue(asset.Key, out CatalogAsset clash))
                    {
                        errors?.Add($"{fullId}: its key clashes with {clash.FullId}; rename one of them");
                        continue;
                    }

                    catalog.m_All.Add(asset);
                    catalog.m_ByKey[asset.Key] = asset;
                    catalog.m_ById[fullId] = asset;
                }
            }

            // An asset renamed or moved (#917, [landmark] former_id): the old full id names it. Before the package
            // aliases below, being more precise.
            foreach (CatalogAsset asset in catalog.m_All)
            {
                if (asset.Definition.FormerId.Length > 0)
                {
                    catalog.AddAlias(asset.Definition.FormerId, asset);
                }
            }

            // Each asset's own aliases (#962), after the ids of former_id and before the package aliases.
            foreach (CatalogAsset asset in catalog.m_All)
            {
                foreach (string alias in asset.Definition.Aliases)
                {
                    string old = alias.Contains('/') ? alias : AssetDefinition.FullId(asset.Package.Id, alias);
                    if (catalog.AddAlias(old, asset)) continue;
                    uint key = KeyOf(old);
                    if (catalog.m_ByKey.TryGetValue(key, out CatalogAsset live))
                    {
                        errors?.Add($"{asset.FullId}: its alias {old} is {(live == asset ? "its own id" : live.FullId == old ? "a loaded asset" : $"in the way of {live.FullId}: their keys clash")}; an alias names an id no longer used");
                    }
                    else if (catalog.m_AliasByKey[key] != asset)
                    {
                        errors?.Add($"{asset.FullId}: its alias {old} already names {catalog.m_AliasByKey[key].FullId}");
                    }
                }
            }

            // Packages that replace older ones (#921): old/asset names this package's asset of the same id.
            foreach (CatalogAsset asset in catalog.m_All)
            {
                foreach (string old in asset.Package.Manifest.Replaces)
                {
                    catalog.AddAlias(AssetDefinition.FullId(old, asset.Definition.Id), asset);
                }
            }

            // A region look (#962) is only drawn in place of its base: never grown, offered, bought or placed by itself.
            catalog.Looks = RegionLookTable.Build(catalog, errors);
            List<CatalogAsset> own = catalog.m_All.Where(a => a.Definition.LookOf.Length == 0).ToList();
            catalog.Growables = own.Where(a => AssetDefinition.IsGrowable(a.Definition.Type)).ToList();
            // A seasonal look of another asset is not placed by itself: placing the base shows it in its season.
            catalog.Seasons = SeasonalVariants.Build(catalog);
            // Creatures (props named creature-...) are drawn by god mode's monster attack, never placed by hand (issue #356).
            // Wild animals (props named animal-...) live on the map by themselves, never placed by hand (issue #1690).
            // Port facilities (a [port] table) are placed by hand like props wherever they stand: quays and pontoons, and the
            // cranes and ferry terminals drawn as transport buildings (#436). So is a building that says props_menu (#618).
            catalog.Props = own.Where(a => (a.Definition.Type == BuildingType.Prop || ((a.Definition.Port != null || a.Definition.PropsMenu) && a.Definition.Type != BuildingType.Vehicle && !AssetDefinition.IsGrowable(a.Definition.Type)))
                && !catalog.Seasons.IsVariant(a.Key)
                && !(a.Definition.Id ?? string.Empty).StartsWith(Disasters.MonsterSpecies.AssetPrefix, System.StringComparison.Ordinal)
                && !(a.Definition.Id ?? string.Empty).StartsWith(AnimalPrefix, System.StringComparison.Ordinal)).ToList();
            catalog.Vehicles = own.Where(a => a.Definition.Type == BuildingType.Vehicle).ToList();
            catalog.Landmarks = own.Where(a => a.Definition.Type == BuildingType.Landmark).ToList();
            catalog.Located = own.Where(a => a.Definition.Location != null && a.Definition.Location.IsValid && a.Definition.Type != BuildingType.Vehicle && !AssetDefinition.IsGrowable(a.Definition.Type)).ToList();
            catalog.ResolveStandIns(errors);
            return catalog;
        }

        /// <summary>Props whose id starts with this are wild animals (core.wildlife, issue #1690): never in the props menu.</summary>
        public const string AnimalPrefix = "animal-";

        static readonly object s_ReuseGate = new object();
        static ModPackage[] s_BuiltFrom;
        static AssetCatalog s_Built;
        static string[] s_BuiltErrors;

        /// <summary>How many times <see cref="BuildOrReuse"/> gave the catalogue it had (tests and timings).</summary>
        public static int Reused { get; private set; }

        /// <summary>
        /// <see cref="Build"/>, or the catalogue built last when
        /// <paramref name="loadOrder"/> is the very same packages in the same
        /// order (#1030). The game opens its installed packages once while
        /// their folders stay the same (<see cref="InstalledPackages"/>: the
        /// same objects until a file in them is added, removed or written), so
        /// a city started with the packages the main menu's game loaded takes
        /// its catalogue as it is instead of parsing every asset again. The
        /// errors found when it was built are given again. A catalogue is not
        /// changed once built, so sharing it is safe.
        /// </summary>
        public static AssetCatalog BuildOrReuse(IEnumerable<ModPackage> loadOrder, List<string> errors = null)
        {
            ModPackage[] order = (loadOrder ?? Enumerable.Empty<ModPackage>()).ToArray();
            lock (s_ReuseGate)
            {
                if (s_Built != null && SamePackages(s_BuiltFrom, order))
                {
                    Reused++;
                    errors?.AddRange(s_BuiltErrors);
                    return s_Built;
                }
            }

            var found = new List<string>();
            AssetCatalog catalog = Build(order, found);
            errors?.AddRange(found);
            lock (s_ReuseGate)
            {
                s_BuiltFrom = order;
                s_Built = catalog;
                s_BuiltErrors = found.ToArray();
            }

            return catalog;
        }

        /// <summary>Forgets the catalogue kept by <see cref="BuildOrReuse"/>, for tests.</summary>
        public static void ForgetBuilt()
        {
            lock (s_ReuseGate)
            {
                s_BuiltFrom = null;
                s_Built = null;
                s_BuiltErrors = null;
            }
        }

        static bool SamePackages(ModPackage[] a, ModPackage[] b)
        {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (!ReferenceEquals(a[i], b[i])) return false;
            }

            return true;
        }

        /// <summary>
        /// Which located assets stand in for which (issue #977), in load order
        /// so every machine with the same packages places the same set: an
        /// asset takes the ones it names unless an earlier asset already took
        /// one of them, in which case it is not placed at all (two redraws of
        /// one landmark on top of each other), as the first in load order wins
        /// for package <c>replaces</c>. Named assets that are not loaded are
        /// passed over; problems go to <paramref name="errors"/>.
        /// </summary>
        void ResolveStandIns(List<string> errors)
        {
            var located = new HashSet<CatalogAsset>(Located);
            var takenBy = new Dictionary<uint, CatalogAsset>();
            foreach (CatalogAsset a in Located)
            {
                List<string> names = a.Definition.Location.StandsInFor;
                if (names == null || names.Count == 0) continue;
                foreach (CheckResult r in AssetChecks.StandIns(a.Definition, a.FullId, id => Find(id)?.Definition))
                {
                    if (r.Severity == CheckSeverity.Error) errors?.Add($"{a.FullId}: {r.Message}");
                }

                var targets = new List<CatalogAsset>();
                CatalogAsset first = null;
                foreach (string name in names)
                {
                    CatalogAsset t = Find(name);
                    if (t == null || t == a || !located.Contains(t)) continue;
                    if (takenBy.TryGetValue(t.Key, out CatalogAsset earlier) && earlier != a)
                    {
                        first = earlier;
                        errors?.Add($"{a.FullId}: {earlier.FullId} already stands in for {t.FullId}; only the first in load order is placed");
                        break;
                    }

                    targets.Add(t);
                }

                if (first != null)
                {
                    m_NotPlaced.Add(a.Key);
                    continue;
                }

                foreach (CatalogAsset t in targets)
                {
                    takenBy[t.Key] = a;
                    m_NotPlaced.Add(t.Key);
                }
            }
        }

        /// <summary>Metres kept clear between a real-world asset and the edge of the map.</summary>
        public const double LocatedMargin = 50;

        /// <summary>
        /// The real-world assets that stand on a geographic map centred on
        /// (<paramref name="centreLatitude"/>, <paramref name="centreLongitude"/>),
        /// with their map positions and headings (<see cref="AssetLocation.MapHeading"/>), in catalog order. A new game
        /// on a map made from a real place places them there by itself. An asset another stands in for is left out
        /// (<see cref="StoodIn"/>, issue #977).
        /// </summary>
        public List<(CatalogAsset Asset, double X, double Z, double Heading)> LocatedOn(double centreLatitude, double centreLongitude, double width, double length)
        {
            var result = new List<(CatalogAsset, double, double, double)>();
            foreach (CatalogAsset a in Located)
            {
                if (m_NotPlaced.Contains(a.Key)) continue;
                AssetLocation l = a.Definition.Location;
                // A structure longer than the map stands on every map its decks run onto (#1110), centre off the map or not.
                if (l.TryToMap(centreLatitude, centreLongitude, width, length, LocatedMargin, out double x, out double z) || DeckOnMap(a, centreLatitude, centreLongitude, width, length, out x, out z))
                {
                    result.Add((a, x, z, l.MapHeading(centreLatitude, centreLongitude)));
                }
            }

            return result;
        }

        /// <summary>Whether a located structure's decks run onto the map though its centre is not on it (#1110), and where it stands.</summary>
        static bool DeckOnMap(CatalogAsset a, double centreLatitude, double centreLongitude, double width, double length, out double x, out double z)
        {
            AssetLocation l = a.Definition.Location;
            (x, z) = l.ToMap(centreLatitude, centreLongitude);
            if (a.Definition.Decks == null || a.Definition.Decks.Count == 0 || double.IsNaN(centreLatitude) || double.IsNaN(centreLongitude)) return false;
            return LandmarkMapFit.DeckOnMap(a.Definition, x, z, l.MapHeading(centreLatitude, centreLongitude), width, length);
        }

        /// <summary>Puts a catalog in force for the running game.</summary>
        public static void Use(AssetCatalog catalog)
        {
            Current = catalog ?? new AssetCatalog();
            Generation++;
        }
    }
}
