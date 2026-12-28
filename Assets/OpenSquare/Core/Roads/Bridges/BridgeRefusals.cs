using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>Why a bridge that stands, or a road under one, may not be changed as asked (#1765): English marked for translation, translated where shown.</summary>
    public static class BridgeRefusals
    {
        // TRANSLATORS: why no road or track can join in the middle of a bridge's main span
        public static readonly string NoJunction = Translations.Mark("Nothing can join in the middle of an arch, cable-stayed, suspension or opening span: join beside it.");

        // TRANSLATORS: why a street or track cannot be made wider under a bridge
        public static readonly string PierUnder = Translations.Mark("Made wider, it would run into a pier of the bridge over it.");

        // TRANSLATORS: why a street or track cannot be changed under a bridge, for example given tram wires
        public static readonly string LowUnder = Translations.Mark("The bridge over it is too low for this.");

        // TRANSLATORS: why the road on a bridge cannot be changed to a railway or a larger road
        public static readonly string TooSteep = Translations.Mark("The bridge that carries it is too steep for this.");

        // TRANSLATORS: why the road on a bridge cannot be changed to a railway
        public static readonly string TooTight = Translations.Mark("The bridge that carries it curves too tightly for this.");

        // TRANSLATORS: why a maglev or a vacuum tube cannot use a bascule, swing or lift bridge
        public static readonly string CannotOpen = Translations.Mark("A maglev or a vacuum tube cannot cross a span that opens: choose a fixed bridge type.");

        // TRANSLATORS: why the road on a bridge cannot be made wider; what is below is a road, a railway or a building
        public static readonly string WiderOver = Translations.Mark("A wider bridge would come too low over what is below it, or stand a pier on it.");
    }
}
