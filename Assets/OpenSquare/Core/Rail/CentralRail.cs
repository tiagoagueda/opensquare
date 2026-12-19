using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Tram track with a single central guide rail (issue #1261), for guided trams of the
    /// Translohr type, as in Paris (T5, T6), Clermont-Ferrand, Padua, Venice-Mestre and
    /// Medellín. The tram runs on rubber tyres on the road surface; one rail 8 cm high,
    /// bonded into a concrete slab between the tyre paths, is clamped by pairs of steel
    /// guide wheels at 45° on every axle, so the tram never leaves it. Built on the
    /// rubber-tyred rule of #1189: a central-rail tram runs only on such track, and a tram
    /// on steel wheels cannot use it.
    /// <para>
    /// The track has no gauge, so it is kept as <see cref="GaugeMm"/>, 0 (#1307; real
    /// gauges are kept in millimetres, and no gauge given is <see cref="TrackGauges.Unset"/>),
    /// in the street's <see cref="CrossSection.TrackGaugeMm"/> and its lanes' gauge. Saves, undo, multiplayer, presets and the junction stamps
    /// carry it as they carry any gauge, track of it joins only track of it, and the
    /// gauge menus show it as "Central rail".
    /// </para>
    /// Figures from #1257 (docs/TRANSIT.md, "Tram figures and the Lisbon corner fixture"):
    /// NTL 2013 comparison of guided systems and an Alstom Translohr brochure.
    /// </summary>
    public static class CentralRail
    {
        /// <summary>The gauge, millimetres, that tram track with a central guide rail keeps: it has none.</summary>
        public const int GaugeMm = 0;

        /// <summary>The console's word for it (<c>road gauge central</c>).</summary>
        public const string Word = "central";

        /// <summary>Whether track of this gauge (millimetres, as a lane or a street keeps it) has a central guide rail.</summary>
        public static bool Is(int gaugeMm) => gaugeMm == GaugeMm;

        /// <summary>Whether track of this gauge in metres (as the drawing code passes it) has a central guide rail.</summary>
        public static bool IsMetres(float gaugeMetres) => gaugeMetres >= 0f && gaugeMetres < 0.01f;

        // ---------------------------------------------------------------- the type's figures (#1257)

        /// <summary>Body width of every Translohr length, metres (2.20 m; a tram on rails is 2.30 to 2.65 m).</summary>
        public const float BodyWidthMetres = 2.2f;

        /// <summary>Tightest curve of every Translohr length, metres (a tram on rails: 18 to 25 m).</summary>
        public const float TightestCurveMetres = 10.5f;

        /// <summary>Steepest grade, per cent (a low-floor tram on rails: 6 to 8 %).</summary>
        public const float SteepestGradePercent = 13f;

        /// <summary>Width a double track takes, metres, against <see cref="SteelDoubleTrackMetres"/> for trams on rails.</summary>
        public const float DoubleTrackMetres = 5.41f;

        /// <summary>Width a double track of trams on rails takes, metres, in the same comparison.</summary>
        public const float SteelDoubleTrackMetres = 6.5f;

        /// <summary>
        /// Width of one track's strip, metres (#1284): half of <see cref="DoubleTrackMetres"/>, so two take what
        /// the type's double track does. A strip of rails is 3.2 m or more.
        /// </summary>
        public const float LaneMetres = DoubleTrackMetres * 0.5f;

        /// <summary>Height of the guide rail, metres (8 cm, in a 24 to 30 cm concrete slab).</summary>
        public const float RailHeightMetres = 0.08f;

        // ---------------------------------------------------------------- drawing

        /// <summary>Half the width of the guide rail's head as drawn, metres.</summary>
        public const float RailHalfWidth = 0.05f;

        /// <summary>
        /// Distance of each tyre path's middle from the rail, metres: the tyres run about 1.7 m apart
        /// under a 2.2 m body (an estimate from the body width; no figure is published).
        /// </summary>
        public const float TyrePathOffset = 0.85f;

        /// <summary>Width of each tyre path, metres (a twin tyre and room to wander).</summary>
        public const float TyrePathWidth = 0.4f;

        /// <summary>Half the width of the track's bed through a junction, metres: the tyre paths and a margin.</summary>
        public const float BandHalfWidth = TyrePathOffset + TyrePathWidth * 0.5f + 0.15f;

        /// <summary>
        /// What the tyre paths are drawn in on a corridor of this surface, or null for none: on asphalt
        /// or concrete the tyres run on the roadway itself (OSM's <c>rollway=roadway</c>); on any other
        /// surface (grass, setts, pavers, ballast) they have concrete strips of their own.
        /// </summary>
        public static Surface? TyrePathSurface(Surface corridor) =>
            corridor == Surface.Asphalt || corridor == Surface.Concrete ? (Surface?)null : Surface.Concrete;

        // ---------------------------------------------------------------- switches

        /// <summary>
        /// How far apart, metres, the two roads of a switch must be before each can have a rail of its
        /// own: the rail head and the guide wheels' clamp beside it.
        /// </summary>
        public const float BladeSpread = 0.3f;

        /// <summary>Shortest and longest movable blade, metres.</summary>
        public const float MinBladeMetres = 2f, MaxBladeMetres = 8f;

        /// <summary>
        /// The length of a central-rail switch's movable blade, metres, for a switch whose diverging road
        /// curves at <paramref name="radius"/>: from the toe to where the two roads are <see cref="BladeSpread"/>
        /// apart (an offset of d² / 2R at d metres along). The blade is one flexible rail that bends to
        /// line up with either road (the flexible type in photos of Paris T5 and Clermont-Ferrand; a
        /// rigid type with two rails is also used, #1257). Beyond it each road has its own fixed rail.
        /// </summary>
        public static float BladeLength(float radius)
        {
            if (!(radius > 0f) || float.IsInfinity(radius)) return MaxBladeMetres;
            float d = (float)Math.Sqrt(2.0 * radius * BladeSpread);
            return Math.Max(MinBladeMetres, Math.Min(MaxBladeMetres, d));
        }

        /// <summary>
        /// Where along a turn through a switch its fixed rail is drawn, as shares of the turn's length
        /// (0 to 1): a road the blade is not set for has no rail over the blade, at its start where the
        /// track splits ahead (<paramref name="facing"/>) or at its end where two tracks join
        /// (<paramref name="trailing"/>); the road the blade is set for (<paramref name="set"/>) is
        /// drawn whole, the blade lying along it.
        /// </summary>
        public static (float from, float to) FixedRail(float turnLength, float bladeLength, bool facing, bool trailing, bool set)
        {
            if (set || !(turnLength > 0f)) return (0f, 1f);
            float share = Math.Min(1f, Math.Max(0f, bladeLength / turnLength));
            float from = facing ? share : 0f;
            float to = trailing ? 1f - share : 1f;
            return from < to ? (from, to) : (0f, 0f);
        }

        // ---------------------------------------------------------------- OpenStreetMap

        /// <summary>
        /// Whether an OSM tram way is guided by a central rail: <c>railway=tram</c> with
        /// <c>guide_rail=centre</c> (as Padua and Venice-Mestre are tagged, with
        /// <c>rollway=roadway</c>; "center" and "central" are read too), or with
        /// <c>rubber_tires=yes</c>, the tag rubber-tyred metro uses (#1189). Paris T5 and T6,
        /// Clermont-Ferrand and Medellín carried neither on 19 Dec 2026: the ruleset lists them
        /// (<see cref="GuidedLines"/>, #1282), and the import gives their ways the tag.
        /// </summary>
        public static bool IsGuidedWay(IReadOnlyDictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue("railway", out string railway) || railway != "tram") return false;
            if (tags.TryGetValue("guide_rail", out string guide))
            {
                switch ((guide ?? string.Empty).Trim().ToLowerInvariant())
                {
                    case "centre": case "center": case "central": case "yes": return true;
                }
            }

            return tags.TryGetValue("rubber_tires", out string tyres) && (tyres ?? string.Empty).Trim().ToLowerInvariant() == "yes";
        }
    }
}
