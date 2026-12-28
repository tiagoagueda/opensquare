namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The glyphs of an airport's cargo area (issue #1421), in core.pictures (<c>Tools/assets/glyph_shapes.py</c>): its
    /// buildings, the grades of a shed, the rooms in it, what stands on the landside and a freighter's stand. Every name is
    /// written in full. Unity-free.
    /// </summary>
    public static class AirCargoGlyphs
    {
        /// <summary>A cargo shed of any grade (the tool's own), and a freighter stand, which is a <see cref="AirportPartKind.Stand"/> with a flag.</summary>
        public const string Shed = "os-air-cargo-shed", FreighterStand = "os-air-cargo-stand";

        /// <summary>A cargo part's glyph; empty for a part that is not cargo's.</summary>
        public static string Of(AirportPartKind kind) => kind switch
        {
            AirportPartKind.CargoShed => Shed,
            AirportPartKind.ColdRoom => "os-air-cargo-cold",
            AirportPartKind.DangerousGoodsRoom => "os-air-cargo-dangerous",
            AirportPartKind.AnimalCentre => "os-air-cargo-animals",
            AirportPartKind.Vault => "os-air-cargo-vault",
            AirportPartKind.BondedZone => "os-air-cargo-bonded",
            AirportPartKind.SortHub => "os-air-cargo-sort-hub",
            AirportPartKind.MailCentre => "os-air-cargo-mail",
            AirportPartKind.TruckDocks => "os-air-cargo-docks",
            AirportPartKind.LorryYard => "os-air-cargo-yard",
            AirportPartKind.HighBay => "os-air-cargo-high-bay",
            _ => string.Empty,
        };

        /// <summary>The glyph of a shed's grade: a forklift, racks, a cog.</summary>
        public static string Of(CargoGrade grade) => grade switch
        {
            CargoGrade.Standard => "os-air-cargo-standard",
            CargoGrade.Automated => "os-air-cargo-automated",
            _ => "os-air-cargo-manual",
        };
    }
}
