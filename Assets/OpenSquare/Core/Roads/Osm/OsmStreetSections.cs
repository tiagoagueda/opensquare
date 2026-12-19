using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Turns imported street profiles into the game's cross-sections. Streets
    /// with the same lanes share one cross-section, so a city of thousands of
    /// ways makes a few dozen.
    /// </summary>
    public sealed class OsmStreetSections
    {
        /// <summary>Preset id the imported streets carry: not a preset, but it tells the UI where they came from.</summary>
        public const string Id = "osm.street";

        readonly Dictionary<string, CrossSection> m_Made = new Dictionary<string, CrossSection>();

        /// <summary>The game's running sides: an imported railway is laid out for its kind's side, as its preset would be.</summary>
        public TrafficSides RailSides = TrafficSides.Default;

        /// <summary>The cross-section of a profile; already laid out for its traffic side, so it is not mirrored again.</summary>
        public CrossSection For(OsmStreetProfile profile)
        {
            string key = profile.Rail != null
                ? "rail " + profile.Rail.Id + " " + profile.Rail.SpeedLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : profile.ToString();
            if (m_Made.TryGetValue(key, out CrossSection made)) return made;
            made = profile.Rail != null ? MakeRail(profile.Rail, RailSides) : Make(profile);
            m_Made[key] = made;
            return made;
        }

        /// <summary>
        /// A railway's cross-section (issue #206): its formation from OSM as a
        /// railway preset is laid (<see cref="RailSections.FromRail"/>), its id
        /// the preset's, so the rules find it (level crossings, fences).
        /// </summary>
        public static CrossSection MakeRail(RailCrossSection rail, TrafficSides sides)
        {
            RailCrossSection laid = RailRules.SideOf(rail.Kind, sides) == TrafficSide.Right ? rail.Clone() : rail.Mirrored();
            return RailSections.FromRail(laid);
        }

        public static CrossSection Make(OsmStreetProfile profile)
        {
            var lanes = new List<LaneSpec>(profile.Lanes.Count);
            foreach (OsmLane lane in profile.Lanes)
            {
                lanes.Add(new LaneSpec(lane.Type, lane.Direction, lane.Width, lane.Surface, lane.Turns) { Change = lane.Change, SpeedLimit = lane.SpeedLimit, Vehicles = lane.Vehicles }); // issues #566, #923, #926
            }

            var section = new CrossSection(Id, Translations.Mark("Street from OpenStreetMap"), profile.Class, profile.SpeedLimit, lanes);
            // Its lamps as OSM's lit tag says, or its kind's default where the way says nothing (issue #1146).
            section.Lamps = profile.Lit ?? LampRules.DefaultFor(profile.Class);
            // A slip road keeps being one (issue #1244): its own grade limit, design speed and surface rank.
            section.Link = profile.Link;
            // Tram tracks in the street (issue #566): the street's own tram option, as the road tool adds it.
            if (!profile.Tram || profile.Class == RoadClass.Motorway || profile.Class == RoadClass.Footway) return section;
            section = section.WithTramTracks(true);
            // Guided trams (#1261): the tram track has a central rail, kept as its gauge.
            if (profile.TramCentralRail) return section.WithTrackGauge(CentralRail.GaugeMm);
            // The gauge of the tram way folded into the street (issue #1260); none known: standard gauge.
            return TrackGauges.IsSet(profile.TramGaugeMm) ? section.WithTrackGauge(profile.TramGaugeMm) : section;
        }
    }
}
