using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Features page of a road's or a track's card (issue #435): noise
    /// walls along it and the pipes, cables and ducts in the trench under it,
    /// the road tool's own supplements (<see cref="RoadSupplements"/>), each a
    /// picture that is lit when the stretch has it. A click adds it or takes it
    /// away on the pieces the scope row takes (<see cref="NetworkEditScope"/>),
    /// through <see cref="SetPieceFeatureCommand"/>; the name and the price
    /// show on mouse-over, and a line the municipality may not lay is greyed
    /// with the reason. Street lighting is not modelled per road, so it is not
    /// offered. Undone within the undo minute.
    /// </summary>
    static class PieceFeaturesPage
    {
        /// <summary>The page's name on the card (English, translated when shown).</summary>
        internal const string Page = "Features";

        static SetPieceFeatureCommand s_Sent;
        static Entity s_SentFor;

        /// <summary>What the page offers, in order: noise walls, then the lines under a road as the road tool lists them.</summary>
        static readonly List<RoadSupplement> s_Features = Features();

        static List<RoadSupplement> Features()
        {
            var list = new List<RoadSupplement> { RoadSupplement.NoiseWalls };
            list.AddRange(RoadSupplements.Utilities);
            return list;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => NetworkPieceCard.AddPage(NetworkPiece.Segment, Page, Fill, Shows);

        static bool Shows(EntityManager em, InspectTarget target) =>
            em.HasComponent<RoadSegment>(target.Entity) && !RoadNetworkEditor.IsLandmarkDeck(em, target.Entity) && SegmentCrossSection.Read(em, target.Entity) != null;

        static void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity segment = target.Entity;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            bool editor = Core.GameSession.IsScenarioEditor;

            NetworkEditScope.For(em, segment);
            if (NetworkEditScope.Row(em) is VisualElement scope) view.Add(scope);
            List<Entity> pieces = NetworkEditScope.Pieces();
            float3[] middles = NetworkEditScope.Middles(em);
            float3 at = em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f);

            var buttons = Ui.Box("os-row", "os-inspect-row", "os-piece-features");
            foreach (RoadSupplement feature in s_Features)
            {
                if (!RoadSupplements.AppliesTo(section, feature)) continue;
                RoadSupplement f = feature;
                bool has = RoadSupplements.Has(section, f);
                string refusal = Refusal(em, at, f, !has, editor);
                var button = new Button(() =>
                {
                    s_Sent = new SetPieceFeatureCommand(middles, f, !has);
                    s_SentFor = segment;
                    SentCommands.Send(s_Sent);
                });
                button.AddToClassList("os-icon-button");
                button.Add(new Icon(IconOf(f)));
                button.SetSelected(has);
                string name = Translations.T(RoadSupplements.Name(f));
                button.tooltip = refusal != null ? Translations.T("{0}: {1}", name, Translations.T(refusal))
                    : has ? Translations.T("{0}: take away", name)
                    : Translations.T("{0}: add, costs {1}", name, DisplayUnits.Money((editor ? 0 : Price(em, pieces, f)) / 100.0));
                button.SetEnabled(refusal == null);
                buttons.Add(button);
            }

            view.Add(buttons);
            if (s_Sent != null && s_SentFor == segment && SentCommands.Result(s_Sent) is SetPieceFeatureCommand result && result.Reason != null && result.Changed == 0)
            {
                view.Note(Translations.T(result.Reason));
            }
        }

        /// <summary>Why the municipality may not lay or take out a line here (marked English), or null; noise walls are the road's own.</summary>
        static string Refusal(EntityManager em, float3 at, RoadSupplement feature, bool add, bool editor)
        {
            (UtilityKind kind, ushort rating) = RoadSupplements.Module(feature);
            return kind == UtilityKind.None ? null : UtilityEditor.CheckRoadModule(em, at, kind, rating, add, editor, false);
        }

        /// <summary>What adding the feature to every piece without it costs, cents: the road's rebuild for walls, the line along it for a line.</summary>
        static long Price(EntityManager em, List<Entity> pieces, RoadSupplement feature)
        {
            (UtilityKind kind, ushort rating) = RoadSupplements.Module(feature);
            LineType type = kind == UtilityKind.None ? null : UtilityCatalog.ForModule(kind, rating);
            long cents = 0;
            foreach (Entity piece in pieces)
            {
                if (!em.Exists(piece) || !em.HasComponent<RoadSegment>(piece)) continue;
                CrossSection now = SegmentCrossSection.Read(em, piece);
                if (now == null || RoadSupplements.Has(now, feature) || !RoadSupplements.AppliesTo(now, feature)) continue;
                RoadSegment road = em.GetComponentData<RoadSegment>(piece);
                cents += type != null
                    ? UtilityEditor.LineCostCents(type, road.Curve, road.Length)
                    : RoadCosts.Upgrade(now, RoadSupplements.Apply(now, feature, true), road.Length).Total;
            }

            return cents;
        }

        /// <summary>A feature's picture.</summary>
        static IconKind IconOf(RoadSupplement feature) => feature switch
        {
            RoadSupplement.NoiseWalls => IconKind.Sound,
            RoadSupplement.WaterMain => IconKind.Water,
            RoadSupplement.Sewer => IconKind.Sewage,
            RoadSupplement.StormDrain => IconKind.StormDrain,
            RoadSupplement.LowVoltage => IconKind.Cable,
            RoadSupplement.MediumVoltage => IconKind.PowerLine,
            RoadSupplement.GasMain => IconKind.Gas,
            RoadSupplement.Fibre => IconKind.Fibre,
            RoadSupplement.Telephone => IconKind.Phone,
            RoadSupplement.CableTv => IconKind.Television,
            RoadSupplement.DistrictHeating => IconKind.DistrictHeat,
            _ => IconKind.RoadModule,
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sent = null;
            s_SentFor = Entity.Null;
        }
    }
}
