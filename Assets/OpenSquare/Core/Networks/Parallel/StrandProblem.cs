using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Networks.Parallel
{
    /// <summary>Why a strand, a drawn path or a template cannot be laid (#1185).</summary>
    public enum StrandProblemKind : byte
    {
        None,

        /// <summary>No path was drawn.</summary>
        NoPath,

        /// <summary>The path has more than <see cref="ParallelLayout.MaxGuidePieces"/> pieces.</summary>
        TooManyPieces,

        /// <summary>The path is longer than <see cref="ParallelLayout.MaxGuideLength"/>.</summary>
        PathTooLong,

        /// <summary>There is no template.</summary>
        NoTemplate,

        /// <summary>The template has more than <see cref="ParallelLayout.MaxStrands"/> strands.</summary>
        TooManyStrands,

        /// <summary>A strand of the template is missing (null).</summary>
        MissingStrand,

        /// <summary>The catalogue's own reason, already in the player's language (an unknown preset, a rail network not built yet).</summary>
        Catalogue,

        /// <summary>The catalogue gave no reason for a preset it cannot find.</summary>
        UnknownPreset,

        /// <summary>The strand is further from the path than <see cref="ParallelLayout.MaxOffset"/>.</summary>
        TooFar,

        /// <summary>A prop row's spacing is under the least.</summary>
        PropSpacing,

        /// <summary>A line's spans are under <see cref="ParallelLayout.MinSpan"/>.</summary>
        LineSpan,

        /// <summary>The inner edge reaches past the centre of a bend.</summary>
        BendTooTight,

        /// <summary>The offset path folds on itself in a bend.</summary>
        BendFolds,

        /// <summary>The strand overlaps an earlier one.</summary>
        Overlap,
    }

    /// <summary>
    /// A problem and the values its sentence needs, kept apart from the words
    /// (#1185): the layout stays pure and deterministic, and the sentence is
    /// translated where it is shown, by <see cref="StrandProblemText"/>.
    /// </summary>
    public readonly struct StrandProblem
    {
        public readonly StrandProblemKind Kind;

        /// <summary>Catalogue: the text. UnknownPreset: the preset's id.</summary>
        public readonly string Text;

        /// <summary>A count (pieces, strands) or a strand's number, counted from 1.</summary>
        public readonly int Count;

        /// <summary>Metres: the offset (TooFar), the radius (BendTooTight), the overlap (Overlap).</summary>
        public readonly double Metres;

        /// <summary>Metres: the room the strand needs (BendTooTight).</summary>
        public readonly double NeededMetres;

        public StrandProblem(StrandProblemKind kind, string text = null, int count = 0, double metres = 0.0, double neededMetres = 0.0)
        {
            Kind = kind;
            Text = text;
            Count = count;
            Metres = metres;
            NeededMetres = neededMetres;
        }

        public bool IsNone => Kind == StrandProblemKind.None;

        public static StrandProblem None => default;
    }

    /// <summary>
    /// The player's words for a <see cref="StrandProblem"/> (#1185), translated
    /// when called, with every measure through <see cref="DisplayUnits"/> and
    /// every number a placeholder. Main thread only, as <see cref="Translations"/>.
    /// </summary>
    public static class StrandProblemText
    {
        /// <summary>The sentence, or null when there is no problem.</summary>
        public static string Sentence(in StrandProblem p)
        {
            switch (p.Kind)
            {
                case StrandProblemKind.None:
                    return null;
                case StrandProblemKind.NoPath:
                    return Translations.T("there is no path");
                case StrandProblemKind.TooManyPieces:
                    // TRANSLATORS: why a parallel build is refused; {0} is the most pieces a drawn path may have.
                    return Translations.N(p.Count, "a path has at most {0} piece", "a path has at most {0} pieces");
                case StrandProblemKind.PathTooLong:
                    // TRANSLATORS: why a parallel build is refused; {0} is the longest a drawn path may be (a length).
                    return Translations.T("a path is at most {0} long", DisplayUnits.Length(p.Metres));
                case StrandProblemKind.NoTemplate:
                    return Translations.T("there is no template");
                case StrandProblemKind.TooManyStrands:
                    // TRANSLATORS: why a parallel build is refused; {0} is the most strands a template may have.
                    return Translations.N(p.Count, "a template has at most {0} strand", "a template has at most {0} strands");
                case StrandProblemKind.MissingStrand:
                    return Translations.T("a strand is missing");
                case StrandProblemKind.Catalogue:
                    return p.Text;
                case StrandProblemKind.UnknownPreset:
                    // TRANSLATORS: why a parallel strand is refused; {0} is the id of a preset the game does not know.
                    return Translations.T("unknown preset '{0}'", p.Text);
                case StrandProblemKind.TooFar:
                    // TRANSLATORS: why a parallel strand is refused; {0} is how far it is from the drawn path, {1} the furthest allowed (lengths).
                    return Translations.T("{0} from the path, beyond the {1} limit", DisplayUnits.Height(p.Metres), DisplayUnits.Height(p.NeededMetres));
                case StrandProblemKind.PropSpacing:
                    // TRANSLATORS: why a parallel strand is refused; {0} is the least spacing between props (a length).
                    return Translations.T("a row of props needs a spacing of at least {0}", DisplayUnits.Height(p.Metres));
                case StrandProblemKind.LineSpan:
                    // TRANSLATORS: why a parallel strand is refused; {0} is the shortest span between a line's poles (a length).
                    return Translations.T("a line needs spans of at least {0}", DisplayUnits.Height(p.Metres));
                case StrandProblemKind.BendTooTight:
                    // TRANSLATORS: why a parallel strand is refused; {0} is the radius of the tightest bend in the path, {1} the room the strand needs from the bend's centre (lengths).
                    return Translations.T("the bend is too tight for this offset: radius {0}, the strand needs over {1}", DisplayUnits.Height(p.Metres), DisplayUnits.Height(p.NeededMetres));
                case StrandProblemKind.BendFolds:
                    return Translations.T("the bend is too tight for this offset");
                case StrandProblemKind.Overlap:
                    // TRANSLATORS: why a parallel strand is refused; {0} is the number of the strand it overlaps, {1} by how much (a length).
                    return Translations.T("overlaps strand {0} by {1}", p.Count, DisplayUnits.Height(p.Metres));
                default:
                    return Translations.T("the strand cannot be laid");
            }
        }
    }
}
