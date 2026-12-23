using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// One region above the game's towns (issue #1409): its government
    /// (<see cref="Region"/>), shared by the main municipality and every
    /// neighbour with a government of its own (<see cref="RegionMembers"/>)
    /// in the main municipality's country (issue #1414, <see cref="SharesRegion"/>),
    /// and the players seated in it rather than in a town
    /// (<see cref="AboveTown"/>, <see cref="SeatAboveTown"/>). Such a player's
    /// municipality is <see cref="AboveTown"/>, their government the region's,
    /// and they act, in every member town, only with the region's own
    /// permissions (<see cref="RegionGovernment.Allows"/>, <see cref="MunicipalChecks"/>).
    /// Made with the government (<see cref="Start"/>), saved in the
    /// <c>governance</c> section after the neighbours (layout 7); an older save's
    /// region holders, who sat in the main municipality's copy of the region's
    /// offices (issue #1408), move into it on load.
    /// </summary>
    public static partial class GovernanceSession
    {
        /// <summary>The "municipality" of a player seated above the town: the region (not a value of the territory layer).</summary>
        public const byte AboveTown = 255;

        static readonly SortedSet<int> s_AboveTown = new SortedSet<int>();

        /// <summary>The region's government, or null (no ruleset yet, or a hierarchy with no region to play).</summary>
        public static RegionGovernment Region { get; private set; }

        /// <summary>The players seated above the town, by number.</summary>
        public static IReadOnlyCollection<int> SeatedAboveTown => s_AboveTown;

        /// <summary>True when some player is seated above the town.</summary>
        public static bool HasSeatsAboveTown => Region != null && s_AboveTown.Count > 0;

        /// <summary>
        /// True when commands are checked against the government of the place they act
        /// on (<see cref="MunicipalChecks"/>): some neighbour has a government of its own,
        /// or some player is seated above the town.
        /// </summary>
        public static bool ChecksPerMunicipality => HasNeighbourGovernments || HasSeatsAboveTown;

        /// <summary>True when <paramref name="actor"/> is a person seated above the town.</summary>
        public static bool IsAboveTown(int actor) => Region != null && GovernanceActors.IsHuman(actor) && s_AboveTown.Contains(actor);

        /// <summary>The region's member towns, ascending: the main municipality, then every neighbour with a government of its own that shares its region (<see cref="SharesRegion"/>).</summary>
        public static IReadOnlyList<byte> RegionMembers
        {
            get
            {
                var members = new List<byte> { HomeMunicipality };
                members.AddRange(s_Neighbours.Keys.Where(SharesRegion));
                return members;
            }
        }

        /// <summary>True when town <paramref name="municipality"/> is a member of the region (0 is read as the main municipality).</summary>
        public static bool IsRegionMember(byte municipality) =>
            municipality == 0 || municipality == HomeMunicipality || (s_Neighbours.ContainsKey(municipality) && SharesRegion(municipality));

        /// <summary>
        /// Makes <paramref name="player"/> belong to the region rather than a town (out of
        /// any town office they held). False without a region, or for an AI or rules actor.
        /// </summary>
        public static bool SeatAboveTown(int player)
        {
            if (Region == null || !GovernanceActors.IsHuman(player))
            {
                return false;
            }

            if (!s_AboveTown.Contains(player))
            {
                LeaveTown(GovernmentOf(player), player);
                s_Seated.Remove(player);
                s_AboveTown.Add(player);
            }

            return true;
        }

        /// <summary>
        /// Seats <paramref name="player"/> above the town in region office
        /// <paramref name="officeId"/> (the lobby's "Above the town" seat, or the console's
        /// <c>role</c>). False when the office is not the region's or not theirs to play.
        /// </summary>
        public static bool TakeRegionOffice(int player, string officeId)
        {
            if (Region == null || !Region.IsRegionOffice(officeId) || !GovernanceActors.IsHuman(player))
            {
                return false;
            }

            OfficeDefinition o = Region.Definition.Office(officeId);
            if (o == null || o.Filling == OfficeFilling.ExOfficio || !Region.State.IsPlayableBy(officeId, player))
            {
                return false;
            }

            SeatAboveTown(player);
            return Region.Take(player, officeId);
        }

        // A player who moves above the town leaves the town's offices: an emptied head office goes to the game.
        static void LeaveTown(GovernanceState town, int player)
        {
            if (town == null || (Region != null && ReferenceEquals(town, Region.State)))
            {
                return;
            }

            foreach (OfficeDefinition o in town.Definition.Offices)
            {
                town.Unseat(o.Id, player);
            }

            string head = town.Definition.HeadOffice;
            if (head != null && town.IsVacant(head) && town.Definition.Office(head)?.Filling == OfficeFilling.Election)
            {
                town.SetElected(head, GovernanceActors.Ai);
            }
        }

        // A player seated in a town (SeatIn) leaves the region's offices.
        static void LeaveRegion(int player)
        {
            if (s_AboveTown.Remove(player))
            {
                Region?.Leave(player);
            }
        }

        static void StartRegion(GovernanceDefinition definition)
        {
            Region = RegionGovernment.Create(definition);
            if (Region != null && Current != null)
            {
                Region.State.Host = Current.Host;
                Region.State.NowMs = Current.NowMs;
            }
        }

        /// <summary>
        /// A save from before the region had a government of its own (issue #1408): the
        /// people who held the region's offices in the main municipality's copy move into
        /// the region's; one who held nothing else there is seated above the town.
        /// </summary>
        static void MigrateRegion()
        {
            if (Region == null || Current == null)
            {
                return;
            }

            foreach (string office in Region.Offices)
            {
                foreach (int player in Current.HoldersOf(office).Select(h => h.Player).Where(GovernanceActors.IsHuman).ToList())
                {
                    Current.Unseat(office, player);
                    if (!Current.OfficesOf(player).Any())
                    {
                        s_AboveTown.Add(player);
                    }

                    Region.Take(player, office);
                }
            }
        }

        static void ClearRegion()
        {
            Region = null;
            s_AboveTown.Clear();
        }

        /// <summary>Writes the region's government and who is seated above the town (after the neighbours, layout 7).</summary>
        public static void WriteRegion(BinaryWriter o)
        {
            o.Write(Region != null);
            if (Region == null)
            {
                return;
            }

            Region.Write(o);
            o.Write(s_AboveTown.Count);
            foreach (int player in s_AboveTown)
            {
                o.Write(player);
            }
        }

        /// <summary>Reads what <see cref="WriteRegion"/> wrote, when anything is left of the section; an older save makes the region now and moves its holders in.</summary>
        static void ReadRegion(BinaryReader i, GovernanceDefinition definition)
        {
            Stream s = i.BaseStream;
            if (!s.CanSeek || s.Position >= s.Length)
            {
                StartRegion(definition);
                MigrateRegion();
                return;
            }

            if (!i.ReadBoolean())
            {
                StartRegion(definition);   // saved without one: a hierarchy that now has a region starts it run by the game
                return;
            }

            Region = RegionGovernment.Read(i, definition);
            int count = i.ReadInt32();
            if (count < 0 || count > MaxSeated)
            {
                throw new InvalidDataException($"governance save has {count} players seated above the town");
            }

            var seats = new List<int>();
            for (int k = 0; k < count; k++)
            {
                int player = i.ReadInt32();
                if (!GovernanceActors.IsHuman(player) || s_Seated.ContainsKey(player) || seats.Contains(player))
                {
                    throw new InvalidDataException($"governance save seats player {player} above the town");
                }

                seats.Add(player);
            }

            if (Region == null)
            {
                StartRegion(definition);   // the hierarchy has no region any more, or a new one: its seats are gone
                return;
            }

            foreach (int player in seats)
            {
                s_AboveTown.Add(player);
            }
        }
    }
}
