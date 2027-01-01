using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws an island platform (#1397, plan I1): between the track nearest <see cref="TrackPoint"/> and the track nearest
    /// <see cref="FarPoint"/>, from <see cref="From"/> to <see cref="To"/> metres along the near segment, the island on its
    /// <see cref="Side"/>, <see cref="Width"/> wide edge to edge, at <see cref="HeightMm"/> (0: the kind's). Checked with
    /// <see cref="IslandBuilds.Check"/> (the station tool's preview asks the same): each face with the island's widths,
    /// and where the tracks are too close they are moved apart with reverse curves (A11) first. Refused, with
    /// <see cref="Reason"/>, when a check refuses, what would carry a face cannot be built (#1609,
    /// <see cref="PlatformSites.OfferIsland"/>), a platform stands on either face's side there, the curves do not fit,
    /// or the city cannot afford it. The city pays both faces (<see cref="PlatformBuilds.PriceCents"/>) and the track
    /// relaid (<see cref="IslandPlan.SpreadCents"/>, with its earthworks); nothing in the scenario editor. Undone within
    /// the minute as a platform (<see cref="PlatformUndo"/>): the island goes, its faces' price and the ground their
    /// cuttings dug (#1609) come back, the track stays where it was moved.
    /// </summary>
    public sealed class DrawIslandCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 TrackPoint;
        public readonly float3 FarPoint;
        public readonly float From;
        public readonly float To;
        public readonly sbyte Side;
        public readonly float Width;
        public readonly ushort HeightMm;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>The scenario editor: built for nothing.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The near face drawn (its other face is <see cref="IslandFaces.Other"/>), or <see cref="Entity.Null"/>.</summary>
        public Entity Platform { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What the city paid for the two faces, cents (the track relaid is not given back on undo).</summary>
        public long CostCents { get; private set; }

        /// <summary>What the city paid for moving the tracks apart, cents.</summary>
        public long SpreadCents { get; private set; }

        /// <summary>The middle of the near face's deck as built, for undo; empty when nothing was built.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public DrawIslandCommand(float3 trackPoint, float3 farPoint, float from, float to, sbyte side, float width, ushort heightMm = 0)
            : this(trackPoint, farPoint, from, to, side, width, heightMm, GameSession.TerraformContext, GameSession.IsScenarioEditor)
        {
        }

        public DrawIslandCommand(float3 trackPoint, float3 farPoint, float from, float to, sbyte side, float width, ushort heightMm,
            TerraformContext context, bool editor)
        {
            TrackPoint = trackPoint;
            FarPoint = farPoint;
            From = from;
            To = to;
            Side = side;
            Width = width;
            HeightMm = heightMm;
            Context = context;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("island start", From, 0f, 100000f) ??
            CommandLimits.Range("island end", To, 0f, 100000f) ??
            CommandLimits.Range("island width", Width, 1f, 100f) ??
            (math.all(math.isfinite(TrackPoint)) && math.all(math.abs(TrackPoint) < 1e7f) ? null : "track point is not a place") ??
            (math.all(math.isfinite(FarPoint)) && math.all(math.abs(FarPoint) < 1e7f) ? null : "far track point is not a place") ??
            (Side == 1 || Side == -1 ? null : $"island side {Side} is not 1 or -1");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            EntityManager em = entityManager;
            Entity near = PlatformBuilds.FindTrack(em, TrackPoint, RoadSpec.SnapRadius);
            Entity far = PlatformBuilds.FindTrack(em, FarPoint, RoadSpec.SnapRadius);
            if (near == Entity.Null)
            {
                Reason = PlatformPlan.NoTrack;
                return;
            }

            if (far == Entity.Null)
            {
                Reason = IslandPlan.NoSecondTrack;
                return;
            }

            // The far point on the same track: an island between the two tracks of a double track, split for it.
            bool split = far == near;

            var options = new PlatformOptions { HeightMm = HeightMm, Island = true };
            IslandPlan plan = IslandBuilds.Check(em, near, far, From, To, Side, Width, options);
            (PlatformOffer nearOffer, PlatformOffer farOffer) = PlatformSites.OfferIsland(em, near, far, plan);   // #1609: what carries each face, refused as a platform's
            if (!plan.Allowed)
            {
                Reason = plan.Refusal;
                return;
            }

            // The faces' own stretches stay clear of other platforms (a spread's stretch has none: CheckSite).
            if (PlatformBuilds.Overlapping(em, near, plan.Near.Side, plan.Near.From, plan.Near.To) != Entity.Null ||
                PlatformBuilds.Overlapping(em, far, plan.Far.Side, plan.Far.From, plan.Far.To) != Entity.Null)
            {
                Reason = Simulation.Freight.FreightGuard.PlatformRefusal(em, near, plan.Near.Side, plan.Near.From, plan.Near.To) ??
                         Simulation.Freight.FreightGuard.PlatformRefusal(em, far, plan.Far.Side, plan.Far.From, plan.Far.To) ?? PlatformBuilds.Overlaps;
                return;
            }

            bool free = Editor || Context == TerraformContext.ScenarioEditor;
            long faces = free ? 0 : PlatformBuilds.PriceCents(plan.Near, nearOffer) + PlatformBuilds.PriceCents(plan.Far, farOffer);
            long spread = free ? 0 : plan.SpreadCents;
            Core.Forestry.ForestStands.Felling wood = Simulation.Freight.FreightQueries.WoodOf(em, near, far, plan); // #1823
            long bill = free ? 0 : faces + spread + Simulation.Zoning.WoodlandWorks.FeeCents(wood);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (bill > 0 && budget != null && !budget.CanAfford(bill))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            if (!free && (Reason = FellingPermit.Refuse(Issuer, wood)) != null) return;

            // The tracks moved apart first; each face then stands beside its track's new stretch.
            (Entity segment, float from, float to, int side) nearFace = (near, plan.Near.From, plan.Near.To, plan.Near.Side);
            (Entity segment, float from, float to, int side) farFace = (far, plan.Far.From, plan.Far.To, plan.Far.Side);
            double grading = 0.0, structures = 0.0;
            if (split)
            {
                if (!SplitTrack(em, near, plan, ref nearFace, ref farFace, ref grading, ref structures)) return;
            }
            else
            {
                if (plan.NearSpread != null && !Move(em, near, plan.NearSpread, nearFace.side, ref nearFace, ref grading, ref structures)) return;
                if (plan.FarSpread != null && !Move(em, far, plan.FarSpread, farFace.side, ref farFace, ref grading, ref structures)) return;
            }

            Platform = StationEditor.CreateIsland(em, nearFace.segment, nearFace.from, nearFace.to, nearFace.side,
                farFace.segment, farFace.from, farFace.to, farFace.side, plan.FaceWidth, plan.Near.Kind, options, budget != null ? faces : 0);
            MarkMade(em, Platform, split ? (byte)(IslandFaces.Moved | IslandFaces.Split) : plan.NearSpread != null ? IslandFaces.Moved : (byte)0);
            Entity other = IslandFaces.Other(em, Platform);
            MarkMade(em, other, split ? (byte)(IslandFaces.Moved | IslandFaces.Split) : plan.FarSpread != null ? IslandFaces.Moved : (byte)0);
            if (budget != null && !free) CostCents = faces;
            Core.Networks.NetworkBuilt.Stamp(em, Platform, CostCents); // its build day and the faces' price, for undo
            Core.Networks.NetworkBuilt.Stamp(em, other, 0); // so the ground its cutting digs is kept too (#1609); the near face has the price
            PlatformSites.BuildIsland(em, Platform, nearOffer, other, farOffer);
            FellUnder(em, Platform, other, free);
            float3 middle = PlatformBuilds.DeckMiddle(em, Platform);
            if (budget != null && !free)
            {
                SpreadCents = spread;
                if (faces + spread > 0)
                {
                    budget.Pay("construction:transport", faces + spread);
                    // TRANSLATORS: What a drawn island platform is called in the city's list of projects (#1397).
                    budget.ReportProject(faces + spread, new ProjectSite(Translations.Mark("Island platform"), middle.x, middle.z), ProjectTags.ForTransport(TransportFacilityKind.RailStation));
                }

                RoadCharges.PayGrading(TransportOwner.Municipal, grading);
                RoadCharges.PayStructures(TransportOwner.Municipal, structures);
            }

            UndoPoints = new[] { middle };
        }

        /// <summary>
        /// Moves one track apart (<see cref="IslandBuilds.Spread"/>) and finds its face's stretch on the new segment along
        /// the island; false, with <see cref="Reason"/>, when the new track could not be laid (the old stretch is laid again).
        /// </summary>
        bool Move(EntityManager em, Entity segment, TrackSpread spread, int side,
            ref (Entity segment, float from, float to, int side) face, ref double grading, ref double structures)
        {
            IslandBuilds.Moved moved = IslandBuilds.Spread(em, segment, spread, Context);
            if (moved.Refusal != null || moved.Along == Entity.Null || !em.HasComponent<RoadSegment>(moved.Along))
            {
                Reason = moved.Refusal ?? TrackSpread.NoRoom;
                return false;
            }

            grading += moved.Grading.Cost;
            structures += moved.Structures.Cost;
            // Laid the way the old track ran, so the island stays on the same side unless the new segment runs back.
            face = IslandBuilds.FaceOn(em, moved.Along, spread.Pieces[1], side);
            return true;
        }

        /// <summary>
        /// Splits a double track for the island between its tracks (<see cref="IslandBuilds.Split"/>) and finds each face's
        /// stretch on its new single track; false, with <see cref="Reason"/>, when they could not be laid.
        /// </summary>
        bool SplitTrack(EntityManager em, Entity segment, IslandPlan plan, ref (Entity segment, float from, float to, int side) nearFace,
            ref (Entity segment, float from, float to, int side) farFace, ref double grading, ref double structures)
        {
            IslandBuilds.Moved moved = IslandBuilds.Split(em, segment, plan, Context);
            if (moved.Refusal != null || moved.Alongs.Count < 2 || moved.Alongs[0] == Entity.Null || moved.Alongs[1] == Entity.Null)
            {
                Reason = moved.Refusal ?? TrackSplit.CannotSplit;
                return false;
            }

            grading += moved.Grading.Cost;
            structures += moved.Structures.Cost;
            nearFace = IslandBuilds.FaceOn(em, moved.Alongs[0], plan.NearSpread.Pieces[1], -1);
            farFace = IslandBuilds.FaceOn(em, moved.Alongs[1], plan.FarSpread.Pieces[1], 1);
            return true;
        }

        /// <summary>Fells the wood under an island where it stands now: its tracks may have moved since it was planned (#1823).</summary>
        internal static void FellUnder(EntityManager em, Entity near, Entity far, bool free)
        {
            Platform a = em.GetComponentData<Platform>(near), b = em.GetComponentData<Platform>(far);
            Simulation.Zoning.WoodlandWorks.FellForCity(Simulation.Freight.FreightQueries.WoodOfPlatforms(em, (a.Segment, a.From, a.To, a.Side, a.Width), (b.Segment, b.From, b.To, b.Side, b.Width)), free);
        }

        /// <summary>How a face's track came to be where it is (<see cref="Platform.IslandMade"/>).</summary>
        internal static void MarkMade(EntityManager em, Entity face, byte made)
        {
            Platform p = em.GetComponentData<Platform>(face);
            p.IslandMade = made;
            em.SetComponentData(face, p);
        }
    }

    /// <summary>
    /// Resizes an island platform (#1397): the island whose face's deck holds <see cref="Point"/> gets the stretch
    /// <see cref="From"/>–<see cref="To"/> along its near track as it stood before the island (<see cref="IslandBuilds.BaseOf"/>:
    /// the station tool measures its handles there) and the width <see cref="Width"/>, edge to edge, both faces together.
    /// Checked as drawing it there afresh (<see cref="IslandBuilds.CheckResize"/>): where its track was moved apart (or
    /// split from a double track) for it, that move is laid again for the new island, nearer or further apart, or the
    /// track laid back on its line where the island no longer needs it moved. The city pays what the faces cost over what
    /// was paid (a smaller island gives nothing back) and the track laid again. Refused, with <see cref="Reason"/>, as a
    /// draw is, and while station parts stand on it when its track is laid again. Not undone: the track has moved.
    /// </summary>
    public sealed class ResizeIslandCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 Point;
        public readonly float From;
        public readonly float To;
        public readonly float Width;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The near face after the change, or <see cref="Entity.Null"/>.</summary>
        public Entity Platform { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What the city paid for the change, cents.</summary>
        public long CostCents { get; private set; }

        public ResizeIslandCommand(float3 point, float from, float to, float width)
            : this(point, from, to, width, GameSession.TerraformContext, GameSession.IsScenarioEditor)
        {
        }

        public ResizeIslandCommand(float3 point, float from, float to, float width, TerraformContext context, bool editor)
        {
            Point = point;
            From = from;
            To = to;
            Width = width;
            Context = context;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("island start", From, 0f, 100000f) ??
            CommandLimits.Range("island end", To, 0f, 100000f) ??
            CommandLimits.Range("island width", Width, 1f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            EntityManager em = entityManager;
            Entity face = StationQueries.PlatformAt(em, Point, PlatformDrawing.HandleReach + 0.5f);
            if (face == Entity.Null || !em.GetComponentData<Platform>(face).IsIsland)
            {
                Reason = IslandBase.NotAnIsland;
                return;
            }

            IslandBase b = IslandBuilds.BaseOf(em, face);
            if (b.Refusal != null)
            {
                Reason = b.Refusal;
                return;
            }

            Platform near = em.GetComponentData<Platform>(b.Near), far = em.GetComponentData<Platform>(b.Far);
            PlatformOptions options = StationQueries.OptionsOf(near);
            options.Island = true;
            options.EndWidth = 0f;
            IslandPlan plan = IslandBuilds.CheckResize(em, b, From, To, Width, options);
            (PlatformOffer nearOffer, PlatformOffer farOffer) = PlatformSites.OfferIsland(em, near.Segment, far.Segment, plan, b.Near, b.Far);   // #1609
            if (!plan.Allowed)
            {
                Reason = plan.Refusal;
                return;
            }

            bool relays = b.Relays || b.Split || plan.Spreads;
            if (relays && (PartsUse(em, b.Near) || PartsUse(em, b.Far)))
            {
                Reason = Translations.Mark("Parts stand on it now: remove them first.");
                return;
            }

            if (!relays && (PlatformBuilds.Overlapping(em, near.Segment, plan.Near.Side, plan.Near.From, plan.Near.To, b.Near) != Entity.Null ||
                            PlatformBuilds.Overlapping(em, far.Segment, plan.Far.Side, plan.Far.From, plan.Far.To, b.Far) != Entity.Null))
            {
                Reason = Simulation.Freight.FreightGuard.PlatformRefusal(em, near.Segment, plan.Near.Side, plan.Near.From, plan.Near.To) ??
                         Simulation.Freight.FreightGuard.PlatformRefusal(em, far.Segment, plan.Far.Side, plan.Far.From, plan.Far.To) ?? PlatformBuilds.Overlaps;
                return;
            }

            bool free = Editor || Context == TerraformContext.ScenarioEditor;
            long price = PlatformBuilds.PriceCents(plan.Near, nearOffer) + PlatformBuilds.PriceCents(plan.Far, farOffer);
            long faces = free ? 0 : PlatformDrawing.ResizeCents(near.CostCents + far.CostCents, price);
            long spread = free ? 0 : plan.SpreadCents;
            Core.Forestry.ForestStands.Felling wood = Simulation.Freight.FreightQueries.WoodOf(em, near.Segment, far.Segment, plan); // #1823
            long bill = free ? 0 : faces + spread + Simulation.Zoning.WoodlandWorks.FeeCents(wood);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (bill > 0 && budget != null && !budget.CanAfford(bill))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            if (!free && (Reason = FellingPermit.Refuse(Issuer, wood)) != null) return;

            var grading = new TerraformResult();
            var structures = new RoadGrading.StructureResult();
            if (!relays)
            {
                StationEditor.PlaceFace(em, b.Near, near.Segment, plan.Near.From, plan.Near.To, plan.Near.Side, plan.FaceWidth, near.IslandMade);
                StationEditor.PlaceFace(em, b.Far, far.Segment, plan.FarFrom, plan.FarTo, plan.FarSide, plan.FaceWidth, far.IslandMade);
            }
            else
            {
                // Off their tracks while those are laid again, so the track's removal leaves them.
                float3 nearMiddle = PlatformBuilds.DeckMiddle(em, b.Near), farMiddle = PlatformBuilds.DeckMiddle(em, b.Far);
                StationEditor.PlaceFace(em, b.Near, Entity.Null, near.From, near.To, near.Side, near.Width, near.IslandMade);
                StationEditor.PlaceFace(em, b.Far, Entity.Null, far.From, far.To, far.Side, far.Width, far.IslandMade);
                (Entity segment, float from, float to, int side) nearFace = default, farFace = default;
                byte nearMade = 0, farMade = 0;
                string why = null;
                bool laid;
                if (b.Split)
                {
                    var both = new List<Entity>(b.NearChain);
                    both.AddRange(b.FarChain);
                    var was = new List<TakenTrack>();
                    Entity twin = IslandBuilds.Restore(em, both, b.NearTrack.Curve, b.NearTrack.Section, b.NearMode, Context, ref grading, ref structures, out why, was);
                    laid = twin != Entity.Null;
                    if (laid)
                    {
                        IslandBuilds.Moved m = IslandBuilds.Split(em, twin, plan, Context);
                        laid = m.Refusal == null && m.Alongs.Count == 2 && m.Alongs[0] != Entity.Null && m.Alongs[1] != Entity.Null;
                        why = m.Refusal ?? (laid ? null : TrackSplit.CannotSplit);
                        if (laid)
                        {
                            Add(ref grading, ref structures, m);
                            TakenTrack.SignAgain(em, was, Laid(m));   // #1545
                            nearFace = IslandBuilds.FaceOn(em, m.Alongs[0], plan.NearSpread.Pieces[1], -1);
                            farFace = IslandBuilds.FaceOn(em, m.Alongs[1], plan.FarSpread.Pieces[1], 1);
                            nearMade = farMade = IslandFaces.Moved | IslandFaces.Split;
                        }
                    }
                }
                else
                {
                    laid = Lay(em, b.NearChain, b.NearTrack, b.NearMode, near.Segment, plan.NearSpread, plan.Near.From, plan.Near.To, plan.Near.Side,
                               ref nearFace, ref nearMade, ref grading, ref structures, ref why) &&
                           Lay(em, b.FarChain, b.FarTrack, b.FarMode, far.Segment, plan.FarSpread, plan.FarFrom, plan.FarTo, plan.FarSide,
                               ref farFace, ref farMade, ref grading, ref structures, ref why);
                }

                if (!laid)
                {
                    // The track stands as far as it was laid; the faces go back beside whatever track is there now.
                    Reason = why ?? TrackSpread.NoRoom;
                    Reattach(em, b.Near, nearMiddle, near);
                    Reattach(em, b.Far, farMiddle, far);
                    return;
                }

                StationEditor.PlaceFace(em, b.Near, nearFace.segment, nearFace.from, nearFace.to, nearFace.side, plan.FaceWidth, nearMade);
                StationEditor.PlaceFace(em, b.Far, farFace.segment, farFace.from, farFace.to, farFace.side, plan.FaceWidth, farMade);
            }

            PlatformSites.BuildIsland(em, b.Near, nearOffer, b.Far, farOffer);   // #1609
            DrawIslandCommand.FellUnder(em, b.Near, b.Far, free);
            Platform = b.Near;
            if (budget != null && !free)
            {
                CostCents = faces + spread;
                if (CostCents > 0)
                {
                    budget.Pay("construction:transport", CostCents);
                    float3 middle = PlatformBuilds.DeckMiddle(em, b.Near);
                    budget.ReportProject(CostCents, new ProjectSite(Translations.Mark("Island platform"), middle.x, middle.z), ProjectTags.ForTransport(TransportFacilityKind.RailStation));
                }

                Platform now = em.GetComponentData<Platform>(b.Near);
                now.CostCents += faces;
                em.SetComponentData(b.Near, now);
                RoadCharges.PayGrading(TransportOwner.Municipal, grading.Cost);
                RoadCharges.PayStructures(TransportOwner.Municipal, structures.Cost);
            }
        }

        /// <summary>
        /// One face's track laid for the resized island: its earlier move laid back on the line (<paramref name="chain"/>),
        /// then moved apart as <paramref name="spread"/> says, if it does; the face's new stretch in <paramref name="face"/>.
        /// </summary>
        bool Lay(EntityManager em, List<Entity> chain, PlatformTrack before, RoadVerticalMode mode, Entity segment, TrackSpread spread,
            float from, float to, int side, ref (Entity segment, float from, float to, int side) face, ref byte made,
            ref TerraformResult grading, ref RoadGrading.StructureResult structures, ref string why)
        {
            Entity track = segment;
            var was = new List<TakenTrack>();
            if (chain.Count > 0)
            {
                track = IslandBuilds.Restore(em, chain, before.Curve, before.Section, mode, Context, ref grading, ref structures, out why, was);
                if (track == Entity.Null) return false;
            }

            if (spread == null)
            {
                face = (track, from, to, side);
                made = 0;
                return true;
            }

            IslandBuilds.Moved m = IslandBuilds.Spread(em, track, spread, Context);
            if (m.Refusal != null || m.Along == Entity.Null)
            {
                why = m.Refusal ?? TrackSpread.NoRoom;
                return false;
            }

            Add(ref grading, ref structures, m);
            TakenTrack.SignAgain(em, was, Laid(m));   // #1545
            face = IslandBuilds.FaceOn(em, m.Along, spread.Pieces[1], side);
            made = IslandFaces.Moved;
            return true;
        }

        /// <summary>The track once it is laid again: what is left of it before and after the island, and the new pieces.</summary>
        static List<Entity> Laid(in IslandBuilds.Moved m) => new List<Entity>(m.Segments) { m.Before, m.After };

        static void Add(ref TerraformResult grading, ref RoadGrading.StructureResult structures, in IslandBuilds.Moved m)
        {
            grading = new TerraformResult { Volume = grading.Volume + m.Grading.Volume, Cost = grading.Cost + m.Grading.Cost };
            structures.Cost += m.Structures.Cost;
        }

        /// <summary>A face put back beside the track now nearest where it stood, as long as it was; removed (with the island) when there is none.</summary>
        static void Reattach(EntityManager em, Entity face, float3 middle, in Platform was)
        {
            if (!em.Exists(face) || !em.HasComponent<Platform>(face)) return;
            Entity segment = PlatformBuilds.FindTrack(em, middle, 15f);
            if (segment == Entity.Null)
            {
                StationEditor.RemovePlatform(em, face);
                return;
            }

            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(s.Curve);
            float along = arc.DistanceAt(s.Curve.ClosestT(middle));
            float half = (was.To - was.From) * 0.5f;
            float from = math.max(0f, along - half), to = math.min(arc.Length, along + half);
            StationEditor.PlaceFace(em, face, segment, from, to, PlatformGeometry.SideOf(s.Curve, middle), was.Width, 0);
        }

        /// <summary>Whether a part stands on the platform or links to it.</summary>
        static bool PartsUse(EntityManager em, Entity platform)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using NativeArray<Entity> parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity part in parts)
            {
                if (em.GetComponentData<StationPart>(part).Platform == platform) return true;
                if (StationEditor.LinksOf(em, part).Contains(platform)) return true;
            }

            return false;
        }
    }
}
