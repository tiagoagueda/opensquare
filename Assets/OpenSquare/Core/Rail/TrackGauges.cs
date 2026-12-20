namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// How a track's gauge is kept (#1307): in real millimetres everywhere, 1435 for standard gauge, and
    /// 0 for the single central guide rail (<see cref="CentralRail"/>), which has no gauge. Where no gauge
    /// is given (a road with no track, a file without the key, a railway kind's or a deck's own gauge, a
    /// road vehicle) the number is <see cref="Unset"/>, never 0. Structs, which start as zeros, keep the
    /// gauge packed (<see cref="Pack"/>), so an untouched one is unset and not a guide rail. A second
    /// gauge (dual-gauge track, variable-gauge trains) keeps 0 for none: no track has a second guide rail.
    /// </summary>
    public static class TrackGauges
    {
        /// <summary>No gauge given. Compare with <see cref="IsSet"/>.</summary>
        public const int Unset = -1;

        /// <summary>Whether a gauge is given: millimetres, or 0 for the central guide rail.</summary>
        public static bool IsSet(int gaugeMm) => gaugeMm >= 0;

        /// <summary>The gauge, or standard gauge when none is given; the central guide rail stays 0.</summary>
        public static int OrStandard(int gaugeMm) => IsSet(gaugeMm) ? gaugeMm : RailRules.StandardGaugeMm;

        /// <summary>The gauge, or <paramref name="own"/> (a kind's, a deck's) when none is given.</summary>
        public static int Or(int gaugeMm, int own) => IsSet(gaugeMm) ? gaugeMm : own;

        // ---------------------------------------------------------------- inside structs

        /// <summary>A gauge as a struct keeps it: 0 for none given, else one more than its millimetres.</summary>
        public static ushort Pack(int gaugeMm) =>
            !IsSet(gaugeMm) ? (ushort)0 : gaugeMm >= ushort.MaxValue ? ushort.MaxValue : (ushort)(gaugeMm + 1);

        /// <summary>The gauge of a struct's packed field.</summary>
        public static int Unpack(ushort packed) => packed - 1;

        // ---------------------------------------------------------------- in saves (core.junctions)

        /// <summary>The <c>core.junctions</c> version that first wrote real millimetres.</summary>
        public const int SavedMillimetresVersion = 14;

        /// <summary>What a save writes where no gauge is given.</summary>
        public const ushort SavedUnset = ushort.MaxValue;

        /// <summary>A gauge as a save writes it: millimetres, 0 for the central guide rail.</summary>
        public static ushort ToSaved(int gaugeMm) => !IsSet(gaugeMm) || gaugeMm > SavedUnset ? SavedUnset : (ushort)gaugeMm;

        /// <summary>
        /// Whether a segment's gauge must be written: standard gauge and a road with no track are what a
        /// segment has without (its lanes say which), so only the others are.
        /// </summary>
        public static bool NeedsSaving(int gaugeMm) => IsSet(gaugeMm) && gaugeMm != RailRules.StandardGaugeMm;

        /// <summary>
        /// The gauge a save's number stands for. Before version <see cref="SavedMillimetresVersion"/> 0 was
        /// standard gauge and 1 the central guide rail. <paramref name="fromLanes"/> is the gauge the
        /// segment's lanes give it (standard gauge, or <see cref="Unset"/> for a road with no track, which
        /// keeps none whatever the save says).
        /// </summary>
        public static int FromSaved(ushort saved, int version, int fromLanes)
        {
            if (!IsSet(fromLanes)) return Unset;
            if (version >= SavedMillimetresVersion) return saved == SavedUnset ? fromLanes : saved;
            return saved == 0 ? fromLanes : saved == OldCentralRail ? CentralRail.GaugeMm : saved;
        }

        // ---------------------------------------------------------------- in road preset files

        /// <summary>The number the central guide rail was kept as before #1307; no track is a millimetre wide, so it is still read.</summary>
        public const int OldCentralRail = 1;

        /// <summary>
        /// The gauge a road preset file's <c>gauge</c> key gives. The game never wrote a 0 for standard
        /// gauge (it left the key out), so 0 is the central guide rail in every file, and so is the 1
        /// written for it before #1307.
        /// </summary>
        public static int FromPresetFile(int written) => written == OldCentralRail ? CentralRail.GaugeMm : written;
    }
}
