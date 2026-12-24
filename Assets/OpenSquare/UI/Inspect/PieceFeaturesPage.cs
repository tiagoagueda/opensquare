using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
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
    /// The Features page of a road's or a track's card (issue #435): street
    /// lighting, noise walls along it and the pipes, cables and ducts in the
    /// trench under it, the road tool's own supplements (<see cref="RoadSupplements"/>),
    /// each a picture that is lit when the stretch has it. A click adds it or
    /// takes it away on the pieces the scope row takes (<see cref="NetworkEditScope"/>),
    /// through <see cref="SetPieceFeatureCommand"/>; the name and the price
    /// show on mouse-over, and a line the municipality may not lay is greyed
    /// with the reason. The lamp button steps through automatic (lit through towns, near junctions and in
    /// tunnels), the whole way and none (#1146, <see cref="SetLampChoiceCommand"/>).
    /// Undone within the undo minute. The page is kept across refreshes
    /// (<see cref="KeptPage"/>).
    /// </summary>
    static class PieceFeaturesPage
    {
        /// <summary>The page's name on the card (English, translated when shown).</summary>
        internal const string Page = "Features";

        static SetPieceFeatureCommand s_Sent;
        static SetLampChoiceCommand s_SentLamps;
        static LampChoice s_Lamps;
        static Entity s_SentFor;

        // The kept page, its buttons, and what a click sends: read when it comes, as the last refresh left them.
        static KeptPage s_Page;
        static readonly List<(RoadSupplement feature, Button button)> s_Buttons = new List<(RoadSupplement, Button)>();
        static readonly HashSet<RoadSupplement> s_Has = new HashSet<RoadSupplement>();
        static Entity s_Segment;
        static float3[] s_Middles = System.Array.Empty<float3>();

        /// <summary>What the page offers, in order: street lighting, noise walls, then the lines under a road as the road tool lists them.</summary>
        static readonly List<RoadSupplement> s_Features = Features();

        static List<RoadSupplement> Features()
        {
            var list = new List<RoadSupplement> { RoadSupplement.StreetLights, RoadSupplement.NoiseWalls };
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
            List<Entity> pieces = NetworkEditScope.Pieces();
            s_Segment = segment;
            s_Middles = NetworkEditScope.Middles(em);
            float3 at = em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f);

            var offered = new List<RoadSupplement>();
            foreach (RoadSupplement feature in s_Features)
            {
                if (RoadSupplements.AppliesTo(section, feature)) offered.Add(feature);
            }

            s_Page ??= new KeptPage();
            if (s_Page.Reshape(segment.Index + "." + segment.Version + ":" + string.Join(",", offered)))
            {
                s_Buttons.Clear();
                var buttons = Ui.Box("os-row", "os-inspect-row", "os-piece-features");
                foreach (RoadSupplement feature in offered)
                {
                    RoadSupplement f = feature;
                    var button = new Button(() => Send(f));
                    button.AddToClassList("os-icon-button");
                    button.Add(new Icon(IconOf(f)));
                    buttons.Add(button);
                    s_Buttons.Add((f, button));
                }

                s_Page.Body.Add(buttons);
            }

            s_Has.Clear();
            s_Lamps = section.Lamps;
            foreach ((RoadSupplement f, Button button) in s_Buttons)
            {
                bool has = RoadSupplements.Has(section, f);
                if (has) s_Has.Add(f);
                string refusal = Refusal(em, at, f, !has, editor);
                string name = Translations.T(RoadSupplements.Name(f));
                button.SetSelected(has);
                // TRANSLATORS: A tooltip in the piece features page. {0} is a name; {1} is the t
                button.tooltip = refusal != null ? Translations.T("{0}: {1}", name, Translations.T(refusal))
                    // TRANSLATORS: A tooltip in the piece features page. {0} is the t; {1} is the t; {2} is an amount of money
                    : f == RoadSupplement.StreetLights ? Translations.T("{0}. Click: {1} ({2} a year when lit the whole way)",
                        Translations.T(LampChoices.Name(section.Lamps)), Translations.T(LampChoices.Name(LampChoices.Next(section.Lamps))),
                        DisplayUnits.Money(LightingPerYear(em, pieces) / 100.0))
                    // TRANSLATORS: A tooltip in the piece features page. {0} is a name
                    : has ? Translations.T("{0}: take away", name)
                    // TRANSLATORS: A tooltip in the piece features page. {0} is a name; {1} is an amount of money
                    : Translations.T("{0}: add, costs {1}", name, DisplayUnits.Money((editor ? 0 : Price(em, pieces, f)) / 100.0));
                button.SetEnabled(refusal == null);
            }

            string note = s_Sent != null && s_SentFor == segment && SentCommands.Result(s_Sent) is SetPieceFeatureCommand result && result.Reason != null && result.Changed == 0
                ? Translations.T(result.Reason)
                : s_SentLamps != null && s_SentFor == segment && SentCommands.Result(s_SentLamps) is SetLampChoiceCommand lamps && lamps.Reason != null && lamps.Changed == 0
                    ? Translations.T(lamps.Reason) : null;
            s_Page.Show(em, view, note);
        }

        static void Send(RoadSupplement feature)
        {
            s_SentFor = s_Segment;
            if (feature == RoadSupplement.StreetLights)
            {
                // Lamps step through automatic, the whole way and none (#1146).
                s_Sent = null;
                s_SentLamps = new SetLampChoiceCommand(s_Middles, LampChoices.Next(s_Lamps));
                SentCommands.Send(s_SentLamps);
                return;
            }

            s_SentLamps = null;
            s_Sent = new SetPieceFeatureCommand(s_Middles, feature, !s_Has.Contains(feature));
            SentCommands.Send(s_Sent);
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
                    : WithTraffic(em, now, RoadSupplements.Apply(now, feature, true), road.Length);
            }

            return cents;
        }

        /// <summary>A rebuild's price with the traffic management of keeping a lane open, as the command pays it (issue #730).</summary>
        static long WithTraffic(EntityManager em, CrossSection now, CrossSection next, float metres)
        {
            long cents = RoadCosts.Upgrade(now, next, metres).Total;
            return cents + RoadBills.TrafficManagementCents(em, now, next, cents, GameSession.TerraformContext, false);
        }

        /// <summary>What the lamps along the pieces cost a year, cents: their electricity and care (<see cref="RoadCostRules.LightingPerYearCents"/>).</summary>
        static long LightingPerYear(EntityManager em, List<Entity> pieces)
        {
            double metres = 0.0, onGrid = 0.0;
            foreach (Entity piece in pieces)
            {
                if (!em.Exists(piece) || !em.HasComponent<RoadSegment>(piece)) continue;
                float length = em.GetComponentData<RoadSegment>(piece).Length;
                // Lamps over the road's own low-voltage cable draw from the grid: only their care is upkeep.
                if (em.HasComponent<RoadCrossSectionInfo>(piece) && RoadSupplements.Has(SegmentCrossSection.Read(em, piece), RoadSupplement.LowVoltage)) onGrid += length;
                else metres += length;
            }

            return RoadCostRules.Current.LightingPerYearCents(metres) + RoadCostRules.Current.LightingPerYearCents(onGrid, onGrid: true);
        }

        /// <summary>A feature's picture.</summary>
        static IconKind IconOf(RoadSupplement feature) => feature switch
        {
            RoadSupplement.StreetLights => IconKind.StreetLamp,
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
            s_Page = null;
            s_Buttons.Clear();
            s_Has.Clear();
            s_Segment = Entity.Null;
            s_Middles = System.Array.Empty<float3>();
        }
    }
}
