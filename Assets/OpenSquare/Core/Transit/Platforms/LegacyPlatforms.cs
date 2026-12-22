using System;
using System.Collections.Generic;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>One 20 m section of an old station's platform, laid beside a track: the track (any id the caller likes), metres along it, and the side.</summary>
    public readonly struct LegacySection
    {
        public readonly long Track;
        public readonly float Along;
        public readonly int Side;

        public LegacySection(long track, float along, int side)
        {
            Track = track;
            Along = along;
            Side = side < 0 ? -1 : 1;
        }
    }

    /// <summary>A stretch of one track and side that an old station's platform covers: becomes one legacy platform.</summary>
    public readonly struct LegacyRun
    {
        public readonly long Track;
        public readonly float From, To;
        public readonly int Side;

        public LegacyRun(long track, float from, float to, int side)
        {
            Track = track;
            From = from;
            To = to;
            Side = side < 0 ? -1 : 1;
        }

        public float Length => To - From;
    }

    /// <summary>
    /// Old stations as drawn platforms (#1396, plan P10; A4, E5, X18): the platforms of a pre-modelled station worked out from
    /// today's geometry, so there is one code path for lines, stopping and walking. A surface station's are the same 20 m
    /// sections <see cref="StationPlatforms"/> lays, beside whatever track runs past the building's front (and its twin across
    /// the line), joined into one platform for each unbroken stretch; an underground station's are the box's two sides. They
    /// are marked legacy and exempt, keep today's step-free result, and are never reshaped. An imported station (E4) gets
    /// platforms of its line's train length. Free of Unity: the simulation finds the track and gives the sections.
    /// </summary>
    public static class LegacyPlatforms
    {
        /// <summary>Sections further apart than this many section lengths along one track are separate platforms.</summary>
        public const double BreakSections = 1.5;

        /// <summary>The height of an underground station's platforms (the box's), mm above the rails.</summary>
        public const int UndergroundHeightMm = 1000;

        /// <summary>How far in front of the building's middle the platform's sections lie, metres (towards the railway).</summary>
        public static double Near(double depth) => depth * 0.5 + TransportFacilityType.PlatformGap + TransportFacilityType.PlatformWidth * 0.5;

        /// <summary>
        /// Where section <paramref name="i"/> of <paramref name="sections"/> of a station at (<paramref name="x"/>,
        /// <paramref name="z"/>) turned <paramref name="yawRadians"/> (its front faces the rotated +Z) would be laid, before
        /// any track serves it: as the station is drawn.
        /// </summary>
        public static (double x, double z) SectionMiddle(double x, double z, double yawRadians, double depth, int i, int sections)
        {
            double along = StationPlatforms.SectionAlong(i, sections), near = Near(depth);
            double sin = Math.Sin(yawRadians), cos = Math.Cos(yawRadians);
            // The model's +X turned by the yaw is (cos, -sin); the front is (sin, cos).
            return (x + along * cos + near * sin, z - along * sin + near * cos);
        }

        /// <summary>
        /// The platforms the sections make: those on one track and side, in order along it, run together while neither is
        /// further than <see cref="BreakSections"/> section lengths from the next; each run reaches half a section beyond its
        /// first and last middles, kept within the track (<paramref name="lengthOf"/>). Ordered by track, side, then start.
        /// </summary>
        public static List<LegacyRun> Runs(IEnumerable<LegacySection> sections, Func<long, float> lengthOf)
        {
            var list = new List<LegacySection>(sections);
            list.Sort((a, b) =>
            {
                int c = a.Track.CompareTo(b.Track);
                if (c != 0) return c;
                c = a.Side.CompareTo(b.Side);
                return c != 0 ? c : a.Along.CompareTo(b.Along);
            });

            var runs = new List<LegacyRun>();
            float half = (float)(StationPlatforms.SectionMetres * 0.5), gap = (float)(StationPlatforms.SectionMetres * BreakSections);
            int start = 0;
            for (int i = 1; i <= list.Count; i++)
            {
                bool end = i == list.Count || list[i].Track != list[start].Track || list[i].Side != list[start].Side || list[i].Along - list[i - 1].Along > gap;
                if (!end) continue;
                long track = list[start].Track;
                float length = lengthOf != null ? lengthOf(track) : float.PositiveInfinity;
                float from = Math.Max(0f, list[start].Along - half), to = Math.Min(length, list[i - 1].Along + half);
                if (to - from > 0.5f) runs.Add(new LegacyRun(track, from, to, list[start].Side));
                start = i;
            }

            return runs;
        }

        /// <summary>
        /// The two platforms of an underground station's box (one each side of the track, as <c>UndergroundStations.Platforms</c>
        /// draws them): <paramref name="platformMetres"/> long, centred <paramref name="centreAlong"/> metres along the track
        /// of <paramref name="trackLength"/>; shortened where the track ends.
        /// </summary>
        public static List<LegacyRun> UndergroundRuns(long track, float centreAlong, float trackLength, float platformMetres)
        {
            var runs = new List<LegacyRun>();
            float from = Math.Max(0f, centreAlong - platformMetres * 0.5f), to = Math.Min(trackLength, centreAlong + platformMetres * 0.5f);
            if (to - from <= 0.5f) return runs;
            runs.Add(new LegacyRun(track, from, to, -1));
            runs.Add(new LegacyRun(track, from, to, 1));
            return runs;
        }

        /// <summary>
        /// An imported station's platform (E4): the line's train length, or the station type's platform where that is shorter
        /// (the type was chosen to fit the train, so it seldom is); at least one section for a train with no known length.
        /// </summary>
        public static float ImportedMetres(float trainMetres, float typePlatformMetres)
        {
            float wanted = trainMetres > 0f ? trainMetres : (float)StationPlatforms.SectionMetres;
            return typePlatformMetres > 0f ? Math.Min(wanted, typePlatformMetres) : wanted;
        }

        /// <summary>A run shortened to <paramref name="metres"/> about its middle (not lengthened).</summary>
        public static LegacyRun Trimmed(LegacyRun run, float metres)
        {
            if (metres <= 0f || run.Length <= metres) return run;
            float middle = (run.From + run.To) * 0.5f;
            return new LegacyRun(run.Track, middle - metres * 0.5f, middle + metres * 0.5f, run.Side);
        }

        /// <summary>
        /// How an old station's stair head becomes a street-entrance part (A4): its level (below the street, so negative) and
        /// footprint, from the pre-modelled shaft's sizes.
        /// </summary>
        public static (sbyte level, float length, float width) EntranceShape() =>
            (-1, Underground.UndergroundStations.EntranceLength, Underground.UndergroundStations.EntranceWidth);
    }

    /// <summary>
    /// "Convert to preset" for an old station (#1396; A4, X3): the pre-modelled building stays until the player converts it,
    /// free, and its value becomes the sum of its parts. Which preset replaces which old type comes with the presets (#1381):
    /// until a preset is registered for a type the action is hidden and refused.
    /// </summary>
    public static class LegacyConversions
    {
        static readonly Dictionary<string, string> s_Presets = new Dictionary<string, string>();

        /// <summary>The preset that replaces an old station type, registered by the presets lane (#1381); null for none yet.</summary>
        public static string PresetFor(string stationTypeId) =>
            stationTypeId != null && s_Presets.TryGetValue(stationTypeId, out string preset) ? preset : null;

        /// <summary>Whether the card shows "convert to preset" for this old type: a preset stands for it.</summary>
        public static bool Available(string stationTypeId) => PresetFor(stationTypeId) != null;

        /// <summary>Registers (or, with null, clears) the preset for an old station type.</summary>
        public static void Register(string stationTypeId, string presetId)
        {
            if (string.IsNullOrEmpty(stationTypeId)) return;
            if (string.IsNullOrEmpty(presetId)) s_Presets.Remove(stationTypeId);
            else s_Presets[stationTypeId] = presetId;
        }
    }
}
