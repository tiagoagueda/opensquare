using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>A yard as the brush would lay it (#1363): the plan, the height of each track's ends, and the whole price with the earthworks.</summary>
    public sealed class YardOffer
    {
        public YardPlan Plan;
        public CrossSection Section;

        /// <summary>The height of the two ends of every track, metres.</summary>
        public float StartY, EndY;
        public bool Allowed = true;
        public string Reason = string.Empty;
        public long CostCents;

        /// <summary>The wood the tracks fell (#1823) and its fee, cents: on top of <see cref="CostCents"/>, paid as it is felled.</summary>
        public Core.Forestry.ForestStands.Felling Wood;
        public long WoodCents;

        /// <summary>The free ends of other track that each track runs on from; null for none.</summary>
        internal readonly List<(Entity start, Entity end)> Ends = new List<(Entity, Entity)>();

        /// <summary>Which of its tracks was looked at last: the one that is refused, when one is; -1 for none.</summary>
        public int Looked = -1;

        internal YardOffer Refuse(string reason)
        {
            Allowed = false;
            Reason = reason;
            return this;
        }
    }

    /// <summary>The checks of what the freight tools draw. The tool's preview and the command call the same ones, so the cursor shows what is charged.</summary>
    public static partial class FreightQueries
    {
        // ---------------------------------------------------------------- loading places

        /// <summary>
        /// The check of a loading place beside a track, for the tool and the command alike. Its price has the terminal's
        /// connection to the line in it when this place is what gives the terminal its first track.
        /// </summary>
        public static LoadingPlacePlan Check(EntityManager em, Entity segment, in LoadingPlaceRequest request)
        {
            LoadingPlaceRequest r = request;
            PlatformTrack track = StationQueries.Track(em, segment);
            Entity self = Entity.Null;
            var ground = new List<Rect2>();
            bool drawn = track != null && math.isfinite(r.From) && math.isfinite(r.To) && math.isfinite(r.Width) && r.From >= -0.01f && r.To <= track.Length + 0.01f && r.To > r.From;
            if (drawn) Strip(track, r.From, r.To, r.Side, r.Width, ground);
            var joined = new List<Entity>();
            Entity terminal;
            if (r.Id != 0)
            {
                self = ById<LoadingPlace>(em, r.Id);
                terminal = TerminalOf(em, self);
            }
            else
            {
                joined = JoinsBeside(em, ground, segment);
                terminal = First(joined);
            }

            string offLot = OnFirmLot(em, ground, ref r, ref terminal, out Entity lot);
            Sorts(em, terminal, ref r);
            LoadingPlacePlan plan = LoadingPlaceChecks.OnTrack(r, track, RoleOf(em, segment), lot != Entity.Null || IsFirms(em, terminal), SitesFor(em, self), null, null, null);
            plan.FirmBuilding = (long)PersistentIds.Of(em, lot);
            SayAround(em, plan, track, self);
            if (!plan.Allowed) return plan;
            if (KeepsLineWaiting(em, segment, r.Kind, terminal)) plan.Warn(LoadingPlaceChecks.OnRunningLine);
            string reason = offLot != null ? offLot
                : PlatformBuilds.LevelOf(em, segment, r.From, r.To) != StationLevel.Surface ? OffGround
                : Overlapping(em, segment, r.Side, r.From, r.To, self) != Entity.Null ? PlaceThere
                : PlatformOn(em, segment, r.Side, r.From, r.To) ? PlatformThere
                : terminal == Entity.Null && NoNumberLeft(em) ? TooMany
                : SiteRefusal(em, ground, NodesOf(em, segment), segment, self, HeightOf(r.Kind), r.Kind == LoadingPlaceKind.ContainerGantry, lot: lot);
            if (reason != null) return plan.Refuse(reason);
            if (r.Id == 0) plan.CostCents += FreightPartChecks.ConnectionCents(lot != Entity.Null ? SidingConnection(terminal) : ConnectionToBuy(em, joined, segment));
            if (lot == Entity.Null) plan.Joined = NumbersOf(em, joined);
            return plan;
        }

        internal static Entity First(List<Entity> terminals) => terminals.Count > 0 ? terminals[0] : Entity.Null;

        // The numbers of the terminals a part makes one; none when it joins only one.
        static int[] NumbersOf(EntityManager em, List<Entity> joined) =>
            joined.Count < 2 ? Array.Empty<int>() : joined.ConvertAll(e => em.GetComponentData<FreightTerminal>(e).Number).ToArray();

        /// <summary>The connection a place beside a track brings with it: the default one when none of the terminals it joins has one yet, else None.</summary>
        internal static YardConnection ConnectionToBuy(EntityManager em, List<Entity> terminals, Entity segment) =>
            terminals.Exists(e => em.GetComponentData<FreightTerminal>(e).Connection != YardConnection.None || em.GetComponentData<FreightTerminal>(e).LegacyAccess != 0)
                ? YardConnection.None
                : FreightPartChecks.DefaultConnection(LoadingTracksWith(em, segment));

        /// <summary>The check of one on the ground by a road.</summary>
        public static LoadingPlacePlan CheckGround(EntityManager em, in LoadingPlaceRequest request)
        {
            LoadingPlaceRequest r = request;
            var ground = new List<Rect2> { r.Ground };
            Entity self = r.Id != 0 ? ById<LoadingPlace>(em, r.Id) : Entity.Null;
            bool sane = Sane(r.Ground);
            List<Entity> joined = self == Entity.Null && sane ? JoinsAll(em, ground, FreightPartChecks.JoinReach, parcelsToo: true) : new List<Entity>();
            Entity terminal = self != Entity.Null ? TerminalOf(em, self) : First(joined);
            Sorts(em, terminal, ref r);
            LoadingPlacePlan plan = LoadingPlaceChecks.OnGround(r, sane && FacesRoad(em, r.Ground), sane ? SlopeOf(r.Ground) : 0f, SitesFor(em, self), null, null);
            SayAround(em, plan, null, self);
            if (!plan.Allowed) return plan;
            plan.Joined = NumbersOf(em, joined);
            string reason = terminal == Entity.Null && NoNumberLeft(em) ? TooMany : SiteRefusal(em, ground, null, Entity.Null, self, HeightOf(r.Kind), false);
            return reason == null ? plan : plan.Refuse(reason);
        }

        /// <summary>
        /// The check of a loading place with other ends and another width, priced at what it adds. Beside a track
        /// <paramref name="from"/> and <paramref name="to"/> are metres along it; on the ground, metres along its front from
        /// its left end as seen from the terminal (less than 0: further left), its front staying where it is.
        /// </summary>
        public static LoadingPlacePlan CheckResize(EntityManager em, Entity place, float from, float to, float width)
        {
            LoadingPlace p = em.GetComponentData<LoadingPlace>(place);
            var r = new LoadingPlaceRequest
            {
                Id = (long)PersistentIds.Of(em, place), Kind = p.Kind, Host = p.Host, Product = p.Product, From = from, To = to, Side = p.Side, Width = width,
                Flags = p.Flags & ~(PlaceFlags.Exempt | PlaceFlags.Legacy), Terminal = (long)PersistentIds.Of(em, p.Terminal),
            };
            LoadingPlacePlan plan;
            if (p.Host == LoadingHost.Ground)
            {
                r.Ground = Resized(p, from, to, width);
                plan = CheckGround(em, r);
            }
            else
            {
                plan = p.Host == LoadingHost.Platform ? CheckPlatform(em, p.Segment, r) : Check(em, p.Segment, r);
            }

            plan.CostCents = plan.Allowed ? math.max(0L, FreightPartCosts.Marked(ValueOf(plan) - p.ValueCents, r.LiveLine)) : 0;
            return plan;
        }

        // A place on the ground with other ends and another depth.
        static Rect2 Resized(in LoadingPlace p, float from, float to, float width)
        {
            Rect2 old = GroundOf(p.Centre, p.Size, p.Yaw);
            float2 left = old.Centre + old.Forward * old.HalfSize.y - old.Right * old.HalfSize.x;
            return new Rect2(left + old.Right * ((from + to) * 0.5f) - old.Forward * (width * 0.5f), old.Forward, new float2(to - from, width) * 0.5f);
        }

        /// <summary>Where a rectangle on the ground is asked for by the offices that may build only in their own area: its corners and its middle.</summary>
        public static List<float2> PlacesOf(in Rect2 ground)
        {
            Span<float2> corners = stackalloc float2[4];
            ground.Corners(corners);
            var places = new List<float2> { ground.Centre };
            foreach (float2 c in corners) places.Add(c);
            return places;
        }

        /// <summary>The same for a stretch beside a track: its ends and points between, no further apart than 25 m; none where there is no track.</summary>
        public static List<float2> PlacesOf(EntityManager em, Entity segment, float from, float to, int side, float width)
        {
            var places = new List<float2>();
            PlatformTrack track = StationQueries.Track(em, segment);
            if (track == null) return places;
            from = math.clamp(from, 0f, track.Length);
            to = math.clamp(to, 0f, track.Length);
            int pieces = math.max(2, (int)math.ceil(math.abs(to - from) / 25f));
            for (int i = 0; i <= pieces; i++)
            {
                float t = track.Arc.TAt(math.lerp(from, to, i / (float)pieces));
                places.Add(LoadingPlaceChecks.StretchOf(track, t, t, side, width).Centre);
            }

            return places;
        }

        /// <summary>The same for a loading place with other ends and another width (<see cref="CheckResize"/>).</summary>
        public static List<float2> PlacesOf(EntityManager em, Entity place, float from, float to, float width)
        {
            LoadingPlace p = em.GetComponentData<LoadingPlace>(place);
            return p.Host == LoadingHost.Ground ? PlacesOf(Resized(p, from, to, width)) : PlacesOf(em, TrackUnder(em, p), from, to, p.Side, width);
        }

        /// <summary>Why a place cannot go back to the size it had: something else was built in the room it left. Null when it can.</summary>
        public static string RestoreRefusal(EntityManager em, Entity place, in LoadingPlace before)
        {
            LoadingPlace now = em.GetComponentData<LoadingPlace>(place);
            if (now.Host == LoadingHost.Platform) return ParcelRefusal(em, before, place);
            var ground = new List<Rect2>();
            Entity among = (before.Flags & PlaceFlags.Exempt) != 0 ? now.Terminal : Entity.Null;
            if (now.Host == LoadingHost.Ground)
            {
                ground.Add(GroundOf(before.Centre, before.Size, before.Yaw));
                return SiteRefusal(em, ground, null, Entity.Null, place, HeightOf(now.Kind), false, terminal: among) ?? BackRefusal(em, SiteLike(em, now), ground, before.Flags, place);
            }

            if (Overlapping(em, now.Segment, now.Side, before.From, before.To, place) != Entity.Null) return PlaceThere;
            if (PlatformOn(em, now.Segment, now.Side, before.From, before.To)) return PlatformThere;
            Strip(StationQueries.Track(em, now.Segment), before.From, before.To, now.Side, before.Width, ground);
            return SiteRefusal(em, ground, NodesOf(em, now.Segment), now.Segment, place, HeightOf(now.Kind), now.Kind == LoadingPlaceKind.ContainerGantry, terminal: among, lot: LotOf(em, now.Terminal))
                ?? BackRefusal(em, SiteLike(em, now), ground, before.Flags, place);
        }

        /// <summary>The gauge and power of the track a terminal's trains stand on, for the stock that may be chosen: its first place's; unwired main-line track when it has none.</summary>
        public static YardTrack TrackOf(EntityManager em, Entity terminal)
        {
            foreach (Entity e in Of<LoadingPlace>(em, terminal))
            {
                Entity segment = TrackUnder(em, em.GetComponentData<LoadingPlace>(e));
                if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                RailCrossSection rail = RailSections.RailOf(SegmentCrossSection.Read(em, segment));
                if (rail == null) continue;
                return new YardTrack(rail.GaugeMm > 0 ? rail.GaugeMm : RailRules.Current.Kind(rail.Kind).GaugeMm, rail.Electrification == Electrification.Overhead,
                    rail.Electrification == Electrification.ThirdRail, rail.Power);
            }

            return YardTrack.Unwired(RailRules.Current);
        }

        /// <summary>What a place as planned is worth, cents, without the markup.</summary>
        public static long ValueOf(LoadingPlacePlan plan)
        {
            LoadingPlaceRequest r = plan.Request;
            return r.Host == LoadingHost.Ground
                ? FreightPartCosts.Current.PlaceCents(r.Kind, r.Ground.HalfSize.x * 2f, r.Ground.HalfSize.y * 2f, plan.Positions)
                : FreightPartCosts.Current.PlaceCents(r.Kind, r.To - r.From, r.Width, plan.Positions);
        }

        // ---------------------------------------------------------------- stores and gates

        /// <summary>The check of a store, for the tool and the command alike.</summary>
        public static FreightPartPlan CheckStorage(EntityManager em, in StorageRequest request)
        {
            StorageRequest r = request;
            r.Ground = FreightPartChecks.GroundOf(r.Kind, r.Step, r.Ground);
            var ground = new List<Rect2> { r.Ground };
            bool sane = Sane(r.Ground);
            List<Entity> joined = sane ? JoinsAll(em, ground, FreightPartChecks.JoinReach, parcelsToo: r.Kind == FreightStorageKind.Shed) : new List<Entity>();
            Entity terminal = First(joined);
            Sorts(em, terminal, ref r);
            FreightPartPlan plan = FreightPartChecks.Storage(r, sane ? SlopeOf(r.Ground) : 0f, Sites(em), null, null);
            if (!plan.Allowed) return plan;
            if (r.Classes != 0) plan.Say(FreightSurroundings.Of(em, ground, null).Judge(r.Ground));
            if (!plan.Allowed) return plan;
            plan.Joined = NumbersOf(em, joined);
            string reason = terminal == Entity.Null && NoNumberLeft(em) ? TooMany : SiteRefusal(em, ground, null, Entity.Null, Entity.Null, HeightOf(r.Kind), false);
            return reason == null ? plan : plan.Refuse(reason);
        }

        /// <summary>The check of a lorry gate; its yaw, in degrees, turns it to the road.</summary>
        public static FreightPartPlan CheckGate(EntityManager em, float2 centre, float yaw, int lanes)
        {
            Rect2 r = FreightPartChecks.GateGround(centre, GroundOf(centre, default, yaw).Forward, lanes);
            bool sane = Sane(r);
            FreightPartPlan plan = FreightPartChecks.Gate(centre, r.Forward, lanes, sane && FacesRoad(em, r), sane ? SlopeOf(r) : 0f, null, null);
            if (!plan.Allowed) return plan;
            var ground = new List<Rect2> { r };
            List<Entity> joined = JoinsAll(em, ground, FreightPartChecks.JoinReach, parcelsToo: true);
            plan.Joined = NumbersOf(em, joined);
            string reason = joined.Count == 0 && NoNumberLeft(em) ? TooMany
                : SiteRefusal(em, ground, null, Entity.Null, Entity.Null, 5f, false);
            return reason == null ? plan : plan.Refuse(reason);
        }

        // ---------------------------------------------------------------- roles

        /// <summary>Whether a track may have a role: its curve and grade, and the loading places beside it.</summary>
        public static Judgement CheckRole(EntityManager em, Entity segment, FreightTrackRole role)
        {
            Judgement No(string reason) => new Judgement(LimitVerdict.Refuse, reason, 0f, 0f);
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment) || !FreightTrackRoles.IsValid(role)) return No(NoTrack);
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section.Network == TrackNetwork.Road) return No(NoTrack);
            if (PlacesNeed(em, segment, role) is string needed) return No(needed);
            RailKind kind = RailSections.RailOf(section)?.Kind ?? RailKind.LightRail;
            return FreightPartChecks.Role(em.GetComponentData<RoadSegment>(segment).Curve, role, kind, null);
        }

        /// <summary>Why a track may not have a role for the loading places beside it, or null.</summary>
        internal static string PlacesNeed(EntityManager em, Entity segment, FreightTrackRole role)
        {
            var places = new List<Entity>();
            PlacesOn(em, segment, places);
            foreach (Entity e in places)
            {
                if (role != FreightTrackRole.Loading && !(role == FreightTrackRole.Siding && IsFirms(em, TerminalOf(em, e)))) return PlaceNeedsRole;
            }

            return null;
        }

        /// <summary>What giving these tracks a role costs, cents: the machines of a hump and of sorting tracks, once a track however many pieces it has.</summary>
        public static long RoleCents(EntityManager em, IReadOnlyList<Entity> segments, FreightTrackRole role)
        {
            var given = new Dictionary<Entity, FreightTrackRole>();
            foreach (Entity e in segments) given[e] = role;
            return FreightPartChecks.RoleChangeCents(TracksFrom(em, segments), TracksFrom(em, segments, given), null);
        }

        // ---------------------------------------------------------------- yards

        /// <summary>
        /// The yard a drag would lay, with everything in its way, the plane its tracks lie in and its price with the
        /// earthworks. Tracks may run on from the end of a track there is, but make no points: those are the player's.
        /// </summary>
        public static YardOffer CheckYard(EntityManager em, in YardRequest request, TerraformContext context)
        {
            YardRequest r = request;
            r.Kind = RailKind.Heavy;
            // Heights are the ground's to give.
            r.First.A.y = r.First.B.y = r.First.C.y = r.First.D.y = 0f;
            var offer = new YardOffer { Plan = YardPlanner.Plan(r, null, null), Section = YardSection() };
            offer.Reason = offer.Plan.Reason;
            if (!offer.Plan.Allowed) return offer.Refuse(offer.Plan.Reason);
            if (!CheckTracks(em, offer, context, FreightTrackRules.Current.Spacing.Hard).Allowed) return offer;

            // A track that runs on from one of the same role is one track with it: its machines are there already.
            var laid = new List<YardArc>();
            for (int i = 0; i < offer.Plan.Tracks.Count; i++)
            {
                long End(Entity node, int free) => node != Entity.Null ? (long)PersistentIds.Of(em, node) : -1 - free;
                laid.Add(new YardArc { Segment = -1 - i, Start = End(offer.Ends[i].start, 2 * i), End = End(offer.Ends[i].end, 2 * i + 1), Role = offer.Plan.Tracks[i].Role, Freight = true });
            }

            long before = offer.Plan.CostCents;
            FreightPartChecks.PriceRoles(offer.Plan, TracksFrom(em), laid, null);
            if (context != TerraformContext.ScenarioEditor) offer.CostCents += offer.Plan.CostCents - before;
            return offer;
        }

        /// <summary>
        /// Lays the planned tracks of an offer in one plane and looks for what is in their way; prices them with the
        /// earthworks.
        /// </summary>
        /// <param name="apart">How far they keep from other railways, metres; 0: only off them.</param>
        /// <param name="yard">The old yard they take the place of: not in the way.</param>
        internal static YardOffer CheckTracks(EntityManager em, YardOffer offer, TerraformContext context, float apart, Entity yard = default)
        {
            const RailKind kind = RailKind.Heavy;
            FreightTrackRules rules = FreightTrackRules.Current;
            List<(Entity start, Entity end)> ends = offer.Ends;
            ends.Clear();
            var ground = new List<(float start, float end, float length)>();
            float grade = float.PositiveInfinity;
            offer.Looked = -1;
            foreach (YardTrackPlan t in offer.Plan.Tracks)
            {
                offer.Looked++;
                if (!OnMap(t.Curve)) return offer.Refuse(OutsideMap);
                if (!FreeEnd(em, t.Curve.A, out Entity start) || !FreeEnd(em, t.Curve.D, out Entity end)) return offer.Refuse(MakesPoints);
                ends.Add((start, end));
                ground.Add((HeightAt(em, start, t.Curve.A), HeightAt(em, end, t.Curve.D), t.Curve.Length()));
                grade = math.min(grade, rules.Grade(t.Role, kind) is var limit && limit.IsNone ? 0f : limit.Preferred);
            }

            (offer.StartY, offer.EndY) = YardTracks.Level(ground, grade);
            double works = 0;
            var wood = new List<Core.Forestry.ForestStands.Felling>();
            for (int i = 0; i < offer.Plan.Tracks.Count; i++)
            {
                YardTrackPlan t = offer.Plan.Tracks[i];
                offer.Looked = i;
                Bezier3 lying = t.Curve;
                lying.A.y = ends[i].start != Entity.Null ? ground[i].start : offer.StartY;
                lying.D.y = ends[i].end != Entity.Null ? ground[i].end : offer.EndY;
                lying.B.y = math.lerp(lying.A.y, lying.D.y, 1f / 3f);
                lying.C.y = math.lerp(lying.A.y, lying.D.y, 2f / 3f);
                Judgement slope = FreightPartChecks.Role(lying, t.Role, kind, rules);
                if (slope.IsRefused) return offer.Refuse(slope.Reason);
                if (slope.IsWarning && offer.Reason.Length == 0) offer.Reason = slope.Reason;

                PlatformTrack track = PlatformTrack.Of(lying, offer.Section);
                var strip = new List<Rect2>();
                Strip(track, 0f, track.Length, 0, PlatformGeometry.TrackToEdge * 2f, strip);
                var joined = new HashSet<Entity>();
                if (ends[i].start != Entity.Null) joined.Add(ends[i].start);
                if (ends[i].end != Entity.Null) joined.Add(ends[i].end);
                if (SiteRefusal(em, strip, joined, Entity.Null, Entity.Null, 6f, false, yard) is string reason) return offer.Refuse(reason);
                if (apart > 0f && TooClose(em, track, ends[i].start != Entity.Null, ends[i].end != Entity.Null, apart)) return offer.Refuse(FreightTrackRules.TooClose);

                RoadPlan road = WithYardLimits(t.Curve, t.Role, () =>
                    RoadNetworkEditor.Plan(em, t.Curve, offer.Section, RoadVerticalMode.ConstantSlopeGraded, context, null, TunnelLayout.Auto, ShapeOf(offer, t.Curve)));
                if (!road.Valid) return offer.Refuse(RoadPlanText.Why(road, offer.Section));
                works += road.Earthworks.Cost + road.Structures.Cost;
                wood.Add(road.Wood);
            }

            offer.Wood = Zoning.WoodlandWorks.Together(wood); // the tracks lie close: what two of them share is felled once (#1823)
            offer.WoodCents = context == TerraformContext.ScenarioEditor ? 0 : Zoning.WoodlandWorks.FeeCents(offer.Wood);

            offer.CostCents = context == TerraformContext.ScenarioEditor ? 0 : offer.Plan.CostCents + (long)math.round(works * 100.0);
            return offer;
        }

        /// <summary>The track the yard brush lays: one track of the region's main-line gauge, without wires, at yard speed.</summary>
        public static CrossSection YardSection() => YardSection(YardTrack.Unwired(RailRules.Current));

        /// <summary>The same of another gauge or with power, for the tracks of an old yard.</summary>
        internal static CrossSection YardSection(YardTrack track)
        {
            RailRules rules = RailRules.Current;
            Electrification power = track.Wired ? Electrification.Overhead : track.ThirdRail ? Electrification.ThirdRail : Electrification.None;
            int gauge = track.GaugeMm > 0 && track.GaugeMm != rules.Kind(RailKind.Heavy).GaugeMm ? track.GaugeMm : TrackGauges.Unset;
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, power, rules, gauge, power: track.Power));
            section.SpeedLimit = 40f / 3.6f;
            return section;
        }

        /// <summary>How far above the ground a yard track's ends stand now, to lie in the yard's plane.</summary>
        internal static RoadShape ShapeOf(YardOffer offer, in Bezier3 curve) => new RoadShape(default,
            math.max(0f, offer.StartY - MapSession.GroundHeight(curve.A.x, curve.A.z)), math.max(0f, offer.EndY - MapSession.GroundHeight(curve.D.x, curve.D.z)));

        /// <summary>
        /// Runs a build or a plan of a yard track: its ends join only what they touch, for its neighbour is nearer than the
        /// road tool's reach, and it may bend as tightly as its use allows, not only as tightly as a running line.
        /// </summary>
        internal static T WithYardLimits<T>(Bezier3 curve, FreightTrackRole role, Func<T> build)
        {
            T Snapped() => RoadNetworkEditor.WithEndpointSnap(EndSnap, build);
            float least = FreightTrackRules.Current.Radius(role, RailKind.Heavy).Hard;
            float line = RailRules.Current.Kind(RailKind.Heavy).AbsoluteMinRadius;
            return least > 0f && least < line && RailSections.MinRadius(curve, 32) < line * 1.05f ? RoadNetworkEditor.WithYardCurve(least, Snapped) : Snapped();
        }

        const float EndSnap = 0.5f;

        // Whether a new track may end here: nowhere near other track, or at the free end of one.
        static bool FreeEnd(EntityManager em, float3 p, out Entity node)
        {
            node = RoadNetworkEditor.FindNode(em, p, EndSnap);
            if (node != Entity.Null)
            {
                if (StationQueries.Arms(em, node) != 1) return StationQueries.Arms(em, node) == 0;
                return SegmentCrossSection.Read(em, em.GetBuffer<NodeSegment>(node, true)[0].Segment).Network == TrackNetwork.Rail;
            }

            return RoadNetworkEditor.FindSegment(em, p, EndSnap, out _) == Entity.Null;
        }

        static float HeightAt(EntityManager em, Entity node, float3 p) => node != Entity.Null ? em.GetComponentData<RoadNode>(node).Position.y : MapSession.GroundHeight(p.x, p.z);

        static bool OnMap(in Bezier3 c)
        {
            if (!MapSession.HasMap) return true;
            MapDefinition map = MapSession.Current.Definition;
            return map.Contains(c.A.xz) && map.Contains(c.B.xz) && map.Contains(c.C.xz) && map.Contains(c.D.xz);
        }

        // Another railway nearer than yard tracks may lie, away from the ends that join one.
        static bool TooClose(EntityManager em, PlatformTrack track, bool startJoined, bool endJoined, float least)
        {
            const float joins = 40f;
            float from = startJoined ? joins : 0f, to = track.Length - (endJoined ? joins : 0f);
            for (float at = from; at <= to; at += 5f)
            {
                if (RoadNetworkEditor.FindSegment(em, track.Curve.Position(track.Arc.TAt(at)), least - 0.05f, out _, TrackNetwork.Rail) != Entity.Null) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- what stands there

        /// <summary>
        /// Why nothing of a terminal may be built on this ground: it leaves the map, stands in water, or a road, another
        /// railway, a building or another part is there. Null when it is free.
        /// </summary>
        /// <param name="joined">Nodes whose railways are the ground's own track run on: not in the way.</param>
        /// <param name="own">Its own track.</param>
        /// <param name="except">A place being reshaped.</param>
        /// <param name="overRails">It spans other tracks (a gantry crane).</param>
        /// <param name="yard">The old yard it takes the place of.</param>
        /// <param name="terminal">A converted yard, whose own parts stand closer than drawn ones may: not in the way.</param>
        /// <param name="lot">The building whose siding it is: its lot is not in the way, only the building itself.</param>
        internal static string SiteRefusal(EntityManager em, List<Rect2> ground, HashSet<Entity> joined, Entity own, Entity except, float height, bool overRails,
            Entity yard = default, Entity terminal = default, Entity lot = default)
        {
            if (ground.Count == 0) return null;
            float4 all = new float4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            Span<float2> corners = stackalloc float2[4];
            foreach (Rect2 r in ground)
            {
                float4 b = r.Bounds();
                all = new float4(math.min(all.xy, b.xy), math.max(all.zw, b.zw));
                if (!MapSession.HasMap) continue;
                r.Corners(corners);
                foreach (float2 c in corners)
                {
                    if (!MapSession.Current.Definition.Contains(c)) return OutsideMap;
                    if (MapSession.Current.IsWater(c)) return InWater;
                }

                if (MapSession.Current.IsWater(r.Centre)) return InWater;
            }

            bool Meets(Rect2 other)
            {
                float4 b = other.Bounds();
                if (b.z < all.x || b.x > all.z || b.w < all.y || b.y > all.w) return false;
                foreach (Rect2 r in ground)
                {
                    if (Rect2.Overlap(r, other)) return true;
                }

                return false;
            }

            if (TrackOrRoadOn(em, ground, all, joined, own, overRails) is string crossed) return crossed;

            HashSet<Entity> converted = YardConversion.ConvertedFacilities(em);
            converted.Add(yard);
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.IsUnderground || type.IsUndergroundStation || converted.Contains(e)) continue;
                if (Meets(f.Footprint(type))) return SomethingThere;
            }

            foreach (Core.Air.Airport airport in AirportEditor.Book(em).All)
            {
                if (airport.Layout == null) continue;
                if (Meets(AirportEditor.Footprint(airport.Layout))) return SomethingThere;
                foreach (Rect2 r in ground)
                {
                    if (AirportEditor.OnLandside(airport.Plan, r)) return SomethingThere;   // its truck docks, lorry yards, car parks and hotels lie outside the fence (#1421, #1695)
                }
            }

            // The simple tests look at every building: only where the whole lies over one is it worth asking piece by piece.
            var around = new Rect2((all.xy + all.zw) * 0.5f, new float2(0f, 1f), (all.zw - all.xy) * 0.5f);
            bool buildings = OnBuilding(em, around, lot), utilities = TransportEditor.OverlapsUtility(em, around);
            foreach (Rect2 r in ground)
            {
                if ((buildings && OnBuilding(em, r, lot)) || (utilities && TransportEditor.OverlapsUtility(em, r))) return SomethingThere;
            }

            var other = new List<Rect2>();
            void Parts(List<Entity> parts)
            {
                foreach (Entity e in parts)
                {
                    if (e != except && !IsOnPlatform(em, e) && (terminal == Entity.Null || TerminalOf(em, e) != terminal) && MayReach(em, e, all, 0f)) Footprint(em, e, other);
                }
            }

            Parts(All<LoadingPlace>(em));
            Parts(All<FreightStorage>(em));
            Parts(All<TerminalPart>(em));
            foreach (Rect2 r in other)
            {
                if (Meets(r)) return PlaceThere;
            }

            foreach (Entity e in StationQueries.Platforms(em))
            {
                Platform p = em.GetComponentData<Platform>(e);
                PlatformTrack track = StationQueries.Track(em, p.Segment);
                if (track == null || PlatformGeometry.Gap(all, track.Curve.BoundsXZ()) > p.Width + 10f) continue;
                other.Clear();
                Strip(track, p.From, p.To, p.Side, p.Width, other);
                foreach (Rect2 r in other)
                {
                    if (Meets(r)) return PlatformThere;
                }
            }

            foreach (Rect2 r in ground)
            {
                if (OverheadStructures.HeightRefusal(em, r, MapSession.GroundHeight(r.Centre.x, r.Centre.y), height) is string overhead) return overhead;
            }

            return null;
        }

        /// <summary>The metres a road or track takes to each side of its middle: of a track its trains' room, not its ballast, for places and yard tracks stand that near.</summary>
        internal static float RoomOf(CrossSection section, float halfWidth)
        {
            if (section.Network == TrackNetwork.Road) return halfWidth;
            float edge = math.min(PlatformGeometry.EdgeOffset(section, 1), PlatformGeometry.EdgeOffset(section, -1));
            return float.IsNaN(edge) ? halfWidth : edge - 0.3f;
        }

        static string TrackOrRoadOn(EntityManager em, List<Rect2> ground, float4 all, HashSet<Entity> joined, Entity own, bool overRails)
        {
            const float widest = 60f;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                RoadSegment s = segments[i];
                if (entities[i] == own || PlatformGeometry.Gap(all, s.Curve.BoundsXZ()) > widest) continue;
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                bool rail = section.Network != TrackNetwork.Road;
                if (rail && (overRails || (joined != null && (joined.Contains(s.Start) || joined.Contains(s.End))))) continue;
                float half = RoomOf(section, SegmentCrossSection.HalfWidth(em, entities[i]));

                float tunnel = UndergroundTunnels.TunnelFrom(em, entities[i]);
                int samples = math.max(2, (int)math.ceil(s.Length / 2f));
                for (int k = 0; k <= samples; k++)
                {
                    float t = k / (float)samples;
                    float3 p = s.Curve.Position(t);
                    if (p.x < all.x - half || p.x > all.z + half || p.z < all.y - half || p.z > all.w + half) continue;
                    if (OverheadStructures.OnDeck(em, entities[i], t) || s.InTunnelAt(t, MapSession.GroundHeight(p.x, p.z), tunnel)) continue;
                    foreach (Rect2 r in ground)
                    {
                        if (TransportEditor.DistanceToRect(r, p.xz) < half) return rail ? RailThere : RoadThere;
                    }
                }
            }

            return null;
        }

        internal static HashSet<Entity> NodesOf(EntityManager em, Entity segment)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            return new HashSet<Entity> { s.Start, s.End };
        }

        internal static bool PlatformOn(EntityManager em, Entity segment, int side, float from, float to)
        {
            foreach (Entity e in StationQueries.PlatformsOn(em, segment))
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (FreightSpans.Clash(side, from, to, p.Side, p.From, p.To)) return true;
            }

            return false;
        }

        static bool Sane(in Rect2 r) => math.all(math.isfinite(r.Centre)) && math.all(math.isfinite(r.Forward)) && math.all(math.isfinite(r.HalfSize)) && math.all(r.HalfSize > 0f);

        /// <summary>Whether a road runs near the front of a rectangle, within the distance a yard's lorry gates use.</summary>
        internal static bool FacesRoad(EntityManager em, in Rect2 r)
        {
            float2 front = r.Centre + r.Forward * r.HalfSize.y;
            return LorryRoad(em, front, TransportEditor.EntranceReach, out _) != Entity.Null;
        }

        /// <summary>Whether lorries drive on a road: not on footpaths, pedestrian streets, cycle tracks and bus roads (#2128).</summary>
        internal static bool TakesLorries(CrossSection section) =>
            section != null && section.Network == TrackNetwork.Road && section.Class != RoadClass.Footway && LowTrafficStreets.CarriesLorries(section);

        /// <summary>The nearest road lorries drive on.</summary>
        internal static Entity LorryRoad(EntityManager em, float2 p, float reach, out float t)
        {
            var at = new float3(p.x, 0f, p.y);
            Entity road = RoadNetworkEditor.FindSegment(em, at, reach, out t, TrackNetwork.Road);
            if (road == Entity.Null || TakesLorries(SegmentCrossSection.Read(em, road))) return road;
            // The nearest is a path: another may lie behind it.
            road = Entity.Null;
            float best = reach;
            ulong bestId = 0;
            var near = new List<Entity>();
            SegmentsNear(em, new float4(p - reach, p + reach), near);
            foreach (Entity e in near)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                float on = curve.ClosestT(at), off = math.distance(curve.Position(on).xz, p);
                ulong id = PersistentIds.Of(em, e);
                // Two as near, at a node: the same one on every machine.
                if (off > best || (off == best && road != Entity.Null && id >= bestId) || !TakesLorries(SegmentCrossSection.Read(em, e))) continue;
                (road, best, bestId, t) = (e, off, id, on);
            }

            return road;
        }

        // The roads and tracks whose bounds come into a box.
        static void SegmentsNear(EntityManager em, float4 box, List<Entity> into)
        {
            if (RoadNetworkEditor.NearSegments(em, box, into)) return;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                float4 b = em.GetComponentData<RoadSegment>(e).Curve.BoundsXZ();
                if (b.z >= box.x && b.x <= box.z && b.w >= box.y && b.y <= box.w) into.Add(e);
            }
        }

        /// <summary>How much the ground under a rectangle slopes, across or along it.</summary>
        internal static float SlopeOf(in Rect2 r)
        {
            float H(float2 p) => MapSession.GroundHeight(p.x, p.y);
            float2 across = r.Right * r.HalfSize.x, along = r.Forward * r.HalfSize.y;
            return math.max(math.abs(H(r.Centre + across) - H(r.Centre - across)) / math.max(1f, 2f * r.HalfSize.x), math.abs(H(r.Centre + along) - H(r.Centre - along)) / math.max(1f, 2f * r.HalfSize.y));
        }

        /// <summary>How high what stands on a place is, metres, for the bridges over it and the limits near airports.</summary>
        internal static float HeightOf(LoadingPlaceKind kind) => kind switch
        {
            LoadingPlaceKind.ContainerGantry => 20f,
            LoadingPlaceKind.BulkLoader => 20f,
            LoadingPlaceKind.BulkGrab => 15f,
            LoadingPlaceKind.SteelHall => 14f,
            LoadingPlaceKind.RotaryDumper => 12f,
            _ => 8f,
        };

        internal static float HeightOf(FreightStorageKind kind) => kind switch
        {
            FreightStorageKind.Silo => 25f,
            FreightStorageKind.Tank => 16f,
            FreightStorageKind.GasTank => 16f,
            FreightStorageKind.Shed => 10f,
            FreightStorageKind.ContainerStack => 12f,
            _ => 6f,
        };

        // ---------------------------------------------------------------- which terminal

        internal static Entity ById<T>(EntityManager em, long id) where T : unmanaged, IComponentData
        {
            foreach (Entity e in All<T>(em))
            {
                if ((long)PersistentIds.Of(em, e) == id) return e;
            }

            return Entity.Null;
        }

        static bool IsFirms(EntityManager em, Entity terminal) => terminal != Entity.Null && em.GetComponentData<FreightTerminal>(terminal).FirmBuilding != 0;

        /// <summary>Why no new terminal may be started, or null.</summary>
        internal static string NumberRefusal(EntityManager em) => NoNumberLeft(em) ? TooMany : null;

        static bool NoNumberLeft(EntityManager em) => FreightNumbers.PeekNext(em) > FreightRouting.MaxTerminalNumber;

        /// <summary>
        /// The public terminal with a part nearest this ground, within <paramref name="reach"/>; the lowest number of two as
        /// near; null for none. A firm's siding is never joined, a parcel terminal only by what it shares with the others.
        /// </summary>
        /// <param name="not">Terminals that are not to be joined either.</param>
        internal static Entity Joins(EntityManager em, List<Rect2> ground, float reach, bool parcelsToo, HashSet<Entity> not = null)
        {
            Entity best = Entity.Null;
            float nearest = float.PositiveInfinity;
            int number = int.MaxValue;
            foreach (KeyValuePair<Entity, float> near in Near(em, ground, reach, parcelsToo, not))
            {
                int n = em.GetComponentData<FreightTerminal>(near.Key).Number;
                if (near.Value > nearest || (near.Value == nearest && n >= number)) continue;
                nearest = near.Value;
                number = n;
                best = near.Key;
            }

            return best;
        }

        /// <summary>
        /// The public terminals a part on this ground makes one (#2123, <see cref="TerminalJoins"/>), the one that stays first:
        /// one for a part that only joins it, none for one that starts its own.
        /// </summary>
        internal static List<Entity> JoinsAll(EntityManager em, List<Rect2> ground, float reach, bool parcelsToo)
        {
            Dictionary<Entity, float> found = Near(em, ground, reach, parcelsToo, null);
            var joined = new List<Entity>();
            if (found.Count == 0) return joined;
            Sorted(em, out _, out HashSet<Entity> parcels);
            var entities = new List<Entity>();
            var near = new List<NearTerminal>();
            foreach (KeyValuePair<Entity, float> n in found)
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(n.Key);
                entities.Add(n.Key);
                near.Add(new NearTerminal { Number = t.Number, Distance = n.Value, Operator = t.Operator.ToString(), Parcels = parcels.Contains(n.Key), Yard = t.Yard != 0 });
            }

            foreach (int i in TerminalJoins.Of(near)) joined.Add(entities[i]);
            return joined;
        }

        // Metres to each terminal within reach, from its nearest part.
        static Dictionary<Entity, float> Near(EntityManager em, List<Rect2> ground, float reach, bool parcelsToo, HashSet<Entity> not)
        {
            var near = new Dictionary<Entity, float>();
            if (ground.Count == 0 || !Any(em)) return near;
            var skipped = not != null ? new HashSet<Entity>(not) : new HashSet<Entity>();
            foreach (Entity e in All<FreightTerminal>(em))
            {
                if (IsFirms(em, e)) skipped.Add(e);
            }

            List<Entity> parts = All<LoadingPlace>(em);
            foreach (Entity e in parts)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (!parcelsToo && p.Kind == LoadingPlaceKind.ParcelPlatform) skipped.Add(p.Terminal);
            }

            parts.AddRange(All<FreightStorage>(em));
            parts.AddRange(All<TerminalPart>(em));
            var theirs = new List<Rect2>();
            var box = new float4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            foreach (Rect2 r in ground)
            {
                float4 b = r.Bounds();
                box = new float4(math.min(box.xy, b.xy), math.max(box.zw, b.zw));
            }

            foreach (Entity e in parts)
            {
                Entity terminal = TerminalOf(em, e);
                if (terminal == Entity.Null || !em.Exists(terminal) || skipped.Contains(terminal) || !MayReach(em, e, box, reach)) continue;
                theirs.Clear();
                Footprint(em, e, theirs);
                float d = float.PositiveInfinity;
                foreach (Rect2 a in ground)
                {
                    foreach (Rect2 b in theirs) d = math.min(d, HazardZones.Distance(a, b));
                }

                if (d > reach || (near.TryGetValue(terminal, out float had) && had <= d)) continue;
                near[terminal] = d;
            }

            return near;
        }

        static List<HazardSite> Sites(EntityManager em)
        {
            var sites = new List<HazardSite>();
            HazardSites(em, sites);
            return sites;
        }

        // What a place would handle, for the distances dangerous goods keep.
        static void Sorts(EntityManager em, Entity terminal, ref LoadingPlaceRequest r)
        {
            r.Terminal = (long)PersistentIds.Of(em, terminal);
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            (r.Classes, r.Food) = HandledBy(r.Kind, r.Flags, r.Product, goods, rules);
        }

        static bool HandlesFood(IReadOnlyList<GoodDef> goods, Func<GoodDef, bool> takes)
        {
            if (goods == null) return false;
            foreach (GoodDef g in goods)
            {
                if (g.Food && takes(g)) return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- reasons

        // TRANSLATORS: why a part of a railway goods terminal cannot be drawn: another part of one stands there.
        public static readonly string PlaceThere = Translations.Mark("Another part of a goods terminal stands there");
        // TRANSLATORS: why a part of a railway goods terminal cannot be drawn: a passenger platform stands there.
        internal static readonly string PlatformThere = Translations.Mark("A platform stands there");
        // TRANSLATORS: why a part of a railway goods terminal cannot be drawn: a railway track is in the way.
        static readonly string RailThere = Translations.Mark("Another track is in the way");
        // TRANSLATORS: why a part of a railway goods terminal cannot be drawn: a road is in the way.
        static readonly string RoadThere = Translations.Mark("A road is in the way");
        static readonly string SomethingThere = Translations.Mark("Something else stands here.");
        static readonly string OutsideMap = Translations.Mark("Outside the map.");
        static readonly string InWater = Translations.Mark("Cannot stand in the water.");
        // TRANSLATORS: why a loading place cannot be drawn beside a railway track: the track is on a bridge or in a tunnel there.
        static readonly string OffGround = Translations.Mark("Only track on the ground can have loading places");
        // TRANSLATORS: why another railway goods terminal cannot be started: the city has as many as the game can number.
        static readonly string TooMany = Translations.Mark("There are too many goods terminals");
        // TRANSLATORS: why several freight yard tracks cannot be drawn: they would branch off a track there. The player draws the points (where tracks part) with the track tool.
        static readonly string MakesPoints = Translations.Mark("Yard tracks can only run on from the end of a track: draw the points with the track tool");
        // TRANSLATORS: why a use (such as loading or sorting) cannot be given to it: there is no railway track there.
        public static readonly string NoTrack = Translations.Mark("There is no track there");
        // TRANSLATORS: why the use of a railway track cannot be changed: goods are loaded beside it.
        static readonly string PlaceNeedsRole = Translations.Mark("A loading place stands beside this track: remove it first");
    }
}
