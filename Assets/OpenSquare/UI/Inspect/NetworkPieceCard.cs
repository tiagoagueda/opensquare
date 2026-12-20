using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Utilities;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The kinds of network piece the selected card shows (issues #411, #435).</summary>
    public enum NetworkPiece
    {
        /// <summary>A stretch of road, tram or rail track between two nodes (<see cref="RoadInspector"/>).</summary>
        Segment,

        /// <summary>A junction or a road's end (<see cref="JunctionInspector"/>).</summary>
        Junction,

        /// <summary>A drawn pipe, cable or wire (<see cref="UtilityLineInspector"/>).</summary>
        UtilityLine,
    }

    /// <summary>
    /// What the network pieces' cards share (issues #411, #412, #435;
    /// docs/UI.md, "Inspecting and editing network pieces"): pages that other
    /// code adds to a kind's card, links from one piece to another, and the
    /// rows every piece has (who owns it).
    ///
    /// A page is a tab of its own on the card, filled each refresh after the
    /// inspector's own rows. The junction and lane pages (#483) join the
    /// segment's and the junction's cards this way:
    /// <code>NetworkPieceCard.AddPage(NetworkPiece.Junction, "Lights", (em, target, view) => ...);</code>
    /// The page's fill starts after <see cref="InspectView.Tab"/> has been
    /// called with its name, so its rows land on its own tab. An editing page
    /// hands the card an element it keeps and redraws itself
    /// (<see cref="InspectView.Keep"/>), and may be offered only on some
    /// pieces of its kind (the <c>shows</c> test).
    /// </summary>
    public static class NetworkPieceCard
    {
        /// <summary>Fills one page of a piece's card.</summary>
        public delegate void PageFill(EntityManager em, in InspectTarget target, InspectView view);

        sealed class Page
        {
            public NetworkPiece Kind;
            public string English;
            public PageFill Fill;
            public System.Func<EntityManager, InspectTarget, bool> Shows;
        }

        static readonly List<Page> s_Pages = new List<Page>();

        /// <summary>
        /// Adds a page named <paramref name="english"/> (translated when
        /// shown) to every card of <paramref name="kind"/>; adding the same
        /// name again replaces it.
        /// </summary>
        public static void AddPage(NetworkPiece kind, [Localised] string english, PageFill fill) => AddPage(kind, english, fill, null);

        /// <summary>
        /// As <see cref="AddPage(NetworkPiece, string, PageFill)"/>, on the
        /// cards of the pieces <paramref name="shows"/> accepts only (null: all).
        /// </summary>
        public static void AddPage(NetworkPiece kind, [Localised] string english, PageFill fill, System.Func<EntityManager, InspectTarget, bool> shows)
        {
            if (string.IsNullOrEmpty(english) || fill == null) return;
            s_Pages.RemoveAll(p => p.Kind == kind && p.English == english);
            s_Pages.Add(new Page { Kind = kind, English = english, Fill = fill, Shows = shows });
        }

        /// <summary>Takes a page off the cards of its kind.</summary>
        public static void RemovePage(NetworkPiece kind, string english) =>
            s_Pages.RemoveAll(p => p.Kind == kind && p.English == english);

        /// <summary>The added pages of a kind, each on its tab; called by the inspectors at the end of their fill.</summary>
        internal static void FillPages(NetworkPiece kind, EntityManager em, in InspectTarget target, InspectView view)
        {
            foreach (Page page in s_Pages)
            {
                if (page.Kind != kind || (page.Shows != null && !page.Shows(em, target))) continue;
                view.Tab(page.English);
                page.Fill(em, target, view);
            }
        }

        /// <summary>
        /// Opens a piece's card on one of its pages (issue #483): what the
        /// junction tool picked opens on the junction's page, Edit on a road
        /// on its lanes. False when there is no card to open.
        /// </summary>
        internal static bool Open(IInspector inspector, InspectTarget target, [Localised] string page)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel == null || inspector == null) return false;
            panel.Show(inspector, target, page);
            return true;
        }

        /// <summary>Whether the card shows a piece now, from any inspector of it.</summary>
        internal static bool Showing(IInspector inspector, Entity entity)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            return panel != null && panel.IsOpen && panel.Inspector == inspector && panel.Target.Entity == entity && entity != Entity.Null;
        }

        /// <summary>
        /// Whether a kept page (<see cref="InspectView.Keep"/>) is on screen:
        /// on the card's open tab, with the card shown (not stepped aside for
        /// a pinned panel). Its owner draws over the city only then.
        /// </summary>
        internal static bool OnScreen(VisualElement page)
        {
            if (page?.panel == null) return false;
            for (VisualElement e = page; e != null; e = e.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None || e.ClassListContains("os-hidden")) return false;
            }

            return true;
        }

        /// <summary>A button that opens another piece's card, after this one in the card's history (a road of a junction, a junction of a road).</summary>
        internal static Button Link(string text, string tooltip, IInspector inspector, InspectTarget target)
        {
            var link = Ui.Plain(new Button(() =>
            {
                InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
                if (panel != null) panel.Show(inspector, target);
            }) { text = text, tooltip = tooltip });
            link.AddToClassList("os-frame-trail");
            return link;
        }

        /// <summary>The row that says who owns a piece: the state's, or the municipality's.</summary>
        internal static void OwnerRow(InspectView view, bool state, string stateWhat)
        {
            // TRANSLATORS: "The state's": A row in a panel in the network piece card, beside the politics icon. Short text: keep the translation short too | "The municipality's": A row in a panel in the network piece card, beside the politics icon. Short text: keep the translation short too
            view.Row(IconKind.Politics, state ? Translations.T("The state's") : Translations.T("The municipality's"),
                state ? stateWhat : Translations.T("The municipality builds, runs and pays for it."));
        }

        /// <summary>What a utility's pipes, cables or wires are called, translated.</summary>
        internal static string KindName(UtilityKind kind) => kind switch
        {
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Water => Translations.T("Water main"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Power => Translations.T("Power line"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Sewage => Translations.T("Sewer"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Storm => Translations.T("Storm drain"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Gas => Translations.T("Gas main"),
            UtilityKind.Heating => Translations.T("District heating pipe"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Fibre => Translations.T("Fibre cable"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Copper => Translations.T("Telephone cable"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            UtilityKind.Coax => Translations.T("Television cable"),
            // TRANSLATORS: A text in the network piece card. Short text: keep the translation short too
            _ => Translations.T("Utility line"),
        };

        /// <summary>A utility's pictogram.</summary>
        internal static IconKind KindIcon(UtilityKind kind) => kind switch
        {
            UtilityKind.Water => IconKind.Water,
            UtilityKind.Power => IconKind.PowerLine,
            UtilityKind.Sewage => IconKind.Sewage,
            UtilityKind.Storm => IconKind.StormDrain,
            UtilityKind.Gas => IconKind.Gas,
            UtilityKind.Heating => IconKind.DistrictHeat,
            UtilityKind.Fibre => IconKind.Fibre,
            UtilityKind.Copper => IconKind.Phone,
            UtilityKind.Coax => IconKind.Television,
            _ => IconKind.Utilities,
        };

        /// <summary>The map mode (a <see cref="HudOverlay"/> id, UtilityHud) that shows a utility's network.</summary>
        internal static string KindLens(UtilityKind kind) => kind switch
        {
            UtilityKind.Water => "water",
            UtilityKind.Power => "power",
            UtilityKind.Sewage => "sewage",
            UtilityKind.Storm => "storm",
            UtilityKind.Gas => "gas",
            UtilityKind.Heating => "heating",
            UtilityKind.Fibre => "fibre",
            UtilityKind.Copper or UtilityKind.Coax => "telecom",
            _ => null,
        };

        /// <summary>
        /// The lens that shows a piece's network, as its card's Lens action
        /// does (issue #435): traffic for a road, a tram track or a junction,
        /// the utility's own for a line; null for a railway, which has none.
        /// </summary>
        internal static string PieceLens(EntityManager em, IInspector inspector, Entity piece)
        {
            if (inspector == JunctionInspector.Instance) return "traffic";
            if (inspector == RoadInspector.Instance)
            {
                CrossSection section = SegmentCrossSection.Read(em, piece);
                return section == null || section.Network != TrackNetwork.Rail ? "traffic" : null;
            }

            if (inspector == UtilityLineInspector.Instance && em.HasComponent<UtilityLine>(piece))
            {
                LineType type = UtilityCatalog.Line(em.GetComponentData<UtilityLine>(piece).Type.ToString());
                return type != null ? KindLens(type.Kind) : null;
            }

            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Pages.Clear();
    }
}
