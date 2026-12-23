using OpenSquare.Core.Politics;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// What played companies agreed and decided (issue #1412,
    /// <see cref="CompanyTerms.Write"/>, with its own layout byte): the terms
    /// of the lines they run, what replaces their worn vehicles and their
    /// standing bids. A save without it has none.
    /// </summary>
    [SaveSection]
    public sealed class CompanyTermsSaveSection : SaveSection
    {
        public const string SectionId = "politics.company-terms";

        public override string Id => SectionId;
        public override int Version => 1;
        public override int Order => 516;

        public override void Write(SaveWriter w) => CompanyTerms.Current.Write(w.Out);

        public override void Read(SaveReader r) => CompanyTerms.Current = CompanyTerms.Read(r.In);

        public override void ReadMissing(SaveReader reader) => CompanyTerms.Reset();
    }
}
