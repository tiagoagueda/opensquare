using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// One government per governed municipality (issue #442): besides the
    /// governed municipality's (<see cref="Current"/>, number 1 on the
    /// territory layer), a neighbour players govern in multiplayer has a
    /// <see cref="GovernanceState"/> of its own, with its own offices,
    /// holders and permissions, under the same hierarchy. Each player
    /// belongs to one municipality (<see cref="MunicipalityOf"/>, the
    /// governed one unless the lobby seated them in a neighbour), and is
    /// checked against that municipality's government. With no neighbour
    /// governments (single player, one-municipality multiplayer) everything
    /// is as it was: every actor's government is <see cref="Current"/>.
    /// Saved in the <c>governance</c> section after the governed
    /// municipality's government (layout 5).
    /// </summary>
    public static partial class GovernanceSession
    {
        /// <summary>The governed municipality's number on the territory layer (<c>TerritorySet.Governed</c>).</summary>
        public const byte HomeMunicipality = 1;

        /// <summary>The last neighbour's number (<c>TerritorySet.LastNeighbour</c>).</summary>
        public const byte LastNeighbour = 254;

        /// <summary>
        /// Layout of the <c>governance</c> section: up to 4, the governed
        /// municipality's government alone (<see cref="GovernanceState.SaveVersion"/>);
        /// 5 follows it with the neighbours' own governments and who sits in
        /// them (issue #442); 6 adds after each neighbour's government the
        /// person its elections are about, its budget, its politics and its
        /// census (GovernanceSession.Worlds.cs); 7 follows them with the region's
        /// own government and who is seated above the town (issue #1409,
        /// GovernanceSession.Region.cs); 8 puts before the neighbours' governments the
        /// ruleset each neighbour takes its institutions from (issue #1414,
        /// GovernanceSession.Institutions.cs).
        /// </summary>
        public const int SaveVersion = 8;

        /// <summary>At most this many players are seated in neighbours (a save holding more is refused).</summary>
        public const int MaxSeated = 1024;

        /// <summary>3 adds the fiscal standing to each neighbour's budget (issue #1796), 4 the ruleset each neighbour takes its institutions from (issue #1414).</summary>
        const byte MunicipalitiesLayout = 4;

        static readonly SortedDictionary<byte, GovernanceState> s_Neighbours = new SortedDictionary<byte, GovernanceState>();
        static readonly SortedDictionary<int, byte> s_Seated = new SortedDictionary<int, byte>();

        /// <summary>The neighbours with a government of their own, by number.</summary>
        public static IReadOnlyDictionary<byte, GovernanceState> NeighbourGovernments => s_Neighbours;

        /// <summary>True when some neighbour has a government of its own (players govern it).</summary>
        public static bool HasNeighbourGovernments => s_Neighbours.Count > 0;

        /// <summary>Players seated in a neighbour's government, with its number (everyone else belongs to the governed municipality).</summary>
        public static IReadOnlyDictionary<int, byte> SeatedInNeighbours => s_Seated;

        /// <summary>Raised when a neighbour's government starts (<see cref="StartNeighbour"/>; not on load).</summary>
        public static event Action<byte, GovernanceState> NeighbourStarted;

        /// <summary>True for a neighbour's number (2 to 254).</summary>
        public static bool IsNeighbour(byte municipality) => municipality > HomeMunicipality && municipality <= LastNeighbour;

        /// <summary>The government of <paramref name="municipality"/>: <see cref="Current"/> for the governed one, a neighbour's own, or null (a neighbour nobody governs as a player).</summary>
        public static GovernanceState For(byte municipality)
        {
            if (municipality == HomeMunicipality)
            {
                return Current;
            }

            if (municipality == AboveTown)
            {
                return Region?.State;   // the region's own government (issue #1409)
            }

            return s_Neighbours.TryGetValue(municipality, out GovernanceState g) ? g : null;
        }

        /// <summary>The municipality <paramref name="actor"/> governs or plays in: a neighbour the lobby seated them in, else the governed one (the AI and the rules too).</summary>
        public static byte MunicipalityOf(int actor) =>
            IsAboveTown(actor) ? AboveTown
            : GovernanceActors.IsHuman(actor) && s_Seated.TryGetValue(actor, out byte m) && s_Neighbours.ContainsKey(m) ? m : HomeMunicipality;

        /// <summary>The government <paramref name="actor"/> is checked against: their municipality's (<see cref="MunicipalityOf"/>). <see cref="Current"/> in single player.</summary>
        public static GovernanceState GovernmentOf(int actor) => For(MunicipalityOf(actor)) ?? Current;

        /// <summary>The local player's municipality.</summary>
        public static byte LocalMunicipality => MunicipalityOf(LocalPlayer);

        /// <summary>The local player's government: what the toolbar, the team panel and the top bar follow.</summary>
        public static GovernanceState Local => GovernmentOf(LocalPlayer);

        /// <summary>
        /// Starts a government of its own for neighbour <paramref name="number"/>
        /// (2 to 254) under <paramref name="definition"/>, or under its own
        /// institutions' offices when it has some (issue #1414), or returns the one it
        /// has. Its host is the governed municipality's (the game's pace and
        /// weather stay the host's wherever they play). Main thread, at a
        /// tick boundary or before the game's first tick, the same on every machine.
        /// </summary>
        public static GovernanceState StartNeighbour(byte number, GovernanceDefinition definition, VacancyPolicy vacancies)
        {
            if (!IsNeighbour(number))
            {
                throw new ArgumentOutOfRangeException(nameof(number), number, "a neighbour is numbered 2 to 254");
            }

            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (s_Neighbours.TryGetValue(number, out GovernanceState existing))
            {
                return existing;
            }

            var state = new GovernanceState(DefinitionFor(number, definition), vacancies) { Host = Current?.Host ?? GovernanceActors.LocalPlayer };
            if (Current != null)
            {
                state.NowMs = Current.NowMs;
            }

            s_Neighbours[number] = state;
            NeighbourStarted?.Invoke(number, state);
            return state;
        }

        /// <summary>
        /// Makes <paramref name="player"/> belong to <paramref name="municipality"/>:
        /// the governed one (1), or a neighbour with a government of its own.
        /// False for an AI or rules actor, or a neighbour without one.
        /// </summary>
        public static bool SeatIn(int player, byte municipality)
        {
            if (!GovernanceActors.IsHuman(player))
            {
                return false;
            }

            if (municipality == AboveTown)
            {
                return SeatAboveTown(player);
            }

            if (municipality == HomeMunicipality)
            {
                LeaveRegion(player);
                s_Seated.Remove(player);
                return true;
            }

            if (!s_Neighbours.ContainsKey(municipality))
            {
                return false;
            }

            LeaveRegion(player);
            s_Seated[player] = municipality;
            return true;
        }

        /// <summary>The governed municipality's host also hosts every neighbour government (who sets the game's pace and weather). Called each tick.</summary>
        public static void FollowHost()
        {
            if (Current == null)
            {
                return;
            }

            foreach (GovernanceState g in s_Neighbours.Values)
            {
                g.Host = Current.Host;
                g.NowMs = Current.NowMs;
            }

            if (Region != null)
            {
                Region.State.Host = Current.Host;
                Region.State.NowMs = Current.NowMs;
            }
        }

        static void ClearNeighbours()
        {
            s_Neighbours.Clear();
            s_Seated.Clear();
            ClearWorlds();
            ClearRegion();
            ClearInstitutions();
        }

        /// <summary>Writes the neighbours' governments and who sits in them (after the governed municipality's government, layout 5).</summary>
        public static void WriteMunicipalities(BinaryWriter o)
        {
            o.Write(MunicipalitiesLayout);
            WriteRulesets(o);   // layout 4 (issue #1414), first: each government is read under its own
            o.Write(s_Neighbours.Count);
            foreach (KeyValuePair<byte, GovernanceState> pair in s_Neighbours)
            {
                o.Write(pair.Key);
                pair.Value.Write(o);
                WriteWorld(o, pair.Key);   // layouts 2 and 3
            }

            o.Write(s_Seated.Count);
            foreach (KeyValuePair<int, byte> pair in s_Seated)
            {
                o.Write(pair.Key);
                o.Write(pair.Value);
            }

            WriteRegion(o);   // layout 7 (issue #1409)
        }

        /// <summary>
        /// Reads what <see cref="WriteMunicipalities"/> wrote, when anything is
        /// left of the section (a save of layout 4 or older ends with the
        /// governed municipality's government: no neighbour governments).
        /// </summary>
        static void ReadMunicipalities(BinaryReader i, GovernanceDefinition definition)
        {
            Stream s = i.BaseStream;
            if (!s.CanSeek || s.Position >= s.Length)
            {
                return;
            }

            byte layout = i.ReadByte();
            if (layout < 1 || layout > MunicipalitiesLayout)
            {
                throw new InvalidDataException($"governance municipalities layout {layout} is not supported");
            }

            if (layout >= 4)
            {
                ReadRulesets(i);   // before: every neighbour under the main municipality's rules
            }

            int count = i.ReadInt32();
            if (count < 0 || count > LastNeighbour - HomeMunicipality)
            {
                throw new InvalidDataException($"governance save has {count} neighbour governments");
            }

            for (int k = 0; k < count; k++)
            {
                byte number = i.ReadByte();
                if (!IsNeighbour(number) || s_Neighbours.ContainsKey(number))
                {
                    throw new InvalidDataException($"governance save has a bad or repeated neighbour {number}");
                }

                GovernanceState state = GovernanceState.Read(i, DefinitionFor(number, definition));
                s_Neighbours[number] = state;
                if (layout >= 2)
                {
                    ReadWorld(i, number, layout);   // layout 1: no budget, politics or census yet (made at the next tick)
                }

                if (s_Rulesets.ContainsKey(number) && state.SavedUnder != state.Definition.Id)
                {
                    OtherInstitutions(number, state);   // its ruleset's package went away, or came back (issue #1414)
                }
            }

            int seated = i.ReadInt32();
            if (seated < 0 || seated > MaxSeated)
            {
                throw new InvalidDataException($"governance save has {seated} players seated in neighbours");
            }

            for (int k = 0; k < seated; k++)
            {
                int player = i.ReadInt32();
                byte municipality = i.ReadByte();
                if (!GovernanceActors.IsHuman(player) || !s_Neighbours.ContainsKey(municipality))
                {
                    throw new InvalidDataException($"governance save seats player {player} in municipality {municipality}");
                }

                s_Seated[player] = municipality;
            }
        }
    }
}
