using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;

namespace OpenSquare.Core.Rules
{
    /// <summary>Why no ferry sails (issue #1414): what the notice says.</summary>
    public enum FerryStopReason : byte
    {
        /// <summary>The ferry crews are on strike.</summary>
        Strike,

        /// <summary>A storm keeps the ferries in port.</summary>
        Storm,
    }

    /// <summary>
    /// Days on which a scenario stops the ferry that competes with the car shuttles
    /// (<c>ferry_stoppages</c>, issue #1414), from the start of the first to the end of the last. The dates
    /// are the scenario's, so every machine and every replay stops it at the same tick.
    /// </summary>
    public readonly struct FerryStoppage
    {
        public readonly ScenarioDay From;
        public readonly ScenarioDay To;
        public readonly FerryStopReason Reason;

        public FerryStoppage(ScenarioDay from, ScenarioDay to, FerryStopReason reason)
        {
            From = from;
            To = to;
            Reason = reason;
        }

        public long FromMs => From.ToMilliseconds();

        /// <summary>The first moment the ferries sail again.</summary>
        public long UntilMs => To.ToMilliseconds() + GameCalendar.MsPerDay;

        public bool Covers(long calendarMs) => calendarMs >= FromMs && calendarMs < UntilMs;

        /// <summary>The stoppage of <paramref name="stoppages"/> in force at <paramref name="calendarMs"/>, or null: the ferries sail.</summary>
        public static FerryStoppage? At(IReadOnlyList<FerryStoppage> stoppages, long calendarMs)
        {
            if (stoppages == null) return null;
            for (int i = 0; i < stoppages.Count; i++)
            {
                if (stoppages[i].Covers(calendarMs)) return stoppages[i];
            }

            return null;
        }

        /// <summary>
        /// What is wrong with <paramref name="stoppages"/>, in English for the scenario's author, or null:
        /// one that ends before it starts, or two that share a day.
        /// </summary>
        public static string Problem(IReadOnlyList<FerryStoppage> stoppages)
        {
            for (int i = 0; i < stoppages.Count; i++)
            {
                if (stoppages[i].UntilMs <= stoppages[i].FromMs) return $"entry {i + 1} ends on {stoppages[i].To}, before it starts on {stoppages[i].From}";
                for (int k = 0; k < i; k++)
                {
                    if (stoppages[i].FromMs < stoppages[k].UntilMs && stoppages[k].FromMs < stoppages[i].UntilMs)
                    {
                        return $"entries {k + 1} and {i + 1} share a day";
                    }
                }
            }

            return null;
        }
    }

    /// <summary>A place on the map a scenario file names (X east, Z north, metres).</summary>
    public readonly struct ScenarioPlace
    {
        public readonly float X;
        public readonly float Z;

        public ScenarioPlace(float x, float z)
        {
            X = x;
            Z = z;
        }

        internal bool IsOnAMap => Math.Abs(X) <= ScenarioPowerLink.Farthest && Math.Abs(Z) <= ScenarioPowerLink.Farthest; // false for NaN too
    }

    /// <summary>A converter station of a <see cref="ScenarioPowerLink"/>.</summary>
    public sealed class ScenarioPowerStation
    {
        /// <summary>The station a scenario gets when it names no type.</summary>
        public const string UsualType = "power.converter_vsc";

        /// <summary><see cref="Turn"/> of a station whose cable side faces its cable's way to the tunnel.</summary>
        public const float FacingItsCable = -1f;

        /// <summary>Where it stands; the nearest free ground to it when something is there by then.</summary>
        public readonly ScenarioPlace At;

        /// <summary>The way its cable side faces, degrees clockwise from north, or <see cref="FacingItsCable"/>.</summary>
        public readonly float Turn;

        /// <summary>Its id in the utility catalogue.</summary>
        public readonly string Type;

        /// <summary>Where its cable bends on the way to the tunnel's entrance; empty for straight there.</summary>
        public readonly ScenarioPlace[] Cable;

        /// <summary>The way of an overhead line from its back to the grid, which its last place joins; empty for none.</summary>
        public readonly ScenarioPlace[] Grid;

        public ScenarioPowerStation(ScenarioPlace at, float turn = FacingItsCable, string type = null, ScenarioPlace[] cable = null, ScenarioPlace[] grid = null)
        {
            At = at;
            Turn = turn;
            Type = type ?? UsualType;
            Cable = cable ?? Array.Empty<ScenarioPlace>();
            Grid = grid ?? Array.Empty<ScenarioPlace>();
        }
    }

