using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The line tool on the state's railway (issue #893). A depot of the state's runs no line of the town's: before
    /// the click the card by the cursor says so, and that the state can be asked to run one instead. Clicked, its
    /// stations are clicked in order, and [ and ] set how often the trains are asked to run; from the second
    /// station the request is ready (<see cref="StateAsks"/>), and the button by the hint asks it
    /// (<see cref="AskStateLineCommand"/>). From a state line's card, "ask for a change" opens the tool with the
    /// line's depot and stations, to ask for other stops or another frequency.
    /// </summary>
    public sealed partial class TransportTool
    {
        /// <summary>The depot clicked is the state's: the line drawn is asked of it.</summary>
        bool m_StateDepot;

        /// <summary>The depot under the cursor is the state's and may be asked for a line.</summary>
        bool m_HoverStateDepot;

        /// <summary>The kind of line asked of the state, and how often its trains are asked to run, minutes.</summary>
        TransitMode m_StateKind;
        int m_HeadwayMinutes = StateLinePlan.DefaultHeadwayMinutes;

        /// <summary>How often the trains are asked to run at weekday rush hours, minutes; 0 for no more often than the rest of the day.</summary>
        int m_PeakMinutes;

        /// <summary>The state's line a change is asked for, 0 for a new line.</summary>
        int m_Replaces;

        /// <summary>What the request offered last was for, to offer it again when the stations or frequency change.</summary>
        string m_Offered;

        bool StateLineDrawn => CurrentMode == Mode.Line && m_Depot.HasValue && m_StateDepot;

        /// <summary>
        /// Opens the line tool to ask the state for a change to its line <paramref name="number"/> (issue #893): the
        /// line's depot and stations are drawn and its frequencies set, ready to be changed and asked for.
        /// </summary>
        public void AskStateForChange(int number, float3 depot, IEnumerable<float3> stations, TransitMode kind, int headwayMinutes, int peakMinutes = 0)
        {
            SelectLine(kind);
            m_Depot = depot;
            m_ChosenDepotNote = null;
            m_StateDepot = true;
            m_StateKind = kind;
            m_HeadwayMinutes = StateLinePlan.Offered(headwayMinutes) ? headwayMinutes : StateLinePlan.DefaultHeadwayMinutes;
            m_PeakMinutes = StateLinePlan.PeakOffered(m_HeadwayMinutes, peakMinutes) ? peakMinutes : 0;
            m_Replaces = number;
            m_Stops.Clear();
            m_Stops.AddRange(stations);
            OfferStateLine();
        }

        /// <summary>
        /// The line tool's check of what is under the cursor, for the state's railway: a depot of the state's is
        /// valid, with the owner's refusal and the offer on the card, when the player's office may ask the state;
        /// once one is clicked, only the state's stations are.
        /// </summary>
        void StateLineHover(EntityManager em, Entity found, bool depot, bool editor)
        {
            TransportFacilityType type = em.HasComponent<TransportFacility>(found) ? TransportCatalog.Type(em.GetComponentData<TransportFacility>(found).Type.ToString()) : null; // none: a drawn station (#1764)
            if (depot)
            {
                m_HoverStateDepot = false;
                m_Replaces = 0;
                string owner = editor || !TransportEditor.IsStateDepot(type) ? null : TransportEditor.OwnerReason(TransportRules.Current.OwnerOf(type));
                if (owner == null) return;
                if (!StateAsks.MayAsk)
                {
                    m_Valid = false;
                    m_Reason = owner;
                    return;
                }

                TransitMode? kind = TransportEditor.StateKindFor(type, LineKind);
                if (!kind.HasValue)
                {
                    m_Valid = false;
                    m_Reason = Translations.Mark("The state does not run this kind of line.");
                    return;
                }

                m_Valid = true;
                m_Reason = null;
                m_HoverStateDepot = true;
                m_StateKind = kind.Value;
                m_DepotNote = Translations.T(owner) + "\n" + Translations.T("Ask the state to run a line instead: click its stations in order.");
                return;
            }

            if (!StateLineDrawn || TransportEditor.IsStateStation(em, found)) return;
            m_Valid = false;
            m_Reason = type == null || type.Kind == TransportFacilityKind.RailStation
                ? Translations.Mark("Every stop must be one of the state's stations.")
                : Translations.Mark("Click a station of the state's.");
        }

        /// <summary>
        /// [ and ] on a line asked of the state: how often its trains run; with Shift, how often at weekday rush hours.
        /// False when the line is the town's.
        /// </summary>
        bool StepStateHeadway(int step, bool rushHours)
        {
            if (!StateLineDrawn) return false;
            if (rushHours)
            {
                m_PeakMinutes = StateLinePlan.StepPeak(m_HeadwayMinutes, m_PeakMinutes, step > 0);
                return true;
            }

            m_HeadwayMinutes = StateLinePlan.StepHeadway(m_HeadwayMinutes, step > 0);
            if (!StateLinePlan.PeakOffered(m_HeadwayMinutes, m_PeakMinutes)) m_PeakMinutes = 0;   // no longer more often than the rest of the day
            return true;
        }

        /// <summary>Leaves the line drawn on the state's railway to be asked of it, from its second station.</summary>
        void OfferStateLine()
        {
            if (!StateLineDrawn || m_Stops.Count < 2) return;
            float3 depot = m_Depot.Value;
            var stations = new List<float3>(m_Stops);
            TransitMode kind = m_StateKind;
            int headway = m_HeadwayMinutes, peak = m_PeakMinutes, replaces = m_Replaces;
            var at = new List<(float x, float z)>();
            foreach (float3 s in stations) at.Add((s.x, s.z));
            float2 middle = (stations[0].xz + stations[stations.Count - 1].xz) * 0.5f;
            string signature = Signature();
            StateAsks.Offer(this, Core.Politics.LobbyKind.Line, StateLinePlan.Target(TransitSystems.Of(kind).Id, headway, at, peak), middle,
                _ => new AskStateLineCommand(depot, stations, kind, headway, replaces, peak),   // the state pays: no share is offered
                () => this != null && StateLineDrawn && Signature() == signature);
            m_Offered = signature;
            LastMessage = null;
        }

        /// <summary>Offers the request again once the stations or the frequency changed (a stop taken back, [ or ]).</summary>
        void KeepStateDraft()
        {
            if (StateLineDrawn && m_Stops.Count >= 2 && Signature() != m_Offered) OfferStateLine();
        }

        string Signature()
        {
            var b = new StringBuilder();
            b.Append((int)m_StateKind).Append('/').Append(m_HeadwayMinutes).Append('/').Append(m_PeakMinutes).Append('/').Append(m_Replaces);
            foreach (float3 s in m_Stops) b.Append(';').Append(math.round(s.x)).Append(',').Append(math.round(s.z));
            return b.ToString();
        }

        /// <summary>The line tool's hint while a line is drawn on the state's railway, translated; null otherwise.</summary>
        string StateLineHint()
        {
            if (!StateLineDrawn) return null;
            string what = m_Replaces > 0
                // TRANSLATORS: A text in the transport tool. {0} is the replaces
                ? Translations.T("A change to line {0}, asked of the state: click its stations in order. Right click takes one back.", m_Replaces)
                // TRANSLATORS: A text in the transport tool. {0} is the count
                : Translations.N(m_Stops.Count, "Click the state's stations in order ({0} so far). Right click takes one back.",
                    "Click the state's stations in order ({0} so far). Right click takes one back.", m_Stops.Count);
            // TRANSLATORS: A text in the transport tool. {0} is the headway minutes
            what += " " + Translations.T("A train every {0} min ([ and ] change it).", m_HeadwayMinutes);
            what += " " + (m_PeakMinutes > 0
                // TRANSLATORS: A text in the transport tool. {0} is the peak minutes
                ? Translations.T("At weekday rush hours, every {0} min (Shift+[ and ] change it).", m_PeakMinutes)
                : Translations.T("No more trains at rush hours (Shift+] asks for them)."));
            what += " " + Translations.T(LineKinds.Name(m_StateKind));
            StateAsks.Draft draft = StateAsks.Current;
            Core.Politics.LobbyRequest asked = draft != null && draft.Owner == (object)this ? StateAsks.RequestFor(draft) : null;
            if (asked != null) what += "\n" + Translations.T(Core.Politics.PoliticsWorld.LobbyStatus(asked));
            else if (m_Stops.Count >= 2) what += "\n" + Translations.T("Press the train by the hint to ask the state: it buys the trains, pays to run them and keeps the fares.");
            return what;
        }
    }
}
