using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Explain;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The why card (issue #664; docs/UI.md, "Why cards"): a figure in its
    /// parts, one bar each, green to the right where it adds and red to the
    /// left where it takes away, largest first, small ones folded into
    /// "other". Each bar's picture leads; its name and amount are on
    /// mouse-over. A part with a door opens the lens or panel that changes it.
    /// A why glyph (<see cref="Glyph"/>) beside a figure opens the card.
    /// <para>
    /// The card opens in the slot across from where its figure sits: from a
    /// selected card (left) it opens in the Manage slot, and from a manager,
    /// a legend or the status bar it opens on the left, so the figure stays in
    /// view. The parts are built only while it is open, every two seconds.
    /// Presentation only: nothing is sent or saved.
    /// </para>
    /// </summary>
    public static class WhyCard
    {
        public const string LeftId = "why.left", RightId = "why.right";

        /// <summary>Bars shown before the rest fold into "other".</summary>
        public const int MostBars = 6;

        sealed class Card
        {
            public PanelFrame Frame;
            public Func<WhyParts> Source;
            public string Key;
        }

        static Card s_Left, s_Right;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Left = s_Right = null;
            WhyBuilders.Reset();
        }

        /// <summary>Makes the two frames once and hosts them in the HUD; a new HUD hosts them again.</summary>
        public static void Register()
        {
            s_Left ??= Make(LeftId, HudSlot.Selected);
            s_Right ??= Make(RightId, HudSlot.Manage);
            HudRegistry.Register(new HudPanel { Id = LeftId, Root = s_Left.Frame.Root });
            HudRegistry.Register(new HudPanel { Id = RightId, Root = s_Right.Frame.Root });
            WhyBuilders.Reset();
        }

        static Card Make(string id, HudSlot slot)
        {
            // TRANSLATORS: A text in the why card, beside the info icon. Short text: keep the translation short too
            var card = new Card { Frame = new PanelFrame(id, slot, IconKind.Info, "Why?") };
            card.Frame.Root.AddToClassList("os-why-card");
            card.Frame.Root.schedule.Execute(() => Refresh(card)).Every(2000);
            return card;
        }

        /// <summary>
        /// Opens the card on a figure's parts. <paramref name="from"/> is the
        /// slot the figure sits in; the card takes the other side. A second
        /// click on the same glyph closes it.
        /// </summary>
        public static void Open(Func<WhyParts> parts, HudSlot from)
        {
            Card card = from == HudSlot.Selected ? s_Right : s_Left;
            if (card == null || parts == null) return;
            if (card.Frame.IsOpen && card.Source == parts)
            {
                card.Frame.Close();
                return;
            }

            card.Source = parts;
            card.Key = null;
            card.Frame.Open();
            Refresh(card);
        }

        /// <summary>
        /// The why glyph to put beside a figure: a small "i" that opens its
        /// card. <paramref name="from"/> is the slot the figure sits in.
        /// </summary>
        public static Button Glyph(Func<WhyParts> parts, HudSlot from)
        {
            Button glyph = Ui.IconButton(IconKind.Info, "Why? What adds to this and what takes away", () => Open(parts, from), "os-why-glyph");
            glyph.name = "why";
            // The figure under it may be a door of its own: the glyph's click is the card's alone.
            glyph.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            return glyph;
        }

        static void Refresh(Card card)
        {
            if (card == null || !card.Frame.IsOpen || card.Source == null) return;
            WhyParts why;
            try
            {
                why = card.Source();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                why = null;
            }

            string key = why == null ? "none" : Key(why);
            if (key == card.Key) return;
            card.Key = key;
            Fill(card.Frame, why);
        }

        static string Key(WhyParts why) =>
            Translations.Language + "|" + why.TitleEnglish + "|" + why.Figure.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|"
            + string.Join(";", why.Parts.Select(p => p.English + "=" + p.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));

        static void Fill(PanelFrame frame, WhyParts why)
        {
            frame.ClearBody();
            VisualElement body = frame.Body;
            if (why == null)
            {
                // TRANSLATORS: A heading in the why card, beside the info icon. Short text: keep the translation short too
                frame.SetTitle(IconKind.Info, Translations.T("Why?"));
                body.Add(Ui.Text("Nothing to explain yet.", "os-dim", "os-wrap"));
                return;
            }

            frame.SetTitle(IconKind.Info, why.TitlePlain ? why.TitleEnglish : Translations.T(why.TitleEnglish), Amount(why.Figure, why.Unit, false));
            List<WhyPart> bars = why.Top(MostBars);
            if (bars.Count == 0)
            {
                body.Add(Ui.Text("Nothing adds to it or takes away from it now.", "os-dim", "os-wrap"));
            }

            double largest = bars.Count == 0 ? 1 : bars.Max(p => Math.Abs(p.Value));
            foreach (WhyPart part in bars) body.Add(Bar(part, largest, why.Unit));

            if (why.NoteEnglish != null) body.Add(Ui.Raw(Translations.T(why.NoteEnglish), "os-dim", "os-wrap", "os-why-note"));
        }

        /// <summary>One part: its picture, then a bar left (takes away) or right (adds) of the middle; name and amount on mouse-over.</summary>
        static VisualElement Bar(in WhyPart part, double largest, WhyUnit unit)
        {
            var row = Ui.Box("os-row", "os-why-row");
            row.Add(new Icon(IconOf(part.Icon)).Classes("os-icon-sm", "os-lead-sm"));
            var track = Ui.Box("os-row", "os-why-track");
            var minus = Ui.Box("os-why-half", "os-why-minus");
            var plus = Ui.Box("os-why-half", "os-why-plus");
            var fill = Ui.Box("os-why-fill", part.Value < 0 ? "os-why-fill-neg" : "os-why-fill-pos");
            fill.style.width = new Length((float)(Math.Abs(part.Value) / Math.Max(1e-9, largest) * 100.0), LengthUnit.Percent);
            (part.Value < 0 ? minus : plus).Add(fill);
            track.Add(minus);
            track.Add(plus);
            row.Add(track);

            string name = part.Plain ? part.English : Translations.T(part.English);
            // TRANSLATORS: A text in the why card. {0} is a name; {1} is the amount
            string tooltip = Translations.T("{0}: {1}", name, Amount(part.Value, unit, true));
            string door = part.Door;
            if (!string.IsNullOrEmpty(door) && DoorExists(door))
            {
                row.Add(new Icon(IconKind.Next).Classes("os-icon-sm", "os-why-door"));
                row.AddToClassList("os-door");
                row.RegisterCallback<ClickEvent>(_ => OpenDoor(door));
                tooltip += "\n" + Translations.T("Click to see what changes it");
            }

            row.tooltip = tooltip;
            return row;
        }

        /// <summary>A figure in its unit, with its sign when <paramref name="signed"/>.</summary>
        public static string Amount(double value, WhyUnit unit, bool signed)
        {
            double a = signed ? Math.Abs(value) : value;
            string text = unit switch
            {
                WhyUnit.BasisPoints => DisplayUnits.Permille((int)Math.Round(a / 10.0)),
                WhyUnit.Permille => DisplayUnits.Permille((int)Math.Round(a)),
                WhyUnit.Cents => DisplayUnits.Money(a / 100.0),
                WhyUnit.Count => DisplayUnits.Count((long)Math.Round(a)),
                WhyUnit.SquareMetres => DisplayUnits.Area(a),
                _ => DisplayUnits.Number(a, "0"),
            };
            if (!signed || Math.Round(value, 6) == 0) return text;
            return (value > 0 ? "+" : "−") + text;
        }

        static IconKind IconOf(string name) =>
            !string.IsNullOrEmpty(name) && Enum.TryParse(name, out IconKind kind) ? kind : IconKind.Info;

        static bool DoorExists(string id) =>
            HudRegistry.Overlays.Any(o => o.Id == id && o.Available) || HudRegistry.Tools.Any(t => t.Id == id);

        /// <summary>Opens a part's door: the lens with that id, else the tool or manager.</summary>
        static void OpenDoor(string id)
        {
            HudOverlay lens = HudRegistry.Overlays.FirstOrDefault(o => o.Id == id);
            if (lens != null && lens.Available)
            {
                lens.Show(true);
                return;
            }

            HudRegistry.Tools.FirstOrDefault(t => t.Id == id)?.Toggle();
        }
    }
}
