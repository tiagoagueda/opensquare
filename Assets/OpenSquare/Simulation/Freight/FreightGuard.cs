using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The track editor's guard for freight loading places (#1363), asked beside <see cref="Stations.PlatformGuard"/> and
    /// of the same shape: each answers null (allowed) or the reason, an English text marked for translation. A city without
    /// loading places pays one empty query.
    /// </summary>
    public static class FreightGuard
    {
        static List<Entity> On(EntityManager em, Entity segment)
        {
            var places = new List<Entity>();
            if (FreightQueries.Any(em)) FreightQueries.PlacesOn(em, segment, places);
            return places;
        }

        /// <summary>Why removing a segment is refused: a loading place stands beside it.</summary>
        public static string RemovalRefusal(EntityManager em, Entity segment) => On(em, segment).Count > 0 ? PlaceOnTrack : null;

        /// <summary>Why a junction at <paramref name="t"/> on a segment is refused: it falls on a loading place, or too near one for a switch.</summary>
        public static string SplitRefusal(EntityManager em, Entity segment, float t)
        {
            List<Entity> places = On(em, segment);
            if (places.Count == 0 || !em.HasComponent<RoadSegment>(segment)) return null;
            float along = new ArcLength(em.GetComponentData<RoadSegment>(segment).Curve).DistanceAt(t);
            float clear = PlatformTrack.SwitchClear(SegmentCrossSection.Read(em, segment));
            foreach (Entity e in places)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (FreightSpans.TooNear(along, p.From, p.To, clear)) return JunctionAtPlace;
            }

            return null;
        }

        /// <summary>Why a new road ending on a node is refused: the node would become a junction beside a loading place, or track would run on from the end a lorry ramp stands at.</summary>
        public static string NodeRefusal(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !FreightQueries.Any(em)) return null;
            int arms = StationQueries.Arms(em, node);
            if (arms < 2) return arms == 1 && RampAtEnd(em, node) ? TrackEndsAtRamp : null;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, true))
            {
                if (!em.HasComponent<RoadSegment>(s.Segment)) continue;
                List<Entity> places = On(em, s.Segment);
                if (places.Count == 0) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                float along = data.Start == node ? 0f : new ArcLength(data.Curve).Length;
                float clear = PlatformTrack.SwitchClear(SegmentCrossSection.Read(em, s.Segment));
                foreach (Entity e in places)
                {
                    LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                    if (FreightSpans.TooNear(along, p.From, p.To, clear)) return JunctionAtPlace;
                }
            }

            return null;
        }

        // Whether a lorry ramp (#1363) stands at the end of the one track of a node: lorries drive on over that end.
        static bool RampAtEnd(EntityManager em, Entity node)
        {
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, true))
            {
                if (!em.HasComponent<RoadSegment>(s.Segment)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                foreach (Entity e in On(em, s.Segment))
                {
                    LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                    if (p.Kind != LoadingPlaceKind.RollingRoadRamp) continue;
                    float length = new ArcLength(data.Curve).Length;
                    if (data.Start == node ? p.From <= LoadingPlaceChecks.EndReach : p.To >= length - LoadingPlaceChecks.EndReach) return true;
                }
            }

            return false;
        }

        /// <summary>Why rebuilding a segment as another section is refused: its loading places could not stay, or a wider road would be too near dangerous goods.</summary>
        public static string SectionRefusal(EntityManager em, Entity segment, CrossSection to)
        {
            if (segment == Entity.Null || to == null) return null;
            if (FreightZones.WideningRefusal(em, segment, to) is string zone) return zone;
            List<Entity> places = On(em, segment);
            if (places.Count == 0 || PlatformGuard.SameTrack(SegmentCrossSection.Read(em, segment), to)) return null;
            PlatformTrack track = StationQueries.Track(em, segment);
            if (track == null) return null;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            track.Section = to;
            float clear = PlatformTrack.SwitchClear(to);
            track.StartClear = math.max(clear, data.StartTrim);
            track.EndClear = math.max(clear, data.EndTrim);
            foreach (Entity e in places)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (to.Network != TrackNetwork.Rail) return PlaceOnTrack;
                // Squeezed into the ground of a yard that was converted: only its own kind of track fits it.
                if ((p.Flags & PlaceFlags.Exempt) != 0) return OtherTrack;
                var r = new LoadingPlaceRequest { Kind = p.Kind, Flags = p.Flags & ~(PlaceFlags.DangerousGoods | PlaceFlags.Reefer | PlaceFlags.FoodGrade), Product = p.Product, From = p.From, To = p.To, Side = p.Side, Width = p.Width };
                LoadingPlacePlan now = LoadingPlaceChecks.OnTrack(r, track, FreightQueries.RoleOf(em, segment), (p.Flags & PlaceFlags.FirmOwned) != 0, null, null, null, null);
                if (!now.Allowed) return now.Reason;
            }

            return null;
        }

        /// <summary>The same for a deck built of several segments.</summary>
        public static string SectionRefusal(EntityManager em, IReadOnlyList<Entity> segments, CrossSection to)
        {
            if (segments == null || !FreightZones.HasDanger(em)) return null;
            foreach (Entity segment in segments)
            {
                if (SectionRefusal(em, segment, to) is string reason) return reason;
            }

            return null;
        }

        /// <summary>
        /// Why a road or track of a section is refused: on the level its width would cover a part of a terminal, as
        /// <see cref="FreightQueries.SiteRefusal"/> has it for a part drawn beside a road there. One on a bridge or in a tunnel
        /// passes where it keeps <see cref="HazardZones.PassClearance"/> from the ground there; a road may end at a gate.
        /// </summary>
        public static string CrossingRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, CrossSection section) =>
            !FreightQueries.Any(em) ? null
            : CrossingRefusal(em, curve, startY, endY, mayPassOverOrUnder, section.Network == TrackNetwork.Road, FreightQueries.RoomOf(section, section.HalfWidth), section.HalfWidth, null);

        /// <summary>The same for one laid again by an undo (#1646): what stood by it before, <paramref name="stood"/>, does not count against it.</summary>
        /// <param name="takes">The metres it takes to each side (<see cref="FreightQueries.RoomOf"/>).</param>
        internal static string CrossingRefusal(EntityManager em, in Bezier3 curve, float startY, float endY, bool mayPassOverOrUnder, bool road, float takes, float halfWidth, FreightStood stood)
        {
            if (!FreightQueries.Any(em)) return null;
            // A hand's breadth of grace: what was drawn right at its edge.
            float room = math.max(0f, takes - 0.1f);
            List<Entity> parts = FreightQueries.All<LoadingPlace>(em);
            parts.AddRange(FreightQueries.All<FreightStorage>(em));
            parts.AddRange(FreightQueries.All<TerminalPart>(em));
            float4 reach = curve.BoundsXZ();
            int samples = 0;
            var ground = new List<Rect2>();
            foreach (Entity e in parts)
            {
                if (!FreightQueries.MayReach(em, e, reach, room)) continue;
                // A parcel place lies on a platform, which keeps track and roads off by itself.
                if (em.HasComponent<LoadingPlace>(e) && em.GetComponentData<LoadingPlace>(e).Host == LoadingHost.Platform) continue;
                FreightStood.Part was = stood?.Of(em, e) ?? FreightStood.Part.New;
                if (was == FreightStood.Part.Stood) continue;
                ground.Clear();
                FreightQueries.Footprint(em, e, ground);
                float keeps = room, inset = 0f;
                if (em.HasComponent<LoadingPlace>(e))
                {
                    // Track may run on from the end of a stretch that lies beside or over its own track: only its middle counts.
                    if (RunsOn(em, em.GetComponentData<LoadingPlace>(e), curve)) (keeps, inset) = (0f, 0.5f);
                }
                else if (em.HasComponent<TerminalPart>(e))
                {
                    if (road && ground.Count > 0 && EndsAt(ground[0], curve, halfWidth)) continue;
                    // A converted yard's gate stands on its old edge, where the road comes in.
                    if (em.GetComponentData<FreightTerminal>(em.GetComponentData<TerminalPart>(e).Terminal).Facility != Entity.Null) keeps = 0f;
                }

                if (was == FreightStood.Part.Back)
                {
                    // It was put back before the track: a gantry may span it, the rest stands beside it.
                    if (em.HasComponent<LoadingPlace>(e) && em.GetComponentData<LoadingPlace>(e).Kind == LoadingPlaceKind.ContainerGantry) continue;
                    (keeps, inset) = (0f, 0.5f);
                }

                foreach (Rect2 piece in ground)
                {
                    Rect2 r = piece;
                    float4 box = r.Bounds();
                    if (PlatformGeometry.Gap(reach, box) > keeps) continue;
                    r.HalfSize = math.max(r.HalfSize - inset, 0.1f);
                    float height = MapSession.GroundHeight(r.Centre.x, r.Centre.y);
                    if (samples == 0) samples = math.max(2, (int)math.ceil(curve.Length() / 2f));
                    for (int k = 0; k <= samples; k++)
                    {
                        float t = k / (float)samples;
                        float2 p = curve.Position(t).xz;
                        if (p.x < box.x - keeps || p.x > box.z + keeps || p.y < box.y - keeps || p.y > box.w + keeps) continue;
                        if (mayPassOverOrUnder && math.abs(math.lerp(startY, endY, t) - height) >= HazardZones.PassClearance) continue;
                        if (TransportEditor.DistanceToRect(r, p) <= keeps) return CrossesPlace;
                    }
                }
            }

            return null;
        }

        // Whether a road comes up to a gate and stops: one end is at it, and it does not go out at the back (towards the terminal).
        static bool EndsAt(in Rect2 gate, in Bezier3 curve, float within)
        {
            if (math.min(TransportEditor.DistanceToRect(gate, curve.A.xz), TransportEditor.DistanceToRect(gate, curve.D.xz)) > within) return false;
            float2 back = gate.Centre - gate.Forward * gate.HalfSize.y, side = gate.Right * gate.HalfSize.x, depth = gate.Forward * 0.1f;
            return PlatformGeometry.FirstCrossing(curve, new[] { back - side, back + side, back + side + depth, back - side + depth }) < 0f;
        }

        // Whether a new track starts or ends where a place's own track does.
        static bool RunsOn(EntityManager em, in LoadingPlace p, in Bezier3 curve)
        {
            if (p.Host == LoadingHost.Ground || p.Segment == Entity.Null || !em.Exists(p.Segment) || !em.HasComponent<RoadSegment>(p.Segment)) return false;
            RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
            foreach (Entity node in new[] { s.Start, s.End })
            {
                float2 at = em.GetComponentData<RoadNode>(node).Position.xz;
                if (math.min(math.distance(at, curve.A.xz), math.distance(at, curve.D.xz)) < 0.5f) return true;
            }

            return false;
        }

        /// <summary>Why a platform may not stand there: a loading place does; null when none does, and then it is another platform.</summary>
        public static string PlatformRefusal(EntityManager em, Entity segment, int side, float from, float to) =>
            FreightQueries.Any(em) && FreightQueries.Overlapping(em, segment, side, from, to) != Entity.Null ? PlaceThere : null;

        /// <summary>
        /// Why removing or moving placed assets is refused: a loading place stands beside the track of one of their decks.
        /// One that belongs to a converted yard or a landmark (exempt) goes with it.
        /// </summary>
        public static string DeckRemovalRefusal(EntityManager em, ICollection<int> assetIds)
        {
            if (assetIds == null || assetIds.Count == 0 || !FreightQueries.Any(em)) return null;
            foreach (Entity e in FreightQueries.All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if ((p.Flags & PlaceFlags.Exempt) != 0 || p.Host == LoadingHost.Platform || p.Segment == Entity.Null || !em.Exists(p.Segment) || !em.HasComponent<LandmarkDeck>(p.Segment)) continue;
                if (assetIds.Contains(em.GetComponentData<LandmarkDeck>(p.Segment).AssetId)) return PlaceOnDeck;
            }

            return null;
        }

        /// <summary>Tells the player which terminal loses a loading place when its track goes by force.</summary>
        public static void NoticeForcedRemoval(EntityManager em, Entity segment)
        {
            List<Entity> places = On(em, segment);
            if (places.Count == 0) return;
            var names = new List<string>();
            foreach (Entity e in places)
            {
                Entity terminal = em.GetComponentData<LoadingPlace>(e).Terminal;
                if (terminal == Entity.Null || !em.Exists(terminal)) continue;
                string name = FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(terminal));
                if (!names.Contains(name)) names.Add(name);
            }

            if (names.Count == 0) return;
            using EntityQuery clock = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            long nowMs = clock.TryGetSingleton(out SimClock c) ? c.CalendarMs : 0;
            float3 at = em.HasComponent<RoadSegment>(segment) ? em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f) : new float3(float.NaN);
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning,
                // TRANSLATORS: A notification's heading when water or subsidence takes track with loading places. {0} is a list of goods terminals' names, comma-separated
                new LocalText("Loading places lost at {0}", string.Join(", ", names)),
                // TRANSLATORS: The text of the notification "Loading places lost at …"
                Translations.T("The track beside them was destroyed, and they went with it."), at, "freight-places");
        }

        // TRANSLATORS: why a railway track cannot be removed or rebuilt: goods are loaded beside it.
        internal static readonly string PlaceOnTrack = Translations.Mark("A loading place stands beside this track: remove it first.");
        // TRANSLATORS: why a railway track cannot be rebuilt as another kind: it belongs to an old goods yard whose loading places fit only the track there is.
        internal static readonly string OtherTrack = Translations.Mark("This yard's loading places fit only the track they have: remove or resize them first.");
        // TRANSLATORS: why a road or track cannot join or cross here: goods are loaded there.
        internal static readonly string JunctionAtPlace = Translations.Mark("This would put a switch or a crossing at a loading place: remove the place first, or join further along.");
        // TRANSLATORS: why a track cannot be built on from the end of another: lorries drive onto trains there, over a ramp.
        internal static readonly string TrackEndsAtRamp = Translations.Mark("A lorry ramp stands at the end of this track: remove it first.");
        // TRANSLATORS: why a road or track cannot be built: it would run through a part of a railway goods terminal.
        internal static readonly string CrossesPlace = Translations.Mark("This would run through a goods terminal: bridge over it or tunnel under it, or remove that part first.");
        // TRANSLATORS: why a passenger platform cannot be drawn: goods are loaded there.
        internal static readonly string PlaceThere = Translations.Mark("A loading place stands there.");
        // TRANSLATORS: why a placed structure (such as a landmark bridge) cannot be removed: goods are loaded beside the track on it.
        internal static readonly string PlaceOnDeck = Translations.Mark("A loading place stands beside this structure's track: remove it first.");
    }
}
