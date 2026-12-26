using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>Why a located blueprint does not stand on a real map (#1623).</summary>
    public enum BlueprintRefusal : byte
    {
        None,

        /// <summary>It has no location or no units: nothing a real map places.</summary>
        NotLocated,

        /// <summary>The map is not made from a real place.</summary>
        NotGeographic,

        /// <summary>None of it is on this map: the landmark is somewhere else.</summary>
        NotOnThisMap,

        /// <summary>Part of it is off the map, and its file asks for all or nothing (<see cref="BlueprintOffMap.Refuse"/>).</summary>
        PartOffMap,

        /// <summary>A unit's asset is not in the loaded packages.</summary>
        MissingAsset,

        /// <summary>A unit's asset is a vehicle or a building that grows: nothing that is placed.</summary>
        NotPlaceable,

        /// <summary>A unit has a height of its own, which placed assets cannot keep yet.</summary>
        UnitHeight,

        /// <summary>Two of its units are one asset that stands once in a city.</summary>
        SameUnitTwice,
    }

    /// <summary>Where one unit of a located blueprint stands on a real map.</summary>
    public struct UnitPlace
    {
        /// <summary>Its index in <see cref="Blueprint.Units"/>.</summary>
        public int Index;

        /// <summary>Its name in the file, or empty.</summary>
        public string Id;

        public CatalogAsset Asset;

        /// <summary>Metres east and north of the map's centre.</summary>
        public double X, Z;

        /// <summary>Its heading in the map's own axes (<see cref="AssetLocation.MapHeading"/>), before the game snaps it.</summary>
        public double Heading;

        /// <summary>Its real place, for the map's frame there (<see cref="AssetLocation.MapFrame"/>).</summary>
        public AssetLocation Location;
    }

    public sealed partial class Blueprint
    {
        /// <summary>Whether its landmark says where it stands.</summary>
        public bool IsLocated => Landmark?.Latitude != null && Landmark.Longitude != null;

        /// <summary>Whether a new game on a real map places it by itself: a landmark with a location and units.</summary>
        public bool StandsOnRealMaps => IsLocated && Units.Count > 0;

        /// <summary>How far apart, metres, the deck ends of neighbouring units may lie (section 11 of docs/design/BLUEPRINTS.md).</summary>
        public const double DeckEndTolerance = 0.10;

        /// <summary>Deck ends of two units nearer than this, metres, are meant to meet.</summary>
        public const double DeckEndReach = 5.0;

        /// <summary>
        /// Where its units stand on a geographic map <paramref name="width"/> by <paramref name="length"/> metres centred
        /// on (<paramref name="centreLatitude"/>, <paramref name="centreLongitude"/>): each unit's place becomes latitude
        /// and longitude (<see cref="LocationOf"/>) and goes through the game's own projection, as a located asset does
        /// (<see cref="AssetCatalog.LocatedOn"/>), so a unit stands exactly where its asset stood by itself. A unit is on
        /// the map when its centre is, or when a deck of it runs onto the map (#1110). All or nothing: null, with the
        /// reason and what it is about, when the whole cannot stand. With <see cref="BlueprintOffMap.Clip"/> the units
        /// off the map are left out.
        /// </summary>
        public List<UnitPlace> UnitsOnMap(AssetCatalog assets, double centreLatitude, double centreLongitude, double width, double length,
            out BlueprintRefusal refusal, out string about)
        {
            about = string.Empty;
            refusal = BlueprintRefusal.None;
            if (!StandsOnRealMaps) return Refused(BlueprintRefusal.NotLocated, out refusal);
            if (double.IsNaN(centreLatitude) || double.IsNaN(centreLongitude)) return Refused(BlueprintRefusal.NotGeographic, out refusal);

            var places = new List<UnitPlace>();
            var once = new HashSet<uint>();
            string off = null;
            for (int i = 0; i < Units.Count; i++)
            {
                Unit u = Units[i];
                string name = string.IsNullOrEmpty(u.Id) ? u.Asset : u.Id;
                CatalogAsset asset = UnitAsset(assets, u, once, out refusal, out about);
                if (asset == null) return null;

                AssetLocation at = LocationOf(u);
                if (at == null || !at.IsValid) return Refused(BlueprintRefusal.NotLocated, out refusal);
                double heading = at.MapHeading(centreLatitude, centreLongitude);
                bool on = at.TryToMap(centreLatitude, centreLongitude, width, length, AssetCatalog.LocatedMargin, out double x, out double z);
                if (!on)
                {
                    (x, z) = at.ToMap(centreLatitude, centreLongitude);
                    on = LandmarkMapFit.DeckOnMap(asset.Definition, x, z, heading, width, length);
                }

                if (!on)
                {
                    off ??= name;
                    continue;
                }

                places.Add(new UnitPlace { Index = i, Id = u.Id ?? string.Empty, Asset = asset, X = x, Z = z, Heading = heading, Location = at });
            }

            if (places.Count == 0) return Refused(BlueprintRefusal.NotOnThisMap, out refusal);
            if (off != null && OffMap == BlueprintOffMap.Refuse)
            {
                about = off;
                return Refused(BlueprintRefusal.PartOffMap, out refusal);
            }

            return places;
        }

        static List<UnitPlace> Refused(BlueprintRefusal why, out BlueprintRefusal refusal)
        {
            refusal = why;
            return null;
        }

        /// <summary>
        /// The asset a unit stands as, or null with why it cannot: not in the loaded packages, nothing that is placed,
        /// a second copy of an asset that stands once (<paramref name="once"/> keeps those met), or a height of its own.
        /// </summary>
        CatalogAsset UnitAsset(AssetCatalog assets, Unit u, HashSet<uint> once, out BlueprintRefusal refusal, out string about)
        {
            about = u.Asset;
            refusal = BlueprintRefusal.None;
            CatalogAsset asset = assets?.Find(u.Asset);
            if (asset == null)
            {
                refusal = BlueprintRefusal.MissingAsset;
                return null;
            }

            if (asset.Definition.Type == BuildingType.Vehicle || AssetDefinition.IsGrowable(asset.Definition.Type))
            {
                refusal = BlueprintRefusal.NotPlaceable;
                return null;
            }

            if (asset.Definition.Unique && !once.Add(asset.Key))
            {
                refusal = BlueprintRefusal.SameUnitTwice;
                return null;
            }

            if (u.Y != 0f)
            {
                about = string.IsNullOrEmpty(u.Id) ? u.Asset : u.Id;
                refusal = BlueprintRefusal.UnitHeight;
                return null;
            }

            about = string.Empty;
            return asset;
        }

        /// <summary>
        /// Whether it is a real landmark whose every unit can stand (#1665): a location, and each unit an asset of the
        /// loaded packages with a real place of its own. Such a landmark is built only at its real place, as one, and
        /// its units' assets are not offered by themselves. Says nothing of the map: <see cref="UnitsOnMap"/> does.
        /// </summary>
        public bool UnitsCanStand(AssetCatalog assets)
        {
            if (!StandsOnRealMaps) return false;
            var once = new HashSet<uint>();
            foreach (Unit u in Units)
            {
                if (UnitAsset(assets, u, once, out _, out _) == null) return false;
                AssetLocation at = LocationOf(u);
                if (at == null || !at.IsValid) return false;
            }

            return true;
        }

        /// <summary>
        /// The unit that stands for the whole where one picture is wanted: the one nearest the landmark's own place,
        /// the first in the file's order among equals; its index in <see cref="Units"/>, -1 for a blueprint without a location or units.
        /// </summary>
        public int LeadUnit()
        {
            if (!StandsOnRealMaps) return -1;
            double lat = Landmark.Latitude.Value, lon = Landmark.Longitude.Value;
            int lead = -1;
            double best = double.MaxValue;
            for (int i = 0; i < Units.Count; i++)
            {
                AssetLocation at = LocationOf(Units[i]);
                if (at == null || !at.IsValid) continue;
                (double x, double z) = at.ToMap(lat, lon);
                double d = x * x + z * z;
                if (d >= best) continue;
                best = d;
                lead = i;
            }

            return lead;
        }

        /// <summary>
        /// The deck ends of neighbouring units that do not meet (section 11): two units' decks of one network whose ends
        /// lie within <see cref="DeckEndReach"/> of each other are meant to join, and must then be within
        /// <see cref="DeckEndTolerance"/> in plan and in height. Measured as the game builds them on a map centred on the
        /// landmark: each unit at its place kept to the centimetre, its heading to a hundredth of a degree, its decks
        /// through the map's frame there (#951). Empty when all meet, or when it has no location.
        /// </summary>
        public List<string> DeckEndProblems(AssetCatalog assets)
        {
            var problems = new List<string>();
            if (!StandsOnRealMaps) return problems;
            double lat = Landmark.Latitude.Value, lon = Landmark.Longitude.Value;
            var ends = new List<(int Unit, string Name, DeckNetwork Network, double X, double Y, double Z)>();
            for (int i = 0; i < Units.Count; i++)
            {
                Unit u = Units[i];
                AssetDefinition d = assets?.Find(u.Asset)?.Definition;
                AssetLocation at = LocationOf(u);
                if (d?.Decks == null || at == null) continue;
                (double x, double z) = at.ToMap(lat, lon);
                float yaw = PlacementSnap.Yaw((float)at.MapHeading(lat, lon));
                PlacementFrame frame = at.MapFrame(lat, lon, yaw);
                if (!frame.IsPlausible) frame = PlacementFrame.Identity;
                string name = string.IsNullOrEmpty(u.Id) ? u.Asset : u.Id;
                foreach (StructureDeck deck in d.Decks)
                {
                    if (deck.Line.Count < 2) continue;
                    List<(double X, double Y, double Z)> line = deck.Place((float)Math.Round(x, 2), (float)Math.Round(z, 2), yaw, u.Y, frame);
                    ends.Add((i, name, deck.Network, line[0].X, line[0].Y, line[0].Z));
                    ends.Add((i, name, deck.Network, line[line.Count - 1].X, line[line.Count - 1].Y, line[line.Count - 1].Z));
                }
            }

            for (int a = 0; a < ends.Count; a++)
            {
                for (int b = a + 1; b < ends.Count; b++)
                {
                    if (ends[a].Unit == ends[b].Unit || ends[a].Network != ends[b].Network) continue;
                    double dx = ends[a].X - ends[b].X, dz = ends[a].Z - ends[b].Z, dy = Math.Abs(ends[a].Y - ends[b].Y);
                    double apart = Math.Sqrt(dx * dx + dz * dz);
                    if (apart > DeckEndReach || dy > DeckEndReach) continue;
                    if (apart > DeckEndTolerance || dy > DeckEndTolerance)
                    {
                        problems.Add(FormattableString.Invariant($"the decks of {ends[a].Name} and {ends[b].Name} end {apart:0.00} m apart and {dy:0.00} m in height; they must meet within {DeckEndTolerance:0.00} m"));
                    }
                }
            }

            return problems;
        }
    }

    /// <summary>
    /// The located blueprints of the loaded packages on a real map (#1587, #1623): which of them a new game places, and
    /// which located assets they stand in for. Unity-free.
    /// </summary>
    public static class LocatedBlueprints
    {
        /// <summary>One blueprint a real map places, with where its units stand.</summary>
        public sealed class Standing
        {
            public BlueprintEntry Entry;
            public List<UnitPlace> Units;
        }

        /// <summary>
        /// The blueprints a new game places on a geographic map, in the catalogue's order, each with its units' places.
        /// <para>A located blueprint stands in for every asset it uses as a unit and for what its landmark lists under
        /// <c>stands_in_for</c>, assets and blueprints alike: their keys go into <paramref name="stoodIn"/> (assets) and
        /// the blueprints named are not placed. It does so whether or not it fits this map, so a file that asks for all
        /// or nothing is not replaced by loose pieces at the edge of a map. Two blueprints that stand in for the same
        /// thing: the first in the catalogue's order is placed, as for assets (#977), but one that names the other under
        /// <c>stands_in_for</c> has its place whatever the order. A blueprint one of whose units another
        /// package's asset stands in for is not placed: that asset is, and the rest of the units by themselves.</para>
        /// <para>By date (#1677): with a <paramref name="day"/>, a blueprint stands in for another only while its own
        /// dates say it stands (<see cref="LandmarkInfo.StandsOn"/>). A package's bridge dated 2030 that names the
        /// shipped one leaves it in place in a game of 2010, and takes its place in one of 2030. One that does not
        /// stand on the day is not placed, and neither are its pieces by themselves. Nor are the pieces of a blueprint
        /// that gives way to another.</para>
        /// What was left out and why goes to <paramref name="said"/>; a landmark that is simply elsewhere is not said.
        /// </summary>
        public static List<Standing> On(BlueprintCatalog blueprints, AssetCatalog assets, double centreLatitude, double centreLongitude,
            double width, double length, HashSet<uint> stoodIn, List<string> said, AssetDate? day = null)
        {
            var standing = new List<Standing>();
            if (blueprints == null || assets == null) return standing;
            Dictionary<string, string> gone = Decide(blueprints, assets, day, out HashSet<string> away, said);
            foreach (BlueprintEntry e in blueprints.Entries)
            {
                Blueprint b = e.Blueprint;
                if (b == null || !b.StandsOnRealMaps) continue;
                bool givesWay = gone.TryGetValue(e.Key, out string by);
                // An asset of another package stands in for one of its units (#977): that asset is placed, not this.
                if (givesWay && by.Length == 0) continue;
                if (givesWay || away.Contains(e.Key))
                {
                    // Another blueprint has its place, or it does not stand on that day: its pieces do not stand by themselves.
                    foreach (Blueprint.Unit u in b.Units)
                    {
                        CatalogAsset piece = assets.Find(u.Asset);
                        if (piece != null) stoodIn?.Add(piece.Key);
                    }

                    continue;
                }

                foreach (string target in Targets(b))
                {
                    CatalogAsset asset = assets.Find(target);
                    if (asset != null) stoodIn?.Add(asset.Key);
                }

                List<UnitPlace> units = b.UnitsOnMap(assets, centreLatitude, centreLongitude, width, length, out BlueprintRefusal refusal, out string about);
                if (units != null) standing.Add(new Standing { Entry = e, Units = units });
                else if (refusal != BlueprintRefusal.NotOnThisMap && refusal != BlueprintRefusal.NotGeographic) said?.Add($"{e.Key}: not placed: {Text(refusal, about)}");
            }

            return standing;
        }

        /// <summary>
        /// The located blueprints that give way, whatever the map, by the rules of <see cref="On"/>: each one's key with
        /// the key of the blueprint that stands in for it (it named it, or it came first for a thing both stand in
        /// for), or an empty text when an asset of another package stands in for one of its units (#977). The props
        /// dock offers none of them and nobody proposes one (#1665): a package's own landmark, a player's rebuild of the
        /// Eiffel tower, takes the place of the shipped one everywhere, not only in a new game. With a
        /// <paramref name="day"/>, only a blueprint that stands on it takes another's place (#1677).
        /// </summary>
        public static Dictionary<string, string> GivingWay(BlueprintCatalog blueprints, AssetCatalog assets, AssetDate? day = null)
        {
            if (blueprints == null || assets == null) return new Dictionary<string, string>(StringComparer.Ordinal);
            return Decide(blueprints, assets, day, out _, null);
        }

        /// <summary>
        /// Who gives way to whom (<see cref="GivingWay"/>), first come first served; <paramref name="away"/> are the
        /// located blueprints that do not stand on <paramref name="day"/>, which stand in for nothing.
        /// </summary>
        static Dictionary<string, string> Decide(BlueprintCatalog blueprints, AssetCatalog assets, AssetDate? day, out HashSet<string> away, List<string> said)
        {
            var gone = new Dictionary<string, string>(StringComparer.Ordinal);
            away = new HashSet<string>(StringComparer.Ordinal);
            var takenBy = new Dictionary<string, string>(StringComparer.Ordinal);
            var active = new List<BlueprintEntry>();
            foreach (BlueprintEntry e in blueprints.Entries)
            {
                Blueprint b = e.Blueprint;
                if (b == null || !b.StandsOnRealMaps) continue;
                if (day is AssetDate today && !b.Landmark.StandsOn(today))
                {
                    away.Add(e.Key);
                    continue;
                }

                // What it stands in for by name it takes from, whatever the order: it reuses the shipped pieces and adds its own.
                string winner = null, shared = null;
                foreach (string target in Targets(b))
                {
                    if (winner == null && takenBy.TryGetValue(target, out string by) && by != e.Key && !b.Landmark.StandsInFor.Contains(by))
                    {
                        winner = by;
                        shared = target;
                    }
                }

                if (winner != null)
                {
                    // An earlier stage of the winner, which names it (#1667), gives way as it should: nothing to say.
                    bool stage = blueprints.Find(winner)?.Blueprint?.Landmark?.StandsInFor.Contains(e.Key) ?? false;
                    if (!stage) said?.Add($"{e.Key}: not placed: {winner} already stands in for {shared}");
                    gone[e.Key] = winner;
                    continue;
                }

                foreach (string target in Targets(b)) takenBy[target] = e.Key;
                active.Add(e);
            }

            foreach (BlueprintEntry e in active)
            {
                // Another blueprint stands in for this one; of two that name each other, the first gives way.
                if (takenBy.TryGetValue(e.Key, out string by) && by != e.Key && !(gone.TryGetValue(by, out string back) && back == e.Key))
                {
                    gone[e.Key] = by;
                    continue;
                }

                foreach (Blueprint.Unit u in e.Blueprint.Units)
                {
                    if (!assets.StoodIn(assets.Find(u.Asset))) continue;
                    gone[e.Key] = string.Empty;
                    break;
                }
            }

            return gone;
        }

        /// <summary>What a located blueprint stands in for: its units' assets, then what its landmark lists.</summary>
        static IEnumerable<string> Targets(Blueprint b)
        {
            foreach (Blueprint.Unit u in b.Units) yield return u.Asset;
            foreach (string s in b.Landmark.StandsInFor) yield return s;
        }

        /// <summary>A refusal in plain English, for the log.</summary>
        public static string Text(BlueprintRefusal refusal, string about)
        {
            switch (refusal)
            {
                case BlueprintRefusal.NotLocated: return "it has no location or no units";
                case BlueprintRefusal.NotGeographic: return "the map is not made from a real place";
                case BlueprintRefusal.NotOnThisMap: return "it is not on this map";
                case BlueprintRefusal.PartOffMap: return $"its unit '{about}' is off the map, and the file asks for all of it (off_map)";
                case BlueprintRefusal.MissingAsset: return $"its unit's asset '{about}' is not in the loaded packages";
                case BlueprintRefusal.NotPlaceable: return $"its unit's asset '{about}' is not one that is placed";
                case BlueprintRefusal.UnitHeight: return $"its unit '{about}' has a height of its own, which is not built yet";
                case BlueprintRefusal.SameUnitTwice: return $"two of its units are '{about}', which stands once in a city";
                default: return string.Empty;
            }
        }
    }
}
