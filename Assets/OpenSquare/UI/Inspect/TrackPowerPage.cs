using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Electrification page of a railway's card (issue #435): a button for
    /// each power the ruleset offers the line's kind besides its own (overhead
    /// wires, a third rail, or none), with what it does and costs on
    /// mouse-over. A click sends <see cref="SetTrackElectrificationCommand"/>
    /// for the stretches the scope row takes (<see cref="NetworkEditScope"/>:
    /// this one, its run, or a stretch dragged along it), which rebuilds each
    /// like any change of cross-section. Undone within the undo minute. The
    /// page is kept across refreshes (<see cref="KeptPage"/>).
    /// </summary>
    static class TrackPowerPage
    {
        /// <summary>The page's name on the card (English, translated when shown).</summary>
        internal const string Page = "Electrification";

        static SetTrackElectrificationCommand s_Sent;
        static Entity s_SentFor;

        // The kept page, its buttons, and where a click aims: read when it comes, as the last refresh left them.
        static KeptPage s_Page;
        static readonly List<(Electrification power, Button button)> s_Buttons = new List<(Electrification, Button)>();
        static Entity s_Segment;
        static float3[] s_Middles = System.Array.Empty<float3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => NetworkPieceCard.AddPage(NetworkPiece.Segment, Page, Fill, Shows);

        static bool Shows(EntityManager em, InspectTarget target) =>
            em.HasComponent<RoadSegment>(target.Entity) &&
            TrackElectrification.Options(SegmentCrossSection.Read(em, target.Entity), RailRules.Current).Count > 0;

        static void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity segment = target.Entity;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            bool editor = Core.GameSession.IsScenarioEditor;

            // This stretch, its run or a stretch dragged along it (#435).
            NetworkEditScope.For(em, segment);
            List<Entity> pieces = NetworkEditScope.Pieces();
            s_Segment = segment;
            s_Middles = NetworkEditScope.Middles(em);

            var offered = new List<Electrification>();
            foreach (Electrification power in TrackElectrification.Options(section, RailRules.Current))
            {
                if (TrackElectrification.Section(section, power, RailRules.Current, GameSetup.Current.TrafficSides) != null) offered.Add(power);
            }

            s_Page ??= new KeptPage();
            if (s_Page.Reshape(segment.Index + "." + segment.Version + ":" + string.Join(",", offered)))
            {
                s_Buttons.Clear();
                var buttons = Ui.Box("os-row", "os-inspect-row");
                foreach (Electrification power in offered)
                {
                    Electrification to = power;
                    var button = new Button(() => Send(to));
                    button.Add(new Icon(IconOf(to)).Classes("os-icon-md", "os-lead-sm"));
                    button.Add(Ui.Raw(NameOf(to)));
                    buttons.Add(button);
                    s_Buttons.Add((to, button));
                }

                s_Page.Body.Add(buttons);
            }

            foreach ((Electrification to, Button button) in s_Buttons)
            {
                long cents = editor ? 0 : Price(em, pieces, to);
                // TRANSLATORS: A tooltip in the track power page. {0} is the what of; {1} is an amount of money
                button.tooltip = Translations.T("{0}; costs {1}", WhatOf(to), DisplayUnits.Money(cents / 100.0));
            }

            string note = s_Sent != null && s_SentFor == segment && SentCommands.Result(s_Sent) is SetTrackElectrificationCommand result && result.Reason != null
                ? Translations.T(result.Reason) : null;
            s_Page.Show(em, view, note);
        }

        static void Send(Electrification to)
        {
            if (s_Middles.Length == 0) return;
            var also = new float3[s_Middles.Length - 1];
            System.Array.Copy(s_Middles, 1, also, 0, also.Length);
            s_Sent = new SetTrackElectrificationCommand(s_Middles[0], to, Core.GameSession.TerraformContext, also);
            s_SentFor = s_Segment;
            SentCommands.Send(s_Sent);
        }

        /// <summary>What giving every piece that power costs, cents: the rebuild's price of each that can take it.</summary>
        static long Price(EntityManager em, List<Entity> pieces, Electrification to)
        {
            long cents = 0;
            foreach (Entity piece in pieces)
            {
                if (!em.Exists(piece) || !em.HasComponent<RoadSegment>(piece)) continue;
                CrossSection now = SegmentCrossSection.Read(em, piece);
                CrossSection becomes = TrackElectrification.Section(now, to, RailRules.Current, GameSetup.Current.TrafficSides);
                if (becomes != null) cents += RoadCosts.Upgrade(now, becomes, em.GetComponentData<RoadSegment>(piece).Length).Total;
            }

            return cents;
        }

        static IconKind IconOf(Electrification e) => e switch
        {
            Electrification.Overhead => IconKind.PowerLine,
            Electrification.ThirdRail => IconKind.Electric,
            _ => IconKind.Train,
        };

        static string NameOf(Electrification e) => e switch
        {
            // TRANSLATORS: A text in the track power page. Short text: keep the translation short too
            Electrification.Overhead => Translations.T("Overhead wires"),
            // TRANSLATORS: A text in the track power page. Short text: keep the translation short too
            Electrification.ThirdRail => Translations.T("Third rail"),
            // TRANSLATORS: A text in the track power page. Short text: keep the translation short too
            _ => Translations.T("No power"),
        };

        static string WhatOf(Electrification e) => e switch
        {
            Electrification.Overhead => Translations.T("Electric trains take power from wires on masts over the track"),
            Electrification.ThirdRail => Translations.T("Electric trains take power from a rail beside the track: the line is fenced, with no level crossings"),
            _ => Translations.T("Take the power off: only diesel, hydrogen and battery trains run"),
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sent = null;
            s_SentFor = Entity.Null;
            s_Page = null;
            s_Buttons.Clear();
            s_Segment = Entity.Null;
            s_Middles = System.Array.Empty<float3>();
        }
    }
}
