using OpenSquare.Core.Politics;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// Companies' own accounts (issue #1411, <see cref="CompanyAccounts.Write"/>,
    /// with its own layout byte): each company's cash, capital, standing,
    /// insolvencies and last months. A section of its own, so the politics
    /// save's version is left alone. Every machine books the same, so a
    /// multiplayer game hashes it. A save without it opens with no books:
    /// each company opens with its capital the first time it earns or spends.
    /// </summary>
    [SaveSection]
    public sealed class CompanyAccountsSaveSection : SaveSection
    {
        public const string SectionId = "politics.company-accounts";

        public override string Id => SectionId;
        public override int Version => 1;
        public override int Order => 515;

        public override void Write(SaveWriter w) => CompanyAccounts.Current.Write(w.Out);

        public override void Read(SaveReader r) => CompanyAccounts.Current = CompanyAccounts.Read(r.In);

        public override void ReadMissing(SaveReader reader) => CompanyAccounts.Reset();
    }
}
