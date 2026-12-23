using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The speed zone brush on railway track (#1002; docs/TRANSIT.md, "Speed
    /// restrictions and line top speeds"): with <see cref="SpeedZoneTrack"/> set,
    /// the left button signs a restriction of <see cref="TrackRestrictionKmh"/> on
    /// every stretch of railway the brush takes, or lifts it
    /// (<see cref="SpeedZoneUsual"/>), through <see cref="SetTrackRestrictionCommand"/>
    /// in steps of the player's units; the stretches it would change are drawn
    /// under the ring as the streets are.
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>The speed zone brush signs restrictions on railway track instead of street limits.</summary>
        public static bool SpeedZoneTrack { get; set; }

        static float? s_TrackRestrictionKmh;

        /// <summary>The restriction painted on track, km/h: 60 km/h, or 40 mph, until changed.</summary>
        public static float TrackRestrictionKmh
        {
            get => s_TrackRestrictionKmh ?? RailSpeedLimits.FromShown(DisplayUnits.System == UnitSystem.Imperial ? 40 : 60, DisplayUnits.System);
            set => s_TrackRestrictionKmh = math.clamp(value, RailSpeedLimits.MinKmh * 0.5f, RailSpeedLimits.MaxRestrictionKmh);
        }

        /// <summary>One step of the player's units down or up from the restriction painted, held between the lowest step and the most a restriction may be.</summary>
        public static void StepTrackRestriction(bool up)
        {
            UnitSystem units = DisplayUnits.System;
            float now = TrackRestrictionKmh;
            float next = up
                ? RailSpeedLimits.Faster(float.MaxValue, now, RailSpeedLimits.MaxRestrictionKmh, units)
                : RailSpeedLimits.Slower(float.MaxValue, now, RailSpeedLimits.MaxRestrictionKmh, units);
            if (next > 0f) TrackRestrictionKmh = next;
        }

        /// <summary>The restriction the brush paints, km/h: 0 lifts it.</summary>
        static float PaintedRestrictionKmh => SpeedZoneUsual ? 0f : TrackRestrictionKmh;

        static void ResetTrackRestriction()
        {
            SpeedZoneTrack = false;
            s_TrackRestrictionKmh = null;
        }

        void FindTrackRestrictions(EntityManager em, float3 ground)
        {
            SetTrackRestrictionCommand.Find(em, ground, SpeedZoneRadius, PaintedRestrictionKmh, DisplayUnits.System, m_SpeedZoneRoads,
                out _, out m_SpeedZoneKept, out _);
        }

        string TrackRestrictionHint()
        {
            string what = SpeedZoneUsual
                // TRANSLATORS: Tool hint of the speed restriction brush on railway track. [ and ] are keys.
                ? Translations.T("Hold the left button to lift the speed restrictions on the track. [ and ] change the brush.")
                // TRANSLATORS: Tool hint of the speed restriction brush on railway track. {0} is the restriction with its unit; [ and ] are keys.
                : Translations.T("Hold the left button to restrict the trains on the track to {0}. [ and ] change the brush.", DisplayUnits.Speed(TrackRestrictionKmh));
            // TRANSLATORS: Tool hint of the speed restriction brush, under the line above. {0} is how many stretches of railway the brush would change.
            what += "\n" + Translations.T("{0} stretches of track under the brush change.", m_SpeedZoneRoads.Count);
            // TRANSLATORS: Tool hint of the speed restriction brush: why some railways under it are left alone.
            if (m_SpeedZoneKept > 0) what += " " + Translations.T("Railways that are not the town's keep their own speed restrictions.");
            return what;
        }
    }
}
