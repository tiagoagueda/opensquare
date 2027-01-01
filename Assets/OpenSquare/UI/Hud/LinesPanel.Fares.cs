using System;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The lines panel's fares view (the ticket button): the single ticket,
    /// the monthly pass, the park-and-ride ticket (issue #720), what each fare zone beyond the first adds, and the
    /// zones as rings round a centre, with how many stops fall in each.
    /// Edits wait in the panel until Apply sends one <see cref="SetTransitFaresCommand"/>
    /// (which may become a proposal, as fee changes do). Read-only where
    /// another level runs the buses.
    /// </summary>
    public sealed partial class LinesPanel
    {
        const long SingleStepCents = 10;
        const long PassStepCents = 100;
        const long ZoneStepCents = 10;
        const long ParkAndRideStepCents = 50;
        const float RingStepMetres = 250f;
        const float DefaultRingMetres = 1_500f;

        bool m_ShowFares;

        /// <summary>The fares being edited, not yet applied; null: the ones in force.</summary>
        FarePolicy m_FaresDraft;

        /// <summary>Width of each ring while editing (the rings are evenly spaced).</summary>
        float m_RingMetres = DefaultRingMetres;

        uint m_ShownFaresVersion = uint.MaxValue;

        /// <summary>The last fares sent, to show why they were refused or that they were proposed.</summary>
        SetTransitFaresCommand m_FaresSent;
        string m_FaresShownReason;

        /// <summary>The open proposal for other fares the panel shows, or null.</summary>
        Proposal m_ShownFaresAsked;

        void ToggleFares()
        {
            m_ShowFares = !m_ShowFares;
            m_ShowFleet = false;
            m_ShowRobotaxi = false;
            m_FaresDraft = null;
            m_FaresSent = null;
            m_ShownVersion = uint.MaxValue;
        }

        /// <summary>True when the fares in force, or the answer to the last ones sent, changed since the panel showed them.</summary>
        bool FaresChanged(EntityManager em)
        {
            bool changed = false;
            uint v = FareState.Version(em);
            if (v != m_ShownFaresVersion)
            {
                m_ShownFaresVersion = v;
                changed = true;
            }

            // Asked for, amended, voted on or withdrawn (#1791).
            PoliticsWorld politics = PoliticsSession.Current;
            Proposal asked = politics?.PendingFor(ProposalSubjects.Fares, CommandSponsor.PartyOf(politics, GovernanceSession.LocalPlayer));
            if (asked != m_ShownFaresAsked)
            {
                m_ShownFaresAsked = asked;
                m_FaresDraft = null;
                changed = true;
            }

            string reason = m_FaresSent?.Reason;
            if (reason != m_FaresShownReason)
            {
                m_FaresShownReason = reason;
                changed = true;
            }

            return changed && m_ShowFares;
        }

        void BuildFares(EntityManager em, BusService service)
        {
            FarePolicy now = FareState.Policy(em);
            FareRules inForce = FareState.Effective(em, TransitRules.Current.Fares);
            PoliticsWorld politics = PoliticsSession.Current;
            Proposal asked = politics?.PendingFor(ProposalSubjects.Fares, CommandSponsor.PartyOf(politics, GovernanceSession.LocalPlayer));
            // From what is asked already, so another change adds to it (#1791); else from what is in force.
            FarePolicy askedFares = (asked?.Payload as SetTransitFaresCommand)?.Policy();
            FarePolicy draft = m_FaresDraft ??= askedFares != null ? FarePolicy.From(askedFares.Apply(TransitRules.Current.Fares), askedFares) : FarePolicy.From(inForce, now);
            string owner = FareState.OwnerReason(Core.GameSession.IsScenarioEditor);

            m_Detail.Add(SectionTitle(IconKind.Ticket, "Fares: what a ticket and a monthly pass cost"));
            if (owner != null)
            {
                var note = Ui.Box("os-row", "os-lines-section");
                note.Add(new Icon(IconKind.Info).Classes("os-lead-sm"));
                note.Add(Ui.Raw(Translations.T(owner), "os-note"));
                m_Detail.Add(note);
            }

            bool editable = owner == null;
            m_Detail.Add(PriceRow(IconKind.Ticket, "A single ticket (one journey, changes included within the transfer time)", draft.SingleCents,
                SingleStepCents, FarePolicy.MaxSingleCents, editable, c => draft.SingleCents = c));
            m_Detail.Add(PriceRow(IconKind.Calendar, "A monthly pass: commuters buy it when it is cheaper than singles", draft.MonthlyPassCents,
                PassStepCents, FarePolicy.MaxMonthlyPassCents, editable, c => draft.MonthlyPassCents = c));
            m_Detail.Add(PriceRow(IconKind.SurfaceParking,
                "A park-and-ride ticket: parking all day at the city's car parks by a stop, and the rides there and back; drivers buy it when it is cheaper than paying each (0: no ticket)",
                draft.ParkAndRideTicketCents >= 0 ? draft.ParkAndRideTicketCents : inForce.ParkAndRideTicketCents, ParkAndRideStepCents, FarePolicy.MaxParkAndRideTicketCents, editable, c => draft.ParkAndRideTicketCents = c));
            m_Detail.Add(PriceRow(IconKind.Plus, "Each fare zone a ticket covers beyond the first adds this", draft.PerZoneCents,
                ZoneStepCents, FarePolicy.MaxPerZoneCents, editable, c => draft.PerZoneCents = c));

            // Zones: rings round a centre, evenly spaced.
            m_Detail.Add(SectionTitle(IconKind.Globe, "Fare zones: rings round a centre; a stop is in the zone it stands in"));
            int rings = draft.Zones?.Rings.Count ?? 0;
            var zones = Ui.Box("os-row", "os-lines-section");
            if (editable)
            {
                zones.Add(Ui.IconButton(IconKind.Minus, "One ring fewer", () => SetRings(draft, rings - 1)));
            }

            var count = Ui.Box("os-row", "os-lines-stat");
            count.Add(new Icon(IconKind.Globe).Classes("os-lead-sm"));
            count.Add(Ui.Raw((rings + 1).ToString(Translations.Culture), "os-stat-value"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the rings
            count.tooltip = Translations.T("Fare zones: {0}", rings + 1);
            zones.Add(count);
            if (editable)
            {
                zones.Add(Ui.IconButton(IconKind.Plus, "One ring more", () => SetRings(draft, rings + 1)));
                zones.Add(Ui.Box("os-lines-gap"));
                // TRANSLATORS: A button label in the lines panel, beside the minus icon. Short text: keep the translation short too
                zones.Add(Ui.IconButton(IconKind.Minus, "Narrower rings", () => { m_RingMetres = Math.Max(FareZones.MinRingMetres, m_RingMetres - RingStepMetres); SetRings(draft, rings); }));
            }

            var width = Ui.Box("os-row", "os-lines-stat");
            width.Add(new Icon(IconKind.Ruler).Classes("os-lead-sm"));
            width.Add(Ui.Raw(DisplayUnits.Kilometres(m_RingMetres), "os-stat-value"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the kilometres
            width.tooltip = Translations.T("Each ring is {0} wide", DisplayUnits.Kilometres(m_RingMetres));
            zones.Add(width);
            if (editable)
            {
                // TRANSLATORS: A button label in the lines panel, beside the plus icon. Short text: keep the translation short too
                zones.Add(Ui.IconButton(IconKind.Plus, "Wider rings", () => { m_RingMetres += RingStepMetres; SetRings(draft, rings); }));
                zones.Add(Ui.IconButton(IconKind.Focus, "Centre the zones where the camera looks", () =>
                {
                    float3 c = ViewCentre();
                    draft.Zones ??= new FareZones();
                    draft.Zones.CentreX = (float)Math.Round(c.x);
                    draft.Zones.CentreZ = (float)Math.Round(c.z);
                    m_ShownVersion = uint.MaxValue;
                }));
            }

            m_Detail.Add(zones);

            // How many stops each zone has, by the draft's rings.
            if (draft.Zones != null && rings > 0 && service != null)
            {
                var perZone = new int[rings + 1];
                foreach (TransitGraph.Stop s in service.Graph.Stops)
                {
                    perZone[draft.Zones.ZoneOf(s.X, s.Z) - 1]++;
                }

                var tiles = Ui.Box("os-lines-tiles");
                for (int z = 0; z < perZone.Length; z++)
                {
                    var tile = Ui.Box("os-row", "os-people-tile");
                    tile.Add(Ui.Raw((z + 1).ToString(Translations.Culture), "os-line-badge-number"));
                    tile.Add(new Icon(IconKind.BusStop).Classes("os-icon-sm", "os-lead-sm"));
                    tile.Add(Ui.Raw(perZone[z].ToString(Translations.Culture), "os-stat-value"));
                    // TRANSLATORS: A tooltip in the lines panel. {0} is a value; {1} is the per zone
                    tile.tooltip = Translations.T("Zone {0}: {1} stops", z + 1, perZone[z]);
                    tiles.Add(tile);
                }

                m_Detail.Add(tiles);
            }

            if (!editable)
            {
                return;
            }

            var actions = Ui.Box("os-row", "os-lines-section");
            Button apply = Ui.IconButton(IconKind.Check, "Apply these fares (they may need approval, as fee changes do)", () =>
            {
                m_FaresSent = new SetTransitFaresCommand(draft);
                CommandQueue.Enqueue(m_FaresSent);
                m_FaresDraft = null;
                m_ShownVersion = uint.MaxValue;
            });
            Tooltips.SetExtra(apply, () =>
            {
                FareRules asks = draft.Apply(TransitRules.Current.Fares);
                return VoteForecasts.Words(w => draft.SameAs(now) ? default : PlayerRequests.TransitFares(w.PlayerPartyId, inForce.SingleFor(0f), asks.SingleFor(0f), asks.MonthlyPassCents, null, inForce.MonthlyPassCents));
            });
            actions.Add(apply);
            actions.Add(Ui.IconButton(IconKind.Restore, "Back to the ruleset's prices (the zones stay)", () =>
            {
                var back = new FarePolicy { Custom = false, PerZoneCents = draft.PerZoneCents, Zones = draft.Zones?.Clone() };
                m_FaresSent = new SetTransitFaresCommand(back);
                CommandQueue.Enqueue(m_FaresSent);
                m_FaresDraft = null;
                m_ShownVersion = uint.MaxValue;
            }));
            if (m_FaresSent?.Reason != null)
            {
                actions.Add(Ui.Raw(Translations.T(m_FaresSent.Reason), m_FaresSent.Proposed ? "os-note" : "os-error"));
            }

            m_Detail.Add(actions);
            if (asked != null)
            {
                m_Detail.Add(VoteForecasts.Pending(politics, asked, askedFares == null ? null : DisplayUnits.Money(askedFares.Apply(TransitRules.Current.Fares).SingleFor(0f) / 100.0), c =>
                {
                    CommandQueue.Enqueue(c);
                    m_FaresSent = null;
                    m_FaresDraft = null;
                }));
            }
        }

        /// <summary>Evenly spaced rings round the draft's centre.</summary>
        void SetRings(FarePolicy draft, int rings)
        {
            rings = Math.Max(0, Math.Min(FareZones.MaxRings, rings));
            if (rings == 0)
            {
                draft.Zones = null;
            }
            else
            {
                if (draft.Zones == null)
                {
                    float3 c = ViewCentre();
                    draft.Zones = new FareZones { CentreX = (float)Math.Round(c.x), CentreZ = (float)Math.Round(c.z) };
                }

                draft.Zones.Rings.Clear();
                for (int i = 1; i <= rings; i++)
                {
                    draft.Zones.Rings.Add(m_RingMetres * i);
                }
            }

            m_ShownVersion = uint.MaxValue;
        }

        VisualElement PriceRow(IconKind icon, [Localised] string tooltip, long cents, long step, long max, bool editable, Action<long> set)
        {
            var row = Ui.Box("os-row", "os-lines-section");
            if (editable)
            {
                // TRANSLATORS: A button label in the lines panel, beside the minus icon. Short text: keep the translation short too
                row.Add(Ui.IconButton(IconKind.Minus, "Cheaper", () => { set(Math.Max(0, cents - step)); m_ShownVersion = uint.MaxValue; }));
            }

            var value = Ui.Box("os-row", "os-lines-stat");
            value.Add(new Icon(icon).Classes("os-lead-sm"));
            value.Add(Ui.Raw(MunicipalBudget.Money(cents), "os-stat-value"));
            value.tooltip = Translations.T(tooltip);
            row.Add(value);
            if (editable)
            {
                // TRANSLATORS: A button label in the lines panel, beside the plus icon. Short text: keep the translation short too
                row.Add(Ui.IconButton(IconKind.Plus, "Dearer", () => { set(Math.Min(max, cents + step)); m_ShownVersion = uint.MaxValue; }));
            }

            return row;
        }
    }
}
