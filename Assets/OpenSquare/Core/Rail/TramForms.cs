// Forms of tram track (#1263): single track worked both ways, and gauntlet (interlaced) track. OpenSquare's own (MIT).

using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>How a stretch of tram track is laid (#1263).</summary>
    public enum TramTrackForm : byte
    {
        /// <summary>A track each way: trams pass each other anywhere.</summary>
        Double,

        /// <summary>One track that trams run both ways: one tram in at a time, passing at loops (short double track) or at its ends.</summary>
        Single,

        /// <summary>
        /// Gauntlet (interlaced) track: both tracks in the room of one, their four rails
        /// overlapping, with no switches at the ends: each way keeps its own rails, but
        /// only one tram can be in at a time. For streets too narrow for double track.
        /// </summary>
        Gauntlet,
    }

    /// <summary>
    /// What the lane editor says of one tram strip that runs both ways (#1280). Part of the
    /// save format: append only.
    /// </summary>
    public enum TramStripForm : byte
    {
        /// <summary>As its road's preset has it (<see cref="TramForms.IsGauntlet"/>): every strip of an older save.</summary>
        AsPreset,

        /// <summary>Gauntlet track, whatever its road.</summary>
        Gauntlet,

        /// <summary>Plain single track, in a gauntlet preset's road too.</summary>
        Single,
    }

    /// <summary>
    /// Single and gauntlet tram track (#1263). A single track is a tram strip that
    /// runs both ways (<c>light-rail both</c> in a preset, or the lane editor's
    /// "both ways" for a tram track). A gauntlet is such a strip in a road built from
    /// a gauntlet preset (<see cref="IsGauntlet"/>: the preset id says so, as a gauge
    /// changer's does), or one the lane editor made so (<see cref="TramStripForm"/>, #1280). Trams never pass each other on
    /// either: <see cref="TramSingleTrack"/> finds the stretches one tram at a time
    /// may be in. A passing loop is a short stretch of double track between two
    /// single ones.
    /// </summary>
    public static class TramForms
    {
        /// <summary>The narrow street with gauntlet track the game ships (<c>core.roads</c>).</summary>
        public const string GauntletStreet = "core.tram-gauntlet-street";

        /// <summary>Single tram track on its own right of way, on grass, that the game ships (<c>core.roads</c>).</summary>
        public const string SingleTrackOnGrass = "core.tram-single-track";

        /// <summary>The word a preset id's own part starts with for a gauntlet: <c>core.tram-gauntlet-street</c>, a mod's <c>mymod.tram-gauntlet-bridge</c>.</summary>
        public const string GauntletWord = "tram-gauntlet";

        /// <summary>
        /// How far apart the two tracks' centre lines of a gauntlet lie, metres: the
        /// near rails of the two tracks then stand this far apart, room for a grooved
        /// rail's head and flangeway. A game choice (no published standard).
        /// </summary>
        public const float GauntletSpacingMetres = 0.3f;

        /// <summary>
        /// Whether a road built from this preset id has gauntlet track: its own part
        /// (after the package's dot) starts with <see cref="GauntletWord"/>.
        /// </summary>
        public static bool IsGauntlet(string presetId)
        {
            if (string.IsNullOrEmpty(presetId)) return false;
            int dot = presetId.IndexOf('.');
            string own = dot >= 0 ? presetId.Substring(dot + 1) : presetId;
            return own.StartsWith(GauntletWord, StringComparison.Ordinal);
        }

        /// <summary>
        /// The form of a tram strip: double unless it runs both ways; then what the lane editor made of it
        /// (<paramref name="own"/>), else a gauntlet in a gauntlet road, else single.
        /// </summary>
        public static TramTrackForm FormOf(bool bothWays, string presetId, TramStripForm own = TramStripForm.AsPreset) =>
            !bothWays ? TramTrackForm.Double
            : own == TramStripForm.Gauntlet || (own != TramStripForm.Single && IsGauntlet(presetId)) ? TramTrackForm.Gauntlet
            : TramTrackForm.Single;

        /// <summary>What a strip must say of itself to be a gauntlet, or plain single track, in a road of this preset: nothing when the preset says it.</summary>
        public static TramStripForm Own(bool gauntlet, string presetId) =>
            gauntlet == IsGauntlet(presetId) ? TramStripForm.AsPreset : gauntlet ? TramStripForm.Gauntlet : TramStripForm.Single;

        /// <summary>
        /// Where the rails of one tram strip lie across it, metres from its middle (right
        /// positive), left to right: two for a track, four for a gauntlet (each track's
        /// pair half <see cref="GauntletSpacingMetres"/> off the middle, interlaced).
        /// </summary>
        public static float[] RailOffsets(float gaugeMetres, TramTrackForm form)
        {
            float half = gaugeMetres * 0.5f;
            if (form != TramTrackForm.Gauntlet) return new[] { -half, half };
            float shift = GauntletSpacingMetres * 0.5f;
            return new[] { -half - shift, -half + shift, half - shift, half + shift };
        }
    }
}
