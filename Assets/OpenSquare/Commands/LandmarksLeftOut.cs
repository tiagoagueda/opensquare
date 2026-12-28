using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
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
    }

    /// <summary>
    /// Takes away the real landmarks a new game placed that turn out to stand on what the map's own import then built
    /// below ground (#1688, decided 28 Dec 2026): the landmarks are placed first, so that the streets join their decks and
    /// the buildings leave them room, and a mapped tunnel or station lies where it is mapped (#1684). The city import
    /// (UI/CityImport.cs) sends it once the streets are in, before the buildings, and again after the public transport
    /// lines. The player is told once which ones and why. One that carries a road or a railway stays: the mapped streets
    /// already run over its decks, and without it they would end at the water. The rules' only.
    /// </summary>
    public sealed class LeaveOutClashingLandmarksCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The placed assets the new game put down (<see cref="Standing"/>): nothing the player built since is looked at.</summary>
        public readonly int[] Ids;

        /// <summary>Landmarks taken away; and those that clash and stay for their decks.</summary>
        public int Removed { get; private set; }
        public int Kept { get; private set; }

        public LeaveOutClashingLandmarksCommand(int[] ids) => Ids = ids ?? System.Array.Empty<int>();

        public string Validate() => CommandLimits.Count("Ids", Ids, 1 << 20, nullable: false);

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

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var asked = new HashSet<int>(Ids);
            var placed = new Dictionary<int, PlacedAsset>(); // looked up, never walked
            var wholes = new List<(string Name, List<int> Units)>();
            var inWhole = new HashSet<int>();
            foreach (PlacedBlueprints.Record r in PlacedBlueprints.All(entityManager))
            {
                var units = new List<int>();
                bool any = false;
                foreach ((string _, int id) in r.Units)
                {
                    units.Add(id);
                    inWhole.Add(id);
                    any |= asked.Contains(id);
                }

                if (any) wholes.Add((r.Name, units));
            }

            foreach (PlacedAsset a in PlacedAssets.All(entityManager))
            {
                placed[a.Id] = a;
                if (!asked.Contains(a.Id) || inWhole.Contains(a.Id)) continue;
                wholes.Add((AssetCatalog.Current?.Find(a.AssetKey)?.Definition.Name ?? a.AssetKey.ToString(), new List<int> { a.Id }));
            }

            var going = new HashSet<int>();
            var said = new List<(string, string, System.Numerics.Vector3)>();
            var below = new PlacingUnderground(entityManager);
            foreach ((string name, List<int> units) in wholes)
            {
                var rooms = new List<UndergroundVolume>();
                bool decks = false;
                foreach (int id in units)
                {
                    if (!placed.TryGetValue(id, out PlacedAsset a)) continue;
                    AssetDefinition d = AssetCatalog.Current?.Find(a.AssetKey)?.Definition;
                    decks |= d != null && d.Decks.Count > 0;
                    PlacingUnderground.AddRooms(d, a.Position, a.Yaw, a.MapFrame, a.SizeFactor, PlacingUnderground.Ground, rooms);
                }

                SitingVerdict verdict = below.Check(rooms);
                if (verdict == null || !verdict.Blocked) continue;
                if (decks)
                {
                    Kept++;
                    continue;
                }

                foreach (int id in units) going.Add(id);
                said.Add((name, PlacingUnderground.Reason(entityManager, verdict), verdict.Blocking[0].At));
            }

            if (going.Count == 0) return;
            PlacedAssets.Remove(entityManager, going);
            Removed = said.Count;
            LandmarksLeftOut.Post(entityManager, said);
        }
    }
}
