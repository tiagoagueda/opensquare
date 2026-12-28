using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>What the line tool has under the cursor (<see cref="TransportEditor.PickLineStop"/>): a stop, or a drawn platform's station.</summary>
    public struct LineStopPick
    {
        /// <summary>The stop: a transport facility, or a drawn <see cref="Station"/>; null for none.</summary>
        public Entity Stop;

        /// <summary>Where a line is told to call for it: naming this point finds the same stop again.</summary>
        public float3 At;

        /// <summary>The drawn platform pointed at; null at a stop that is a facility.</summary>
        public Entity Platform;

        /// <summary>Why the line cannot call there, translated or marked for translation; null when it can.</summary>
        public string Reason;

        public readonly bool Valid => Stop != Entity.Null && Reason == null;
    }

    /// <summary>The line tool's last answer about a drawn station, kept while the cursor stays on it: the check asks every vehicle of the kind. Drop it now and then, as the station may change.</summary>
    public sealed class LineStopCheck
    {
        internal (Entity station, Entity depot, TransitMode? kind, bool first) Asked;
        internal string Reason;

        public void Forget() => Asked = default;
    }

    /// <summary>
    /// The one look-up of the stop a line is given by a point on the map (#1764): the line tool, the wizard, the lines panel,
    /// the commands, the console and the state's lines all ask it, so a drawn platform's station (#1392) counts wherever an
    /// old station does. The nearer of the two is taken; an old station's own platforms give the old station.
    /// </summary>
    public static partial class TransportEditor
    {
        /// <summary>How near the cursor a stop is taken by the line tool, metres.</summary>
        public const float LinePickRadius = 15f;

        /// <summary>
        /// The stop at a point, within <paramref name="radius"/>: a facility <paramref name="accept"/> takes (null: any), or with
        /// <paramref name="drawn"/> the station of a drawn platform. <paramref name="at"/> names the same stop again;
        /// <paramref name="platform"/> is the drawn platform, null at a facility.
        /// </summary>
        public static Entity FindLineStop(EntityManager em, float3 p, float radius, Func<Entity, TransportFacilityType, bool> accept, bool drawn, out float3 at, out Entity platform)
        {
            at = p;
            platform = Entity.Null;
            Entity facility = FindFacility(em, p, radius, accept);
            float away = float.PositiveInfinity;
            if (facility != Entity.Null)
            {
                TransportFacility f = em.GetComponentData<TransportFacility>(facility);
                at = f.Position;
                away = math.distance(f.Position.xz, p.xz) <= LinePlatforms.NamedWithin ? LinePlatforms.Named : DistanceToRect(f.Footprint(TransportCatalog.Type(f.Type.ToString())), p.xz);
            }

            if (!drawn) return facility;
            Entity stop = LinePlatforms.StopAt(em, p, radius, out Entity beside, out float platformAway);
            if (stop == Entity.Null || stop == facility || platformAway >= away) return facility;
            if (em.HasComponent<TransportFacility>(stop))
            {
                // An old station pointed at by one of its own platforms.
                TransportFacility old = em.GetComponentData<TransportFacility>(stop);
                if (!(TransportCatalog.Type(old.Type.ToString()) is TransportFacilityType type) || (accept != null && !accept(stop, type))) return facility;
                at = old.Position;
                return stop;
            }

            at = StationQueries.Extent(em, beside).Middle;
            platform = beside;
            return stop;
        }

        /// <summary>The stop a line of trains, trams or road vehicles is given by a point (<see cref="FindLineStop"/>); null for none its vehicles call at.</summary>
        static Entity LineStopAt(EntityManager em, float3 p, float radius, bool rail, bool tram) =>
            FindLineStop(em, p, radius, (_, t) => rail ? t.Kind == TransportFacilityKind.RailStation : t.Kind == TransportFacilityKind.BusStop || t.Kind == TransportFacilityKind.CoachTerminal,
                rail || tram, out _, out _);

        /// <summary>
        /// The nearest stop a line of <paramref name="mode"/> may be given within <paramref name="radius"/> of a point (the lines
        /// panel's "call at the stop nearest the view"); false for none.
        /// </summary>
        public static bool NearestLineStop(EntityManager em, float3 p, float radius, TransitMode mode, out float3 at)
        {
            bool rail = TrainRoutes.KindOf(mode) != null;
            return FindLineStop(em, p, radius, (_, t) => rail ? t.Kind == TransportFacilityKind.RailStation : t.Kind == TransportFacilityKind.BusStop || t.Kind == TransportFacilityKind.CoachTerminal,
                rail || TransitSystems.Of(mode).StreetTrack, out at, out _) != Entity.Null;
        }

        /// <summary>
        /// Every place a line may be given by number (the console's <c>bus list</c>): the facilities in the order built, then the
        /// stations drawn with the station tool in theirs, each at the point that names it. An old station's platforms are the old station's.
        /// </summary>
        public static List<(Entity place, float3 at)> NumberedPlaces(EntityManager em)
        {
            var places = new List<(Entity, float3)>();
            foreach ((Entity e, TransportFacility f) in Facilities(em)) places.Add((e, f.Position));
            if (!StationQueries.Any(em)) return places;
            var stations = new SortedDictionary<int, (Entity, float3)>();
            foreach (Entity platform in StationQueries.Platforms(em))
            {
                Entity station = StationQueries.StationOf(em, platform);
                if (station == Entity.Null) continue;
                Station s = em.GetComponentData<Station>(station);
                if (s.Facility != Entity.Null && em.Exists(s.Facility)) continue;
                if (!stations.ContainsKey(s.Number)) stations[s.Number] = (station, StationQueries.Extent(em, platform).Middle);
            }

            places.AddRange(stations.Values);
            return places;
        }

        /// <summary>
        /// Whether a line whose first stop is at a point starts at a station of trains rather than a stop in the street: an old rail
        /// station, or a drawn one with a platform that is not a tram's. It settles what a combined depot's automatic line is (#433).
        /// </summary>
        public static bool AtRailStation(EntityManager em, float3 p, float radius)
        {
            Entity stop = FindLineStop(em, p, radius, (_, t) => t.IsStop, true, out _, out _);
            if (stop == Entity.Null) return false;
            if (em.HasComponent<TransportFacility>(stop))
                return TransportCatalog.Type(em.GetComponentData<TransportFacility>(stop).Type.ToString())?.Kind == TransportFacilityKind.RailStation;
            foreach (Entity platform in StationQueries.PlatformsOf(em, stop))
            {
                PlatformKind kind = em.GetComponentData<Platform>(platform).Kind;
                if (kind != PlatformKind.Tram && kind != PlatformKind.GuidedTram) return true;
            }

            return false;
        }

        /// <summary>
        /// What the line tool takes for a click at <paramref name="ground"/> (at <paramref name="deck"/> first, when the cursor is on
        /// one), for a line of <paramref name="kind"/> (null: automatic) from the depot at <paramref name="depot"/> that has
        /// <paramref name="before"/> stops already. A drawn station the line cannot call at says why (#1764).
        /// </summary>
        public static LineStopPick PickLineStop(EntityManager em, float3 depot, TransitMode? kind, int before, float3 ground, float3? deck = null, LineStopCheck last = null)
        {
            var pick = new LineStopPick();
            if (deck.HasValue) pick.Stop = FindLineStop(em, deck.Value, LinePickRadius, (_, t) => t.IsStop, true, out pick.At, out pick.Platform);
            if (pick.Stop == Entity.Null) pick.Stop = FindLineStop(em, ground, LinePickRadius, (_, t) => t.IsStop, true, out pick.At, out pick.Platform);
            if (pick.Stop == Entity.Null) pick.Reason = Translations.Mark("Click a stop or station.");
            else if (pick.Platform != Entity.Null)
            {
                Entity from = FindFacility(em, depot, 4f, t => t.IsDepot);
                TransportFacilityType type = from == Entity.Null ? null : TransportCatalog.Type(em.GetComponentData<TransportFacility>(from).Type.ToString());
                (Entity, Entity, TransitMode?, bool) asked = (pick.Stop, from, kind, before == 0);
                if (last != null && last.Asked.Equals(asked)) pick.Reason = last.Reason;
                else
                {
                    pick.Reason = DrawnStopRefusal(em, pick.Stop, type, kind, before);
                    if (last != null) (last.Asked, last.Reason) = (asked, pick.Reason);
                }
            }

            return pick;
        }

        /// <summary>
        /// Why no line of <paramref name="kind"/> (null: any the depot runs) can call at a drawn station as its stop number
        /// <paramref name="call"/> (from 0), or null when a vehicle on order today can: the line's own check at that stop alone
        /// (<see cref="LinePlatforms.CallRefusal"/>). The way there is checked when the line is opened.
        /// </summary>
        public static string DrawnStopRefusal(EntityManager em, Entity station, TransportFacilityType depot, TransitMode? kind, int call)
        {
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            bool dated = TryNow(em, out long now);
            string reason = null;
            var uses = new LinePlatforms.Uses(em, Entity.Null);
            foreach (TransitMode mode in kind.HasValue ? new[] { kind.Value } : LineKinds.AutomaticFor(depot))
            {
                if (LineCalls.KindOf(mode) == null) continue;
                foreach (TransitVehicleType vehicle in TransitVehicleCatalog.ChoicesFor(mode))
                {
                    if (dated && !TransitVehicleCatalog.Offered(vehicle, now)) continue;
                    string why = LinePlatforms.CallRefusal(em, station, vehicle, call, uses);
                    if (why == null) return null;
                    reason ??= why;
                }

                reason ??= Translations.Mark("No vehicle for this kind of line is made yet.");
            }

            return reason ?? Translations.Mark("Every point of a line must be a bus stop.");
        }

        /// <summary>Whether a line's stop is a station of the state's: an old station by its type, a drawn one by the track its platforms stand at.</summary>
        public static bool IsStateStation(EntityManager em, Entity stop)
        {
            if (stop == Entity.Null || !em.Exists(stop)) return false;
            if (em.HasComponent<TransportFacility>(stop)) return IsStateStation(TransportCatalog.Type(em.GetComponentData<TransportFacility>(stop).Type.ToString()));
            List<Entity> platforms = StationQueries.PlatformsOf(em, stop);
            foreach (Entity platform in platforms)
            {
                PlatformTrack track = StationQueries.Track(em, em.GetComponentData<Platform>(platform).Segment);
                if (track == null || !RoadCosts.IsState(track.Section)) return false;
            }

            return platforms.Count > 0;
        }

        /// <summary>Whether a drawn station takes a line's trains or trams as the wizard proposes them: with <paramref name="ends"/> where the line ends, else at a call on the way.</summary>
        static bool WizardMayCall(EntityManager em, Entity station, TransitMode mode, TransitVehicleType vehicle, bool ends) =>
            LineCalls.KindOf(mode) != null && LinePlatforms.CallRefusal(em, station, vehicle, ends ? 0 : 1) == null;

        /// <summary>The stop at a point the wizard may use for a line of the kind, old or drawn (#1764).</summary>
        static Entity WizardStopNear(EntityManager em, float3 p, float radius, TransitMode mode, TransitVehicleType vehicle, bool ends, out float3 at)
        {
            bool Takes(Entity e, TransportFacilityType t) => WizardMayCall(em, e, t, mode, vehicle);
            Entity stop = FindLineStop(em, p, radius, Takes, LineCalls.KindOf(mode) != null, out at, out Entity platform);
            if (platform == Entity.Null || WizardMayCall(em, stop, mode, vehicle, ends)) return stop;
            return FindLineStop(em, p, radius, Takes, false, out at, out _); // the drawn one does not take it: an old one near
        }
    }
}
