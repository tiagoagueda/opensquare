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

namespace OpenSquare.UI
{
    /// <summary>
    /// The Electrification page of a railway's card (issue #435): a button for
    /// each power the ruleset offers the line's kind besides its own (overhead
    /// wires, a third rail, or none), with what it does and costs on
    /// mouse-over. A click sends <see cref="SetTrackElectrificationCommand"/>
    /// for this stretch, which rebuilds it like any change of cross-section.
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
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            float3 at = data.Curve.Position(0.5f);
            bool editor = Core.GameSession.IsScenarioEditor;

            var buttons = Ui.Box("os-row", "os-inspect-row");
            foreach (Electrification power in TrackElectrification.Options(section, RailRules.Current))
            {
                Electrification to = power;
                CrossSection becomes = TrackElectrification.Section(section, to, RailRules.Current, GameSetup.Current.TrafficSides);
                if (becomes == null) continue;
                long cents = editor ? 0 : RoadCosts.Upgrade(section, becomes, data.Length).Total;
                var button = new UnityEngine.UIElements.Button(() =>
                {
                    s_Sent = new SetTrackElectrificationCommand(at, to);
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
