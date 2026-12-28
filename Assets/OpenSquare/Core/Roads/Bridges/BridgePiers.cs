using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What a pier has to carry and leave free, metres.</summary>
    public readonly struct PierBrief
    {
        /// <summary>Half the deck's width.</summary>
        public readonly float HalfWidth;

        /// <summary>From the ground, or the bed, to the deck's underside.</summary>
        public readonly float Height;

        /// <summary>Half the pier's thickness along the road.</summary>
        public readonly float HalfAlong;

        /// <summary>For a portal: half the width it leaves free between its columns; 0: as its deck needs.</summary>
        public readonly float Clear;

        /// <summary>For a wall: as wide as the whole deck, one with it (a rigid frame's leg).</summary>
        public readonly bool Whole;

        /// <summary>For a steel tower: only two legs and what joins them, half of a tower that a short span stands on (<see cref="BridgeRules.IsTowerSpan"/>).</summary>
        public readonly bool Bent;

        public PierBrief(float halfWidth, float height, float halfAlong, float clear = 0f, bool whole = false, bool bent = false)
        {
            Whole = whole;
            Bent = bent;
            HalfWidth = halfWidth;
            Height = height;
            HalfAlong = halfAlong;
            Clear = clear;
        }
    }

    /// <summary>
    /// One solid piece of a pier: between two level rectangles, so it may lean and taper. X is across the road, Y up from
    /// the ground, Z along the road; the halves are across and along.
    /// </summary>
    public readonly struct PierPart
    {
        public readonly Vector3 Bottom, Top;
        public readonly Vector2 BottomHalf, TopHalf;

        public PierPart(Vector3 bottom, Vector2 bottomHalf, Vector3 top, Vector2 topHalf)
        {
            Bottom = bottom;
            Top = top;
            BottomHalf = bottomHalf;
            TopHalf = topHalf;
        }

        /// <summary>The piece as far as it is built up to <paramref name="height"/> over the ground, which is over its bottom.</summary>
        public PierPart UpTo(float height)
        {
            if (Top.Y <= height) return this;
            float u = (height - Bottom.Y) / Math.Max(1e-3f, Top.Y - Bottom.Y);
            return new PierPart(Bottom, BottomHalf, Vector3.Lerp(Bottom, Top, u), Vector2.Lerp(BottomHalf, TopHalf, u));
        }

        /// <summary>An upright block of one size from <paramref name="from"/> to <paramref name="to"/>.</summary>
        public static PierPart Block(float x, float halfAcross, float halfAlong, float from, float to) =>
            new PierPart(new Vector3(x, from, 0f), new Vector2(halfAcross, halfAlong), new Vector3(x, to, 0f), new Vector2(halfAcross, halfAlong));
    }

    /// <summary>A square brace between two points of a pier, as <see cref="PierPart"/> places them.</summary>
    public readonly struct PierBrace
    {
        public readonly Vector3 A, B;
        public readonly float Half;

        public PierBrace(Vector3 a, Vector3 b, float half)
        {
            A = a;
            B = b;
            Half = half;
        }
    }

    /// <summary>The solid pieces and braces of one pier.</summary>
    public sealed class PierShape
    {
        public readonly List<PierPart> Parts = new List<PierPart>();
        public readonly List<PierBrace> Braces = new List<PierBrace>();

        public void Clear()
        {
            Parts.Clear();
            Braces.Clear();
        }
    }

    /// <summary>Where one foot of a pier meets the ground: how far right of the road's middle, and its halves across and along.</summary>
    public readonly struct PierFoot
    {
        public readonly float Across, Along, HalfAcross, HalfAlong;

        public PierFoot(float across, float along, float halfAcross, float halfAlong)
        {
            Across = across;
            Along = along;
            HalfAcross = halfAcross;
            HalfAlong = halfAlong;
        }
    }

    /// <summary>
    /// The forms of a pier (#1765, <see cref="BridgePierForm"/>): for each, one function that builds its solid pieces, from
    /// which it is drawn (<c>RoadMeshBuilder</c>), stands in the way (<see cref="Feet"/>) and gets its foundation
    /// (<see cref="Foundation"/>). A new form is an entry of the enum and one of these functions. Sizes are proportions for
    /// how it looks and what it covers, not a check of what it carries. Pure arithmetic: the same on every machine.
    /// </summary>
    public static class BridgePiers
    {
        /// <summary>A form's word in the console, in ids and in its glyph's name (<c>os-pier-*</c>).</summary>
        public static string Word(BridgePierForm form) => form switch
        {
            BridgePierForm.Wall => "wall",
            BridgePierForm.TwinColumn => "twin-column",
            BridgePierForm.Hammerhead => "hammerhead",
            BridgePierForm.V => "v",
            BridgePierForm.Y => "y",
            BridgePierForm.Portal => "portal",
            BridgePierForm.Tapered => "tapered",
            BridgePierForm.SteelTower => "steel-tower",
            BridgePierForm.TimberBent => "timber-bent",
            _ => "auto",
        };

        /// <summary>A deck wider than this on each side of its middle stands on two columns where no form is asked for, metres.</summary>
        public const float WideHalf = 9f;

        /// <summary>How far under the deck a pier's head reaches, as a share of the deck's half width: under its outer beams.</summary>
        public const float HeadShare = 0.85f;

        /// <summary>The form a pier has: the one asked for, else its design's, else a wall, or two columns under a wide deck.</summary>
        public static BridgePierForm Resolve(BridgePierForm asked, BridgeFormSpec design, float halfWidth)
        {
            if (asked != BridgePierForm.Auto) return asked;
            if (design != null && design.Pier != BridgePierForm.Auto) return design.Pier;
            return halfWidth > WideHalf ? BridgePierForm.TwinColumn : BridgePierForm.Wall;
        }

        /// <summary>
        /// The spans that meet <paramref name="along"/> metres along the road: <paramref name="span"/>, the later, whose pier
        /// stands there, and <paramref name="other"/>, the earlier; the same twice at an end of the bridge. False where none does.
        /// </summary>
        public static bool SpansAt(IReadOnlyList<BridgeSpan> spans, float along, out BridgeSpan span, out BridgeSpan other)
        {
            int after = -1, before = -1;
            for (int i = 0; i < spans.Count; i++)
            {
                if (Math.Abs(spans[i].From - along) < 0.05f) after = i;
                if (Math.Abs(spans[i].To - along) < 0.05f) before = i;
            }

            span = after >= 0 ? spans[after] : before >= 0 ? spans[before] : default;
            other = before >= 0 ? spans[before] : span;
            return after >= 0 || before >= 0;
        }

        /// <summary>How deep the decks that meet over a pier are there, metres: the deeper of the two (the same span twice at a bridge's end).</summary>
        public static float DepthOver(in BridgeSpan span, in BridgeSpan other, BridgeRules rules) =>
            Math.Max(rules.DepthOverPier(span.Type, span.Length, span.Form), rules.DepthOverPier(other.Type, other.Length, other.Form));

        /// <summary>Half the thickness along the road of the pier beside a span that opens, at least, metres.</summary>
        public const float MovableHalf = 1.6f;

        /// <summary>
        /// Half a pier's thickness along the road, metres; the pier beside a span that opens, which holds its hinge or
        /// machinery, is thicker, and so is one beside a long span of any but the families' first designs.
        /// </summary>
        public static float HalfAlong(in BridgeSpan span, in BridgeSpan other, BridgeRules rules)
        {
            float opens = Math.Max(span.Type.IsMovable() ? span.Length : 0f, other.Type.IsMovable() ? other.Length : 0f);
            if (opens > 0f) return Math.Max(MovableHalf, 0.03f * opens);
            float usual = rules.PierMargin * 0.4f;
            return span.Form == BridgeForm.Standard && other.Form == BridgeForm.Standard ? usual : Math.Max(usual, Math.Min(4f, 0.01f * Math.Max(span.Length, other.Length)));
        }

        /// <summary>
        /// The ordinary pier where <paramref name="span"/> meets <paramref name="other"/>, with its deck
        /// <paramref name="above"/> metres over the ground: its form (<paramref name="span"/> is the later of the two, whose
        /// pier it is) and what it carries: as wide a head as the two designs need (<see cref="Seat"/>), a leg that is one
        /// with a rigid frame on either side, and half a tower where one of them is a trestle's short span
        /// (<paramref name="tower"/>, <see cref="TowerAt"/>). Drawing, clearances and foundations all ask here.
        /// </summary>
        public static BridgePierForm Between(in BridgeSpan span, in BridgeSpan other, float halfWidth, float above, BridgeRules rules, out PierBrief brief, bool tower = false)
        {
            BridgeFormSpec design = rules.FormOf(span.Type, span.Form), next = rules.FormOf(other.Type, other.Form);
            bool frame = design.Form == BridgeForm.RigidFrame || next.Form == BridgeForm.RigidFrame;
            BridgePierForm form = Resolve(span.Pier, next.Form == BridgeForm.RigidFrame ? next : design, Math.Max(design.HalfOf(halfWidth), next.HalfOf(halfWidth)));
            float over = DepthOver(span, other, rules);
            brief = frame && form == BridgePierForm.Wall
                ? new PierBrief(Math.Max(0.5f, halfWidth - 0.4f), above - over, Math.Max(0.3f, 0.5f * over), whole: true)
                : new PierBrief(Math.Max(Seat(design, halfWidth), Seat(next, halfWidth)), above - over, HalfAlong(span, other, rules), bent: tower && form == BridgePierForm.SteelTower);
            return form;
        }

        /// <summary>Whether a short span over a trestle's tower (<see cref="BridgeRules.IsTowerSpan"/>) starts or ends <paramref name="along"/> metres along the road.</summary>
        public static bool TowerAt(IReadOnlyList<BridgeSpan> spans, float along)
        {
            for (int i = 1; i < spans.Count - 1; i++)
            {
                if ((Math.Abs(spans[i].From - along) < 0.05f || Math.Abs(spans[i].To - along) < 0.05f) && BridgeRules.IsTowerSpan(spans, i)) return true;
            }

            return false;
        }

        /// <summary>The radius of the round pier in the middle of a span that swings, metres, by half the deck's width: what is drawn and what nothing may stand in.</summary>
        public static float PivotRadius(float halfWidth) => Math.Max(2.5f, 0.75f * halfWidth);

        /// <summary>Half the depth of an arch's ribs, metres: by its span, so a long arch is not a wire and a short one not a wall; 0 for any other span.</summary>
        public static float ArchRibHalf(in BridgeSpan span) => span.Type == BridgeType.Arch ? Clamp(span.Length / 130f, 0.4f, 2.5f) : 0f;

        /// <summary>How far under the road an arch under the deck springs, metres; 0 for any other span.</summary>
        public static float SpringingDepth(in BridgeSpan span, BridgeRules rules) =>
            span.Type == BridgeType.Arch && !span.Above ? BridgeArchShape.Under(rules.FormOf(BridgeType.Arch, span.Form), span.Length, false, 1f) : 0f;

        /// <summary>Half of what an arch under the deck is thick, upright, where it springs: the block there goes by it; 0 for any other span.</summary>
        static float SpringingHalf(in BridgeSpan span, BridgeRules rules)
        {
            if (span.Type != BridgeType.Arch || span.Above || span.Form == BridgeForm.Standard) return ArchRibHalf(span);
            BridgeFormSpec spec = rules.FormOf(BridgeType.Arch, span.Form);
            return Math.Min(4f, 0.5f * BridgeArchShape.RibHeightAt(spec, span.Length, spec.RiseAt(span.Length), 1f));
        }

        /// <summary>Whether a span is a vault of masonry under the road, which stands on masonry piers of its own.</summary>
        public static bool IsVault(in BridgeSpan span) => span.Type == BridgeType.Arch && !span.Above && BridgeArchShape.IsVault(span.Form);

        /// <summary>
        /// The block an arch under the deck springs from, up to <paramref name="under"/> metres under the road; false where
        /// neither span is one. A vault's is its masonry pier, as wide as the walls over it and wider towards the ground, which
        /// is <paramref name="above"/> metres under the road.
        /// </summary>
        public static bool ArchBlock(in BridgeSpan span, in BridgeSpan other, float halfWidth, BridgeRules rules, out PierFoot foot, out float under, float above = 0f)
        {
            if (IsVault(span) || IsVault(other))
            {
                under = Math.Min(IsVault(span) ? SpringingDepth(span, rules) : float.MaxValue, IsVault(other) ? SpringingDepth(other, rules) : float.MaxValue);
                float half = Math.Max(IsVault(span) ? BridgeArchShape.VaultPierHalf(span.Form, span.Length) : 0f, IsVault(other) ? BridgeArchShape.VaultPierHalf(other.Form, other.Length) : 0f);
                float wider = Math.Max(0f, above - under) * BridgeArchShape.PierBatter;
                foot = new PierFoot(0f, 0f, halfWidth + BridgeArchShape.MasonryOut + Math.Min(1f, wider), Math.Min(Math.Max(half, BridgeArchShape.PierFootMost), half + wider));
                return true;
            }

            float springing = Math.Max(SpringingDepth(span, rules), SpringingDepth(other, rules)), rib = Math.Max(SpringingHalf(span, rules), SpringingHalf(other, rules));
            foot = new PierFoot(0f, 0f, halfWidth * 0.6f + rib * 1.5f, rib * 2f);
            under = springing - rib;
            return springing > 0f;
        }

        /// <summary>Concrete boxes side by side under a deck: one under each 16 m of its width.</summary>
        public static int Boxes(float halfWidth) => Math.Max(1, (int)Math.Ceiling(halfWidth / 8f - 1e-3f));

        /// <summary>Half the width of a box's underside, as a share of half the deck it carries.</summary>
        public const float BoxFoot = 0.45f;

        /// <summary>
        /// Half the width a pier's head is made for, as the half width of a deck (<see cref="PierBrief.HalfWidth"/>): the
        /// deck's own, less under a concrete box, whose underside is narrower, and more under trusses or girders beside the deck.
        /// </summary>
        public static float Seat(BridgeFormSpec design, float halfWidth)
        {
            switch (design.Form)
            {
                case BridgeForm.BoxGirder:
                case BridgeForm.CantileverBox:
                case BridgeForm.SegmentalBox:
                    int boxes = Boxes(halfWidth);
                    return ((boxes - 1f + BoxFoot) * halfWidth / boxes + 0.3f) / HeadShare;
                case BridgeForm.CantileverTruss:
                    return (halfWidth + 2.2f) / HeadShare;
                case BridgeForm.PanelBridge:
                    return (halfWidth + 1.4f) / HeadShare;
                case BridgeForm.PonyTruss:
                case BridgeForm.ThroughTruss:
                case BridgeForm.GlulamTruss:
                case BridgeForm.CoveredBridge:
                case BridgeForm.DoubleDeckTruss:
                case BridgeForm.HalfThroughGirder:
                    return (halfWidth + 1f) / HeadShare;
                default:
                    return design.HalfOf(halfWidth);
            }
        }

        /// <summary>The pieces of a pier, from the ground (0) to the deck's underside.</summary>
        public static void Shape(BridgePierForm form, in PierBrief b, PierShape into)
        {
            into.Clear();
            if (b.Height <= 0f) return;
            switch (form)
            {
                case BridgePierForm.TwinColumn:
                    TwinColumn(b, into);
                    break;
                case BridgePierForm.Hammerhead:
                    Hammerhead(b, into);
                    break;
                case BridgePierForm.V:
                    Arms(b, into, 0.2f);
                    break;
                case BridgePierForm.Y:
                    Arms(b, into, 0.55f);
                    break;
                case BridgePierForm.Portal:
                    Portal(b, into);
                    break;
                case BridgePierForm.Tapered:
                    Tapered(b, into);
                    break;
                case BridgePierForm.SteelTower:
                    SteelTower(b, into);
                    break;
                case BridgePierForm.TimberBent:
                    TimberBent(b, into);
                    break;
                default:
                    Wall(b, into);
                    break;
            }
        }

        /// <summary>Where a pier meets the ground: what building under the bridge and roads there must keep clear of.</summary>
        public static void Feet(BridgePierForm form, in PierBrief b, List<PierFoot> into)
        {
            into.Clear();
            var shape = new PierShape();
            Shape(form, b, shape);
            foreach (PierPart p in shape.Parts)
            {
                if (p.Bottom.Y <= 1e-3f) into.Add(new PierFoot(p.Bottom.X, p.Bottom.Z, p.BottomHalf.X, p.BottomHalf.Y));
            }
        }

        /// <summary>
        /// What of a pier nothing may stand or pass in: its <see cref="Feet"/>, as one block where braces close the room
        /// between them (a steel tower, a timber bent).
        /// </summary>
        public static void Solids(BridgePierForm form, in PierBrief b, List<PierFoot> into)
        {
            Feet(form, b, into);
            if (into.Count < 2 || (form != BridgePierForm.SteelTower && form != BridgePierForm.TimberBent)) return;
            float across = 0f, along = 0f;
            foreach (PierFoot f in into)
            {
                across = Math.Max(across, Math.Abs(f.Across) + f.HalfAcross);
                along = Math.Max(along, Math.Abs(f.Along) + f.HalfAlong);
            }

            into.Clear();
            into.Add(new PierFoot(0f, 0f, across, along));
        }

        /// <summary>
        /// The foundation of a pier: <paramref name="plain"/> (<see cref="BridgeFoundations.Size(BridgeSupport, float, float, BridgeStand, bool, bool)"/>),
        /// which a wall and two columns have, made as large as the feet of the other forms and a metre round them.
        /// </summary>
        public static BridgeFoundationSize Foundation(BridgePierForm form, in PierBrief b, BridgeFoundationSize plain)
        {
            if (form == BridgePierForm.Auto || form == BridgePierForm.Wall || form == BridgePierForm.TwinColumn) return plain;
            var feet = new List<PierFoot>();
            Feet(form, b, feet);
            float across = 0f, along = 0f;
            foreach (PierFoot f in feet)
            {
                across = Math.Max(across, Math.Abs(f.Across) + f.HalfAcross);
                along = Math.Max(along, Math.Abs(f.Along) + f.HalfAlong);
            }

            return new BridgeFoundationSize(Math.Max(plain.Across, 2f * across + 2f), Math.Max(plain.Along, 2f * along + 2f), plain.Depth);
        }

        // ------------------------------------------------------------------ the forms

        /// <summary>The head under the deck: how deep, no more than a share of a low pier.</summary>
        static float HeadDepth(in PierBrief b, float full) => Math.Min(full, 0.4f * b.Height);

        static void Wall(in PierBrief b, PierShape into)
        {
            if (b.Whole)
            {
                // A frame's leg: as thick at the top as the frame's corner asks, thinner at its foot.
                into.Parts.Add(new PierPart(Vector3.Zero, new Vector2(b.HalfWidth, 0.6f * b.HalfAlong), new Vector3(0f, b.Height, 0f), new Vector2(b.HalfWidth, b.HalfAlong)));
                return;
            }

            float shaft = 0.6f * b.HalfWidth, head = HeadShare * b.HalfWidth, under = b.Height - HeadDepth(b, Math.Max(0.8f, head - shaft));
            into.Parts.Add(PierPart.Block(0f, shaft, b.HalfAlong, 0f, under));
            into.Parts.Add(new PierPart(new Vector3(0f, under, 0f), new Vector2(shaft, b.HalfAlong), new Vector3(0f, b.Height, 0f), new Vector2(head, b.HalfAlong)));
        }

        static void TwinColumn(in PierBrief b, PierShape into)
        {
            float under = b.Height - HeadDepth(b, 1.6f);
            foreach (float side in new[] { -1f, 1f }) into.Parts.Add(PierPart.Block(side * 0.55f * b.HalfWidth, Math.Min(1.25f, 0.25f * b.HalfWidth), b.HalfAlong, 0f, under));
            into.Parts.Add(PierPart.Block(0f, HeadShare * b.HalfWidth, 1.2f * b.HalfAlong, under, b.Height));
        }

        static void Hammerhead(in PierBrief b, PierShape into)
        {
            float shaft = Clamp(0.22f * b.HalfWidth, 0.6f, 3f), head = HeadShare * b.HalfWidth;
            float depth = HeadDepth(b, Math.Max(1.2f, 0.45f * (head - shaft))), lip = 0.35f * depth;
            into.Parts.Add(PierPart.Block(0f, shaft, b.HalfAlong, 0f, b.Height - depth));
            into.Parts.Add(new PierPart(new Vector3(0f, b.Height - depth, 0f), new Vector2(shaft, b.HalfAlong), new Vector3(0f, b.Height - lip, 0f), new Vector2(head, b.HalfAlong)));
            into.Parts.Add(PierPart.Block(0f, head, b.HalfAlong, b.Height - lip, b.Height));
        }

        /// <summary>Two arms leaning apart over one stem, which takes at least <paramref name="stemShare"/> of the height: a V's is only its foot.</summary>
        static void Arms(in PierBrief b, PierShape into, float stemShare)
        {
            float head = HeadShare * b.HalfWidth, arm = Clamp(0.14f * b.HalfWidth, 0.4f, 1.6f), foot = 1.6f * arm;
            float top = b.Height - HeadDepth(b, 0.8f), stem = Math.Max(stemShare * b.Height, top - 1.6f * head);
            into.Parts.Add(PierPart.Block(0f, foot, b.HalfAlong, 0f, stem));
            foreach (float side in new[] { -1f, 1f })
            {
                into.Parts.Add(new PierPart(new Vector3(side * (foot - arm), stem, 0f), new Vector2(arm, b.HalfAlong),
                    new Vector3(side * (head - arm), top, 0f), new Vector2(arm, b.HalfAlong)));
            }

            into.Parts.Add(PierPart.Block(0f, head, b.HalfAlong, top, b.Height));
        }

        static void Portal(in PierBrief b, PierShape into)
        {
            float clear = b.Clear > 0f ? b.Clear : 0.7f * b.HalfWidth, column = Clamp(0.12f * clear, 0.6f, 2f);
            float under = b.Height - HeadDepth(b, Math.Max(1.2f, 0.2f * clear)), reach = Math.Max(HeadShare * b.HalfWidth, clear + 2f * column);
            foreach (float side in new[] { -1f, 1f }) into.Parts.Add(PierPart.Block(side * (clear + column), column, b.HalfAlong, 0f, under));
            into.Parts.Add(PierPart.Block(0f, reach, 1.2f * b.HalfAlong, under, b.Height));
        }

        static void Tapered(in PierBrief b, PierShape into)
        {
            float top = 0.45f * b.HalfWidth, spread = b.Height / 40f, head = HeadShare * b.HalfWidth, under = b.Height - HeadDepth(b, Math.Max(1f, head - top));
            into.Parts.Add(new PierPart(Vector3.Zero, new Vector2(top + spread, b.HalfAlong + spread), new Vector3(0f, under, 0f), new Vector2(top, b.HalfAlong)));
            into.Parts.Add(new PierPart(new Vector3(0f, under, 0f), new Vector2(top, b.HalfAlong), new Vector3(0f, b.Height, 0f), new Vector2(head, b.HalfAlong)));
        }

        /// <summary>Four legs leaning in, level struts at every storey and crossed braces between them on all four faces.</summary>
        static void SteelTower(in PierBrief b, PierShape into)
        {
            float cap = HeadDepth(b, 0.8f), under = b.Height - cap, leg = Clamp(0.15f + b.Height / 250f, 0.2f, 0.5f);
            float across = 0.6f * b.HalfWidth, along = Math.Max(1f, b.HalfAlong), outAcross = across + under / 8f, outAlong = along + under / 16f;
            Vector3 Corner(float sx, float sz, float y)
            {
                float down = 1f - y / Math.Max(0.01f, under);
                return new Vector3(sx * (across + (outAcross - across) * down), y, sz * (along + (outAlong - along) * down));
            }

            if (b.Bent)
            {
                Bent(b, into, leg, across, outAcross, under);
                return;
            }

            var corners = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) };
            foreach ((float sx, float sz) in corners) into.Parts.Add(new PierPart(Corner(sx, sz, 0f), new Vector2(leg, leg), Corner(sx, sz, under), new Vector2(leg, leg)));
            into.Parts.Add(PierPart.Block(0f, HeadShare * b.HalfWidth, along + leg, under, b.Height));
            int storeys = Math.Max(1, (int)Math.Round(under / 9f));
            for (int k = 0; k < storeys; k++)
            {
                float y0 = under * k / storeys, y1 = under * (k + 1) / storeys;
                for (int c = 0; c < 4; c++)
                {
                    (float ax, float az) = corners[c];
                    (float bx, float bz) = corners[(c + 1) % 4];
                    if (k > 0) into.Braces.Add(new PierBrace(Corner(ax, az, y0), Corner(bx, bz, y0), 0.6f * leg));
                    into.Braces.Add(new PierBrace(Corner(ax, az, y0), Corner(bx, bz, y1), 0.45f * leg));
                    into.Braces.Add(new PierBrace(Corner(bx, bz, y0), Corner(ax, az, y1), 0.45f * leg));
                }
            }
        }

        /// <summary>One of a tower's two halves: two legs leaning in, a cap, struts and crossed braces between them.</summary>
        static void Bent(in PierBrief b, PierShape into, float leg, float across, float outAcross, float under)
        {
            Vector3 Leg(float side, float y) => new Vector3(side * (outAcross + (across - outAcross) * y / Math.Max(0.01f, under)), y, 0f);
            foreach (float side in new[] { -1f, 1f }) into.Parts.Add(new PierPart(Leg(side, 0f), new Vector2(leg, leg), Leg(side, under), new Vector2(leg, leg)));
            into.Parts.Add(PierPart.Block(0f, HeadShare * b.HalfWidth, 1.5f * leg, under, b.Height));
            int storeys = Math.Max(1, (int)Math.Round(under / 9f));
            for (int k = 0; k < storeys; k++)
            {
                float y0 = under * k / storeys, y1 = under * (k + 1) / storeys;
                if (k > 0) into.Braces.Add(new PierBrace(Leg(-1f, y0), Leg(1f, y0), 0.6f * leg));
                into.Braces.Add(new PierBrace(Leg(-1f, y0), Leg(1f, y1), 0.45f * leg));
                into.Braces.Add(new PierBrace(Leg(1f, y0), Leg(-1f, y1), 0.45f * leg));
            }
        }

        /// <summary>A row of posts under a cap, the outer two leaning out, with crossed braces in every storey.</summary>
        static void TimberBent(in PierBrief b, PierShape into)
        {
            const float post = 0.17f;
            float cap = HeadDepth(b, 0.4f), under = b.Height - cap, reach = 0.75f * b.HalfWidth, lean = under / 6f;
            int posts = Math.Max(4, 2 * (int)Math.Ceiling(reach / 2.5f));
            for (int i = 0; i < posts; i++)
            {
                float x = -reach + 2f * reach * i / (posts - 1), foot = i == 0 ? x - lean : i == posts - 1 ? x + lean : x;
                into.Parts.Add(new PierPart(new Vector3(foot, 0f, 0f), new Vector2(post, post), new Vector3(x, under, 0f), new Vector2(post, post)));
            }

            into.Parts.Add(PierPart.Block(0f, HeadShare * b.HalfWidth, 1.2f * post, under, b.Height));
            int storeys = Math.Max(1, (int)Math.Round(under / 5f));
            for (int k = 0; k < storeys; k++)
            {
                float y0 = under * k / storeys, y1 = under * (k + 1) / storeys;
                float x0 = reach + lean * (1f - y0 / Math.Max(0.01f, under)), x1 = reach + lean * (1f - y1 / Math.Max(0.01f, under));
                if (k > 0) into.Braces.Add(new PierBrace(new Vector3(-x0, y0, 0f), new Vector3(x0, y0, 0f), 0.1f));
                into.Braces.Add(new PierBrace(new Vector3(-x0, y0, 1.5f * post), new Vector3(x1, y1, 1.5f * post), 0.07f));
                into.Braces.Add(new PierBrace(new Vector3(x0, y0, -1.5f * post), new Vector3(-x1, y1, -1.5f * post), 0.07f));
            }
        }

        static float Clamp(float x, float least, float most) => Math.Max(least, Math.Min(most, x));
    }
}
