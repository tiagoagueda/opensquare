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
            bool tram = IsTramTrack(profile);
            string key = tram
                ? string.Join(" ", "tram", profile.Rail.TrackCount, profile.Rail.GaugeMm, profile.Rail.Electrification, profile.TramCentralRail, profile.TrackDirection,
                    profile.TrackSurface, profile.Rail.SpeedLimit.ToString(System.Globalization.CultureInfo.InvariantCulture))
                : profile.Rail != null
                ? "rail " + profile.Rail.Id + " " + profile.Rail.SpeedLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : profile.LeftHandTraffic ? profile + " left" : profile.ToString();
            if (m_Made.TryGetValue(key, out CrossSection made)) return made;
            made = tram ? MakeTramTrack(profile, RailSides) : profile.Rail != null ? MakeRail(profile.Rail, RailSides) : Make(profile);
            m_Made[key] = made;
            return made;
        }

        /// <summary>
        /// Whether a profile is a tram way off the street (<c>railway=tram</c>), laid as tram track of its own rather
        /// than as a railway (#1327). Light rail, metro and main lines (<c>railway=light_rail</c> and the rest) stay
        /// railways, with stations, signals and level crossings; trams and tram-trains run on onto light-rail track.
        /// </summary>
        public static bool IsTramTrack(OsmStreetProfile profile) => profile?.Rail != null && profile.Highway == OsmStreetNetwork.TramHighway;

        /// <summary>The fastest a track on grass is usual at, km/h: faster line lies on ballast, as the two presets do.</summary>
        const float GrassKmh = 50f;

        /// <summary>
        /// Tram track of its own from an OSM tram way (#1327), as the tram track presets lay it: tram stops stand beside
        /// it, guided trams run on it, and where it crosses a street there are no railway barriers. On the way's own
        /// surface, else a guided line's on concrete, a fast line's on ballast and the rest on grass. One track runs
        /// both ways unless OSM gives its direction.
        /// </summary>
        public static CrossSection MakeTramTrack(OsmStreetProfile profile, TrafficSides sides)
        {
            RailCrossSection rail = profile.Rail;
            int tracks = System.Math.Max(1, System.Math.Min(4, rail.TrackCount));
            Surface surface = profile.TrackSurface ?? (profile.TramCentralRail ? Surface.Concrete : rail.SpeedLimit * 3.6f > GrassKmh + 0.5f ? Surface.Ballast : Surface.Grass);
            bool ballast = surface == Surface.Ballast;
            float width = profile.TramCentralRail ? CentralRail.LaneMetres : ballast ? 3.3f : LaneType.LightRail.DefaultWidth();
            LaneSpec Edge() => surface == Surface.Grass
                ? new LaneSpec(LaneType.Planting, LaneDirection.Both, 0.8f)
                : new LaneSpec(LaneType.Buffer, LaneDirection.Both, 0.8f, surface);

            var lanes = new List<LaneSpec> { Edge() };
            for (int i = 0; i < tracks; i++)
            {
                LaneDirection direction = tracks == 1
                    ? profile.TrackDirection > 0 ? LaneDirection.Forward : profile.TrackDirection < 0 ? LaneDirection.Backward : LaneDirection.Both
                    : 2 * i + 1 < tracks ? LaneDirection.Backward : 2 * i + 1 > tracks ? LaneDirection.Forward : LaneDirection.Both;
                // The lanes keep the trams' running side by turning round where it is not the road's (LaneNetworkBuilder):
                // a one-way track is turned here first, so it ends as OSM has it.
                if (tracks == 1 && sides.Tram != sides.Road) direction = Opposite(direction);
                lanes.Add(new LaneSpec(LaneType.LightRail, direction, width, surface));
            }

            lanes.Add(Edge());
            string id = tracks == 1 ? RoadPresets.TramSingleTrack : ballast ? RoadPresets.TramTrackBallast : RoadPresets.TramTrack;
            string name = tracks == 1 ? Translations.Mark("Single tram track from OpenStreetMap") : Translations.Mark("Tram track from OpenStreetMap");
            var section = new CrossSection(id, name, RoadClass.Local, rail.SpeedLimit, lanes)
            {
                Overhead = rail.Electrification == Electrification.None ? OverheadWires.None : OverheadWires.TramCatenary,
                TrackGaugeMm = profile.TramCentralRail ? CentralRail.GaugeMm : rail.GaugeMm,
            };
            section = section.WithMappedTracks(true); // #1319
            return sides.Road == TrafficSide.Right ? section : section.Mirrored();
        }

        static LaneDirection Opposite(LaneDirection d) =>
            d == LaneDirection.Forward ? LaneDirection.Backward : d == LaneDirection.Backward ? LaneDirection.Forward : d;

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

        /// <summary>
        /// Gives a one-way street the tram track that runs against its traffic (#1327), on the side the other way's
        /// traffic would keep to; the track with the traffic stays only where trams run that way too.
        /// </summary>
        static void TramsAgainstTraffic(CrossSection section, bool with, bool leftHandTraffic)
        {
            int track = section.Lanes.FindIndex(l => l.Type == LaneType.LightRail);
            if (track < 0) return;
            LaneSpec against = section.Lanes[track];
            against.Direction = Opposite(against.Direction);
            if (!with) section.Lanes.RemoveAt(track);
            bool Carriageway(LaneSpec l) => l.Type == LaneType.Driving || l.Type == LaneType.Bus || l.Type == LaneType.LightRail;
            int at = leftHandTraffic ? section.Lanes.FindLastIndex(Carriageway) + 1 : section.Lanes.FindIndex(Carriageway);
            section.Lanes.Insert(at, against);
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
            if (profile.TramAgainst) TramsAgainstTraffic(section, profile.TramWith, profile.LeftHandTraffic); // #1327
            section = section.WithMappedTracks(true); // #1319
            // Guided trams (#1261): the tram track has a central rail, kept as its gauge.
            if (profile.TramCentralRail) return section.WithTrackGauge(CentralRail.GaugeMm);
            // The gauge of the tram way folded into the street (issue #1260); none known: standard gauge.
            return TrackGauges.IsSet(profile.TramGaugeMm) ? section.WithTrackGauge(profile.TramGaugeMm) : section;
        }
    }
}