    /// <summary>
    /// A direct-current link through a tunnel that opens by itself on a date (<c>power_links</c>, issue #1414), finished and
    /// at no cost to anybody: the cable in the tunnel's first bore, or in the second when a link lies in the first
    /// already, a converter station at each end and the cables between. The date and the places are the scenario's, so
    /// it is the same on every machine and in every replay.
    /// </summary>
    public sealed class ScenarioPowerLink
    {
        /// <summary>The farthest from a map's middle a place can be, metres.</summary>
        internal const float Farthest = 1_000_000f;

        /// <summary>The longest id, and the most places on one way of cable or line.</summary>
        public const int MaxId = 60, MaxPlaces = 50;

        /// <summary>Its name in the save, which says it has opened.</summary>
        public readonly string Id;

        /// <summary>The day it opens, or the first day after it that it can.</summary>
        public readonly ScenarioDay On;

        /// <summary>The company it belongs to, as after <c>power_link:</c>, or null for whoever the ruleset gives the national grid.</summary>
        public readonly string Company;

        /// <summary>A place over the tunnel.</summary>
        public readonly ScenarioPlace Tunnel;

        /// <summary>Its two stations; each cable goes to the nearer of the tunnel's entrances.</summary>
        public readonly ScenarioPowerStation[] Stations;

        public ScenarioPowerLink(string id, ScenarioDay on, string company, ScenarioPlace tunnel, params ScenarioPowerStation[] stations)
        {
            Id = id;
            On = on;
            Company = company;
            Tunnel = tunnel;
            Stations = stations;
        }

        /// <summary>What is wrong with it, in English for the scenario's author, or null.</summary>
        public string Problem()
        {
            if (string.IsNullOrEmpty(Id) || Id.Length > MaxId || !Id.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-'))
                return $"'id' has 1 to {MaxId} lower-case letters, digits, '_' or '-'";
            if (!On.IsValid) return "'on' is not a day";
            if (Company != null && (Company.Length > MaxId || Company == "*" || !Owners.IsWellFormed(Owners.PowerLink(Company))))
                return $"'company' is the id after \"{Owners.PowerLinkKind}:\" in what a company owns";
            if (!Tunnel.IsOnAMap) return "'tunnel' is not on a map";
            if (Stations == null || Stations.Length != 2 || Stations.Contains(null)) return "'stations' lists the two at its ends";
            foreach (ScenarioPowerStation s in Stations)
            {
                if (string.IsNullOrEmpty(s.Type)) return "a station has no type";
                if (!(s.Turn >= 0f && s.Turn <= 360f) && s.Turn != ScenarioPowerStation.FacingItsCable) return "a station's 'turn' is from 0 to 360 degrees";
                if (!s.At.IsOnAMap || !Way(s.Cable) || !Way(s.Grid)) return $"a station, its cable or its line is not on a map, or has more than {MaxPlaces} places";
            }

            return null;
        }

        static bool Way(ScenarioPlace[] places) => places != null && places.Length <= MaxPlaces && places.All(p => p.IsOnAMap);

        /// <summary>What is wrong with a scenario's links, or null: one of them, or an id used twice.</summary>
        public static string Problem(IReadOnlyList<ScenarioPowerLink> links)
        {
            for (int i = 0; i < links.Count; i++)
            {
                if (links[i].Problem() is string problem) return $"entry {i + 1}: {problem}";
                for (int k = 0; k < i; k++)
                {
                    if (links[k].Id == links[i].Id) return $"entries {k + 1} and {i + 1} have the same id";
                }
            }

            return null;
        }

        /// <summary>The links whose day has come at <paramref name="calendarMs"/> and that <paramref name="opened"/> does not know, in the scenario's order.</summary>
        public static IEnumerable<ScenarioPowerLink> Due(IReadOnlyList<ScenarioPowerLink> links, long calendarMs, Func<string, bool> opened) =>
            links == null ? Enumerable.Empty<ScenarioPowerLink>() : links.Where(l => calendarMs >= l.On.ToMilliseconds() && !opened(l.Id));

        /// <summary>Whether it is its own day: the only one on which the player is told that it cannot open yet.</summary>
        public bool IsItsDay(long calendarMs) => calendarMs >= On.ToMilliseconds() && calendarMs < On.ToMilliseconds() + GameCalendar.MsPerDay;
    }

    /// <summary>A neighbour town a scenario gives institutions of its own (<c>neighbours</c>, issue #1414).</summary>
    public sealed class ScenarioTown
    {
        public ScenarioTown(byte number, string name, string rulesetId)
        {
            Number = number;
            Name = name ?? string.Empty;
            RulesetId = rulesetId ?? throw new ArgumentNullException(nameof(rulesetId));
        }

        /// <summary>Its number on the map's territory layer (2 to 254).</summary>
        public byte Number { get; }

        /// <summary>What the lobby calls it before the map is loaded, or empty.</summary>
        public string Name { get; }

