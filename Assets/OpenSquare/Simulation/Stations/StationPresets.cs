using System.Collections.Generic;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// A platform of a preset as put down (#1381): its track line's ends on the map (<see cref="A"/>, <see cref="B"/>),
    /// its side of that line looking from A to B, its width (0: the region's preferred, X1), end width, height (0: the
    /// kind's) and its station (an index into the preset's names). Sent inside the place command.
    /// </summary>
    public struct PresetPlatformOrder
    {
        public float3 A, B;
        public sbyte Side;
        public float Width, EndWidth;
        public ushort HeightMm;
        public int Station;
    }

    /// <summary>
    /// A station part or unit of a preset as put down (#1381): as <see cref="Blueprint.Part"/>, with a part that stands
    /// at a place of the file already on the map (<see cref="Position"/>, its height above the ground; <see cref="Yaw"/>
    /// radians). Sent inside the place command.
    /// </summary>
    public struct PresetPartOrder
    {
        public StationPartKind Kind;
        public string Unit;
        public int Platform;
        public bool Relative, OnTrack;
        public float Along, Out;

        /// <summary>Its place on the map, its y the height above the ground; for a part over the track only the y counts, its height above the platform's top (0 as the file has it).</summary>
        public float3 Position;

        /// <summary>Radians clockwise from north for a part at a place; degrees from the platform's outward direction for a relative one.</summary>
        public float Yaw;

        public sbyte Level;
        public float Length, Width, Rise;
        public float From, To;
        public int[] LinkPlatforms;
        public int[] LinkParts;
    }

    /// <summary>A preset checked against the track it is put on (<see cref="StationPresets.Plan"/>): what each piece is, where, what it costs, or why it is refused.</summary>
    public sealed class PresetPlan
    {
        public sealed class PlatformPiece
        {
            public Entity Segment;
            public PlatformPlan Plan;
            public bool Reversed;
            public StationLevel Level;

            /// <summary>What carries it (#1537): the ground, a widened deck, a slope cut back, a box or a cavern, with its share of the price.</summary>
            public PlatformOffer Offer;

            /// <summary>Its price, cents, with what carries it.</summary>
            public long Cents;
            public int Station;
        }

        public sealed class PartPiece
        {
            public StationPart Part;

            /// <summary>How far its near side stands from the platform edge, for one on a platform (#1523): what parts placed later are kept clear of.</summary>
            public StationPartDetail? Detail;
            public int Platform = -1;
            public int[] LinkPlatforms;
            public int[] LinkParts;
        }

        public readonly List<PlatformPiece> Platforms = new List<PlatformPiece>();
        public readonly List<PartPiece> Parts = new List<PartPiece>();

        /// <summary>The sum of the parts, cents (X3): platforms with what carries them, parts and units. Never a throat (X4).</summary>
        public long Cents;

        /// <summary>Why it cannot be put down, marked for translation; null when it can.</summary>
        public string Reason;

        public bool Allowed => Reason == null;
    }

    /// <summary>What a preset put down made (<see cref="StationPresets.Build"/>), by persistent id, for its undo.</summary>
    public sealed class PresetBuilt
    {
        public readonly List<ulong> Platforms = new List<ulong>();
        public readonly List<ulong> Parts = new List<ulong>();

        /// <summary>The stations its platforms ended in (after any merge with a station near, A2).</summary>
        public readonly List<Entity> Stations = new List<Entity>();

        public int Count => Platforms.Count + Parts.Count;
    }

    /// <summary>
    /// Station presets (#1381, #1362) put down from their blueprints (format 2): the pose a preset takes on the track
    /// under the cursor, its platforms and parts as orders on the map, the check of every platform against its track
    /// and the region's rules (X1: only a landmark's are exempt), the price as the sum of its parts (X3, never a throat,
    /// X4), and the making of its stations, platforms and parts through <see cref="StationEditor"/>. One code path for a
    /// preset the player puts down (<c>PlacePresetCommand</c>) and an old station converted (<see cref="Convert"/>).
    /// </summary>
    public static class StationPresets
    {
        /// <summary>The wood under a checked preset's platforms and parts (issue #1823).</summary>
        public static Core.Forestry.ForestStands.Felling WoodOf(EntityManager em, PresetPlan plan)
        {
            var platforms = new List<(Entity, float, float, int, float)>();
            foreach (PresetPlan.PlatformPiece p in plan.Platforms) platforms.Add((p.Segment, p.Plan.From, p.Plan.To, p.Plan.Side, p.Plan.Width));
            var parts = new List<StationPart>();
            foreach (PresetPlan.PartPiece p in plan.Parts) parts.Add(p.Part);
            return Zoning.WoodlandWorks.Together(new[] { Freight.FreightQueries.WoodOfPlatforms(em, platforms.ToArray()), Zoning.WoodlandWorks.OfParts(parts) });
        }

        /// <summary>
        /// About the same before its own track is laid, so that it cannot be checked yet: each platform straight from end to
        /// end beside its track, and the parts that stand by themselves.
        /// </summary>
        public static Core.Forestry.ForestStands.Felling WoodOf(PresetPlatformOrder[] platforms, PresetPartOrder[] parts)
        {
            var ground = new List<Core.Zoning.Rect2>();
            foreach (PresetPlatformOrder p in platforms)
            {
                float2 along = p.B.xz - p.A.xz;
                float length = math.length(along);
                if (!(length > 0f) || !(p.Width > 0f)) continue;
                along /= length;
                float2 aside = new float2(along.y, -along.x) * p.Side; // to the right of its direction
                float2 middle = (p.A.xz + p.B.xz) * 0.5f + aside * (PlatformGeometry.TrackToEdge + p.Width * 0.5f);
                ground.Add(new Core.Zoning.Rect2(middle, along, new float2(p.Width * 0.5f, length * 0.5f)));
            }

            var own = new List<StationPart>();
            foreach (PresetPartOrder p in parts)
            {
                if (p.Platform < 0 && !p.OnTrack) own.Add(new StationPart { Position = p.Position, Yaw = p.Yaw, Level = p.Level, Length = p.Length, Width = p.Width });
            }

            return Zoning.WoodlandWorks.Together(new[] { Zoning.WoodlandWorks.OfRects(ground), Zoning.WoodlandWorks.OfParts(own) });
        }

        /// <summary>How far from the cursor a track is looked for to fit a preset onto, metres.</summary>
        public const float FitRadius = 30f;

        /// <summary>How far from an old station's middle its track is looked for when it is converted, metres.</summary>
        public const float ConvertRadius = 60f;

        public static readonly string NotAPreset = Translations.Mark("That is not a station preset.");
        public static readonly string NoPresetFor = Translations.Mark("No preset rebuilds this station.");
        public static readonly string NoTrackToFit = Translations.Mark("The preset needs track to stand beside: put it on a railway.");

        // ---- which preset ----------------------------------------------------------------------------------------

        /// <summary>The catalogue entry of the preset that rebuilds facility type <paramref name="typeId"/> (one whose <c>replaces</c> names it, a package's first), else the shipped one.</summary>
        public static BlueprintEntry ForFacilityType(string typeId, BlueprintCatalog catalog = null)
        {
            catalog ??= BlueprintCatalog.Current;
            string shipped = StationPresetIds.ForFacilityType(typeId);
            if (shipped != null && catalog.Find(shipped) is BlueprintEntry own && own.Blueprint?.Preset != null) return own;
            foreach (BlueprintEntry e in catalog.Entries)
            {
                if (!e.Own && e.Blueprint?.Preset != null && e.Blueprint.Preset.Replaces.Contains(typeId)) return e;
            }

            return null;
        }

        /// <summary>
        /// Whether the preset with this key may put down exempt platforms (X1): a landmark preset a package ships, never one
        /// in the player's own content nor one read from text, so no hand-made file waives the region's rules.
        /// </summary>
        public static bool MayBeExempt(string key, BlueprintCatalog catalog = null)
        {
            BlueprintEntry e = string.IsNullOrEmpty(key) ? null : (catalog ?? BlueprintCatalog.Current).Find(key);
            return e != null && !e.Own && e.Blueprint != null && e.Blueprint.Exempt;
        }

        // ---- the pose and the orders --------------------------------------------------------------------------------

        /// <summary>
        /// Where a preset goes with its middle at <paramref name="cursor"/>: one that fits onto track takes the track's
        /// line and heading under the cursor (the way nearer <paramref name="turned"/>); one that brings its own, or finds
        /// no track, stands as the player turned it.
        /// </summary>
        public static PresetPose PoseAt(EntityManager em, Blueprint blueprint, float2 cursor, float turned, bool mirrored)
        {
            if (blueprint?.Preset == null || blueprint.Preset.Tracks == PresetTracks.Fit)
            {
                var at = new float3(cursor.x, Ground(cursor.x, cursor.y), cursor.y);
                Entity segment = RoadNetworkEditor.FindSegment(em, at, FitRadius, out _, TrackNetwork.Rail);
                // #1523: a copy of a tram's platforms fits its own track; a railway station's preset never turns to a tram's.
                if (segment == Entity.Null && blueprint != null && (blueprint.Preset == null || blueprint.Preset.Replaces.Count == 0))
                {
                    segment = RoadNetworkEditor.FindSegment(em, at, FitRadius, out _, TrackNetwork.Tram);
                }

                if (segment != Entity.Null && em.HasComponent<RoadSegment>(segment))
                {
                    return PresetPose.OnTrack(em.GetComponentData<RoadSegment>(segment).Curve, at, turned, mirrored);
                }
            }

            return new PresetPose(cursor.x, cursor.y, turned, mirrored);
        }

        /// <summary>The platforms of a preset at <paramref name="pose"/>, as orders on the map.</summary>
        public static PresetPlatformOrder[] Platforms(Blueprint blueprint, in PresetPose pose)
        {
            var list = new PresetPlatformOrder[blueprint.Platforms.Count];
            for (int i = 0; i < list.Length; i++)
            {
                Blueprint.Platform p = blueprint.Platforms[i];
                float2 a = pose.Apply(p.Ax, p.Az), b = pose.Apply(p.Bx, p.Bz);
                list[i] = new PresetPlatformOrder
                {
                    A = new float3(a.x, Ground(a.x, a.y), a.y),
                    B = new float3(b.x, Ground(b.x, b.y), b.y),
                    Side = (sbyte)pose.Side(p.Side),
                    Width = p.Width,
                    EndWidth = p.EndWidth,
                    HeightMm = (ushort)math.clamp(p.HeightMm, 0, ushort.MaxValue),
                    Station = p.Station,
                };
            }

            return list;
        }

        /// <summary>The parts and units of a preset at <paramref name="pose"/>, as orders on the map.</summary>
        public static PresetPartOrder[] Parts(Blueprint blueprint, in PresetPose pose)
        {
            var list = new PresetPartOrder[blueprint.Parts.Count];
            for (int i = 0; i < list.Length; i++)
            {
                Blueprint.Part p = blueprint.Parts[i];
                var o = new PresetPartOrder
                {
                    Kind = p.Kind,
                    Unit = p.Asset ?? string.Empty,
                    Platform = p.Platform,
                    Relative = p.Relative,
                    OnTrack = p.OnTrack,
                    Along = p.Along,
                    Out = p.Out,
                    Level = p.Level,
                    Length = p.Length,
                    Width = p.Width,
                    Rise = p.Rise,
                    From = p.From,
                    To = p.To,
                    LinkPlatforms = p.LinkPlatforms.ToArray(),
                    LinkParts = p.LinkParts.ToArray(),
                };
                if (p.Relative || StationPartKinds.IsAlongPlatform(p.Kind))
                {
                    // Turned from the platform's outward direction, which mirroring turns the other way.
                    o.Yaw = pose.Mirrored ? -p.Yaw : p.Yaw;
                }
                else
                {
                    float2 at = pose.Apply(p.X, p.Z);
                    o.Position = new float3(at.x, p.Y, at.y);
                    o.Yaw = math.radians(pose.Yaw(p.Yaw));
                }

                list[i] = o;
            }

            return list;
        }

        // ---- the check -------------------------------------------------------------------------------------------

        /// <summary>
        /// Checks a preset's platforms against the track beside them (each the one check, <see cref="StationQueries.Check"/>,
        /// with the region's rules unless <paramref name="exempt"/>), places its parts and prices everything. Refused, with
        /// the reason, when a platform finds no track or breaks a limit: a preset is put down whole or not at all. What
        /// carries each platform is offered, priced and refused as the station tool does (#1537, <see cref="PlatformSites.Offer"/>),
        /// platforms of one track sharing one box or cavern (X6); a landmark's exempt ones are never refused by it.
        /// With <paramref name="converting"/> an old station's place is taken as it is: nothing is refused for what carries
        /// it or for the old platforms still there, and no slope is cut. A platform off the ground gets its ways to the
        /// preset's building (<see cref="WithWays"/>), refused only where the heights leave no room for them (#1708).
        /// </summary>
        public static PresetPlan Plan(EntityManager em, IReadOnlyList<PresetPlatformOrder> platforms, IReadOnlyList<PresetPartOrder> parts, bool exempt,
            PriceFactors factors = null, StationPartCosts costs = null, bool converting = false)
        {
            var plan = new PresetPlan();
            if (platforms == null || platforms.Count == 0)
            {
                plan.Reason = NotAPreset;
                return plan;
            }

            var structures = new List<(long group, PlatformPlan plan, PlatformOffer offer)>();
            foreach (PresetPlatformOrder o in platforms)
            {
                float3 mid = (o.A + o.B) * 0.5f;
                Entity segment = RoadNetworkEditor.FindSegment(em, mid, PresetFit.SnapRadius, out _, TrackNetwork.Rail);
                if (segment == Entity.Null && !converting) segment = RoadNetworkEditor.FindSegment(em, mid, PresetFit.SnapRadius, out _, TrackNetwork.Tram); // #1523
                if (segment == Entity.Null || !em.HasComponent<RoadSegment>(segment))
                {
                    plan.Reason = NoTrackToFit;
                    return plan;
                }

                RoadSegment road = em.GetComponentData<RoadSegment>(segment);
                var arc = new ArcLength(road.Curve);
                float tA = road.Curve.ClosestT(o.A), tB = road.Curve.ClosestT(o.B);
                if (math.distance(road.Curve.Position(tA).xz, o.A.xz) > PresetFit.SnapRadius || math.distance(road.Curve.Position(tB).xz, o.B.xz) > PresetFit.SnapRadius)
                {
                    // An end beyond the segment: the whole platform must stand beside one stretch of track.
                    plan.Reason = PlatformPlan.OffTrack;
                    return plan;
                }

                float metresA = arc.DistanceAt(tA), metresB = arc.DistanceAt(tB);
                PresetFit.Span(metresA, metresB, o.Side, out float from, out float to, out int side, out bool reversed);
                PlatformTrack track = StationQueries.Track(em, segment);
                float width = PresetFit.Width(o.Width, track?.Kind ?? PlatformKind.Heavy, track?.SpeedKmh ?? 0f);
                var options = new PlatformOptions { Exempt = exempt, EndWidth = o.EndWidth, HeightMm = o.HeightMm };
                PlatformPlan check = StationQueries.Check(em, segment, from, to, side, width, options);
                PlatformOffer offer = PlatformSites.Offer(em, segment, check);
                if (converting && offer.Carrier == PlatformCarrier.Cutting) offer = new PlatformOffer();
                if (!exempt && !converting) PlatformOffers.Judge(check, offer);
                if (!check.Allowed)
                {
                    plan.Reason = check.Reason;
                    return plan;
                }

                if (!converting && (PlatformBuilds.Overlapping(em, segment, check.Side, check.From, check.To) != Entity.Null
                    || plan.Platforms.Exists(p => p.Segment == segment && p.Plan.Side == check.Side && p.Plan.From < check.To - 0.01f && p.Plan.To > check.From + 0.01f)))
                {
                    plan.Reason = Freight.FreightGuard.PlatformRefusal(em, segment, check.Side, check.From, check.To) ?? PlatformBuilds.Overlaps;
                    return plan;
                }

                structures.Add(((long)segment.Index << 32 | (uint)segment.Version, check, offer));
                plan.Platforms.Add(new PresetPlan.PlatformPiece { Segment = segment, Plan = check, Reversed = reversed, Level = PlatformOffers.LevelOf(offer.Carrier), Offer = offer, Station = o.Station });
            }

            PresetPricing.ShareStructures(structures, factors, costs);
            foreach (PresetPlan.PlatformPiece piece in plan.Platforms)
            {
                PlatformPlan p = piece.Plan;
                int height = p.HeightMm > 0 ? p.HeightMm : PlatformRules.Current.Kind(p.Kind).DefaultHeight();
                piece.Cents = PresetPricing.PlatformCents(p.Kind, p.Length, PlatformDrawing.MeanWidth(p.Length, p.Width, p.EndWidth), height, factors, costs) + piece.Offer.StructureCents;
                plan.Cents += piece.Cents;
            }

            if (parts != null)
            {
                IReadOnlyList<PresetPartOrder> orders = WithWays(em, plan, parts, out string noWay);
                if (!converting) plan.Reason = noWay; // #1708
                foreach (PresetPartOrder o in orders)
                {
                    PresetPlan.PartPiece piece = PlacePart(em, plan, o);
                    if (piece == null) continue;
                    piece.Part.CostCents = PresetPricing.PartCents(o.Kind, piece.Part.Length, piece.Part.Width, piece.Part.Rise, factors, costs);
                    plan.Cents += piece.Part.CostCents;
                    plan.Parts.Add(piece);
                    if (!converting) plan.Reason ??= Freight.FreightZones.StationRefusal(em, piece.Part); // #1363
                }
            }

            return plan;
        }

        /// <summary>
        /// The parts of a preset as its platforms' levels want them (<see cref="PresetHallWays"/>): with a platform in a tunnel
        /// (#1513) or on a viaduct (#1708), its building gets escalators and a lift to it and its crossing the level the track
        /// asks for; the same list when nothing changes. <paramref name="refusal"/>: why the heights leave no room for them.
        /// </summary>
        static IReadOnlyList<PresetPartOrder> WithWays(EntityManager em, PresetPlan plan, IReadOnlyList<PresetPartOrder> parts, out string refusal)
        {
            refusal = null;
            if (!plan.Platforms.Exists(p => p.Level != StationLevel.Surface)) return parts;
            var shapes = new List<PresetHallWays.Part>();
            foreach (PresetPartOrder o in parts)
            {
                shapes.Add(new PresetHallWays.Part
                {
                    Kind = o.Kind, Level = o.Level, Platform = o.Platform, Relative = o.Relative,
                    LinkPlatforms = new List<int>(o.LinkPlatforms ?? System.Array.Empty<int>()), LinkParts = new List<int>(o.LinkParts ?? System.Array.Empty<int>()),
                });
            }

            List<PresetHallWays.Way> ways = PresetHallWays.For(shapes, p => plan.Platforms[p].Level, plan.Platforms.Count);
            if (ways.Count == 0) return parts;
            var list = new List<PresetPartOrder>(parts);
            for (int i = 0; i < list.Count; i++)
            {
                PresetPartOrder o = list[i];
                o.LinkPlatforms = shapes[i].LinkPlatforms.ToArray();
                o.LinkParts = shapes[i].LinkParts.ToArray();
                if (shapes[i].Moved)
                {
                    o.Kind = shapes[i].Kind;
                    o.Level = (sbyte)shapes[i].Level;
                    o.Width = math.max(o.Width, PresetHallWays.CrossingWidth);
                    o.Position.y = CrossingAbove(em, plan.Platforms[o.Platform], out string shallow);
                    refusal ??= shallow;
                }

                list[i] = o;
            }

            for (int i = 0; i < parts.Count; i++)
            {
                PresetPartOrder o = list[i];
                if (shapes[i].Crossing < 0 || o.Platform < 0 || !o.Relative) continue;
                ToCrossing(plan, list[shapes[i].Crossing], shapes[i].Toward, ref o);
                list[i] = o;
            }

            foreach (PresetHallWays.Way way in ways)
            {
                var o = new PresetPartOrder
                {
                    Kind = way.Kind, Unit = string.Empty, Platform = way.Platform, Relative = true,
                    LinkPlatforms = new[] { way.Platform }, LinkParts = new[] { way.Hall },
                };
                if (shapes[way.Hall].Moved)
                {
                    // Beside the platform's other ways to it, or where a stair stands clear of the back edge.
                    int beside = shapes.FindIndex(s => s.Crossing == way.Hall && s.Platform == way.Platform);
                    o.Out = beside >= 0 ? list[beside].Out : -2f;
                    ToCrossing(plan, list[way.Hall], way.Toward, ref o);
                }
                else if (!ToBuilding(em, plan, list[way.Hall], way.Toward, ref o) && list[way.Hall].Kind == StationPartKind.UnitFacade)
                {
                    refusal ??= PresetHallWays.OutOfReach;
                }

                list.Add(o);
            }

            return list;
        }

        /// <summary>
        /// How high a moved crossing's floor is above its platform's top, m: as the station tool places one by hand, over the
        /// tracks' clearance on a viaduct and over the platform level in a station box, which must leave room for it under
        /// the street (<paramref name="shallow"/>: the reason when it does not).
        /// </summary>
        static float CrossingAbove(EntityManager em, PresetPlan.PlatformPiece on, out string shallow)
        {
            shallow = null;
            PlatformPlan p = on.Plan;
            int height = p.HeightMm > 0 ? p.HeightMm : PlatformRules.Current.Kind(p.Kind).DefaultHeight();
            if (on.Level != StationLevel.Underground) return StationPartChecks.FootbridgeRise(RailSections.RailOf(SegmentCrossSection.Read(em, on.Segment))?.Clearance ?? 0f, height);
            StationPartPlacer.LevelAt(em, on.Segment, p.From, p.To, out float depth, out _);
            if (depth < UndergroundStations.PlatformHall + UndergroundStations.Concourse) shallow = StationBox.TooShallow;
            return UndergroundStations.PlatformHall - height / 1000f;
        }

        /// <summary>The side of its line from A to B a platform of the plan is on: its orders are measured that way, its plan along the segment.</summary>
        static int OrderSide(PresetPlan.PlatformPiece on) => on.Reversed ? -on.Plan.Side : on.Plan.Side;

        /// <summary>Lays a way up along its platform to a moved crossing, as high as that is.</summary>
        static void ToCrossing(PresetPlan plan, in PresetPartOrder crossing, int toward, ref PresetPartOrder o)
        {
            PresetPlan.PlatformPiece on = plan.Platforms[o.Platform];
            float turned = math.radians(crossing.Yaw); // at 0 its length lies across the platform
            float wide = math.abs(math.sin(turned)) * crossing.Length + math.abs(math.cos(turned)) * crossing.Width;
            o.Level = crossing.Level;
            o.Rise = math.max(1f, crossing.Position.y);
            (o.Length, o.Width) = StationPartChecks.Footprint(o.Kind, o.Rise);
            o.Along = PresetHallWays.AtCrossing(toward, o.Length, crossing.Along, wide, on.Plan.Length);
            o.Yaw = PresetHallWays.YawAlong(toward, OrderSide(on));
        }

        /// <summary>Lays a way between a platform and the building <paramref name="hall"/> along the platform, as high as the street is above or below it there; false when it is too long to reach.</summary>
        static bool ToBuilding(EntityManager em, PresetPlan plan, in PresetPartOrder hall, int toward, ref PresetPartOrder o)
        {
            PresetPlan.PlatformPiece on = plan.Platforms[o.Platform];
            PlatformPlan p = on.Plan;
            StationPart building = PlacePart(em, plan, hall).Part;
            PresetFit.Project(p.BackPoints, p.Side, building.Position, out float at, out _);
            PresetFit.OnLine(p.BackPoints, at, out float3 back, out float2 direction);
            float turned = building.Yaw - PresetFit.Yaw(direction); // at 0 its length lies along the platform
            float wide = math.abs(math.cos(turned)) * building.Length + math.abs(math.sin(turned)) * building.Width;
            o.Rise = math.max(1f, math.abs(building.Position.y - back.y));
            (o.Length, o.Width) = StationPartChecks.Footprint(o.Kind, o.Rise);
            bool reaches = PresetHallWays.AtBuilding(toward, on.Level == StationLevel.Underground, o.Length, on.Reversed ? p.Length - at : at, wide, p.Length, out o.Along, out o.Out);
            o.Yaw = PresetHallWays.YawAlong(toward, OrderSide(on));
            return reaches;
        }

        /// <summary>Where a part of the preset stands, or null for one whose platform is not in the preset (never for a file the reader kept).</summary>
        static PresetPlan.PartPiece PlacePart(EntityManager em, PresetPlan plan, in PresetPartOrder o)
        {
            var part = new StationPart
            {
                Kind = o.Kind,
                Level = o.Level,
                Length = o.Length,
                Width = o.Width,
                Rise = o.Rise,
                Unit = new FixedString64Bytes(Clip(o.Unit ?? string.Empty, 60)),
            };
            PresetPlan.PlatformPiece on = o.Platform >= 0 && o.Platform < plan.Platforms.Count ? plan.Platforms[o.Platform] : null;
            if (o.Platform >= 0 && on == null) return null;
            StationPartDetail? detail = null;

            if (on != null)
            {
                PlatformPlan p = on.Plan;
                float length = p.Length;
                // The platform's own metres from its A end; its sampled lines run with the segment, from its From.
                float FromStart(float fromA) => on.Reversed ? length - fromA : fromA;
                float2 away;
                if (StationPartKinds.IsAlongPlatform(o.Kind))
                {
                    float a = PresetFit.OnSegment(o.From, p.From, p.To, on.Reversed), b = PresetFit.OnSegment(o.To, p.From, p.To, on.Reversed);
                    part.From = math.min(a, b);
                    part.To = math.max(a, b);
                    part.Length = part.To - part.From;
                    PresetFit.OnLine(p.BackPoints, (part.From + part.To) * 0.5f - p.From, out float3 middle, out float2 dir);
                    away = PresetFit.Right(dir) * p.Side;
                    part.Position = middle;
                    part.Yaw = PresetFit.Yaw(dir);
                    detail = new StationPartDetail { FromEdge = o.Kind == StationPartKind.Canopy ? math.max(0f, p.Width - StationPartChecks.CanopyColumnsFromBack) : 0f };
                }
                else if (o.Relative)
                {
                    float along = math.clamp(FromStart(o.Along), 0f, length);
                    PresetFit.OnLine(o.OnTrack ? p.EdgePoints : p.BackPoints, along, out float3 point, out float2 dir);
                    away = PresetFit.Right(dir) * p.Side;
                    if (o.OnTrack)
                    {
                        // Over the track's centre line at that point, across it.
                        RoadSegment road = em.GetComponentData<RoadSegment>(on.Segment);
                        float3 centre = road.Curve.Position(new ArcLength(road.Curve).TAt(p.From + along));
                        (part.Position, part.Yaw) = PresetFit.Beside(new float3(centre.x, point.y + o.Position.y, centre.z), away, 0f, o.Yaw);
                    }
                    else
                    {
                        (part.Position, part.Yaw) = PresetFit.Beside(point, away, o.Out, o.Yaw);
                        detail = Stretch(ref part, p, along, o.Out, o.Yaw);
                    }
                }
                else
                {
                    part.Position = o.Position;
                    part.Yaw = o.Yaw;
                }

                part.Platform = Entity.Null; // set as it is made
            }
            else
            {
                part.Position = o.Position;
                part.Yaw = o.Yaw;
            }

            // A part placed by its own position (no platform, or a platform but not placed along it) keeps its height
            // above the ground; one placed along a platform stands on the ground only where its kind does.
            bool absolute = on == null || (!o.Relative && !StationPartKinds.IsAlongPlatform(o.Kind));
            if (absolute) part.Position.y = Ground(part.Position.x, part.Position.z) + o.Position.y;
            else if (PresetFit.StandsOnGround(o.Kind)) part.Position.y = Ground(part.Position.x, part.Position.z);
            return new PresetPlan.PartPiece { Part = part, Detail = detail, Platform = o.Platform, LinkPlatforms = o.LinkPlatforms, LinkParts = o.LinkParts };
        }

        /// <summary>
        /// Notes which stretch of its platform a part standing on it takes up, and how far from the edge (#1523), as the
        /// station tool does for one it places; null, and no stretch, for one that stands behind the platform.
        /// </summary>
        static StationPartDetail? Stretch(ref StationPart part, PlatformPlan p, float along, float outward, float yawDegrees)
        {
            if (outward >= 0f) return null;
            if (StationPartChecks.AtPlatformEnd(part.Kind))
            {
                part.From = part.To = p.From + along;
                return new StationPartDetail();
            }

            (float length, float width) = StationPartChecks.Footprint(part.Kind, part.Rise);
            if (part.Length > 0f) length = part.Length;
            if (part.Width > 0f) width = part.Width;
            // Its yaw is from the outward direction: at 0 its length lies across the platform, a quarter round along it.
            float sin = math.abs(math.sin(math.radians(yawDegrees))), cos = math.abs(math.cos(math.radians(yawDegrees)));
            float half = (length * sin + width * cos) * 0.5f;
            part.From = p.From + along - half;
            part.To = p.From + along + half;
            float wide = PlatformGeometry.WidthAt(p.From + along, p.From, p.To, p.Width, p.EndWidth);
            return new StationPartDetail { FromEdge = math.max(0f, wide + outward - (length * cos + width * sin) * 0.5f) };
        }

        // ---- the making --------------------------------------------------------------------------------------------

        /// <summary>
        /// Makes what <paramref name="plan"/> holds: its stations (named from <paramref name="names"/>), platforms (each
        /// merging with a station within the merge distance, A2) and parts with their links, each keeping what it cost
        /// (its book value: the parts sum, X3). Pays nothing: the caller pays or, for a conversion, does not (X3).
        /// </summary>
        public static PresetBuilt Build(EntityManager em, PresetPlan plan, IReadOnlyList<string> names, bool exempt)
        {
            var built = new PresetBuilt();
            if (plan == null || !plan.Allowed) return built;
            var stations = new Dictionary<int, Entity>();
            var platforms = new Entity[plan.Platforms.Count];
            for (int i = 0; i < plan.Platforms.Count; i++)
            {
                PresetPlan.PlatformPiece piece = plan.Platforms[i];
                if (!stations.TryGetValue(piece.Station, out Entity station) || !em.Exists(station))
                {
                    string name = names != null && piece.Station < names.Count ? names[piece.Station] : null;
                    station = StationEditor.CreateStation(em, string.IsNullOrEmpty(name) ? null : name);
                }

                PlatformPlan p = piece.Plan;
                var options = new PlatformOptions { Exempt = exempt, EndWidth = p.EndWidth, HeightMm = p.HeightMm };
                Entity platform = StationEditor.CreatePlatform(em, piece.Segment, p.From, p.To, p.Side, p.Width, p.Kind, options, piece.Cents, station);
                Core.Networks.NetworkBuilt.Stamp(em, platform, 0); // its build day, so the ground its cutting digs is kept for the undo (#1536); the preset's undo refunds the price
                PlatformSites.Build(em, platform, p, piece.Offer); // #1537: the deck, the box or cavern, the cutting
                platforms[i] = platform;
                stations[piece.Station] = em.GetComponentData<Platform>(platform).Station; // a merge may have kept another
                built.Platforms.Add(PersistentIds.Of(em, platform));
            }

            var parts = new Entity[plan.Parts.Count];
            for (int i = 0; i < plan.Parts.Count; i++)
            {
                PresetPlan.PartPiece piece = plan.Parts[i];
                StationPart part = piece.Part;
                if (piece.Platform >= 0 && piece.Platform < platforms.Length)
                {
                    part.Platform = platforms[piece.Platform];
                    part.Station = em.GetComponentData<Platform>(part.Platform).Station;
                }
                else
                {
                    part.Station = em.GetComponentData<Platform>(platforms[PlatformOf(plan, i)]).Station;
                }

                var links = new List<Entity>();
                if (piece.LinkPlatforms != null)
                {
                    foreach (int l in piece.LinkPlatforms)
                    {
                        if (l >= 0 && l < platforms.Length) links.Add(platforms[l]);
                    }
                }

                parts[i] = StationEditor.AddPart(em, part, links);
                if (piece.Detail is StationPartDetail detail) em.AddComponentData(parts[i], detail);
                built.Parts.Add(PersistentIds.Of(em, parts[i]));
            }

            for (int i = 0; i < plan.Parts.Count; i++)
            {
                if (plan.Parts[i].LinkParts == null) continue;
                foreach (int l in plan.Parts[i].LinkParts)
                {
                    if (l >= 0 && l < parts.Length && l != i) StationEditor.Link(em, parts[i], parts[l]);
                }
            }

            foreach (Entity platform in platforms)
            {
                Entity s = em.GetComponentData<Platform>(platform).Station;
                if (!built.Stations.Contains(s)) built.Stations.Add(s);
            }

            return built;
        }

        /// <summary>
        /// The platform whose station a part on none belongs to (#1523: a copy may hold several stations): the first it
        /// links, itself or through other parts, else the nearest.
        /// </summary>
        static int PlatformOf(PresetPlan plan, int part)
        {
            if (plan.Platforms.Count == 1) return 0;
            var seen = new HashSet<int> { part };
            var next = new List<int> { part };
            for (int n = 0; n < next.Count; n++)
            {
                PresetPlan.PartPiece piece = plan.Parts[next[n]];
                if (piece.Platform >= 0) return piece.Platform;
                if (piece.LinkPlatforms != null && piece.LinkPlatforms.Length > 0) return piece.LinkPlatforms[0];
                for (int i = 0; i < plan.Parts.Count; i++)
                {
                    bool linked = piece.LinkParts != null && System.Array.IndexOf(piece.LinkParts, i) >= 0
                        || plan.Parts[i].LinkParts != null && System.Array.IndexOf(plan.Parts[i].LinkParts, next[n]) >= 0;
                    if (linked && seen.Add(i)) next.Add(i);
                }
            }

            int nearest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < plan.Platforms.Count; i++)
            {
                List<float3> back = plan.Platforms[i].Plan.BackPoints;
                if (back.Count == 0) continue;
                float gap = math.distance(back[back.Count / 2].xz, plan.Parts[part].Part.Position.xz);
                if (gap >= best) continue;
                best = gap;
                nearest = i;
            }

            return nearest;
        }

        /// <summary>
        /// Takes away what a preset made, by persistent id: its parts, then its platforms (a station left with none goes, with
        /// its parts). The ground the platforms' cuttings dug goes back first (#1536).
        /// </summary>
        public static int Remove(EntityManager em, IReadOnlyList<ulong> platforms, IReadOnlyList<ulong> parts)
        {
            int removed = 0;
            var wanted = new HashSet<ulong>();
            if (parts != null) foreach (ulong id in parts) wanted.Add(id);
            foreach (Entity e in ById(em, ComponentType.ReadOnly<StationPart>(), wanted))
            {
                StationEditor.RemovePart(em, e);
                removed++;
            }

            wanted.Clear();
            if (platforms != null) foreach (ulong id in platforms) wanted.Add(id);
            List<Entity> gone = ById(em, ComponentType.ReadOnly<Platform>(), wanted);
            // The newest first: where two cuttings overlap, the older one's ground is right only once the newer one's is back.
            for (int i = gone.Count - 1; i >= 0; i--) PlatformCuttings.PutBack(em, gone[i], 0);
            foreach (Entity e in gone)
            {
                StationEditor.RemovePlatform(em, e);
                removed++;
            }

            return removed;
        }

        static List<Entity> ById(EntityManager em, ComponentType type, HashSet<ulong> ids)
        {
            var list = new List<Entity>();
            if (ids.Count == 0) return list;
            using EntityQuery q = em.CreateEntityQuery(type, ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> idsOf = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                if (ids.Contains(idsOf[i].Value)) list.Add(all[i]);
            }

            // In id order: the same on every machine.
            list.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            return list;
        }

        // ---- convert ---------------------------------------------------------------------------------------------

        /// <summary>
        /// Converts an old pre-modelled station (A4) to the preset that rebuilds its type (#1381; the legacy lane's card
        /// action calls this): free, its value becomes the parts sum (X3). The preset is fitted onto the track the old
        /// station stood beside, its building on the old building's side; the old station's legacy platforms (the
        /// stations whose <see cref="Station.Facility"/> is it) go first. The new station keeps the facility in
        /// <see cref="Station.Facility"/>, so what still names the old station finds it; the facility itself is left for
        /// the caller to take away once its lines call at the new station. Returns the new station, or null with the
        /// reason (no preset for the type, no track, a platform the region's rules refuse), changing nothing.
        /// </summary>
        public static Entity Convert(EntityManager em, Entity facility, out string reason, out long valueCents)
        {
            valueCents = 0;
            if (facility == Entity.Null || !em.Exists(facility) || !em.HasComponent<TransportFacility>(facility))
            {
                reason = NoPresetFor;
                return Entity.Null;
            }

            TransportFacility old = em.GetComponentData<TransportFacility>(facility);
            BlueprintEntry entry = ForFacilityType(old.Type.ToString());
            if (entry == null)
            {
                reason = NoPresetFor;
                return Entity.Null;
            }

            Entity segment = RoadNetworkEditor.FindSegment(em, old.Position, ConvertRadius, out _, TrackNetwork.Rail);
            if (segment == Entity.Null)
            {
                reason = NoTrackToFit;
                return Entity.Null;
            }

            // Along the track, the way the old building's front ran (its +Z faces the track, so its right is along it),
            // mirrored when the building stood on the track's left: the preset's building stands on its right.
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            float facing = math.degrees(old.Yaw) + 90f;
            PresetPose along = PresetPose.OnTrack(road.Curve, old.Position, facing, false);
            float2 dir = new float2(math.sin(math.radians(along.Heading)), math.cos(math.radians(along.Heading)));
            float2 toBuilding = old.Position.xz - new float2(along.X, along.Z);
            bool left = math.dot(toBuilding, PresetFit.Right(dir)) < 0f;
            var pose = new PresetPose(along.X, along.Z, along.Heading, left);

            Blueprint blueprint = entry.Blueprint;
            var legacy = new List<Entity>();
            foreach (Entity s in StationQueries.Stations(em))
            {
                if (em.GetComponentData<Station>(s).Facility == facility) legacy.Add(s);
            }

            // The old legacy platforms stand where the new ones go: checked with them away, put back if refused.
            PresetPlan plan = Plan(em, Platforms(blueprint, pose), Parts(blueprint, pose), exempt: false, converting: true);
            if (!plan.Allowed)
            {
                reason = plan.Reason;
                return Entity.Null;
            }

            foreach (Entity s in legacy)
            {
                foreach (Entity p in StationQueries.PlatformsOf(em, s)) StationEditor.RemovePlatform(em, p);
                StationEditor.RemoveStationIfEmpty(em, s);
            }

            PresetBuilt built = Build(em, plan, blueprint.StationNames, exempt: false);
            Entity station = built.Stations.Count > 0 ? built.Stations[0] : Entity.Null;
            if (station != Entity.Null)
            {
                Station data = em.GetComponentData<Station>(station);
                data.Facility = facility;
                em.SetComponentData(station, data);
            }

            valueCents = plan.Cents;
            reason = null;
            return station;
        }

        static float Ground(float x, float z) => MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f;

        static string Clip(string s, int bytes)
        {
            while (System.Text.Encoding.UTF8.GetByteCount(s) > bytes) s = s.Substring(0, s.Length - 1);
            return s;
        }
    }
}
