using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Notices of lines whose vehicles stand: wires without electricity (#1338), and, after a city is loaded, streets
    /// too steep for them (#1339). Third-rail lines have their own (<see cref="CheckThirdRailFeeds"/>).
    /// </summary>
    public sealed partial class TransportSystem
    {
        readonly FeedWatch m_WireFeeds = new FeedWatch();
        readonly List<int> m_DeadWires = new List<int>();
        readonly List<int> m_SteepStopped = new List<int>();

        /// <summary>Another city is loaded: what was told of the last one's lines, kept by their numbers, says nothing of its own.</summary>
        void ForgetStanding()
        {
            m_WireFeeds.Clear();
            m_DeadWires.Clear();
            m_SteepStopped.Clear();
        }

        /// <summary>Checks the wire lines' depots with every reading of the loads: a line whose vehicles stand is told of once.</summary>
        void CheckWireFeeds(EntityManager em)
        {
            var numbers = new List<int>(m_LineDepot.Keys);
            numbers.Sort();
            foreach (int number in numbers)
            {
                BusService.Line line = Buses.LineByNumber(number);
                if (line == null || line.Suspended || !line.Type.UsesWire) continue; // a line cut is told of for that
                if (m_WireFeeds.Check(number, line.OffWire == null && !DepotPowered(em, m_LineDepot[number]))) m_DeadWires.Add(number);
            }

            m_WireFeeds.Keep(m_LineDepot.Keys);
        }

        /// <summary>One notice for the lines found without electricity together (an imported city has none anywhere yet), with a way to the power lines.</summary>
        void NotifyDeadWires(long now)
        {
            if (m_DeadWires.Count == 0) return;
            m_LineDepot.TryGetValue(m_DeadWires[0], out Entity depot);
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning,
                // TRANSLATORS: A notice's title. {0} is a transit line's number
                m_DeadWires.Count == 1 ? Translations.T("Line {0} has no electricity", m_DeadWires[0]) : Translations.T("Lines without electricity"),
                LineFeeds.NoticeBody(NamesOf(m_DeadWires), TractionPower.ServiceOf(depot), TractionPower.Reach),
                PlaceOf(depot), actions: FeedActions(m_DeadWires[0]));
            m_DeadWires.Clear();
        }

        /// <summary>What a notice of a line without electricity offers: the power lines to draw, and the line.</summary>
        static NoticeAction[] FeedActions(int line) => new[]
        {
            // TRANSLATORS: A button in a notice: opens the tool that draws overhead power lines. Short text: keep the translation short too
            NoticeAction.Panel(UtilityFamilies.OverheadLines, Translations.Mark("Draw a power line")),
            // TRANSLATORS: A button in a notice: opens the lines panel on the line. Short text: keep the translation short too
            NoticeAction.Line(line, Translations.Mark("Open the line")),
        };

        /// <summary>One notice for a loaded city's lines that can no longer climb a street on their way, at the first of them.</summary>
        void NotifySteepStops(long now)
        {
            if (m_SteepStopped.Count == 0) return;
            m_SteepStopped.Sort();
            int first = m_SteepStopped[0];
            // TRANSLATORS: A notice's title, after a city is loaded; its text lists the lines
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Lines stopped by a street too steep"),
                SteepStreets.NoticeBody(NamesOf(m_SteepStopped)),
                Buses.LineByNumber(first)?.CutSteep?.Middle,
                // TRANSLATORS: A button in a notice: opens the lines panel on the first of the lines it lists. Short text: keep the translation short too
                actions: new[] { NoticeAction.Line(first, Translations.Mark("Open the first line")) });
            m_SteepStopped.Clear();
        }

        float3? PlaceOf(Entity facility) =>
            EntityManager.Exists(facility) && EntityManager.HasComponent<TransportFacility>(facility)
                ? EntityManager.GetComponentData<TransportFacility>(facility).Position : (float3?)null;

        /// <summary>Lines by number and the name the player gave them.</summary>
        List<string> NamesOf(List<int> numbers)
        {
            var names = new List<string>();
            foreach (int number in numbers)
            {
                string badge = number.ToString(Translations.Culture);
                names.Add(LineLabels.Of(badge, TransitLineNames.Get(EntityManager, NamedLineKind.Transit, number)));
            }

            return names;
        }
    }
}
