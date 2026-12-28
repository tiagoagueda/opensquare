using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>What players read about offices and permissions, translated.</summary>
    public static class GovernanceText
    {
        static readonly Dictionary<string, string> s_Names = new Dictionary<string, string>
        {
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.RoadsBuild, Translations.Mark("Build roads") },
            { Permissions.RoadsTraffic, Translations.Mark("Set junctions and tolls") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.RoadsDemolish, Translations.Mark("Demolish roads") },
            { Permissions.TerrainShape, Translations.Mark("Shape the ground") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.PlanningZone, Translations.Mark("Zone land") },
            { Permissions.PlanningLandUsePlan, Translations.Mark("Change the land-use plan") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.BuildingsPlace, Translations.Mark("Start buildings") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.BuildingsDemolish, Translations.Mark("Demolish buildings") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.PropsPlace, Translations.Mark("Place props") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.UtilitiesBuild, Translations.Mark("Build utilities") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.UtilitiesRemove, Translations.Mark("Remove utilities") },
            { Permissions.UtilitiesOperator, Translations.Mark("Choose who runs a utility") },
            { Permissions.ServicesBuild, Translations.Mark("Build city services") },
            { Permissions.ServicesLevel, Translations.Mark("Set service levels") },
            { Permissions.TransportFacilities, Translations.Mark("Build car parks, depots and stops") },
            { Permissions.TransportRemove, Translations.Mark("Remove car parks, depots and stops") },
            { Permissions.TransportLines, Translations.Mark("Run transit lines") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.FinanceTaxes, Translations.Mark("Set taxes") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.FinanceFees, Translations.Mark("Set fees") },
            { Permissions.FinanceLoans, Translations.Mark("Take and repay loans") },
            { Permissions.FinanceGrants, Translations.Mark("Apply for grants") },
            { Permissions.FinanceIncentives, Translations.Mark("Offer business incentives") },
            { Permissions.FinanceBudget, Translations.Mark("Share out the budget") },
            { Permissions.PoliticsVote, Translations.Mark("Vote with the party") },
            { Permissions.PoliticsPropose, Translations.Mark("Table and withdraw proposals") },
            { Permissions.PoliticsDecide, Translations.Mark("Decide the mayor's matters") },
            { Permissions.PoliticsReferendum, Translations.Mark("Call a referendum") },
            { Permissions.PoliticsPetition, Translations.Mark("Start a petition") },
            { Permissions.PoliticsCoalition, Translations.Mark("Make and end coalitions") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.PoliticsCampaign, Translations.Mark("Campaign") },
            { Permissions.PoliticsMotion, Translations.Mark("Table a motion of no confidence") },
            { Permissions.PoliticsTerritory, Translations.Mark("Propose annexations and mergers") },
            { Permissions.PoliticsLobby, Translations.Mark("Lobby the state") },
            { Permissions.TeamAppoint, Translations.Mark("Appoint the team") },
            { Permissions.TeamDismiss, Translations.Mark("Dismiss team members") },
            // TRANSLATORS: A name or label in the governance text. Short text: keep the translation short too
            { Permissions.TeamDelegate, Translations.Mark("Delegate responsibilities") },
            { Permissions.StateRoads, Translations.Mark("Build national roads") },
            { Permissions.StateRail, Translations.Mark("Build national rail") },
            { Permissions.StateGrid, Translations.Mark("Build the national grid") },
            { Permissions.StateServices, Translations.Mark("Run state services") },
            { Permissions.StateTaxes, Translations.Mark("Set national taxes") },
            { Permissions.StateOversight, Translations.Mark("Oversee local decisions") },
            { Permissions.RegionFunding, Translations.Mark("Answer requests for regional funding") },
            { Permissions.RegionNetworks, Translations.Mark("Build and run regional networks") },
            { Permissions.RegionOpinion, Translations.Mark("Give the region's opinion") },
            // TRANSLATORS: What an office of a private railway company lets its holder do, in a list of such things. Short text: keep the translation short too
            { Permissions.CompanyTunnels, Translations.Mark("Order works in the company's own tunnels") },
            { Permissions.GamePace, Translations.Mark("Change the calendar pace") },
            { Permissions.GameWeather, Translations.Mark("Change the weather") },
            { Permissions.GameRoles, Translations.Mark("Switch roles for testing") },
        };

        /// <summary>A permission in words, translated; a mod's own id as it is.</summary>
        public static string Name(string permission) =>
            permission != null && s_Names.TryGetValue(permission, out string english) ? Translations.T(english) : permission ?? string.Empty;

        // TRANSLATORS: A text in the governance text. {0} is the name
        /// <summary>Why something was refused: the permission the player lacks.</summary>
        public static string Missing(string permission) => Translations.T("Your office does not allow this: {0}", Name(permission));

        // TRANSLATORS: A text in the governance text. {0} is the name
        /// <summary>Why something was refused: a territorial office acting outside the district it serves (issue #327).</summary>
        public static string OutsideTerritory(string permission) => Translations.T("Only in the district your office serves: {0}", Name(permission));

        /// <summary>Why something was refused: it is a company's own, and a person plays the company's offices that do it (issue #1410).</summary>
        public static string OwnedBy(OrganisationDefinition owner, string permission) =>
            // TRANSLATORS: A text in the governance text. {0} is a company's name; {1} is what was refused
            Translations.T("This is {0}'s own, and its team runs it: {1}", owner?.Name ?? string.Empty, Name(permission));

        /// <summary>Why something was refused: a company's office acting on what the company does not own (issue #1410).</summary>
        public static string OutsideOrganisation(string permission) =>
            // TRANSLATORS: A text in the governance text. {0} is what was refused
            Translations.T("Only on what your company owns: {0}", Name(permission));

        /// <summary>A player as the interface names them: "You", their lobby name (<see cref="PlayerNames"/>) or "Player N".</summary>
        public static string Who(int player, int localPlayer) =>
            // TRANSLATORS: A text in the governance text. Short text: keep the translation short too
            player == localPlayer ? Translations.T("You")
            : player == GovernanceActors.Ai ? Translations.T("A party colleague")
            : PlayerNames.Of(player);

        /// <summary>One line for the timeline, or null for changes not worth a notification.</summary>
        public static string Event(GovernanceEvent e, GovernanceDefinition d, int localPlayer)
        {
            string who = Who(e.Player, localPlayer);
            string office = d.Office(e.Office)?.Name ?? e.Office;
            switch (e.Kind)
            {
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.Elected: return Translations.T("{0} took office as {1}", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.Appointed: return Translations.T("{0} appointed as {1}", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.Dismissed: return Translations.T("{0} dismissed as {1}", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.Resigned: return Translations.T("{0} resigned as {1}", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.Delegated: return Translations.T("{0}: responsibilities changed as {1}", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.TermEnded: return Translations.T("{0} left office as {1} with the outgoing team", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.CoveredByAi: return Translations.T("{0} dropped out: the game runs {1} until they return", who, office);
                // TRANSLATORS: A text in the governance text. {0} is the who; {1} is the office
                case GovernanceEventKind.Returned: return Translations.T("{0} is back as {1}", who, office);
                default: return null;
            }
        }

        /// <summary>
        /// The news a team statement makes (issue #328): a story against the
        /// governing party (<paramref name="mayorPartyId"/>), and one for the
        /// party the speaker joined or runs for, if any. Party colleagues the
        /// game plays are named by their office, people as "Player N".
        /// </summary>
        public static List<NewsItem> StatementNews(TeamStatement st, GovernanceDefinition d, IReadOnlyList<Party> parties, int mayorPartyId, long day)
        {
            bool ai = st.Player == GovernanceActors.Ai;
            string office = st.Office == null ? null : d.Office(st.Office)?.Name ?? st.Office;
            // TRANSLATORS: A text in the governance text. {0} is the player
            string who = ai ? office ?? Translations.T("A party colleague") : Translations.T("Player {0}", st.Player + 1);
            string party = st.PartyId >= 0 && parties != null && st.PartyId < parties.Count ? parties[st.PartyId].Name : null;
            string headline;
            switch (st.Kind)
            {
                case TeamStatementKind.SpokeOut:
                    // TRANSLATORS: A name or label in the governance text. {0} is a value
                    headline = Translations.Mark("{0} criticises the mayor in public");
                    break;
                case TeamStatementKind.ResignedInProtest:
                    // TRANSLATORS: A name or label in the governance text. {0} is a value
                    headline = Translations.Mark("{0} resigns in protest against the mayor");
                    break;
                case TeamStatementKind.ChangedParty:
                    // TRANSLATORS: "The former {0} joins {1}": A name or label in the governance text. {0} is a value; {1} is a value | "{0} leaves the governing party": A name or label in the governance text. {0} is a value; {1} is a value
                    headline = ai ? Translations.Mark("The former {0} joins {1}") : Translations.Mark("{0} leaves the governing party for {1}");
                    break;
                case TeamStatementKind.RunsAgainstMayor:
                    // TRANSLATORS: "The former {0} will run agains": A name or label in the governance text. {0} is a value | "{0} will run against the mayor": A name or label in the governance text. {0} is a value
                    headline = ai ? Translations.Mark("The former {0} will run against the mayor") : Translations.Mark("{0} will run against the mayor");
                    break;
                default:
                    headline = party != null
                        // TRANSLATORS: "The former {0} campaigns again": A name or label in the governance text. {0} is a value; {1} is a value | "{0} campaigns against the mayo": A name or label in the governance text. {0} is a value; {1} is a value
                        ? ai ? Translations.Mark("The former {0} campaigns against the mayor for {1}") : Translations.Mark("{0} campaigns against the mayor for {1}")
                        // TRANSLATORS: "The former {0} campaigns again": A name or label in the governance text. {0} is a value | "{0} campaigns against the mayo": A name or label in the governance text. {0} is a value
                        : ai ? Translations.Mark("The former {0} campaigns against the mayor") : Translations.Mark("{0} campaigns against the mayor");
                    break;
            }

            object[] args = party != null ? new object[] { who, party } : new object[] { who };
            int importance = st.Kind == TeamStatementKind.Campaigns ? 0 : 1;
            var news = new List<NewsItem>
            {
                new NewsItem { Day = day, Kind = NewsKind.Team, Headline = headline, Args = args, PartyId = mayorPartyId, Sentiment = st.MayorSentiment, Importance = importance, DecayDays = 45 },
            };
            if (party != null && st.PartySentiment != 0 && st.PartyId != mayorPartyId)
            {
                // The same story, heard as good news for the party they joined (no headline of its own in the feed).
                news.Add(new NewsItem { Day = day, Kind = NewsKind.Team, Headline = headline, Args = args, PartyId = st.PartyId, Sentiment = st.PartySentiment, Importance = -1, DecayDays = 45 });
            }

            return news;
        }
    }
}
