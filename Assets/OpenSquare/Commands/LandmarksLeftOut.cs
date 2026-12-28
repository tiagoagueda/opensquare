using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Tells the player which real landmarks a new game left out because something below ground is where they would stand
    /// (#1688), and what: one short message. Output only, never read by the simulation.
    /// </summary>
    public static class LandmarksLeftOut
    {
        /// <summary>Where these messages come from (<see cref="Notification.Source"/>).</summary>
        public const string Source = "landmarks";

        /// <summary>For one landmark: its name and the reason (both English, marked for translation), and where they meet.</summary>
        public static void Post(EntityManager em, string name, string reason, System.Numerics.Vector3 at) => Post(em, new[] { (name, reason, at) });

        /// <summary>For several, one line each, with a place to go to when it is one.</summary>
        public static void Post(EntityManager em, IReadOnlyList<(string Name, string Reason, System.Numerics.Vector3 At)> left)
        {
            if (left.Count == 0) return;
            var lines = new List<string>(left.Count);
            foreach ((string name, string reason, System.Numerics.Vector3 _) in left)
            {
                // TRANSLATORS: A line of the message that names the real landmarks a new game left out (#1688). {0} is the landmark's name; {1} is a whole sentence saying what is in its way
                lines.Add(Translations.T("{0}: {1}", Translations.T(name), Translations.T(reason)));
            }

            System.Numerics.Vector3 at = left[0].At;
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.Planning, Importance.Notable,
                // TRANSLATORS: Title of a message in a new game on a real map (#1688): these real landmarks are not placed, since something below ground is in their way. {0} is the count
                Translations.N(left.Count, "{0} landmark left out", "{0} landmarks left out", left.Count),
                string.Join("\n", lines), left.Count == 1 ? new float3(at.X, at.Y, at.Z) : (float3?)null, source: Source);
        }

        /// <summary>For one that something turned out to be in the way of only once streets ran over it: it stays, and the message goes to the place.</summary>
        public static void PostKept(EntityManager em, string name, string reason, System.Numerics.Vector3 at) =>
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.Planning, Importance.Notable,
                // TRANSLATORS: Title of a message in a new game on a real map (#1688): this real landmark, a bridge, is kept although something below ground is in its way, since the city's streets or railways already run over it. {0} is its name. The text under it says what is in the way
                Translations.T("{0} stays, as streets run over it", Translations.T(name)), Translations.T(reason), new float3(at.X, at.Y, at.Z), source: Source);
    }

    /// <summary>
    /// Takes away the real landmarks a new game placed that are in the way of what the map's own import builds below
    /// ground (#1688, decided 28 Dec 2026): the landmarks are placed first, so that the streets join their decks and the
    /// buildings leave them room, and a mapped tunnel or station lies where it is mapped (#1684). The city import
    /// (UI/CityImport.cs) sends it three times. Before the first street with the mapped tunnels near the landmarks that
    /// carry a road or a railway (<see cref="Ahead"/>): one in their way goes then, and its streets come in as the map's
    /// own bridges. Once the streets are in, before the buildings, and after the public transport lines, with nothing to
    /// come: then what was really dug counts. A landmark with decks found only then stays, since without it the streets
    /// would end at the water. The player is told once of each, by name and with what is in the way. The rules' only.
    /// </summary>
    public sealed class LeaveOutClashingLandmarksCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>How far from a landmark's rooms a mapped tunnel's line may run and still be looked at, metres: more than any bore is wide.</summary>
        public const float NearReach = 60f;

        /// <summary>The placed assets the new game put down (<see cref="Standing"/>): nothing the player built since is looked at.</summary>
        public readonly int[] Ids;

        /// <summary>Mapped tunnels that are not dug yet, to look at instead of what is below ground, for the landmarks with decks alone; null once they are in.</summary>
        public readonly IReadOnlyList<OsmStreetPiece> ToCome;

        /// <summary>Landmarks taken away; and those that clash and stay for their decks.</summary>
        public int Removed { get; private set; }
        public int Kept { get; private set; }

        /// <summary>The placed assets of those that stay: the player was told, so the import does not ask of them again.</summary>
        [Net.NotSent] public List<int> KeptIds { get; private set; } = new List<int>();

        public LeaveOutClashingLandmarksCommand(int[] ids, IReadOnlyList<OsmStreetPiece> toCome = null)
        {
            Ids = ids ?? System.Array.Empty<int>();
            ToCome = toCome;
        }

        public string Validate()
        {
            if (ToCome != null)
            {
                foreach (OsmStreetPiece piece in ToCome)
                {
                    if (piece?.Profile == null) return "ToCome holds a piece that is missing";
                }
            }

            return CommandLimits.Count("Ids", Ids, 1 << 20, nullable: false);
        }

        /// <summary>The placed assets of real landmarks that take room below ground and stand now, in the city's order.</summary>
        public static int[] Standing(EntityManager em)
        {
            var ids = new List<int>();
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                AssetDefinition d = AssetCatalog.Current?.Find(a.AssetKey)?.Definition;
                if (d?.Location != null && AssetUnderground.TakesRoom(d)) ids.Add(a.Id);
            }

            return ids.ToArray();
        }

        /// <summary>
        /// Those of <paramref name="ids"/> that nothing below ground is in the way of now, in their order: what a finished
        /// import goes on looking at once it has looked at its streets (UI/CityImport.Resume.cs). One that clashes by then
        /// stands over what the player dug since, or was told of, and stays.
        /// </summary>
        public static int[] Unclashing(EntityManager em, int[] ids) => Sift(em, ids, clashing: false);

        /// <summary>
        /// The others: those something below ground is in the way of now, for a save made while the import's lines open
        /// (UI/CityImport.cs, <see cref="Core.Terrain.Import.LandmarkLooks.LinesOpened"/>).
        /// </summary>
        public static int[] Clashing(EntityManager em, int[] ids) => Sift(em, ids, clashing: true);

        static int[] Sift(EntityManager em, int[] ids, bool clashing)
        {
            if (ids == null || ids.Length == 0) return System.Array.Empty<int>();
            var clash = new HashSet<int>(); // looked up, never walked
            var below = new PlacingUnderground(em);
            foreach (Whole whole in Wholes(em, ids))
            {
                if (below.CheckStanding(whole.Rooms, whole.Units)?.Blocked == true) clash.UnionWith(whole.Units);
            }

            return System.Array.FindAll(ids, id => clash.Contains(id) == clashing);
        }

        /// <summary>The look before the first street: with the tunnels among the map's pieces that come near a landmark with decks; null when none does.</summary>
        public static LeaveOutClashingLandmarksCommand Ahead(EntityManager em, int[] ids, IReadOnlyList<OsmStreetPiece> pieces)
        {
            if (pieces == null) return null;
            var boxes = new List<float4>();
            foreach (Whole whole in Wholes(em, ids))
            {
                if (!whole.Decks) continue;
                foreach (UndergroundVolume room in whole.Rooms)
                {
                    float reach = room.HalfWidth + NearReach;
                    boxes.Add(new float4(math.min(room.A.X, room.B.X) - reach, math.min(room.A.Z, room.B.Z) - reach,
                        math.max(room.A.X, room.B.X) + reach, math.max(room.A.Z, room.B.Z) + reach));
                }
            }

            if (boxes.Count == 0) return null;
            var near = new List<OsmStreetPiece>();
            foreach (OsmStreetPiece piece in pieces)
            {
                if (!ImportStreetsCommand.IsTunnel(piece)) continue;
                System.Numerics.Vector2 min = System.Numerics.Vector2.Min(System.Numerics.Vector2.Min(piece.A, piece.B), System.Numerics.Vector2.Min(piece.C, piece.D));
                System.Numerics.Vector2 max = System.Numerics.Vector2.Max(System.Numerics.Vector2.Max(piece.A, piece.B), System.Numerics.Vector2.Max(piece.C, piece.D));
                if (boxes.Exists(b => max.X >= b.x && max.Y >= b.y && min.X <= b.z && min.Y <= b.w)) near.Add(piece);
            }

            return near.Count == 0 ? null : new LeaveOutClashingLandmarksCommand(ids, near);
        }

        /// <summary>A landmark that stands: all its units' rooms together, and whether any of them carries a road or a railway.</summary>
        sealed class Whole
        {
            public string Name;
            public readonly List<int> Units = new List<int>();
            public readonly List<UndergroundVolume> Rooms = new List<UndergroundVolume>();
            public bool Decks;
        }

        static List<Whole> Wholes(EntityManager em, int[] ids)
        {
            var asked = new HashSet<int>(ids);
            var placed = new Dictionary<int, PlacedAsset>(); // looked up, never walked
            var wholes = new List<Whole>();
            var inWhole = new HashSet<int>();
            foreach (PlacedBlueprints.Record r in PlacedBlueprints.All(em))
            {
                var whole = new Whole { Name = r.Name };
                foreach ((string _, int id) in r.Units)
                {
                    whole.Units.Add(id);
                    inWhole.Add(id);
                }

                if (whole.Units.Exists(asked.Contains)) wholes.Add(whole);
            }

            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                placed[a.Id] = a;
                if (!asked.Contains(a.Id) || inWhole.Contains(a.Id)) continue;
                var whole = new Whole { Name = AssetCatalog.Current?.Find(a.AssetKey)?.Definition.Name ?? a.AssetKey.ToString() };
                whole.Units.Add(a.Id);
                wholes.Add(whole);
            }

            foreach (Whole whole in wholes)
            {
                foreach (int id in whole.Units)
                {
                    if (!placed.TryGetValue(id, out PlacedAsset a)) continue;
                    AssetDefinition d = AssetCatalog.Current?.Find(a.AssetKey)?.Definition;
                    whole.Decks |= d != null && d.Decks.Count > 0;
                    PlacingUnderground.AddRooms(d, a.Position, a.Yaw, a.MapFrame, a.SizeFactor, PlacingUnderground.Ground, whole.Rooms);
                }
            }

            return wholes;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var going = new HashSet<int>();
            var said = new List<(string, string, System.Numerics.Vector3)>();
            TunnelsToCome tunnels = ToCome == null ? null : new ImportStreetsCommand(ToCome).PlanTunnels(entityManager);
            var below = new PlacingUnderground(entityManager);
            foreach (Whole whole in Wholes(entityManager, Ids))
            {
                if (tunnels != null && !whole.Decks) continue; // looked at once the tunnels are really there
                SitingVerdict verdict = tunnels != null
                    ? PlacingUnderground.CheckPlanned(whole.Rooms, tunnels.Volumes, tunnels.Mouths)
                    : below.CheckStanding(whole.Rooms, whole.Units);
                if (verdict == null || !verdict.Blocked) continue;
                InTheWay first = verdict.Blocking[0];
                string reason = tunnels != null ? PlacingUnderground.Text(tunnels.Uses[(int)first.Owner.Id]) : PlacingUnderground.Reason(entityManager, verdict);
                if (tunnels == null && whole.Decks)
                {
                    Kept++;
                    KeptIds.AddRange(whole.Units);
                    LandmarksLeftOut.PostKept(entityManager, whole.Name, reason, first.At);
                    continue;
                }

                foreach (int id in whole.Units) going.Add(id);
                said.Add((whole.Name, reason, first.At));
            }

            if (going.Count == 0) return;
            PlacedAssets.Remove(entityManager, going);
            Removed = said.Count;
            LandmarksLeftOut.Post(entityManager, said);
        }
    }
}
