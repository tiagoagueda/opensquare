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
    /// like any change of cross-section. Undone within the undo minute.
    /// </summary>
    static class TrackPowerPage
    {
        /// <summary>The page's name on the card (English, translated when shown).</summary>
        internal const string Page = "Electrification";

        static SetTrackElectrificationCommand s_Sent;
        static Entity s_SentFor;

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
            if (NetworkEditScope.Row(em) is VisualElement scope) view.Add(scope);
            List<Entity> pieces = NetworkEditScope.Pieces();
            float3[] middles = NetworkEditScope.Middles(em);
            if (middles.Length == 0) return;
            float3 at = middles[0];
            var also = new float3[middles.Length - 1];
            System.Array.Copy(middles, 1, also, 0, also.Length);

            var buttons = Ui.Box("os-row", "os-inspect-row");
            foreach (Electrification power in TrackElectrification.Options(section, RailRules.Current))
            {
                Electrification to = power;
                if (TrackElectrification.Section(section, to, RailRules.Current, GameSetup.Current.TrafficSides) == null) continue;
                long cents = editor ? 0 : Price(em, pieces, to);
                var button = new Button(() =>
                {
                    s_Sent = new SetTrackElectrificationCommand(at, to, Core.GameSession.TerraformContext, also);
                    s_SentFor = segment;
                    SentCommands.Send(s_Sent);
                });
                button.Add(new Icon(IconOf(to)).Classes("os-icon-md", "os-lead-sm"));
                button.Add(Ui.Raw(NameOf(to)));
                button.tooltip = Translations.T("{0}; costs {1}", WhatOf(to), DisplayUnits.Money(cents / 100.0));
                buttons.Add(button);
            }

            view.Add(buttons);
            if (s_Sent != null && s_SentFor == segment && SentCommands.Result(s_Sent) is SetTrackElectrificationCommand result && result.Reason != null)
            {
                view.Note(Translations.T(result.Reason));
            }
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
            Electrification.Overhead => Translations.T("Overhead wires"),
            Electrification.ThirdRail => Translations.T("Third rail"),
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
        }
    }
}
