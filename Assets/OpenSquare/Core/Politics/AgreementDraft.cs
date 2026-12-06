using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// Terms being drawn up in the Politics manager before they are proposed
    /// (issue #488): what a partner may be asked for, where the terms start
    /// (the partner's own first word, so a first proposal is never refused out
    /// of hand) and the steps of the − and + buttons. Unity-free, so it is
    /// tested in .NET (<c>AgreementDraftTests</c>); the proposal itself is
    /// <c>NegotiateAgreementCommand</c>, as the console's.
    /// </summary>
    public static class AgreementDraft
    {
        /// <summary>The term a draft starts with, months.</summary>
        public const int StartMonths = 24;

        /// <summary>One step of the term, months.</summary>
        public const int MonthStep = 6;

        /// <summary>One step of a share, thousandths (1 %).</summary>
        public const int ShareStepPermille = 10;

        /// <summary>One step of a price is this share of it, thousandths (5 %), and at least one whole money unit.</summary>
        public const int PriceStepPermille = 50;

        static readonly AgreementKind[] s_Neighbour = { AgreementKind.WasteDisposal, AgreementKind.SharedTransit, AgreementKind.EmergencyCover, AgreementKind.CostSharing };
        static readonly AgreementKind[] s_Region = { AgreementKind.RegionalFunding };

        /// <summary>The kinds of agreement <paramref name="partner"/> may be asked for: the region only co-funds; a neighbour anything else.</summary>
        public static IReadOnlyList<AgreementKind> KindsWith(byte partner) => partner == AgreementBook.Region ? s_Region : s_Neighbour;

        /// <summary>Whether either side may give the service (waste and emergency cover); otherwise only the city does.</summary>
        public static bool HasSide(AgreementKind kind) => !Agreements.CityOnly(kind);

        /// <summary>
        /// Terms to start from: the partner's opening figure, the most it
        /// would sign for (waste, ceilings), <see cref="StartMonths"/>, and
        /// road construction for a share of building.
        /// </summary>
        public static AgreementTerms Start(AgreementBook book, in AgreementPartner partner, AgreementKind kind, AgreementSide side, int cityPopulation, long month)
        {
            var t = new AgreementTerms
            {
                Kind = kind,
                Partner = partner.Number,
                Side = HasSide(kind) ? side : AgreementSide.CityProvides,
                Months = StartMonths,
                Tag = Agreements.IsFunding(kind) ? Agreements.Tags[0] : null,
            };
            if (book == null) return t;
            if (Agreements.HasQuantity(kind)) t.Quantity = book.MaxQuantity(kind, t.Side, partner, cityPopulation, month);
            return Agreements.WithFigure(t, book.Opening(t, partner, cityPopulation));
        }

        /// <summary>One step of the figure: 1 % of a share, or 5 % of a price (at least a whole money unit, 100 cents).</summary>
        public static long FigureStep(in AgreementTerms t)
        {
            if (Agreements.IsShare(t.Kind)) return ShareStepPermille;
            long step = Math.Max(0, t.PriceCents) * PriceStepPermille / 1000 / 100 * 100;
            return Math.Max(100, step);
        }

        /// <summary>The figure moved by <paramref name="steps"/> steps, never below one step (a share at most 100 %).</summary>
        public static AgreementTerms MoveFigure(AgreementTerms t, int steps)
        {
            long step = FigureStep(t);
            long figure = Math.Max(step, Agreements.Figure(t) + steps * step);
            return Agreements.WithFigure(t, figure);
        }

        /// <summary>The term moved by <paramref name="steps"/> steps, within <see cref="Agreements.MinMonths"/> and <see cref="Agreements.MaxMonths"/>.</summary>
        public static AgreementTerms MoveMonths(AgreementTerms t, int steps)
        {
            t.Months = Math.Max(Agreements.MinMonths, Math.Min(Agreements.MaxMonths, t.Months + steps * MonthStep));
            return t;
        }

        /// <summary>One step of the quantity: a tenth of the most the partner signs for, at least 1.</summary>
        public static long QuantityStep(long most) => Math.Max(1, most / 10);

        /// <summary>The quantity moved by <paramref name="steps"/> steps of <see cref="QuantityStep"/>, from one step up to <paramref name="most"/> (when there is a most).</summary>
        public static AgreementTerms MoveQuantity(AgreementTerms t, int steps, long most)
        {
            if (!Agreements.HasQuantity(t.Kind)) return t;
            long step = QuantityStep(most);
            long q = Math.Max(step, t.Quantity + steps * step);
            if (most > 0) q = Math.Min(most, q);
            t.Quantity = q;
            return t;
        }
    }
}
