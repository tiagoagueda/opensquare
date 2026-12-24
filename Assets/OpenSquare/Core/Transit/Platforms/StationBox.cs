using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Underground;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The cut-and-cover box a platform drawn on tunnel track brings (#1390, plan P4): sized from the platform, not the
    /// fixed box of the old underground station. Along the track it is the platform with <see cref="UndergroundStations.EndRoom"/>
    /// at each end (stairs, plant and ventilation rooms); across, the platform's width with the kind's
    /// <c>box_extra_width</c> (the track beside it, the gap and the walls); top to bottom the kind's <c>box_depth</c>
    /// (Tiago, 22 Dec 2026: the box size is a ruleset key per kind). Its floor is the base slab under the rails
    /// (<see cref="UndergroundStations.BoxBottom"/>), as the old station's; it is dug and priced per m³
    /// (<c>station_part_costs.station_box</c>) with the station's systems per metre (X6), and drawn and checked against
    /// other works as <see cref="UndergroundStations"/> volumes. The player builds the way to the street.
    /// </summary>
    public readonly struct StationBox
    {
        public readonly float Length;
        public readonly float Width;
        public readonly float Depth;

        public StationBox(float length, float width, float depth)
        {
            Length = Math.Max(0f, length);
            Width = Math.Max(0f, width);
            Depth = Math.Max(0f, depth);
        }

        /// <summary>The box a platform of <paramref name="kind"/>, <paramref name="platformLength"/> by <paramref name="platformWidth"/> metres, brings.</summary>
        public static StationBox For(PlatformKind kind, float platformLength, float platformWidth, PlatformRules rules = null)
        {
            PlatformKindRules k = (rules ?? PlatformRules.Current).Kind(kind);
            return new StationBox(UndergroundStations.BoxLength(platformLength), Math.Max(0f, platformWidth) + k.BoxExtraWidth, k.BoxDepth);
        }

        public float VolumeM3 => Length * Width * Depth;

        /// <summary>Elevation of the base slab's underside under rails at <paramref name="railLevel"/>.</summary>
        public static float Bottom(float railLevel) => UndergroundStations.BoxBottom(railLevel);

        /// <summary>Elevation of the roof's top over rails at <paramref name="railLevel"/>.</summary>
        public float Top(float railLevel) => Bottom(railLevel) + Depth;

        /// <summary>The digging and shell, cents: the box's volume at <c>station_box</c>'s price per m³, made regional.</summary>
        public long DigCents(PriceFactors factors = null, StationPartCosts costs = null) =>
            (costs ?? StationPartCosts.Current).Part(StationPartKeys.StationBox).PriceCents(new PartMeasure(volume: VolumeM3), factors);

        /// <summary>
        /// The box's envelope, centred on (<paramref name="x"/>, <paramref name="z"/>) (the middle of the box on the ground
        /// plane), its length along <paramref name="along"/>; <paramref name="id"/> its owner's id in the underground index;
        /// <paramref name="cavern"/>: mined, with an arched roof (<see cref="CrownRise"/>), not dug from the street.
        /// </summary>
        public UndergroundVolume Volume(long id, float x, float z, Vector2 along, float railLevel, bool cavern = false) =>
            UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Station, id, UndergroundStations.BoxDetail), x, z, along, Length, Width,
                Top(railLevel), Bottom(railLevel), cavern ? CrownRise : 0f);

        /// <summary>
        /// How far a mined cavern's roof of this size rises from its walls to its crown, m (#1538): as a junction cavern's
        /// (<see cref="TunnelJunctions.CrownRiseShare"/> of the span), and never more than a third of the depth, so the
        /// platform's back keeps its headroom. The crown is where the box's roof would be.
        /// </summary>
        public float CrownRise => Math.Min(Depth / 3f, Math.Min(TunnelJunctions.MaxCrownRise, Width * TunnelJunctions.CrownRiseShare));

        /// <summary>
        /// Why rails <paramref name="railDepth"/> metres below the ground cannot have this box (English, marked for
        /// translation), or null: its roof needs <see cref="UndergroundStations.RoofCover"/> over it, and deeper than
        /// <see cref="UndergroundStations.MaxRailDepth"/> a station is a mined cavern (phase 3, I2), not a box.
        /// </summary>
        public string DepthProblem(float railDepth)
        {
            float aboveRails = Depth - UndergroundStations.TrackBed - UndergroundStations.BaseSlab;
            if (railDepth < aboveRails + UndergroundStations.RoofCover) return TooShallow;
            return railDepth > UndergroundStations.MaxRailDepth ? TooDeep : null;
        }

        public static readonly string TooShallow = Translations.Mark("The track is too shallow here for a station box.");
        public static readonly string TooDeep = Translations.Mark("The track is too deep here for a station box.");

        public override string ToString() => $"box {Length:0.#} × {Width:0.#} × {Depth:0.#} m";
    }
}