        /// <summary>Full id of the ruleset its offices, elections, approvals and taxes come from.</summary>
        public string RulesetId { get; }
    }

    /// <summary>
    /// Who loses when the company a scenario names goes insolvent (<c>lose_on_insolvency</c>, issue #1414): the players
    /// holding one of its offices at that moment, and nobody else. Taking a town office later does not undo it, and
    /// joining the company later does not bring it. The next insolvency counts for whoever runs the company then.
    /// Pure, and read from the governments alone, so it is the same on every machine.
    /// </summary>
    public static class ScenarioLoss
    {
        /// <summary>The people who hold an office of <paramref name="organisation"/>, by number: also one who dropped out, who keeps the office.</summary>
        public static IReadOnlyList<int> TeamOf(GovernanceState state, string organisation) =>
            state == null
                ? (IReadOnlyList<int>)Array.Empty<int>()
                : Humans(state, state.Definition.OfficesOf(organisation)).Distinct().OrderBy(p => p).ToList();

        /// <summary>The people with a part in the game, by number: in an office of any town, company or the region, or seated in one of them.</summary>
        public static IReadOnlyList<int> Players()
        {
            var players = new SortedSet<int>(GovernanceSession.SeatedInNeighbours.Keys);
            players.UnionWith(GovernanceSession.SeatedAboveTown);
            foreach (GovernanceState state in GovernanceSession.NeighbourGovernments.Values.Append(GovernanceSession.Current).Append(GovernanceSession.Region?.State))
            {
                if (state != null) players.UnionWith(Humans(state, state.Definition.Offices));
            }

            return players.ToList();
        }

        static IEnumerable<int> Humans(GovernanceState state, IEnumerable<OfficeDefinition> offices) =>
            offices.SelectMany(o => state.HoldersOf(o.Id)).Select(h => h.Player).Where(GovernanceActors.IsHuman);

        /// <summary>
        /// Whether the insolvency loses the scenario for everybody: nobody of <paramref name="players"/> is left who
        /// neither runs the company (<paramref name="team"/>) nor <paramref name="lostBefore"/>, or one person plays
        /// alone. Otherwise <paramref name="losers"/> are those it is lost for now: none when the game runs the company.
        /// </summary>
        public static bool IsForEverybody(IReadOnlyCollection<int> players, IReadOnlyCollection<int> team, IReadOnlyCollection<int> lostBefore, out IReadOnlyList<int> losers)
        {
            losers = team.Except(lostBefore).OrderBy(p => p).ToList();
            return players.Count <= 1 || !players.Except(team).Except(lostBefore).Any();
        }
    }

    /// <summary>The office a scenario seats a single player in (<c>seat</c>, issue #1414).</summary>
    public static class ScenarioSeat
    {
        /// <summary>
        /// Why <paramref name="office"/> cannot be the seat under <paramref name="definition"/>, in English, or null.
        /// It is a playable office of the main town (its head's too) or of a company: none above the town, of a
        /// district, held ex officio or for god mode only.
        /// </summary>
        public static string Problem(GovernanceDefinition definition, string office)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (office == definition.HeadOffice) return null;
            OfficeDefinition o = definition.Office(office);
            if (o == null) return $"there is no office '{office}' in the scenario's government";
            if (o.Playable != Playability.Yes) return $"office '{office}' cannot be played";
            if (o.Filling == OfficeFilling.ExOfficio) return $"office '{office}' comes with another one";
            if (o.Territorial) return $"office '{office}' serves a district";
            return Multiplayer.LobbyRoles.PlaceOf(definition, o) != Multiplayer.OfficeLevelPlace.Town ? $"office '{office}' is not the town's or a company's" : null;
        }

        /// <summary>
        /// Seats <paramref name="player"/> in <paramref name="office"/> as a new game starts: the game's own head runs
        /// the town, and the game acts in the offices nobody holds. Nothing for the head's office, the player's anyway.
        /// </summary>
        public static void Take(GovernanceState state, int player, string office)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (string.IsNullOrEmpty(office) || office == state.Definition.HeadOffice || Problem(state.Definition, office) != null) return;
            state.TakeOffice(player, office);
            state.Vacancies = VacancyPolicy.Ai;
        }

        /// <summary>
        /// Whether the town's elections move <paramref name="player"/>: always without a scenario's seat; with one, only
        /// while they head the town or sit in its opposition. The head of a company keeps the company whoever is elected.
        /// </summary>
        public static bool FollowsElections(GovernanceState state, int player, string office)
        {
            if (string.IsNullOrEmpty(office) || office == state.Definition.HeadOffice) return true;
            string opposition = state.Definition.OppositionOffice;
            return state.Holds(player, state.Definition.HeadOffice) || (opposition != null && state.Holds(player, opposition));
        }
    }
}
