using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>The stretch of drawn platform a parcel place is on now (<see cref="FreightQueries.ParcelsOn"/>).</summary>
    public struct ParcelStretch
    {
        public Entity Platform, Segment;

        /// <summary>Metres along the segment, and the side of it the platform is on.</summary>
        public float From, To;
        public sbyte Side;

        /// <summary>The platform's width, metres.</summary>
        public float Width;

        /// <summary>Why the place is closed, English, translated when shown; null while it is open. The rest is not set then.</summary>
        public string Closed;

        public readonly float Length => Closed != null ? 0f : To - From;
    }

    /// <summary>
    /// Parcel places (#1363, 2.19), each on a stretch of a drawn platform. The platform may change under it: splitting and
    /// joining track gives it another segment, other metres and even another side. So the place keeps its two ends as points
    /// on the platform, put there when the player draws it and never moved since, and where it is now is found from them.
    /// </summary>
    public static partial class FreightQueries
    {
        // How far a point of a place may lie off a platform's edges and still be on it, metres: what rounding and a track redrawn under it move it.
        const float OnDeck = 0.5f;

        // Finding a point along a bent track is good to some centimetres: a place as long as the least one stays open.
        const float Slack = 0.5f;

        /// <summary>
        /// Where a parcel place is now: its ends brought onto its own platform, or, where too little of that is left, onto the
        /// platform that has most of it (the rest of one that was split, one built again there; of two alike the lowest id).
        /// Closed, with the reason, while no platform has the least a train needs; it opens again when one is back.
        /// </summary>
        public static ParcelStretch ParcelsOn(EntityManager em, in LoadingPlace place)
        {
            float least = FreightPlaceRules.Current.Of(LoadingPlaceKind.ParcelPlatform)?.MinLength ?? 20f;
            string why = PlatformGone;
            if (place.Platform != Entity.Null && em.Exists(place.Platform) && em.HasComponent<Platform>(place.Platform))
            {
                ParcelStretch own = Brought(em, place.Platform, place, true);
                if (own.Closed == null && own.Length >= least - Slack) return own;
                why = own.Closed ?? PlatformTooShort;
            }

            var best = new ParcelStretch { Closed = why };
            foreach (Entity e in StationQueries.Platforms(em))
            {
                if (e == place.Platform) continue;
                ParcelStretch other = Brought(em, e, place, false);
                if (other.Closed != null || other.Length < least - Slack) continue;
                if (best.Closed == null && (other.Length < best.Length || (other.Length == best.Length && PersistentIds.Of(em, e) > PersistentIds.Of(em, best.Platform)))) continue;
                best = other;
            }

            return best;
        }

        // A place's ends brought onto one platform. Of another than its own they must lie on its deck, or it is a neighbour.
        static ParcelStretch Brought(EntityManager em, Entity platform, in LoadingPlace place, bool own)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            var no = new ParcelStretch { Closed = PlatformGone };
            PlatformTrack track = p.Segment == Entity.Null || !em.Exists(p.Segment) ? null : StationQueries.Track(em, p.Segment);
            if (track == null || !FreightKind(track) || p.Legacy) return no;
            float a = PlatformDrawing.Along(track, new float3(place.EndA.x, 0f, place.EndA.y)), b = PlatformDrawing.Along(track, new float3(place.EndB.x, 0f, place.EndB.y));
            float from = FreightSpans.Round(math.clamp(math.min(a, b), p.From, p.To)), to = FreightSpans.Round(math.clamp(math.max(a, b), p.From, p.To));
            // Nothing moved: the metres it was drawn with, to the centimetre.
            if (p.Segment == place.Segment && p.Side == place.Side && math.abs(from - place.From) < 0.1f && math.abs(to - place.To) < 0.1f) (from, to) = (place.From, place.To);
            if (!own && !(to > from && OnDeckOf(track, p, place, a, b))) return no;
            if (to > from && PlatformBuilds.LevelOf(em, p.Segment, from, to) != StationLevel.Surface) return new ParcelStretch { Closed = PlatformOffGround };
            return new ParcelStretch { Platform = platform, Segment = p.Segment, From = from, To = to, Side = p.Side, Width = p.Width };
        }

        static bool OnDeckOf(PlatformTrack track, in Platform p, in LoadingPlace place, float a, float b)
        {
            float edge = PlatformGeometry.EdgeOffset(track.Section, p.Side);
            if (float.IsNaN(edge)) edge = PlatformGeometry.TrackToEdge;
            Bezier3 curve = track.Curve;
            int side = p.Side;
            float width = p.Width;
            bool Off(float2 at)
            {
                float across = PlatformDrawing.Across(curve, new float3(at.x, 0f, at.y), side) - edge;
                return across < -OnDeck || across > width + OnDeck;
            }

            // An end beyond the platform says nothing: the track may bend away before it.
            bool aOn = a > p.From - OnDeck && a < p.To + OnDeck, bOn = b > p.From - OnDeck && b < p.To + OnDeck;
            if (aOn || bOn) return !((aOn && Off(place.EndA)) || (bOn && Off(place.EndB)));
            float middle = track.Arc.TAt((math.max(math.min(a, b), p.From) + math.min(math.max(a, b), p.To)) * 0.5f);
            Rect2 deck = LoadingPlaceChecks.StretchOf(track, middle, middle, side, width);
            return PlatformGeometry.PointSegment(deck.Centre, place.EndA, place.EndB) <= width * 0.5f + OnDeck;
        }

        static bool FreightKind(PlatformTrack track) => RailSections.RailOf(track.Section) is RailCrossSection rail && (rail.Kind == RailKind.Heavy || rail.Kind == RailKind.Commuter);

        /// <summary>Metres of a parcel place still on its platform; under the least, 0 and why it is closed.</summary>
        public static float PlatformStretch(EntityManager em, in LoadingPlace place, out string closed)
        {
            ParcelStretch on = ParcelsOn(em, place);
            closed = on.Closed;
            return on.Length;
        }

        /// <summary>Puts a parcel place on a platform as the player draws it: its stretch there and its two ends as points on the middle of the deck.</summary>
        internal static void PutOnPlatform(EntityManager em, ref LoadingPlace place, Entity segment, sbyte side)
        {
            PlatformTrack track = StationQueries.Track(em, segment);
            if (track == null) return;
            place.Segment = segment;
            place.Side = side;
            place.Platform = PlatformUnder(em, segment, side, place.From, place.To);
            float ta = track.Arc.TAt(place.From), tb = track.Arc.TAt(place.To);
            float2 a = LoadingPlaceChecks.StretchOf(track, ta, ta, side, place.Width).Centre, b = LoadingPlaceChecks.StretchOf(track, tb, tb, side, place.Width).Centre;
            place.EndA = new float2(FreightSpans.Round(a.x), FreightSpans.Round(a.y));
            place.EndB = new float2(FreightSpans.Round(b.x), FreightSpans.Round(b.y));
        }

        /// <summary>The platform on a side of a track that has most of a stretch; null for none.</summary>
        static Entity PlatformUnder(EntityManager em, Entity segment, int side, float from, float to)
        {
            Entity best = Entity.Null;
            float most = 0f;
            foreach (Entity e in StationQueries.PlatformsOn(em, segment))
            {
                Platform p = em.GetComponentData<Platform>(e);
                float shared = math.min(to, p.To) - math.max(from, p.From);
                if (p.Side != side || shared <= most) continue;
                most = shared;
                best = e;
            }

            return best;
        }

        /// <summary>The check of one on the drawn platform beside a track there; of one that stands (its id given), on the platform it is on now.</summary>
        public static LoadingPlacePlan CheckPlatform(EntityManager em, Entity segment, in LoadingPlaceRequest request)
        {
            LoadingPlaceRequest r = request;
            Entity self = r.Id != 0 ? ById<LoadingPlace>(em, r.Id) : Entity.Null;
            if (self != Entity.Null)
            {
                ParcelStretch on = ParcelsOn(em, em.GetComponentData<LoadingPlace>(self));
                if (on.Closed != null) return Refused(r, on.Closed);
                segment = on.Segment;
                r.Side = on.Side;
            }

            PlatformTrack track = StationQueries.Track(em, segment);
            if (track == null) return Refused(r, NoTrack);
            bool drawn = math.isfinite(r.From) && math.isfinite(r.To) && r.To > r.From;
            Entity platform = drawn ? PlatformUnder(em, segment, r.Side, r.From, r.To) : Entity.Null;
            if (platform == Entity.Null) return Refused(r, NoPlatform);
            Platform p = em.GetComponentData<Platform>(platform);
            r.Width = p.Width;
            var ground = new List<Rect2>();
            Strip(track, math.max(r.From, p.From), math.min(r.To, p.To), r.Side, p.Width, ground);
            Entity terminal = self != Entity.Null ? TerminalOf(em, self) : JoinsParcels(em, ground);
            Sorts(em, terminal, ref r);
            LoadingPlacePlan plan = LoadingPlaceChecks.OnPlatform(r, p.From, p.To, p.Width, RailSections.RailOf(track.Section)?.Kind ?? RailKind.LightRail, p.Legacy,
                PlatformBuilds.LevelOf(em, segment, r.From, r.To) == StationLevel.Surface, LinePlatforms.LinesAt(em, platform).Count > 0, null, null);
            if (!plan.Allowed) return plan;
            string reason = self == Entity.Null && LotUnder(em, ground, out _) != Entity.Null ? LoadingPlaceChecks.NotAtFirms
                : ParcelsAt(em, platform, r.From, r.To, self) ? PlaceThere : terminal == Entity.Null && NoNumberLeft(em) ? TooMany : null;
            if (reason != null) return plan.Refuse(reason);
            plan.SayOn(0, ParcelsNearDanger(em, ground, self));
            return plan;
        }

        // Dangerous goods too near a parcel place, as a rack is refused near one; of one that stands, not those it is too near to already.
        static Judgement ParcelsNearDanger(EntityManager em, List<Rect2> ground, Entity self)
        {
            var sites = new List<HazardSite>();
            foreach (HazardPart p in FreightHazards(em)) sites.Add(p.Site);
            sites.AddRange(OtherHazards(em));
            var parcels = new HazardSite { Kind = HazardSiteKind.Place };
            if (self != Entity.Null)
            {
                var now = new List<Rect2>();
                Footprint(em, self, now);
                sites.RemoveAll(s => now.Exists(r => HazardSources.TooNear(new HazardSite { Kind = HazardSiteKind.Place, Footprint = r }, s)));
            }

            Judgement worst = Judgement.Ok;
            foreach (Rect2 r in ground)
            {
                parcels.Footprint = r;
                worst = Judgement.Worst(worst, HazardZones.Site(parcels, sites));
            }

            return worst;
        }

        /// <summary>Whether a terminal is for parcels: its trains stand on the running line, so it has no points of its own.</summary>
        public static bool IsParcels(EntityManager em, Entity terminal) =>
            terminal != Entity.Null && Of<LoadingPlace>(em, terminal).Exists(e => em.GetComponentData<LoadingPlace>(e).Kind == LoadingPlaceKind.ParcelPlatform);

        // A plan refused before it is judged, all of it in the refusal's colour.
        static LoadingPlacePlan Refused(in LoadingPlaceRequest r, string reason)
        {
            var plan = new LoadingPlacePlan { Request = r };
            if (r.To > r.From) plan.Stretches.Add((r.From, r.To, new Judgement(LimitVerdict.Refuse, reason, 0f, 0f)));
            return plan.Refuse(reason);
        }

        /// <summary>Whether another parcel place has any of a stretch of a platform; a closed one keeps what is left of it, for it opens again with the rest.</summary>
        static bool ParcelsAt(EntityManager em, Entity platform, float from, float to, Entity except)
        {
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (e == except || p.Host != LoadingHost.Platform) continue;
                ParcelStretch on = ParcelsOn(em, p);
                if (on.Closed != null) on = Brought(em, platform, p, p.Platform == platform);
                if (on.Closed == null && on.Platform == platform && on.From < to - 0.01f && on.To > from + 0.01f) return true;
            }

            return false;
        }

        /// <summary>Where a new parcel place may lie against something on a platform: its ends and those of the other parcel places there.</summary>
        public static void ParcelMarks(EntityManager em, Entity platform, Entity except, List<float> into)
        {
            into.Clear();
            Platform p = em.GetComponentData<Platform>(platform);
            into.Add(p.From);
            into.Add(p.To);
            foreach (Entity e in All<LoadingPlace>(em))
            {
                if (e == except || !IsOnPlatform(em, e)) continue;
                ParcelStretch on = ParcelsOn(em, em.GetComponentData<LoadingPlace>(e));
                if (on.Closed != null || on.Platform != platform) continue;
                into.Add(on.From);
                into.Add(on.To);
            }
        }

        /// <summary>A place as it is now: a parcel place with the track and the metres its platform has given it, no track while it is closed; any other as it is.</summary>
        public static LoadingPlace Now(EntityManager em, LoadingPlace place)
        {
            if (place.Host != LoadingHost.Platform) return place;
            ParcelStretch on = ParcelsOn(em, place);
            (place.Platform, place.Segment, place.From, place.To, place.Side, place.Width) = (on.Platform, on.Segment, on.From, on.To, on.Side, on.Closed != null ? place.Width : on.Width);
            return place;
        }

        /// <summary>Why a parcel place cannot go back where it was: another is there now. Null when it can, also with its platform gone: it is closed then.</summary>
        internal static string ParcelRefusal(EntityManager em, in LoadingPlace place, Entity except)
        {
            ParcelStretch on = ParcelsOn(em, place);
            // The little that is left of its platform may have another place on it by now.
            if (on.Closed != null && place.Platform != Entity.Null) on = Brought(em, place.Platform, place, true);
            return on.Closed == null && ParcelsAt(em, on.Platform, on.From, on.To, except) ? PlaceThere : null;
        }

        /// <summary>
        /// The terminal a parcel place joins, always one for parcels alone: a parcel terminal near, or a gate, road docks or
        /// a shed with nothing else yet; null for a new one.
        /// </summary>
        internal static Entity JoinsParcels(EntityManager em, List<Rect2> ground)
        {
            Sorted(em, out HashSet<Entity> goods, out _);
            return Joins(em, ground, FreightPartChecks.JoinReach, parcelsToo: true, goods);
        }

        /// <summary>Whether a terminal is of the other sort than a part for parcels, or for goods; one with only gates, road docks and sheds is of neither.</summary>
        internal static bool IsOther(EntityManager em, Entity terminal, bool parcelPart)
        {
            if (terminal == Entity.Null) return false;
            Sorted(em, out HashSet<Entity> goods, out HashSet<Entity> parcels);
            return (parcelPart ? goods : parcels).Contains(terminal);
        }

        // The terminals that take whole goods, and those for parcels alone.
        static void Sorted(EntityManager em, out HashSet<Entity> goods, out HashSet<Entity> parcels)
        {
            goods = new HashSet<Entity>();
            parcels = new HashSet<Entity>();
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Kind == LoadingPlaceKind.ParcelPlatform) parcels.Add(p.Terminal);
                else if (p.Kind != LoadingPlaceKind.GoodsDockRoad) goods.Add(p.Terminal);
            }

            foreach (Entity e in All<FreightStorage>(em))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                if (s.Kind != FreightStorageKind.Shed) goods.Add(s.Terminal);
            }

            // What was an old yard takes goods, whatever is left of it.
            foreach (Entity e in All<FreightTerminal>(em))
            {
                if (em.GetComponentData<FreightTerminal>(e).Facility != Entity.Null) goods.Add(e);
            }

            goods.ExceptWith(parcels);
        }

        // What is said against a parcel place as it stands: why it is closed, dangerous goods near, a platform narrower than it should be, or that passengers wait there too.
        static string ParcelWarning(EntityManager em, in LoadingPlace p)
        {
            ParcelStretch on = ParcelsOn(em, p);
            if (on.Closed != null) return on.Closed;
            PlatformTrack track = StationQueries.Track(em, on.Segment);
            Platform platform = em.GetComponentData<Platform>(on.Platform);
            var r = new LoadingPlaceRequest { Kind = p.Kind, Host = p.Host, From = on.From, To = on.To, Side = on.Side, Width = on.Width };
            LoadingPlacePlan plan = LoadingPlaceChecks.OnPlatform(r, platform.From, platform.To, platform.Width, RailSections.RailOf(track.Section).Kind, false, true,
                LinePlatforms.LinesAt(em, on.Platform).Count > 0, null, null);
            var ground = new List<Rect2>();
            Strip(track, on.From, on.To, on.Side, on.Width, ground);
            Judgement danger = ParcelsNearDanger(em, ground, Entity.Null);
            if (danger.IsRefused || (danger.IsWarning && !plan.Warns)) return danger.Reason;
            return plan.Warns ? plan.Reason : null;
        }

        /// <summary>The lines whose passengers wait on the platform a parcel place is on, by number: they share its track.</summary>
        public static List<int> PassengerLines(EntityManager em, in LoadingPlace place)
        {
            ParcelStretch on = ParcelsOn(em, place);
            return on.Closed != null ? new List<int>() : LinePlatforms.LinesAt(em, on.Platform);
        }

        // The track a parcel train stands on beside a stretch, at its middle.
        static float3 StandsAt(EntityManager em, in ParcelStretch on)
        {
            PlatformTrack track = StationQueries.Track(em, on.Segment);
            float t = track.Arc.TAt((on.From + on.To) * 0.5f);
            return LineCalls.TrackBeside(track.Section, on.Side, out float offset, out _) ? PlatformGeometry.Beside(track.Curve, t, offset) : track.Curve.Position(t);
        }

        /// <summary>
        /// Gives the terminals their parcel platforms: each open stretch is a track its trains are worked at, and they stop at
        /// the longest that reaches the line, the first of two alike. One with none open says why.
        /// </summary>
        static void PutParcels(EntityManager em, List<(TerminalModel model, ParcelStretch on)> parcels, HashSet<long> reached)
        {
            var stops = new Dictionary<TerminalModel, (bool reached, float length)>();
            foreach ((TerminalModel m, ParcelStretch on) in parcels)
            {
                if (on.Closed != null)
                {
                    if (!stops.ContainsKey(m)) m.PlatformClosed ??= on.Closed;
                    continue;
                }

                m.PlatformClosed = null;
                long segment = (long)PersistentIds.Of(em, on.Segment);
                bool joined = reached.Contains(segment);
                m.Tracks.Add(new TerminalTrack { Segment = segment, Role = RoleOf(em, on.Segment), Length = on.Length, HasPlace = true });
                m.Connected |= joined;
                if (stops.TryGetValue(m, out (bool reached, float length) best) && (best.reached != joined ? best.reached : best.length >= on.Length)) continue;
                stops[m] = (joined, on.Length);
                PutStop(m, StandsAt(em, on).xz);
            }
        }

        /// <summary>
        /// Where a parcel terminal's trains call: at its platform's own track, centred on its stretch, so that they keep the
        /// others off it as any train at a platform does. Null for another terminal, or one without a stretch open.
        /// </summary>
        public static PlatformStop? ParcelStop(EntityManager em, TerminalModel terminal)
        {
            if (terminal == null || !terminal.Parcels || !terminal.HasStop) return null;
            foreach (Entity e in Of<LoadingPlace>(em, TerminalByNumber(em, terminal.Number)))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host != LoadingHost.Platform) continue;
                ParcelStretch on = ParcelsOn(em, p);
                if (on.Closed != null) continue;
                float3 at = StandsAt(em, on);
                if (FreightSpans.Round(at.x) != terminal.StopX || FreightSpans.Round(at.z) != terminal.StopZ) continue;
                // Nobody waits for it: no room, doors or number of the station's.
                return new PlatformStop { Track = at, Length = on.Length, HeightMm = em.GetComponentData<Platform>(on.Platform).HeightMm, Key = (long)PersistentIds.Of(em, on.Platform) };
            }

            return null;
        }

        static bool IsOnPlatform(EntityManager em, Entity e) => em.HasComponent<LoadingPlace>(e) && em.GetComponentData<LoadingPlace>(e).Host == LoadingHost.Platform;

        /// <summary>The track a place is beside now; null on the ground and for a closed parcel place.</summary>
        internal static Entity TrackUnder(EntityManager em, in LoadingPlace p) => p.Host == LoadingHost.Platform ? ParcelsOn(em, p).Segment : p.Segment;

        // The ground of a parcel place: its stretch of platform; where there is none, the strip between the points it kept, so that it can still be picked and taken away.
        static void ParcelGround(EntityManager em, in LoadingPlace p, List<Rect2> into)
        {
            ParcelStretch on = ParcelsOn(em, p);
            if (on.Closed == null)
            {
                Strip(StationQueries.Track(em, on.Segment), on.From, on.To, on.Side, on.Width, into);
                return;
            }

            float2 along = p.EndB - p.EndA;
            float length = math.length(along);
            into.Add(new Rect2((p.EndA + p.EndB) * 0.5f, length > 0.01f ? along / length : new float2(0f, 1f), new float2(p.Width, math.max(0.1f, length)) * 0.5f));
        }

        // Whether a parcel place may have ground within some metres of a box, told from the points it kept: its track bends no further off them than half their distance.
        static bool ParcelsMayReach(in LoadingPlace p, float4 box, float within) =>
            PlatformGeometry.Gap(box, new float4(math.min(p.EndA, p.EndB), math.max(p.EndA, p.EndB))) <= p.Width + math.distance(p.EndA, p.EndB) * 0.5f + 1f + within;

        // TRANSLATORS: why parcels are not loaded at a railway station any more: the platform they were loaded at has been removed.
        static readonly string PlatformGone = Translations.Mark("Its platform is gone");
        // TRANSLATORS: why parcels are not loaded at a railway station any more: the platform was shortened, and a parcel train needs at least 20 m of it.
        static readonly string PlatformTooShort = Translations.Mark("Too little of its platform is left");
        // TRANSLATORS: why parcels are not loaded at a railway station any more: its track now runs on a bridge or in a tunnel, where the vans cannot reach it.
        static readonly string PlatformOffGround = Translations.Mark("Its platform is no longer at ground level");
        // TRANSLATORS: why a parcel platform cannot be drawn at the pointer: parcels are loaded on a passenger platform the player has drawn, and there is none.
        static readonly string NoPlatform = Translations.Mark("Draw it along a platform");
    }
}
