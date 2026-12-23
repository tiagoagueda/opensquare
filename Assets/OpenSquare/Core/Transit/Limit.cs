using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a check says about a value (#1383): within the preferred value, past it (a warning), or past the limit (refused).</summary>
    public enum LimitVerdict : byte
    {
        /// <summary>Within the preferred value: nothing to say.</summary>
        Ok,
        /// <summary>Past the preferred value but within the limit: allowed, with a warning (drawn amber).</summary>
        Warn,
        /// <summary>Past the limit: refused (drawn red).</summary>
        Refuse,
    }

    /// <summary>Which way a <see cref="Limit"/> points.</summary>
    public enum LimitSense : byte
    {
        /// <summary>The value must be at least the limit: a radius, a width, a warning time.</summary>
        AtLeast,
        /// <summary>The value must be at most the limit: a grade, a cant, a step.</summary>
        AtMost,
    }

    /// <summary>
    /// The answer of <see cref="Limit.Judge(float)"/>: the verdict, the reason to show (an English text marked for
    /// translation, shown with <c>Translations.T</c>; empty when <see cref="LimitVerdict.Ok"/>), the value judged and the bound
    /// it crossed (the preferred value for a warning, the limit for a refusal).
    /// </summary>
    public readonly struct Judgement
    {
        public readonly LimitVerdict Verdict;
        public readonly string Reason;
        public readonly float Value;
        public readonly float Bound;

        public Judgement(LimitVerdict verdict, string reason, float value, float bound)
        {
            Verdict = verdict;
            Reason = reason ?? string.Empty;
            Value = value;
            Bound = bound;
        }

        public static readonly Judgement Ok = new Judgement(LimitVerdict.Ok, string.Empty, 0f, 0f);

        public bool IsOk => Verdict == LimitVerdict.Ok;
        public bool IsWarning => Verdict == LimitVerdict.Warn;
        public bool IsRefused => Verdict == LimitVerdict.Refuse;

        /// <summary>The worse of two judgements; the first when they are as bad (a refusal beats a warning beats Ok).</summary>
        public static Judgement Worst(Judgement a, Judgement b) => b.Verdict > a.Verdict ? b : a;

        public override string ToString() => Verdict == LimitVerdict.Ok ? "Ok" : $"{Verdict}: {Reason} ({Value} against {Bound})";
    }

    /// <summary>
    /// A preferred value that warns and a limit that refuses (#1383, decided on #1346): every platform, part and line
    /// check judges its value against one of these. <see cref="AtLeast"/> for radii, widths and times,
    /// <see cref="AtMost"/> for grades, cant and steps. A value exactly at a bound is within it. The limit never lies
    /// on the safe side of the preferred value: the constructors move the preferred value out to the limit if it does.
    /// Infinity is a usable bound: a preferred radius of +∞ ("straight preferred") warns on any curve.
    /// </summary>
    public readonly struct Limit : IEquatable<Limit>
    {
        public readonly LimitSense Sense;
        /// <summary>The value past which a warning is given.</summary>
        public readonly float Preferred;
        /// <summary>The value past which the check refuses.</summary>
        public readonly float Hard;

        Limit(LimitSense sense, float preferred, float hard)
        {
            Sense = sense;
            Hard = hard;
            Preferred = sense == LimitSense.AtLeast ? Math.Max(preferred, hard) : Math.Min(preferred, hard);
        }

        /// <summary>The value must be at least <paramref name="hard"/>, and warns below <paramref name="preferred"/>.</summary>
        public static Limit AtLeast(float preferred, float hard) => new Limit(LimitSense.AtLeast, preferred, hard);

        /// <summary>The value must be at most <paramref name="hard"/>, and warns above <paramref name="preferred"/>.</summary>
        public static Limit AtMost(float preferred, float hard) => new Limit(LimitSense.AtMost, preferred, hard);

        /// <summary>No limit at all: everything is Ok.</summary>
        public static readonly Limit None = new Limit(LimitSense.AtMost, float.PositiveInfinity, float.PositiveInfinity);

        /// <summary>True when nothing can ever be refused or warned (both bounds at the far end).</summary>
        public bool IsNone => Sense == LimitSense.AtMost ? float.IsPositiveInfinity(Hard) && float.IsPositiveInfinity(Preferred)
                                                         : float.IsNegativeInfinity(Hard) && float.IsNegativeInfinity(Preferred);

        /// <summary>The verdict alone.</summary>
        public LimitVerdict VerdictOf(float value)
        {
            if (float.IsNaN(value)) return LimitVerdict.Refuse;
            if (Sense == LimitSense.AtLeast)
            {
                if (value < Hard) return LimitVerdict.Refuse;
                return value < Preferred ? LimitVerdict.Warn : LimitVerdict.Ok;
            }

            if (value > Hard) return LimitVerdict.Refuse;
            return value > Preferred ? LimitVerdict.Warn : LimitVerdict.Ok;
        }

        /// <summary>Judges a value with the generic reasons ("past the preferred value", "past the limit").</summary>
        public Judgement Judge(float value) => Judge(value, PastPreferred, PastLimit);

        /// <summary>
        /// Judges a value; <paramref name="warnReason"/> and <paramref name="refuseReason"/> are English texts the caller
        /// marked with <c>Translations.Mark</c> ("Steeper than the preferred grade", "Too steep for a platform").
        /// </summary>
        public Judgement Judge(float value, string warnReason, string refuseReason)
        {
            switch (VerdictOf(value))
            {
                case LimitVerdict.Refuse: return new Judgement(LimitVerdict.Refuse, refuseReason, value, Hard);
                case LimitVerdict.Warn: return new Judgement(LimitVerdict.Warn, warnReason, value, Preferred);
                default: return new Judgement(LimitVerdict.Ok, string.Empty, value, Preferred);
            }
        }

        /// <summary>The stricter of two limits of the same sense, bound by bound (the track's and the vehicle's, the kind's and the region's).</summary>
        public static Limit Stricter(Limit a, Limit b)
        {
            if (a.Sense != b.Sense) throw new ArgumentException("limits of different senses");
            return a.Sense == LimitSense.AtLeast
                ? new Limit(LimitSense.AtLeast, Math.Max(a.Preferred, b.Preferred), Math.Max(a.Hard, b.Hard))
                : new Limit(LimitSense.AtMost, Math.Min(a.Preferred, b.Preferred), Math.Min(a.Hard, b.Hard));
        }

        /// <summary>Generic reasons, marked for translation (the text extractor reads these).</summary>
        public static readonly string PastPreferred = Translations.Mark("Past the preferred value");
        public static readonly string PastLimit = Translations.Mark("Past the limit");

        public bool Equals(Limit other) => Sense == other.Sense && Preferred.Equals(other.Preferred) && Hard.Equals(other.Hard);
        public override bool Equals(object obj) => obj is Limit other && Equals(other);
        public override int GetHashCode() => ((int)Sense * 397) ^ Preferred.GetHashCode() ^ (Hard.GetHashCode() * 31);
        public override string ToString() => $"{Sense} preferred {Preferred}, limit {Hard}";
    }
}
